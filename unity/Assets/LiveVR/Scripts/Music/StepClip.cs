using System;
using System.Collections.Generic;

namespace LiveVR.Music
{
    /// <summary>A note in the sequencer's clip. Times are in beats from the start of the clip's loop.</summary>
    public struct StepNote
    {
        public int Pitch;
        public float Start, Length;
        public int Velocity; // 1..127
        public int Chance;   // percent
        public bool Muted;   // switched off in Live

        public float End => Start + Length;
        public bool Is(int pitch, float start) => Pitch == pitch && Math.Abs(Start - start) < StepClip.Same;
    }

    public enum StepChange { Add, Remove, Velocity, Chance, Length }

    /// <summary>
    /// The clip that the step sequencer has open: its notes as Live last sent them, with the changes
    /// made here on top. Live takes about 0.2 s to confirm a change, so it shows at once and is sent
    /// again if Live doesn't confirm it. After that, what Live says counts.
    /// Pure logic with no Unity calls, so tools/steps-check can run it.
    /// </summary>
    public sealed class StepClip
    {
        public const float Same = 2e-3f;   // as in remote_script/LiveVR/sequencer.py
        public const float BlockBeats = 4f;
        const float ResendAfter = 0.35f, GiveUpAfter = 1.4f;

        public const int NoClip = -1, Drums = 0, Melodic = 1;

        /// <summary>Changes whenever another clip is open.</summary>
        public int Id { get; private set; } = -1;
        public int Kind { get; private set; } = NoClip;
        public bool Exists => Kind != NoClip;
        public string Track { get; private set; } = "";
        public string Name { get; private set; } = "";
        public int Rgb { get; private set; } = -1;
        /// <summary>A bar, and a beat of the clip's time signature, in quarter notes.</summary>
        public float Bar { get; private set; } = 4f;
        public float Beat { get; private set; } = 1f;
        /// <summary>The clip's place in the set, from 0; -1: its track is folded away.</summary>
        public int TrackIndex { get; private set; } = -1;
        public int SceneIndex { get; private set; } = -1;

        /// <summary>Beats, with a change that Live hasn't confirmed yet.</summary>
        public float Length => _toLength > 0f ? _toLength : _length;
        /// <summary>Live is still doubling the clip.</summary>
        public bool Doubling => _toLength > 0f && _doubling;

        /// <summary>How changes get to Live. The number is the new velocity, percent or beats.</summary>
        public Action<StepChange, StepNote, float> Send;
        public Action<float> SendLength;
        public Action<float> SendDouble;

        sealed class Pending
        {
            public StepChange Change;
            public StepNote Note;
            public float Value, SentAt, FirstAt;
            public bool Held;     // still under the finger: not sent yet
            public bool Replaces; // an earlier change of the same thing, which Live may be about to confirm
        }

        readonly List<StepNote[][]> _blocks = new List<StepNote[][]>(); // each 4 beats, in the parts they came in
        readonly List<Pending> _pending = new List<Pending>();
        readonly List<StepNote> _live = new List<StepNote>(), _notes = new List<StepNote>();
        bool _liveChanged = true, _changed = true;
        float _length, _toLength, _fromLength, _lengthSentAt, _lengthFirstAt;
        bool _doubling;
        int _revision;

        static bool AddsOrRemoves(StepChange c) => c == StepChange.Add || c == StepChange.Remove;

        // -- What Live says ----------------------------------------------------

        public void SetInfo(int id, int kind, string track, int rgb, string name, float length, float bar, float beat, int trackIndex, int sceneIndex)
        {
            if (id != Id || kind == NoClip) Forget();
            Id = id;
            Kind = kind;
            Track = track;
            Rgb = rgb;
            Name = name;
            Bar = bar > 0f ? bar : 4f;
            Beat = beat > 0f ? beat : 1f;
            TrackIndex = trackIndex;
            SceneIndex = sceneIndex;
            _length = Math.Max(0f, length);
            int blocks = BlockCount(_length);
            if (blocks < _blocks.Count) _blocks.RemoveRange(blocks, _blocks.Count - blocks);
            while (_blocks.Count < blocks) _blocks.Add(null);
            _liveChanged = true;
        }

