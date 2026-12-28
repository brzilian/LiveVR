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
    /// The drum and note pads: 36, 40 or 46 mm each, as the settings say.
    ///
    ///   Pads  Perform              Live 120.0 BPM
    ///   [Drum] [Note]  [&lt;] [&gt;] * Drums 808 Kit                 [C Minor]
    ///   [Accent]     (4 x 4 drum pads)
    ///   [Velocity]        or, in Note mode, 8 x 4 notes
    ///   [Up]
    ///   [Down]
    ///             (=== move handle ===)
    ///
    /// Drum mode needs only four columns, so the panel is narrower then; its left edge and the
    /// buttons there stay where they are. Up and Down go to the next 16 drums, or an octave.
    ///
    /// In Note mode the key button opens the root, the scale, In key or Chromatic, and the grid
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
        const int Rows = 4, Columns = 8, DrumColumns = 4, Count = Rows * Columns, ScalesPerPage = 10;
        const int AccentVelocity = 127;
        const int MinNoteOctave = -1, MaxNoteOctave = 6;
        const float Mm = 0.001f;
        const float PadX = 90f, PadY = 62f, PadGap = 12f; // mm; X and Y are the first pad's far left corner
        // The rest of the panel is laid out around the pads, mm.
        float _padSize = AppSettings.DefaultPadSize;
        float PadPitch => _padSize + PadGap;
        float NoteWidth => WidthOf(Columns);
        float DrumWidth => WidthOf(DrumColumns);
        float WidthOf(int columns) => WidthOf(columns, _padSize);
        static float WidthOf(int columns, float padSize) => PadX + columns * (padSize + PadGap) - PadGap + 14f;
        /// <summary>The panel's width in Note mode with pads of this size, meters. Its place is the middle of that, in Drum mode too.</summary>
        public static float FullWidth(int padSizeMm) => WidthOf(Columns, padSizeMm) * Mm;
        float PadsDepth => Rows * PadPitch - PadGap;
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
            public int Note;
            public float Until; // for a velocity being tried out; 0: until the finger lifts
        }

        PlayPad[] _pads;
        readonly Dictionary<int, Sounding> _sounding = new Dictionary<int, Sounding>(); // by pad
        readonly List<PokeTarget> _targets = new List<PokeTarget>();

        Transform _picker;
        Key _drum, _note, _previous, _next, _key, _accent, _velocity, _up, _down;
        Key _inKey, _chromaticKey, _follow, _scalesBack, _scalesOn, _done;
        readonly Key[] _roots = new Key[12], _scaleKeys = new Key[ScalesPerPage];
        readonly Key[] _intervals = new Key[PadLayout.MaxInterval - PadLayout.MinInterval + 1];
        TextMeshPro _track, _range, _hint, _scalePageLabel;
        MeshRenderer _armDot;

        // Remembered between runs.
        int _mode, _root, _scale = 1, _interval = PadLayout.MaxInterval, _noteOctave = 3;
        int _noteVelocity; // 0: not set, so the velocity from the settings counts. The same for each drum
        readonly int[] _velocities = new int[LiveClient.DrumBank];
        bool _chromatic, _followLive;
        readonly Dictionary<string, int> _saved = new Dictionary<string, int>();

        int _shownTrack = -1, _scalePage;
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
            _padSize = AppSettings.PadSize;
            Width = NoteWidth * Mm;
            Depth = (PadY + PadsDepth + 22f) * Mm;
            BuildChrome("Pads", -Width / 2f + Pad, Depth / 2f - TopPad);

            _mode = Load("Mode", Drum) == Note ? Note : Drum;
            _root = Mathf.Clamp(Load("Root", 0), 0, 11);
            _scale = Mathf.Clamp(Load("Scale", 1), 0, PadLayout.Scales.Count - 1);
            _interval = Mathf.Clamp(Load("Interval", PadLayout.MaxInterval), PadLayout.MinInterval, PadLayout.MaxInterval);
            _noteVelocity = Mathf.Clamp(Load("Velocity", 0), 0, 127);
            _chromatic = Load("Chromatic", 0) == 1;
            _followLive = Load("FollowLive", 0) == 1;
            _played = Load("Played", 0) == 1;

            BuildHeader();
            BuildSide();
            BuildPads();
            BuildPicker();
            _hint = Text(transform, "Hint", PadX, HintY, NoteWidth - PadX - 14f, 11f, 5.6f, TextAlignmentOptions.Center, Look.TextDim);
            FitToMode();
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

        float HintY => PadY + PadsDepth + 4f;

        void BuildHeader()
        {
            _drum = Button(transform, "Drum pads", 14f, 28f, 40f, 18f, "Drum", 5.8f, () => SetMode(Drum));
            _note = Button(transform, "Note pads", 64f, 28f, 40f, 18f, "Note", 5.8f, () => SetMode(Note));
            _previous = Arrow(transform, "Previous track", 124f, 28f, 22f, 18f, new Vector2(-1, 0), () => MoveTrack(-1));
            _next = Arrow(transform, "Next track", 156f, 28f, 22f, 18f, new Vector2(1, 0), () => MoveTrack(1));
            _armDot = Look.Shape(transform, "Armed", ShapeMesh.Disc(0.002f), Look.Record);
            _armDot.transform.localPosition = At(190f, 35f, 4f, 4f, GlassTop + 0.0004f);
            _track = Text(transform, "Track", 198f, 28f, 88f, 18f, 6.6f, TextAlignmentOptions.Left, Look.Text);
            _key = Button(transform, "Key and scale", NoteWidth - 114f, 28f, 100f, 18f, "", 6.2f, () => ShowPicker(!_picking));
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
            _up = UpDown("Up", 2, 1);
            _down = UpDown("Down", 3, -1);
            // In the gap between the two, which show what it means.
            _range = Text(transform, "Range", 10f, RowY(1) + _padSize, 64f, PadGap, 5.4f, TextAlignmentOptions.Center, Look.TextDim);
        }

        Key TwoLines(string label, int fromTop, System.Action press)
        {
            var key = Button(transform, label, 14f, PadY + fromTop * PadPitch, 56f, _padSize, null, 0f, press);
            key.Button.WithLabel(7.4f * LabelShare * Mm, new Vector3(0, 0, 0.0055f));
            key.Button.Text.text = label;
            key.Second = Look.Label(key.Button.Target.Face, "Setting", new Vector3(0, 0, -0.0065f), new Vector2(0.052f, 0.012f),
                6f * LabelShare * Mm, TextAlignmentOptions.Center, Look.TextDim);
            return key;
        }

        Key UpDown(string label, int fromTop, int step)
        {
            var key = Button(transform, label, 14f, PadY + fromTop * PadPitch, 56f, _padSize, null, 0f, () =>
            {
                if (_mode == Drum) MoveBank(step);
                else MoveOctave(step);
            });
            key.Button.WithIcon(ShapeMesh.Triangle(0.009f, new Vector2(0, step)), new Vector3(0, 0, 0.007f));
            key.Button.WithLabel(6f * LabelShare * Mm, new Vector3(0, 0, -0.008f));
            return key;
        }

        /// <summary>Rows count from the bottom, as the pads do.</summary>
        float RowY(int row) => PadY + (Rows - 1 - row) * PadPitch;

        void BuildPads()
        {
            _pads = new PlayPad[Count];
            for (int i = 0; i < Count; i++)
            {
                int pad = i;
                var p = PlayPad.Create(transform, $"Pad {i}", At(PadX + i % Columns * PadPitch, RowY(i / Columns), _padSize, _padSize), _padSize * Mm, TileThickness);
                p.Target.Pressed += () => Press(pad);
                p.Target.Released += () => Off(pad);
                p.Drag.Changed += v => SetVelocity(pad, Round(v));
                p.Drag.Released += () => TryOut(pad);
                _pads[i] = p;
                _targets.Add(p.Target);
            }
        }

        Transform Group(string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(transform, false);
            return t;
        }

        // The key picker is designed for 40 mm pads, whose place it takes. It stretches along with them.
        float PickScaleX => (NoteWidth - PadX - 14f) / 404f;
        float PickScaleY => PadsDepth / 196f;
        float PickX(float x) => PadX + (x - PadX) * PickScaleX;
        float PickY(float y) => PadY + (y - PadY) * PickScaleY;

        Key PickerButton(string name, float x, float y, float w, float h, string label, float size, System.Action press) =>
            Button(_picker, name, PickX(x), PickY(y), w * PickScaleX, h * PickScaleY, label, size, press);

        Key PickerArrow(string name, float x, float y, float side, int step) =>
            Arrow(_picker, name, PickX(x), PickY(y), side * PickScaleX, side * PickScaleY, new Vector2(step, 0), () => TurnScales(step));

        void BuildPicker()
        {
            _picker = Group("Key picker");
            const float h = 26f;
            Title("Layout", PadX, 51f);
            _inKey = PickerButton( "In key", 90f, 62f, 48f, h, "In key", 6.2f, () => SetChromatic(false));
            _chromaticKey = PickerButton( "Chromatic", 148f, 62f, 56f, h, "Chromatic", 6.2f, () => SetChromatic(true));
            Title("Grid interval", 218f, 51f);
            for (int i = 0; i < _intervals.Length; i++)
            {
                int interval = PadLayout.MinInterval + i;
                _intervals[i] = PickerButton( "Grid interval " + interval, 218f + i * 34f, 62f, h, h, interval.ToString(CultureInfo.InvariantCulture), 7f, () =>
                {
                    _interval = interval;
                    Save("Interval", interval);
                });
            }
            _follow = PickerButton( "Follow Live's scale", 424f, 62f, 70f, h, "Follow Live", 6.2f, () =>
            {
                _followLive = !_followLive;
                Save("FollowLive", _followLive ? 1 : 0);
            });

            Title("Root", PadX, 97f);
            for (int i = 0; i < _roots.Length; i++)
            {
                int root = i;
                _roots[i] = PickerButton( "Root " + PadLayout.RootName(i), PadX + i * 34.36f, 108f, h, h, PadLayout.RootName(i), 7f, () => PickKey(root, ShownScale()));
            }
            Title("Scale", PadX, 144f);
            for (int i = 0; i < _scaleKeys.Length; i++)
            {
                int slot = i;
                _scaleKeys[i] = PickerButton( "Scale " + i, PadX + i % 5 * 82.8f, 155f + i / 5 * 36f, 72.8f, h, "", 5.8f,
                    () => PickKey(_music.Root, _scalePage * ScalesPerPage + slot));
            }
            _scalesBack = PickerArrow("Previous scales", 90f, 232f, h, -1);
            _scalesOn = PickerArrow("More scales", 126f, 232f, h, 1);
            _scalePageLabel = Text(_picker, "Scale page", PickX(162f), PickY(232f), 60f, h * PickScaleY, 5.6f, TextAlignmentOptions.Left, Look.TextDim);
            _done = PickerButton( "Close the key picker", 424f, 232f, 70f, h, "Done", 6.6f, () => ShowPicker(false));
            _picker.gameObject.SetActive(false);
        }

        void Title(string words, float x, float y) =>
            Text(_picker, words, PickX(x), PickY(y), 100f, 9f, 5.6f, TextAlignmentOptions.Left, Look.TextDim).text = words;

        // -- What the buttons do ---------------------------------------------

        void SetMode(int mode)
        {
            AllOff();
            ShowPicker(false);
            _mode = mode;
            Save("Mode", mode);
            FitToMode();
            live.SetPadsMode(mode, true);
        }

        /// <summary>Drums take four columns of pads and a narrower panel.</summary>
        void FitToMode()
        {
            float width = _mode == Drum ? DrumWidth : NoteWidth;
            SetTrim((NoteWidth - width) * Mm);
            // The track's names end before the panel does, or before the key button.
            Resize(_track, 198f, 28f, width - (_mode == Drum ? 212f : 322f), 18f);
            Resize(_hint, PadX, HintY, width - PadX - 14f, 11f);
            ShowPads();
        }

        void Resize(TextMeshPro t, float x, float y, float w, float h)
        {
            t.rectTransform.sizeDelta = new Vector2(w * Mm, h * Mm);
            t.transform.localPosition = At(x, y, w, h, GlassTop + 0.0008f); // as in Look.Label
        }

        void ShowPads()
        {
            for (int i = 0; i < Count; i++)
            {
                _pads[i].gameObject.SetActive(!_picking && (_mode == Note || i % Columns < DrumColumns));
                _pads[i].Drag.gameObject.SetActive(false); // UpdatePads brings it back when it is needed
            }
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
            Save(OctaveKey, _noteOctave += step);
        }

        bool CanMoveOctave(int step) =>
            _noteOctave + step >= MinNoteOctave && _noteOctave + step <= MaxNoteOctave;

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
            ShowPads();
            if (on) _scalePage = Mathf.Max(0, ShownScale()) / ScalesPerPage;
        }

        // -- What the pads play ----------------------------------------------

        /// <summary>A pad's place among the 16 drum pads, from the bottom left. Only for the left four columns.</summary>
        static int DrumPlace(int pad) => pad / Columns * DrumColumns + pad % Columns;

        LiveClient.DrumInfo DrumAt(int place) =>
            _bank != null && live.DrumBanks.TryGetValue(_bank.Value, out var bank) ? bank[place] : new LiveClient.DrumInfo { Rgb = -1 };

        /// <summary>The MIDI note a pad plays. False: the pad has nothing to play.</summary>
        bool TryGetNote(int pad, out int note)
        {
            note = 0;
            if (_mode == Note)
            {
                note = PadLayout.Note(pad, _music, _noteOctave, _chromatic, _interval);
                return live.PadsTrack.Exists && note >= 0 && note <= 127;
            }
            if (pad % Columns >= DrumColumns || !DrumAt(DrumPlace(pad)).Exists) return false;
            note = _bank.Value + DrumPlace(pad);
            return true;
        }

        void Press(int pad)
        {
            if (!TryGetNote(pad, out int note)) return;
            On(pad, note, 0f);
            // Live plays only an armed track, so this first note is silent; the next ones aren't.
            if (!live.PadsTrack.Armed) live.ArmPadsTrack();
            if (_played) return;
            _played = true;
            Save("Played", 1);
        }

        void On(int pad, int note, float until)
        {
            Off(pad);
            if (bridge == null) return;
            // Already sounding from another pad: end it first, so each note on has its note off.
            if (HeldElsewhere(pad, note)) bridge.SendNote(note, 0);
            bridge.SendNote(note, _accentOn ? AccentVelocity : VelocityOf(pad));
            _sounding[pad] = new Sounding { Note = note, Until = until };
        }

        void Off(int pad)
        {
            if (!_sounding.TryGetValue(pad, out var s)) return;
            _sounding.Remove(pad);
            // The same note can be on two pads. It ends when the last of them is let go.
            foreach (var other in _sounding.Values) if (other.Note == s.Note) return;
            bridge.SendNote(s.Note, 0);
        }

        void AllOff()
        {
            if (_pads == null) return;
            for (int i = 0; i < Count; i++) Off(i);
        }

        /// <summary>Remembers the velocity just set and plays the pad once with it.</summary>
        void TryOut(int pad)
        {
            // Pressed but not dragged, a pad that follows the settings goes on doing so.
            if (_mode == Note) { if (_noteVelocity > 0) Save("Velocity", _noteVelocity); }
            else if (_bank != null && _velocities[DrumPlace(pad)] > 0) Save(VelocityKey(DrumPlace(pad)), _velocities[DrumPlace(pad)]);
            if (_setVelocity && Still && TryGetNote(pad, out int note)) On(pad, note, Time.unscaledTime + 0.22f);
        }

        /// <summary>Each drum has its velocity; in Note mode there is one for all.</summary>
        int VelocityOf(int pad)
        {
            int set = _mode == Note ? _noteVelocity : _velocities[DrumPlace(pad)];
            return set > 0 ? set : AppSettings.PadVelocity;
        }

        void SetVelocity(int pad, int velocity)
        {
            if (_mode == Note) _noteVelocity = velocity;
            else _velocities[DrumPlace(pad)] = velocity;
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
            // Notes go through the bridge, everything else through Live.
            bool connected = live.Connected && (bridge == null || bridge.State == BridgeClient.LinkState.Connected);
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
            for (int i = 0; i < _velocities.Length; i++) _velocities[i] = Mathf.Clamp(Load(VelocityKey(i), 0), 0, 127);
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
            _armDot.enabled = track.Exists;
            Look.SetColor(_armDot, (track.Armed ? Look.Record : Look.Outline) * dim);
            SetText(_key.Button.Text, PadLayout.RootName(_music.Root) + " " + _music.Name);
            Show(_key, usable, _picking, dim, _mode == Note);
        }

        void UpdateSide(bool usable, float dim)
        {
            Show(_accent, usable, _accentOn, dim, true, Amber);
            SetText(_velocity.Second, _setVelocity ? "Done" : _mode == Note ? VelocityOf(0).ToString(CultureInfo.InvariantCulture) : "Set");
            Show(_velocity, usable, _setVelocity, dim);
            bool drums = _mode == Drum;
            SetText(_up.Button.Text, drums ? "Pads up" : "Octave up");
            SetText(_down.Button.Text, drums ? "Pads down" : "Octave down");
            Show(_up, usable && (drums ? NextBank(1) != null : CanMoveOctave(1)), false, dim);
            Show(_down, usable && (drums ? NextBank(-1) != null : CanMoveOctave(-1)), false, dim);
            SetText(_range, drums ? DrumRange() : NoteRange());
            _range.color = Look.TextDim * dim;
        }

        string DrumRange()
        {
            if (_bank == null) return "";
            int low = Mathf.Max(0, _bank.Value), high = Mathf.Min(127, _bank.Value + LiveClient.DrumBank - 1);
            return $"{PadLayout.RootName(low)}{PadLayout.Octave(low)} to {PadLayout.RootName(high)}{PadLayout.Octave(high)}";
        }

        string NoteRange()
        {
            int low = 127, high = 0;
            for (int i = 0; i < Count; i++)
            {
                int note = PadLayout.Note(i, _music, _noteOctave, _chromatic, _interval);
                if (note > 127) continue;
                low = Mathf.Min(low, note);
                high = Mathf.Max(high, note);
            }
            return _fullNames[low] + " to " + _fullNames[high];
        }

        void UpdatePads(LiveClient.PadsTrackInfo track, bool usable, float dim)
        {
            for (int i = 0; i < Count; i++)
            {
                if (_mode == Drum && i % Columns >= DrumColumns) continue; // not shown
                var p = _pads[i];
                bool plays = TryGetNote(i, out int note) && track.Mode == _mode, drag = _setVelocity && plays;
                p.Target.interactable = usable && plays && !_setVelocity;
                if (p.Drag.gameObject.activeSelf != drag) p.Drag.gameObject.SetActive(drag);
                p.Drag.interactable = usable;
                p.Drag.pressDepth = pressDepth;
                p.Drag.slowGain = slowGain;
                int velocity = VelocityOf(i);
                p.Drag.SetFromLive(velocity);

                var s = new PlayPad.State { Exists = plays, Dim = dim, Bar = -1f, BarColor = _accentOn ? Amber : Color.white };
                s.Held = p.Target.IsPressed || p.Drag.IsHeld;
                s.Glowing = plays && (PlayedByLive(note) || HeldElsewhere(i, note));
                if (_mode == Note)
                {
                    bool root = _music.IsRoot(note);
                    s.Color = root ? LiveClient.ToColor(track.Rgb) : _music.Contains(note) ? InKey : OutOfKey;
                    s.Name = !plays ? "" : root ? _fullNames[note] : _names[note];
                }
                else
                {
                    var drum = DrumAt(DrumPlace(i));
                    s.Color = LiveClient.ToColor(drum.Rgb);
                    s.Name = drum.Name;
                    s.NameAtTop = true;
                    s.Bar = (_accentOn ? AccentVelocity : velocity) / 127f;
                }
                if (drag) s.Number = velocity.ToString(CultureInfo.InvariantCulture);
                if (drag && s.Held) s.Color = Look.Cyan;
                p.Show(s);
            }
        }

        /// <summary>Another pad with the same note is sounding.</summary>
        bool HeldElsewhere(int pad, int note)
        {
            foreach (var pair in _sounding) if (pair.Key != pad && pair.Value.Note == note) return true;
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
            for (int i = 0; i < _intervals.Length; i++)
                Show(_intervals[i], usable && !_chromatic, !_chromatic && _interval == PadLayout.MinInterval + i, dim);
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
            else if (_picking) words = !_chromatic ? $"Each row starts {_interval} notes up the scale from the row below" : "";
            else if (!track.Exists) words = _mode == Drum ? "No track in this set has a Drum Rack" : "No MIDI track in this set has an instrument";
            else if (_setVelocity)
            {
                words = _mode == Note ? "Press any pad and drag up or down. All notes share one velocity" : "Press a drum pad and drag up or down";
                color = Look.Cyan;
            }
            else if (!track.Armed) words = "Not armed. Press a pad once to arm the track, then play";
            else if (_accentOn)
            {
                words = "Accent on: every pad plays at 127";
                color = Amber;
            }
            else if (!_played) words = "Press a pad with one finger";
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
