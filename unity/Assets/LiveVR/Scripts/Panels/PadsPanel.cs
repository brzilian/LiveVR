using System.Collections.Generic;
using System.Globalization;
using LiveVR.Interaction;
using LiveVR.Music;
using LiveVR.Net;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// The drum and note pads: 8 columns by 4 rows of 40 mm pads.
    ///
    ///   Pads  Perform                                                Live 120.0 BPM
    ///   [Drum] [Note]  [&lt;] [&gt;] * Drums 808 Kit       Pads [v] [^]     [C Minor v]
    ///   [Accent]       (16 drum pads)            |  (the selected drum at 16 pitches)
    ///   [Velocity]
    ///   [Octave up]        or, in Note mode, 32 notes across the full width
    ///   [Octave down]
    ///                        (=== move handle ===)
    ///
    /// Drum mode is laid out like 16 Pitches on Ableton Move: pressing a drum plays and selects
    /// it, and the right half plays that drum at 16 pitches. A Drum Rack uses the note number
    /// to pick the drum, so the pitch goes beside it as the note's own pitch bend (MPE).
    ///
    /// The key button opens the root, the scale, In key or Chromatic, and in Note mode the grid
    /// interval: how many scale notes up each row starts from the row below.
    ///
    /// Choosing a track with the arrows, Drum or Note arms it in Live, as Push does.
    /// </summary>
    public class PadsPanel : GlassPanel
    {
        public BridgeClient bridge;
        [Tooltip("Velocity drag feel: share of the finger's movement that counts when it moves slowly.")]
        public float slowGain = 0.35f;

        const int Drum = LiveClient.PadsDrum, Note = LiveClient.PadsNote;
        const int Rows = 4, Columns = 8, Count = Rows * Columns, ScalesPerPage = 10;
        const int AccentVelocity = 127, DefaultVelocity = 100;
        const int MinNoteOctave = -1, MaxNoteOctave = 6, MinPitchOctave = 1, MaxPitchOctave = 5;
        const float Mm = 0.001f;
        const float PadX = 90f, PadY = 62f, PadPitch = 52f; // mm, the first pad's far left corner
        const float LabelShare = 0.7f; // cap height of a font size, as on the design

        static readonly Color Amber = new Color(1f, 0.70f, 0.24f);
        static readonly Color InKey = new Color(0.82f, 0.83f, 0.85f), OutOfKey = new Color(0.28f, 0.29f, 0.32f);

        /// <summary>A button, with a second line of words on some.</summary>
        sealed class Key
        {
            public PanelButton Button;
            public TextMeshPro Second; // a smaller line under the first
        }

        struct Sounding
        {
            public int Channel, Note;
            public float Until; // for a velocity being tried out; 0: until the finger lifts
        }

        PlayPad[] _pads;
        readonly Dictionary<int, Sounding> _sounding = new Dictionary<int, Sounding>(); // by pad
        readonly MpeChannels _channels = new MpeChannels();
        readonly List<PokeTarget> _targets = new List<PokeTarget>();

        Transform _picker, _split;
        Key _drum, _note, _previous, _next, _bankDown, _bankUp, _key, _accent, _velocity, _up, _down;
        Key _inKey, _chromaticKey, _follow, _scalesBack, _scalesOn, _done;
        readonly Key[] _roots = new Key[12], _scaleKeys = new Key[ScalesPerPage];
        readonly Key[] _intervals = new Key[PadLayout.MaxInterval - PadLayout.MinInterval + 1];
        TextMeshPro _track, _bankLabel, _range, _pitchTitle, _hint, _intervalLabel, _scalePageLabel;
        MeshRenderer _armDot;

        // Remembered between runs.
        int _mode, _root, _scale = 1, _interval = PadLayout.MaxInterval, _pitchOctave = 3, _noteOctave = 3, _noteVelocity = DefaultVelocity;
        readonly int[] _velocities = new int[LiveClient.DrumBank];
        bool _chromatic, _followLive;
        readonly Dictionary<string, int> _saved = new Dictionary<string, int>();

        int _shownTrack = -1, _selected, _scalePage;
        int? _bank; // the shown bank's lowest note; null: pick one once the drums are known
        bool _accentOn, _setVelocity, _picking, _played;
        MusicKey _music;
        // The notes' names in this key, without and with the octave, so they aren't put together every frame.
        readonly string[] _names = new string[128], _fullNames = new string[128];
        int _namedRoot = -1;
        int[] _namedSteps;

        void Start()
        {
            S = Workspace.For(workspace);
            Width = 508f * Mm;
            Depth = 280f * Mm;
            BuildChrome("Pads", -Width / 2f + Pad, Depth / 2f - TopPad);

            _mode = Load("Mode", Drum) == Note ? Note : Drum;
            _root = Mathf.Clamp(Load("Root", 0), 0, 11);
            _scale = Mathf.Clamp(Load("Scale", 1), 0, PadLayout.Scales.Count - 1);
            _interval = Mathf.Clamp(Load("Interval", PadLayout.MaxInterval), PadLayout.MinInterval, PadLayout.MaxInterval);
            _pitchOctave = Mathf.Clamp(Load("PitchOctave", 3), MinPitchOctave, MaxPitchOctave);
            _noteVelocity = Mathf.Clamp(Load("Velocity", DefaultVelocity), 1, 127);
            _chromatic = Load("Chromatic", 0) == 1;
            _followLive = Load("FollowLive", 0) == 1;
            _played = Load("Played", 0) == 1;

            BuildHeader();
            BuildSide();
            BuildPads();
            BuildPicker();
            _hint = Text(transform, "Hint", PadX, 262f, 404f, 11f, 5.6f, TextAlignmentOptions.Center, Look.TextDim);
            Targets = _targets.ToArray();
            AddPlacement("Pads");
            live.SetPadsMode(_mode, false); // arms nothing until a finger asks for it
        }

        // -- Building. Places and sizes are in mm from the panel's far left corner, as in the design. --

        Vector3 At(float x, float y, float w, float h, float height = 0f) =>
            new Vector3((x + w / 2f) * Mm - Width / 2f, height, Depth / 2f - (y + h / 2f) * Mm);

        TextMeshPro Text(Transform parent, string name, float x, float y, float w, float h, float size, TextAlignmentOptions align, Color color) =>
            Look.Label(parent, name, At(x, y, w, h, GlassTop), new Vector2(w * Mm, h * Mm), size * LabelShare * Mm, align, color);

        Key Button(Transform parent, string name, float x, float y, float w, float h, string label, float size, System.Action press)
        {
            var b = PanelButton.Create(parent, name, At(x, y, w, h), new Vector2(w * Mm, h * Mm));
            if (label != null)
            {
                b.WithLabel(size * LabelShare * Mm);
                b.Text.text = label;
            }
            b.Clicked += press;
            _targets.Add(b.Target);
            return new Key { Button = b };
        }

        Key Arrow(Transform parent, string name, float x, float y, float w, float h, Vector2 way, System.Action press)
        {
            var key = Button(parent, name, x, y, w, h, null, 0f, press);
            key.Button.WithIcon(ShapeMesh.Triangle(0.006f, way));
            return key;
        }

        void BuildHeader()
        {
            var up = new Vector2(0, 1);
            var right = new Vector2(1, 0);
            _drum = Button(transform, "Drum pads", 14f, 28f, 40f, 18f, "Drum", 5.8f, () => SetMode(Drum));
            _note = Button(transform, "Note pads", 64f, 28f, 40f, 18f, "Note", 5.8f, () => SetMode(Note));
            _previous = Arrow(transform, "Previous track", 124f, 28f, 22f, 18f, new Vector2(-1, 0), () => MoveTrack(-1));
            _next = Arrow(transform, "Next track", 156f, 28f, 22f, 18f, right, () => MoveTrack(1));
            _armDot = Look.Shape(transform, "Armed", ShapeMesh.Disc(0.002f), Look.Record);
            _armDot.transform.localPosition = At(190f, 35f, 4f, 4f, GlassTop + 0.0004f);
            _track = Text(transform, "Track", 198f, 28f, 86f, 18f, 6.6f, TextAlignmentOptions.Left, Look.Text);
            _bankLabel = Text(transform, "Drum bank", 288f, 28f, 24f, 18f, 5.6f, TextAlignmentOptions.Center, Look.TextDim);
            _bankLabel.text = "Pads";
            _bankDown = Arrow(transform, "Lower 16 drum pads", 314f, 28f, 22f, 18f, new Vector2(0, -1), () => MoveBank(-1));
            _bankUp = Arrow(transform, "Higher 16 drum pads", 346f, 28f, 22f, 18f, up, () => MoveBank(1));
            _key = Button(transform, "Key and scale", 394f, 28f, 100f, 18f, "", 6.2f, () => ShowPicker(!_picking));
        }

        void BuildSide()
        {
            _accent = TwoLines("Accent", 0, () =>
            {
                _accentOn = !_accentOn;
            });
            _accent.Second.text = AccentVelocity.ToString(CultureInfo.InvariantCulture);
            _velocity = TwoLines("Velocity", 1, () =>
            {
                ShowPicker(false);
                AllOff();
                _setVelocity = !_setVelocity;
            });
            _up = Octave("Octave up", 2, 1);
            _down = Octave("Octave down", 3, -1);
            // In the 12 mm between the two octave buttons, which show what it means.
            _range = Text(transform, "Range", 10f, RowY(1) + 40f, 64f, 12f, 5.4f, TextAlignmentOptions.Center, Look.TextDim);
        }

        Key TwoLines(string label, int fromTop, System.Action press)
        {
            var key = Button(transform, label, 14f, PadY + fromTop * PadPitch, 56f, 40f, null, 0f, press);
            key.Button.WithLabel(7.4f * LabelShare * Mm, new Vector3(0, 0, 0.0055f));
            key.Button.Text.text = label;
            key.Second = Look.Label(key.Button.Target.Face, "Setting", new Vector3(0, 0, -0.0065f), new Vector2(0.052f, 0.012f),
                6f * LabelShare * Mm, TextAlignmentOptions.Center, Look.TextDim);
            return key;
        }

        Key Octave(string label, int fromTop, int step)
        {
            var key = Button(transform, label, 14f, PadY + fromTop * PadPitch, 56f, 40f, null, 0f, () => MoveOctave(step));
            key.Button.WithIcon(ShapeMesh.Triangle(0.009f, new Vector2(0, step)), new Vector3(0, 0, 0.007f));
            key.Button.WithLabel(6f * LabelShare * Mm, new Vector3(0, 0, -0.008f));
            key.Button.Text.text = label;
            return key;
        }

        /// <summary>Rows count from the bottom, as the pads do.</summary>
        static float RowY(int row) => PadY + (Rows - 1 - row) * PadPitch;

        void BuildPads()
        {
            _pads = new PlayPad[Count];
            for (int i = 0; i < Count; i++)
            {
                int pad = i;
                var p = PlayPad.Create(transform, $"Pad {i}", At(PadX + i % Columns * PadPitch, RowY(i / Columns), 40f, 40f), TileThickness);
                p.Target.Pressed += () => Press(pad);
                p.Target.Released += () => Off(pad);
                p.Drag.Changed += v => SetVelocity(pad, Round(v));
                p.Drag.Released += () => TryOut(pad);
                _pads[i] = p;
                _targets.Add(p.Target);
            }

            _split = Group("Drum mode");
            var line = Look.Shape(_split, "Divider", ShapeMesh.Box(0.0008f, 0.196f), Look.Outline * 0.7f);
            line.transform.localPosition = At(291.6f, 62f, 0.8f, 196f, GlassTop + 0.0004f);
            Text(_split, "Drum pads title", PadX, 49f, 196f, 10f, 5.8f, TextAlignmentOptions.Center, Look.TextDim).text = "Drum pads";
            _pitchTitle = Text(_split, "Pitches title", 298f, 49f, 196f, 10f, 5.8f, TextAlignmentOptions.Center, Look.TextDim);
        }

        Transform Group(string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(transform, false);
            return t;
        }

        void BuildPicker()
        {
            _picker = Group("Key picker");
            const float h = 26f;
            Title("Layout", PadX, 51f);
            _inKey = Button(_picker, "In key", 90f, 62f, 48f, h, "In key", 6.2f, () => SetChromatic(false));
            _chromaticKey = Button(_picker, "Chromatic", 148f, 62f, 56f, h, "Chromatic", 6.2f, () => SetChromatic(true));
            _intervalLabel = Title("Grid interval", 218f, 51f);
            for (int i = 0; i < _intervals.Length; i++)
            {
                int interval = PadLayout.MinInterval + i;
                _intervals[i] = Button(_picker, "Grid interval " + interval, 218f + i * 34f, 62f, h, h, interval.ToString(CultureInfo.InvariantCulture), 7f, () =>
                {
                    _interval = interval;
                    Save("Interval", interval);
                });
            }
            _follow = Button(_picker, "Follow Live's scale", 424f, 62f, 70f, h, "Follow Live", 6.2f, () =>
            {
                _followLive = !_followLive;
                Save("FollowLive", _followLive ? 1 : 0);
            });

            Title("Root", PadX, 97f);
            for (int i = 0; i < _roots.Length; i++)
            {
                int root = i;
                _roots[i] = Button(_picker, "Root " + PadLayout.RootName(i), PadX + i * 34.36f, 108f, h, h, PadLayout.RootName(i), 7f, () => PickKey(root, ShownScale()));
            }
            Title("Scale", PadX, 144f);
            for (int i = 0; i < _scaleKeys.Length; i++)
            {
                int slot = i;
                _scaleKeys[i] = Button(_picker, "Scale " + i, PadX + i % 5 * 82.8f, 155f + i / 5 * 36f, 72.8f, h, "", 5.8f,
                    () => PickKey(_music.Root, _scalePage * ScalesPerPage + slot));
            }
            _scalesBack = Arrow(_picker, "Previous scales", 90f, 232f, h, h, new Vector2(-1, 0), () => TurnScales(-1));
            _scalesOn = Arrow(_picker, "More scales", 126f, 232f, h, h, new Vector2(1, 0), () => TurnScales(1));
            _scalePageLabel = Text(_picker, "Scale page", 162f, 232f, 60f, h, 5.6f, TextAlignmentOptions.Left, Look.TextDim);
            _done = Button(_picker, "Close the key picker", 424f, 232f, 70f, h, "Done", 6.6f, () => ShowPicker(false));
            _picker.gameObject.SetActive(false);
        }

        TextMeshPro Title(string words, float x, float y)
        {
            var t = Text(_picker, words, x, y, 100f, 9f, 5.6f, TextAlignmentOptions.Left, Look.TextDim);
            t.text = words;
            return t;
        }

        // -- What the buttons do ---------------------------------------------

        void SetMode(int mode)
        {
            AllOff();
            ShowPicker(false);
            _mode = mode;
            Save("Mode", mode);
            live.SetPadsMode(mode, true);
        }

        void MoveTrack(int step)
        {
            AllOff();
            live.MovePadsTrack(step);
        }

        void MoveBank(int step)
        {
            int? to = NextBank(step);
            if (to == null) return;
            AllOff();
            ShowBank(to.Value);
        }

        int? NextBank(int step)
        {
            int? found = null;
            foreach (int bank in live.DrumBanks.Keys) // in order, lowest first
            {
                if (step > 0 && bank > _bank) return bank;
                if (step < 0 && bank < _bank) found = bank;
            }
            return found;
        }

        void MoveOctave(int step)
        {
            if (!CanMoveOctave(step)) return;
            AllOff();
            if (_mode == Note) Save(OctaveKey, _noteOctave += step);
            else Save("PitchOctave", _pitchOctave += step);
        }

        bool CanMoveOctave(int step) => _mode == Note
            ? _noteOctave + step >= MinNoteOctave && _noteOctave + step <= MaxNoteOctave
            : _pitchOctave + step >= MinPitchOctave && _pitchOctave + step <= MaxPitchOctave;

        void SetChromatic(bool on)
        {
            _chromatic = on;
            Save("Chromatic", on ? 1 : 0);
        }

        /// <summary>Choosing a root or scale here stops following Live's. Live's own scale isn't changed.</summary>
        void PickKey(int root, int scale)
        {
            if (scale >= PadLayout.Scales.Count) return;
            _root = root;
            if (scale >= 0) _scale = scale;
            _followLive = false;
            Save("Root", _root);
            Save("Scale", _scale);
            Save("FollowLive", 0);
        }

        /// <summary>The place in the list of the scale in use, or -1 for one of Live's that isn't in it.</summary>
        int ShownScale()
        {
            for (int i = 0; i < PadLayout.Scales.Count; i++) if (PadLayout.Scales[i].Name == _music.Name) return i;
            return -1;
        }

        static int ScalePages => (PadLayout.Scales.Count + ScalesPerPage - 1) / ScalesPerPage;

        void TurnScales(int step) => _scalePage = PadLayout.Mod(_scalePage + step, ScalePages);

        void ShowPicker(bool on)
        {
            if (on == _picking) return;
            AllOff();
            _picking = on;
            _setVelocity = false;
            _picker.gameObject.SetActive(on);
            foreach (var p in _pads)
            {
                p.gameObject.SetActive(!on);
                p.Drag.gameObject.SetActive(false); // UpdatePads brings it back when it is needed
            }
            if (on) _scalePage = Mathf.Max(0, ShownScale()) / ScalesPerPage;
        }

        // -- What the pads play ----------------------------------------------

        bool IsPitch(int pad) => _mode == Drum && pad % Columns >= Columns / 2;
        /// <summary>The place of a pad within its own four columns, 0 to 15 from the bottom left.</summary>
        static int InHalf(int pad) => pad / Columns * (Columns / 2) + pad % (Columns / 2);

        LiveClient.DrumInfo DrumAt(int place) =>
            _bank != null && live.DrumBanks.TryGetValue(_bank.Value, out var bank) ? bank[place] : new LiveClient.DrumInfo { Rgb = -1 };

        /// <summary>The MIDI note a pad plays and its bend in semitones. False: the pad has nothing to play.</summary>
        bool TryGetNote(int pad, out int note, out int bend)
        {
            note = bend = 0;
            if (_mode == Note)
            {
                note = PadLayout.Note(pad, _music, _noteOctave, _chromatic, _interval);
                return live.PadsTrack.Exists && note >= 0 && note <= 127;
            }
            bool pitch = IsPitch(pad);
            int place = pitch ? _selected : InHalf(pad);
            if (!DrumAt(place).Exists) return false;
            note = _bank.Value + place;
            if (pitch) bend = PadLayout.Pitch(InHalf(pad), _music, _pitchOctave, _chromatic);
            return Mathf.Abs(bend) <= PadLayout.MaxBend;
        }

        void Press(int pad)
        {
            if (!TryGetNote(pad, out int note, out int bend)) return;
            On(pad, note, bend, 0f);
            // Live plays only an armed track, so this first note is silent; the next ones aren't.
            if (!live.PadsTrack.Armed) live.ArmPadsTrack();
            if (_mode == Drum && !IsPitch(pad)) _selected = InHalf(pad);
            if (_played) return;
            _played = true;
            Save("Played", 1);
        }

        void On(int pad, int note, int bend, float until)
        {
            Off(pad);
            if (bridge == null) return;
            int channel = _channels.Take();
            if (channel < 0) return;
            // Every note gets its own channel and bend, unbent ones too, so that a bend left by an
            // earlier note can't detune it even if the port isn't set to MPE.
            bridge.SendBentNote(note, _accentOn ? AccentVelocity : VelocityOf(pad), channel, bend);
            _sounding[pad] = new Sounding { Channel = channel, Note = note, Until = until };
        }

        void Off(int pad)
        {
            if (!_sounding.TryGetValue(pad, out var s)) return;
            _sounding.Remove(pad);
            bridge.SendNote(s.Note, 0, s.Channel);
            _channels.Release(s.Channel);
        }

        void AllOff()
        {
            if (_pads == null) return;
            for (int i = 0; i < Count; i++) Off(i);
        }

        /// <summary>Remembers the velocity just set and plays the pad once with it.</summary>
        void TryOut(int pad)
        {
            if (_mode == Note) Save("Velocity", _noteVelocity);
            else if (_bank != null) Save(VelocityKey(InHalf(pad)), _velocities[InHalf(pad)]);
            if (_setVelocity && Still && live.Connected && TryGetNote(pad, out int note, out int bend)) On(pad, note, bend, Time.unscaledTime + 0.22f);
        }

        /// <summary>Each drum has its velocity (its 16 pitches use it too); in Note mode there is one for all.</summary>
        int VelocityOf(int pad) => _mode == Note ? _noteVelocity : _velocities[IsPitch(pad) ? _selected : InHalf(pad)];

        void SetVelocity(int pad, int velocity)
        {
            if (_mode == Note) _noteVelocity = velocity;
            else _velocities[InHalf(pad)] = velocity;
        }

        static int Round(float v) => (int)(v + 0.5f);

        string VelocityKey(int place) => $"Velocity.{live.PadsTrack.Name}.{live.PadsTrack.Instrument}.{_bank + place}";
        string OctaveKey => "Octave." + live.PadsTrack.Name;

        // -- Remembering -----------------------------------------------------

        const string Prefix = "LiveVR.Pads.";

        int Load(string key, int fallback)
        {
            if (_saved.TryGetValue(key, out int v)) return v;
            if (!int.TryParse(PlayerPrefs.GetString(Prefix + key, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) v = fallback;
            return _saved[key] = v;
        }

        void Save(string key, int value)
        {
            _saved[key] = value;
            PlayerPrefs.SetString(Prefix + key, value.ToString(CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
        }

        // -- Every frame -----------------------------------------------------

        void Update()
        {
            if (_pads == null || live == null) return;
            bool connected = live.Connected;
            float dim = UpdateChrome(connected);
            var track = live.PadsTrack;
            UpdateKey();
            if (track.Id != _shownTrack)
            {
                AllOff();
                _shownTrack = track.Id;
                _bank = null;
                _noteOctave = Mathf.Clamp(Load(OctaveKey, 3), MinNoteOctave, MaxNoteOctave);
            }
            UpdateBank();
            if (!connected) AllOff();
            EndTryOuts();

            bool usable = connected && Still;
            UpdateHeader(track, usable, dim);
            UpdateSide(usable, dim);
            if (_picking) UpdatePicker(usable, dim);
            else UpdatePads(track, usable, dim);
            _split.gameObject.SetActive(_mode == Drum && !_picking);
            UpdateHint(track, connected, dim);
        }

        void UpdateKey()
        {
            var scale = PadLayout.Scales[_scale];
            _music = _followLive && live.ScaleIntervals.Length > 0
                ? new MusicKey(PadLayout.Mod(live.ScaleRoot, 12), live.ScaleName, live.ScaleIntervals)
                : new MusicKey(_root, scale.Name, scale.Steps);
            if (_music.Root == _namedRoot && _music.Steps == _namedSteps) return;
            _namedRoot = _music.Root;
            _namedSteps = _music.Steps;
            for (int n = 0; n < _names.Length; n++)
            {
                _names[n] = PadLayout.Name(n, _music);
                _fullNames[n] = _names[n] + PadLayout.Octave(n).ToString(CultureInfo.InvariantCulture);
            }
        }

        void UpdateBank()
        {
            if (_mode != Drum || live.DrumBanks.Count == 0 || (_bank != null && live.DrumBanks.ContainsKey(_bank.Value))) return;
            AllOff();
            // C1, where a Drum Rack's first 16 pads usually are, or else its lowest drums.
            int? first = null;
            foreach (int bank in live.DrumBanks.Keys) first ??= bank;
            ShowBank(live.DrumBanks.ContainsKey(36) ? 36 : first.Value);
        }

        void ShowBank(int bank)
        {
            _bank = bank;
            for (int i = 0; i < _velocities.Length; i++) _velocities[i] = Mathf.Clamp(Load(VelocityKey(i), DefaultVelocity), 1, 127);
            _selected = 0;
            for (int i = LiveClient.DrumBank - 1; i >= 0; i--) if (DrumAt(i).Exists) _selected = i;
        }

        void EndTryOuts()
        {
            if (_sounding.Count == 0) return;
            for (int i = 0; i < Count; i++)
                if (_sounding.TryGetValue(i, out var s) && s.Until > 0f && Time.unscaledTime >= s.Until) Off(i);
        }

        void UpdateHeader(LiveClient.PadsTrackInfo track, bool usable, float dim)
        {
            Show(_drum, usable, _mode == Drum, dim);
            Show(_note, usable, _mode == Note, dim);
            Show(_previous, usable && track.Exists, false, dim);
            Show(_next, usable && track.Exists, false, dim);
            Color color = Color.Lerp(LiveClient.ToColor(track.Rgb), Color.white, 0.25f);
            SetText(_track, track.Exists ? $"<noparse>{track.Name}</noparse>  <color=#9AA0A8><noparse>{track.Instrument}</noparse></color>" : "");
            _track.color = color * dim;
            // The names get the bank buttons' room in Note mode.
            float width = _mode == Drum ? 86f : 186f;
            _track.rectTransform.sizeDelta = new Vector2(width * Mm, 18f * Mm);
            _track.transform.localPosition = At(198f, 28f, width, 18f, GlassTop + 0.0008f);
            _armDot.enabled = track.Exists;
            Look.SetColor(_armDot, (track.Armed ? Look.Record : Look.Outline) * dim);
            bool drums = _mode == Drum;
            _bankLabel.enabled = drums;
            _bankLabel.color = Look.TextDim * dim;
            Show(_bankDown, usable && NextBank(-1) != null, false, dim, drums);
            Show(_bankUp, usable && NextBank(1) != null, false, dim, drums);
            SetText(_key.Button.Text, PadLayout.RootName(_music.Root) + " " + _music.Name);
            Show(_key, usable, _picking, dim);
        }

        void UpdateSide(bool usable, float dim)
        {
            Show(_accent, usable, _accentOn, dim, true, Amber);
            SetText(_velocity.Second, _setVelocity ? "Done" : _mode == Note ? VelocityOf(0).ToString(CultureInfo.InvariantCulture) : "Set");
            Show(_velocity, usable, _setVelocity, dim);
            Show(_up, usable && CanMoveOctave(1), false, dim);
            Show(_down, usable && CanMoveOctave(-1), false, dim);

            int low = int.MaxValue, high = int.MinValue;
            for (int i = 0; i < Count; i++)
            {
                if (_mode == Drum && !IsPitch(i)) continue;
                int note = ShownNote(i);
                if (note > 127 || (_mode == Drum && Mathf.Abs(note - PadLayout.MiddleC) > PadLayout.MaxBend)) continue;
                low = Mathf.Min(low, note);
                high = Mathf.Max(high, note);
            }
            SetText(_range, _fullNames[low] + " to " + _fullNames[high]);
            _range.color = Look.TextDim * dim;
        }

        /// <summary>The note a pad is named after. Every drum counts as C3: Live can't tell what pitch a sample has.</summary>
        int ShownNote(int pad) => _mode == Note
            ? PadLayout.Note(pad, _music, _noteOctave, _chromatic, _interval)
            : PadLayout.MiddleC + PadLayout.Pitch(InHalf(pad), _music, _pitchOctave, _chromatic);

        void UpdatePads(LiveClient.PadsTrackInfo track, bool usable, float dim)
        {
            var selected = DrumAt(_selected);
            if (_mode == Drum)
                SetText(_pitchTitle, selected.Exists ? $"<color=#EBF0F2><noparse>{selected.Name}</noparse></color>  at 16 pitches" : "16 pitches");
            _pitchTitle.color = Look.TextDim * dim;

            for (int i = 0; i < Count; i++)
            {
                var p = _pads[i];
                bool plays = TryGetNote(i, out int note, out _) && track.Mode == _mode, pitch = IsPitch(i), tone = pitch || _mode == Note;
                bool drag = _setVelocity && plays && !pitch;
                p.Target.interactable = usable && plays && !_setVelocity;
                if (p.Drag.gameObject.activeSelf != drag) p.Drag.gameObject.SetActive(drag);
                p.Drag.interactable = usable;
                p.Drag.pressDepth = pressDepth;
                p.Drag.slowGain = slowGain;
                int velocity = VelocityOf(i);
                p.Drag.SetFromLive(velocity);

                var s = new PlayPad.State { Exists = plays, Dim = dim, Bar = -1f, BarColor = _accentOn ? Amber : Color.white };
                s.Held = p.Target.IsPressed || p.Drag.IsHeld;
                if (tone)
                {
                    int shown = ShownNote(i);
                    bool root = _music.IsRoot(shown);
                    Color own = LiveClient.ToColor(pitch ? selected.Rgb : track.Rgb);
                    s.Color = root ? own : _music.Contains(shown) ? InKey : OutOfKey;
                    s.Name = !plays ? "" : root ? _fullNames[shown] : _names[shown];
                    s.Tag = pitch && shown == PadLayout.MiddleC ? "Original" : "";
                    s.Glowing = HeldElsewhere(i, shown) || (!pitch && PlayedByLive(note));
                    if (pitch && _setVelocity) s.Color *= 0.35f; // these use the drum's velocity
                }
                else
                {
                    var drum = DrumAt(InHalf(i));
                    s.Color = LiveClient.ToColor(drum.Rgb);
                    s.Name = drum.Name;
                    s.NameAtTop = true;
                    s.Bar = (_accentOn ? AccentVelocity : velocity) / 127f;
                    s.Selected = plays && InHalf(i) == _selected;
                    s.Glowing = plays && PlayedByLive(note);
                }
                if (drag) s.Number = velocity.ToString(CultureInfo.InvariantCulture);
                if (drag && s.Held) s.Color = Look.Cyan;
                p.Show(s);
            }
        }

        /// <summary>Another pad with the same note is down.</summary>
        bool HeldElsewhere(int pad, int note)
        {
            if (_setVelocity) return false;
            for (int i = 0; i < Count; i++)
                if (i != pad && _pads[i].Target.IsPressed && (_mode == Note || IsPitch(i)) && ShownNote(i) == note) return true;
            return false;
        }

        bool PlayedByLive(int note)
        {
            float now = Time.unscaledTime;
            foreach (var n in live.ClipNotes) if (n.Pitch == note && n.From <= now && now < n.To) return true;
            return false;
        }

        void UpdatePicker(bool usable, float dim)
        {
            Show(_inKey, usable, !_chromatic, dim);
            Show(_chromaticKey, usable, _chromatic, dim);
            bool interval = _mode == Note; // the 16 pitches keep Move's order
            _intervalLabel.enabled = interval;
            for (int i = 0; i < _intervals.Length; i++)
                Show(_intervals[i], usable && !_chromatic, !_chromatic && _interval == PadLayout.MinInterval + i, dim, interval);
            Show(_follow, usable && (_followLive || live.ScaleIntervals.Length > 0), _followLive, dim);

            Color chosen = _followLive ? Color.Lerp(Look.Cyan, Look.ButtonBody, 0.5f) : Look.Cyan; // softer: Live decides
            for (int i = 0; i < _roots.Length; i++) Show(_roots[i], usable, i == _music.Root, dim, true, chosen);
            int scale = ShownScale();
            for (int i = 0; i < _scaleKeys.Length; i++)
            {
                int at = _scalePage * ScalesPerPage + i;
                bool exists = at < PadLayout.Scales.Count;
                if (exists) SetText(_scaleKeys[i].Button.Text, PadLayout.Scales[at].Name);
                Show(_scaleKeys[i], usable, at == scale, dim, exists, chosen);
            }
            Show(_scalesBack, usable, false, dim);
            Show(_scalesOn, usable, false, dim);
            SetText(_scalePageLabel, $"{_scalePage + 1} of {ScalePages}");
            Show(_done, usable, false, dim);
        }

        void UpdateHint(LiveClient.PadsTrackInfo track, bool connected, float dim)
        {
            string words = "";
            Color color = Look.TextDim;
            bool known = track.Mode == _mode;
            if (!connected || !known) { }
            else if (_picking) words = _mode == Note && !_chromatic ? $"Each row starts {_interval} notes up the scale from the row below" : "";
            else if (!track.Exists) words = _mode == Drum ? "No track in this set has a Drum Rack" : "No MIDI track in this set has an instrument";
            else if (_setVelocity)
            {
                words = _mode == Note ? "Press any pad and drag up or down. All notes share one velocity" : "Press a drum pad and drag up or down";
                color = Look.Cyan;
            }
            else if (!track.Armed) words = "This track isn't armed. Press a pad once to arm it, then play";
            else if (_accentOn)
            {
                words = "Accent on: every pad plays at 127";
                color = Amber;
            }
            else if (!_played) words = _mode == Note ? "Press a pad with one finger" : "Press a drum pad to select and play it";
            SetText(_hint, words);
            _hint.color = color * dim;
        }

        static void Show(Key key, bool usable, bool on, float dim, bool shown = true, Color? onColor = null)
        {
            var b = key.Button;
            b.Target.interactable = usable && shown;
            b.Target.showBody = shown;
            Color body = on ? onColor ?? Look.Cyan : Look.ButtonBody * (usable ? 1f : 0.7f);
            b.Target.baseColor = body * dim;
            b.Target.lit = on ? 0.7f : 0f;
            Color ink = on ? Look.TextOn(body) : usable ? Look.Text : Look.Outline;
            if (b.Icon != null) b.Icon.enabled = shown;
            b.SetIconColor(ink * dim);
            if (b.Text != null)
            {
                b.Text.enabled = shown;
                b.Text.color = ink * dim;
            }
            if (key.Second != null) key.Second.color = (on ? ink : Look.TextDim) * dim;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            AllOff();
        }
    }
}