        /// <summary>Another clip, or none: nothing of the old one is left.</summary>
        public void Forget()
        {
            Id = -1;
            Kind = NoClip;
            Track = Name = "";
            TrackIndex = SceneIndex = -1;
            _length = _toLength = 0f;
            _blocks.Clear();
            _pending.Clear();
            _liveChanged = true;
        }

        const int MaxBlocks = 256;
        static int BlockCount(float length) => Math.Min(MaxBlocks, (int)Math.Ceiling(length / BlockBeats - 1e-4f));

        public void SetNotes(int id, int block, int part, int parts, StepNote[] notes)
        {
            if (id != Id || block < 0 || block >= MaxBlocks || part < 0 || part >= parts || parts > 1000) return;
            // The notes of a clip that just got longer can come before its new length.
            while (_blocks.Count <= block) _blocks.Add(null);
            if (_blocks[block] == null || _blocks[block].Length != parts) _blocks[block] = new StepNote[parts][];
            _blocks[block][part] = notes;
            _liveChanged = true;
        }

        /// <summary>Every note has arrived.</summary>
        public bool Complete
        {
            get
            {
                foreach (var b in _blocks) if (b == null || Array.IndexOf(b, null) >= 0) return false;
                return Exists;
            }
        }

        // -- What it shows -----------------------------------------------------

        /// <summary>Goes up when the notes or the length may have changed.</summary>
        public int Revision
        {
            get
            {
                _ = Notes;
                return _revision;
            }
        }

        /// <summary>In order of their start. Not to be changed.</summary>
        public List<StepNote> Notes
        {
            get
            {
                if (_liveChanged)
                {
                    _live.Clear();
                    foreach (var b in _blocks)
                        if (b != null) foreach (var part in b) if (part != null) _live.AddRange(part);
                    _liveChanged = false;
                    _changed = true;
                }
                if (_changed)
                {
                    _notes.Clear();
                    _notes.AddRange(_live);
                    foreach (var p in _pending) Apply(p);
                    _notes.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.Pitch.CompareTo(b.Pitch));
                    _changed = false;
                    _revision++;
                }
                return _notes;
            }
        }

        static int Find(List<StepNote> notes, int pitch, float start)
        {
            for (int i = 0; i < notes.Count; i++) if (notes[i].Is(pitch, start)) return i;
            return -1;
        }

        void Apply(Pending p)
        {
            int at = Find(_notes, p.Note.Pitch, p.Note.Start);
            if (p.Change == StepChange.Add)
            {
                if (at >= 0) return;
                for (int i = 0; i < _notes.Count; i++)
                {
                    var n = _notes[i];
                    if (n.Pitch != p.Note.Pitch || n.Start >= p.Note.Start || n.End <= p.Note.Start) continue;
                    n.Length = p.Note.Start - n.Start;
                    _notes[i] = n;
                }
                _notes.Add(p.Note);
            }
            else if (at < 0) { }
            else if (p.Change == StepChange.Remove) _notes.RemoveAt(at);
            else _notes[at] = With(_notes[at], p.Change, p.Value);
        }

        static StepNote With(StepNote n, StepChange change, float value)
        {
            if (change == StepChange.Velocity) n.Velocity = (int)value;
            else if (change == StepChange.Chance) n.Chance = (int)value;
            else if (change == StepChange.Length) n.Length = value;
            return n;
        }

        /// <summary>Beats until the next note of the same pitch. A note can't reach past it.</summary>
        public float Room(int pitch, float start)
        {
            foreach (var n in Notes) if (n.Pitch == pitch && n.Start > start + Same) return n.Start - start;
            return float.MaxValue;
        }

        // -- Changes -----------------------------------------------------------

        public void Add(StepNote note, float now)
        {
            note.Length = Math.Min(note.Length, Room(note.Pitch, note.Start));
            Change(StepChange.Add, note, 0f, now);
        }

        public void Remove(StepNote note, float now) => Change(StepChange.Remove, note, 0f, now);

        void Change(StepChange change, StepNote note, float value, float now)
        {
            var p = Put(change, note, value);
            p.Held = false;
            p.FirstAt = p.SentAt = now;
            Send?.Invoke(change, p.Note, value);
        }

        Pending Put(StepChange change, StepNote note, float value)
        {
            bool all = AddsOrRemoves(change);
            int before = _pending.RemoveAll(p => p.Note.Is(note.Pitch, note.Start) && (p.Change == change || all));
            var added = new Pending { Change = change, Note = note, Value = value, Replaces = before > 0 };
            _pending.Add(added);
            _changed = true;
            return added;
        }

        /// <summary>Shows a value while the finger still drags it. Live gets it with <see cref="Commit"/>, so the drag is one Undo step.</summary>
        public void Preview(StepChange change, StepNote note, float value) => Put(change, note, value).Held = true;

        public void Commit(float now)
        {
            foreach (var p in _pending)
            {
                if (!p.Held) continue;
                p.Held = false;
                p.FirstAt = p.SentAt = now;
                Send?.Invoke(p.Change, p.Note, p.Value);
            }
        }

        public void CancelPreview()
        {
            if (_pending.RemoveAll(p => p.Held) > 0) _changed = true;
        }

        public void SetLength(float beats, float now)
        {
            if (!Exists || Math.Abs(beats - Length) < Same) return;
            _toLength = beats;
            _doubling = false;
            _changed = true;
            _lengthFirstAt = _lengthSentAt = now;
            SendLength?.Invoke(beats);
        }

        public void Double(float now)
        {
            if (!Exists || Doubling) return;
            _fromLength = Length;
            _toLength = 2f * _fromLength;
            _doubling = true;
            _changed = true;
            _lengthFirstAt = _lengthSentAt = now;
            SendDouble?.Invoke(_fromLength);
        }

        /// <summary>Call every frame: drops what Live has confirmed, and sends the rest again.</summary>
        public void Update(float now)
        {
            if (_toLength > 0f)
            {
                if (Math.Abs(_length - _toLength) < Same || now - _lengthFirstAt > GiveUpAfter)
                {
                    _toLength = 0f;
                    _changed = true;
                }
                else if (now - _lengthSentAt > ResendAfter)
                {
                    _lengthSentAt = now;
                    if (_doubling) SendDouble?.Invoke(_fromLength);
                    else SendLength?.Invoke(_toLength);
                }
            }
            if (_pending.Count == 0) return;
            _ = Notes; // brings _live up to date
            for (int i = _pending.Count - 1; i >= 0; i--)
            {
                var p = _pending[i];
                if (p.Held) continue;
                bool early = p.Replaces && now - p.FirstAt < ResendAfter;
                if (!early && Confirmed(p) || now - p.FirstAt > GiveUpAfter)
                {
                    _pending.RemoveAt(i);
                    _changed = true;
                }
                else if (now - p.SentAt > ResendAfter)
                {
                    p.SentAt = now;
                    Send?.Invoke(p.Change, p.Note, p.Value);
                }
            }
        }

        bool Confirmed(Pending p)
        {
            int at = Find(_live, p.Note.Pitch, p.Note.Start);
            if (p.Change == StepChange.Remove) return at < 0;
            if (at < 0) return false;
            var n = _live[at];
            return p.Change == StepChange.Add || p.Change == StepChange.Velocity && n.Velocity == (int)p.Value
                || p.Change == StepChange.Chance && n.Chance == (int)p.Value
                || p.Change == StepChange.Length && Math.Abs(n.Length - p.Value) < Same;
        }
    }
}
