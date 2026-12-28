using System.Collections.Generic;
using LiveVR.Input;
using LiveVR.Interaction;
using LiveVR.Music;
using LiveVR.Net;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// The step sequencer (spec SEQ-1 to SEQ-3), for Produce: 32 steps of one MIDI clip, for one sound at a time.
    ///
    ///   Sequencer  Produce                                             Live 120.0 BPM
    ///   [Pick clip] Drums  Beat A       [&lt;]  Bars 1-2 of 2  [&gt;]  [Follow]
    ///   Drums    [v] [^]      [Notes] [Velocity] [Length] [Chance]
    ///   (4 x 4 sounds)     1   [ ] [ ] [ ] [ ] [ ] [ ] [ ] [ ]
    ///                      1.3 ...
    ///   [1/4] [1/8] [1/16] [1/32]   Clip [-] 2 bars [+] [Double] [Quantize]  Step 5: velocity 90
    ///                      (=== move handle ===)
    ///
    /// In Notes, a tap adds or removes a note. In the other three, a press and drag on a step changes
    /// its note, as on the pads. Live gets a drag's value when the finger lifts, so it is one Undo step.
    /// </summary>
    public class SequencerPanel : GlassPanel
    {
        [Tooltip("The clip launcher, where Pick clip waits for a press.")]
        public ClipLauncherPanel clips;
        [Tooltip("Velocity and chance drag feel: share of the finger's movement that counts when it moves slowly.")]
        public float slowGain = 0.35f;

        const float Mm = 0.001f, LabelShare = 0.7f;           // cap height of a font size, as on the design
        const float W = 490f, D = 284f;                       // mm, as are all places here, from the far left corner
        const float GridX = 164f, GridY = 88f, StepSize = 32f, StepGap = 8f, Pitch = StepSize + StepGap;
        const float SoundW = 28f, SoundPitch = 34f, RowH = 22f, BottomY = 252f;
        const int Sounds = 16, SoundColumns = 4;
        const float LengthTravel = 0.010f;                    // meters of drag for each step of length
        const float ValueTravel = 0.100f;                     // meters of drag for all of velocity or chance
        const float NearAbove = 0.07f, NearBelow = 0.04f, NearAround = 0.02f; // a finger here keeps Follow from turning the page
        const float ReadoutSeconds = 5f;
        const string Prefix = "LiveVR.Sequencer.";

        static readonly float[] StepBeats = { 1f, 0.5f, 0.25f, 0.125f };
        static readonly string[] StepNames = { "1/4", "1/8", "1/16", "1/32" };
        static readonly string[] ModeNames = { "Notes", "Velocity", "Length", "Chance" };
        static readonly StepChange[] ModeChanges = { StepChange.Add, StepChange.Velocity, StepChange.Length, StepChange.Chance };
        static readonly string[] ModeHints = { "Tap a step", "Press a step, drag up or down", "Press a step, drag sideways", "Press a step, drag up or down" };
        static readonly int[] AllTwelve = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };
        static readonly Color InKey = new Color(0.82f, 0.83f, 0.85f);

        sealed class Sound
        {
            public PanelButton Button;
            public MeshRenderer Ring, Dot, Outline;
            public int Pitch;
            public bool Exists, Used;
            public Color Color;
            public string Name = "";
        }

        /// <summary>What a step shows, worked out only when the notes or the view change.</summary>
        struct Cell
        {
            public bool PastEnd, HasNote, Other;
            public StepNote Note;
            public float Tail;
            public string Number;
        }

        readonly List<PokeTarget> _targets = new List<PokeTarget>();
        readonly StepTile[] _steps = new StepTile[StepGrid.Count];
        readonly Cell[] _cells = new Cell[StepGrid.Count];
        readonly Sound[] _sounds = new Sound[Sounds];
        readonly PanelButton[] _modes = new PanelButton[4], _sizes = new PanelButton[4];
        readonly TextMeshPro[] _rows = new TextMeshPro[StepGrid.Rows];
        PanelButton _pick, _back, _on, _followKey, _soundsDown, _soundsUp, _shorter, _longer, _double, _quantize;
        TextMeshPro _name, _page, _soundsName, _bars, _readout;

        StepGrid _grid;
        int _mode;
        bool _follow = true;
        int _bank = 36, _octave = 3;
        MusicKey _key;
        (int, int, float, int, int) _view;                             // what a held step belongs to
        ((int, int, float, int, int), int, int, int, int, int) _drawn; // what the cells and sounds were worked out for
        int _shownClip = int.MinValue;
        string _shownName = "";
        bool _choose;            // the clip just opened: go to a sound that it uses
        int _held = -1;          // the step a finger drags
        StepNote _heldNote;
        string _said = "";
        float _saidUntil, _knownAt;
        Color _saidColor;

        void Start()
        {
            S = Workspace.For(workspace);
            Width = W * Mm;
            Depth = D * Mm;
            BuildChrome("Sequencer", -Width / 2f + Pad, Depth / 2f - TopPad);
            _grid = new StepGrid(live.Steps);
            _follow = PlayerPrefs.GetString(Prefix + "Follow", "1") == "1";
            if (int.TryParse(PlayerPrefs.GetString(Prefix + "Step", ""), out int step) && step >= 0 && step < StepBeats.Length) _grid.SetStep(StepBeats[step]);
            UpdateKey();
            BuildTop();
            BuildSounds();
            BuildSteps();
            BuildBottom();
            Targets = _targets.ToArray();
            AddPlacement("Sequencer");
            Listen(true);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (_grid != null) Listen(true); // back from the dock; the first time, Start does it
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (_grid == null || live == null) return;
            LetGo();
            Listen(false);
        }

        /// <summary>While the panel is hidden, Live needn't report the clip.</summary>
        void Listen(bool on)
        {
            live.ClipPicked -= OnPicked;
            if (on) live.ClipPicked += OnPicked;
            live.ShowSteps(on);
        }

        // -- Building. Places and sizes are in mm from the panel's far left corner, as in the design. --

        static Vector3 At(float x, float y, float w, float h, float height = 0f) =>
            new Vector3((x + w / 2f - W / 2f) * Mm, height, (D / 2f - y - h / 2f) * Mm);

        TextMeshPro Text(string name, float x, float y, float w, float h, float size, TextAlignmentOptions align, Color color) =>
            Look.Label(transform, name, At(x, y, w, h, GlassTop), new Vector2(w * Mm, h * Mm), size * LabelShare * Mm, align, color);

        PanelButton Button(string name, float x, float y, float w, string label, float size, System.Action press)
        {
            var b = PanelButton.Create(transform, name, At(x, y, w, RowH), new Vector2(w * Mm, RowH * Mm));
            if (label != null)
            {
                b.WithLabel(size * LabelShare * Mm);
                b.Text.text = label;
            }
            b.Clicked += press;
            _targets.Add(b.Target);
            return b;
        }

        PanelButton Arrow(string name, float x, float y, Vector2 way, System.Action press) =>
            Button(name, x, y, 26f, null, 0f, press).WithIcon(ShapeMesh.Triangle(0.007f, way));

        void BuildTop()
        {
            const float y1 = 26f, y2 = 56f;
            _pick = Button("Pick clip", 14f, y1, 60f, "Pick clip", 7f, TogglePick);
            _name = Text("Clip", 82f, y1, 186f, RowH, 9f, TextAlignmentOptions.Left, Look.Text);
            _back = Arrow("Earlier steps", 276f, y1, new Vector2(-1, 0), () => Turn(-1));
            _page = Text("Page", 304f, y1, 86f, RowH, 7.4f, TextAlignmentOptions.Center, Look.Text);
            _on = Arrow("Later steps", 392f, y1, new Vector2(1, 0), () => Turn(1));
            _followKey = Button("Follow the playhead", 426f, y1, 50f, "Follow", 7f, () =>
            {
                _follow = !_follow;
                Save("Follow", _follow ? "1" : "0");
            });

            _soundsName = Text("Sounds", 14f, y2, 68f, RowH, 7f, TextAlignmentOptions.Left, Look.TextDim);
            _soundsDown = Arrow("Lower sounds", 84f, y2, new Vector2(0, -1), () => MoveSounds(-1));
            _soundsUp = Arrow("Higher sounds", 118f, y2, new Vector2(0, 1), () => MoveSounds(1));
            for (int i = 0; i < _modes.Length; i++)
            {
                int mode = i;
                _modes[i] = Button(ModeNames[i], GridX + i * 80f, y2, 72f, ModeNames[i], 7.6f, () =>
                {
                    _mode = mode;
                    Say(ModeHints[mode], Look.TextDim);
                });
            }
        }

        void BuildSounds()
        {
            for (int i = 0; i < Sounds; i++)
            {
                int place = i;
                float x = 14f + i % SoundColumns * SoundPitch, y = GridY + (SoundColumns - 1 - i / SoundColumns) * Pitch;
                var size = new Vector2(SoundW * Mm, StepSize * Mm);
                var b = PanelButton.Create(transform, "Sound " + i, At(x, y, SoundW, StepSize), size, 0.0025f);
                b.Target.thickness = TileThickness;
                b.Target.hoverTint = false; // the ring shows it
                b.Target.lit = 0.7f;        // full color, as on the pads
                b.WithLabel(5.6f * LabelShare * Mm, new Vector3(0, 0, -0.0085f));
                b.Clicked += () => ChooseSound(_sounds[place].Pitch);
                var sound = new Sound { Button = b };
                sound.Outline = Look.Shape(b.Target.Face, "No sound", ShapeMesh.Frame(size.x, size.y, 0.0006f), Look.Outline);
                sound.Ring = Look.Shape(b.Target.Face, "Chosen", ShapeMesh.Frame(size.x + 0.0032f, size.y + 0.0032f, 0.0016f), Look.Cyan, 0.0006f);
                sound.Dot = Look.Shape(b.Target.Face, "Has notes", ShapeMesh.Disc(0.003f), Look.Text);
                sound.Dot.transform.localPosition += new Vector3(0, 0, 0.007f);
                _sounds[i] = sound;
                _targets.Add(b.Target);
            }
        }

        void BuildSteps()
        {
            for (int r = 0; r < _rows.Length; r++)
                _rows[r] = Text("Row " + r, 143f, GridY + r * Pitch, 19f, StepSize, 5.8f, TextAlignmentOptions.Center, Look.TextDim);
            for (int i = 0; i < _steps.Length; i++)
            {
                int step = i;
                var at = At(GridX + i % StepGrid.Columns * Pitch, GridY + i / StepGrid.Columns * Pitch, StepSize, StepSize);
                var t = StepTile.Create(transform, "Step " + i, at, StepSize * Mm, StepGap * Mm, TileThickness);
                t.Target.Pressed += () => PressStep(step);
                t.Drag.Grabbed += () => Grab(step);
                t.Drag.Changed += v => DragTo(step, v);
                t.Drag.Released += () => Release(step);
                _steps[i] = t;
                _targets.Add(t.Target);
            }
        }

        void BuildBottom()
        {
            for (int i = 0; i < _sizes.Length; i++)
            {
                int size = i;
                _sizes[i] = Button("Steps of " + StepNames[i], 14f + i * 34f, BottomY, 28f, StepNames[i], 6.8f, () =>
                {
                    _grid.SetStep(StepBeats[size]);
                    Save("Step", size.ToString(System.Globalization.CultureInfo.InvariantCulture));
                });
            }
            Text("Clip length", GridX, BottomY, 28f, RowH, 7f, TextAlignmentOptions.Left, Look.TextDim).text = "Clip";
            _shorter = Button("One bar shorter", 194f, BottomY, 26f, "-", 10f, () => Resize(-1));
            _bars = Text("Bars", 221f, BottomY, 40f, RowH, 7.6f, TextAlignmentOptions.Center, Look.Text);
            _longer = Button("One bar longer", 262f, BottomY, 26f, "+", 10f, () => Resize(1));
            _double = Button("Double the clip", 296f, BottomY, 40f, "Double", 6.8f, () =>
            {
                if (_grid.CanDouble) live.Steps.Double(Time.unscaledTime);
            });
            _quantize = Button("Quantize the sound", 344f, BottomY, 48f, "Quantize", 6.8f, Quantize);
            _readout = Text("Readout", 396f, BottomY, 80f, RowH, 6.4f, TextAlignmentOptions.Right, Look.Text);
            _readout.textWrappingMode = TextWrappingModes.Normal; // the longer hints take two lines
        }

        static void Save(string key, string value)
        {
            PlayerPrefs.SetString(Prefix + key, value);
            PlayerPrefs.Save();
        }

        // -- What the buttons do ---------------------------------------------

        void Say(string words, Color color)
        {
            _said = words;
            _saidColor = color;
            _saidUntil = Time.unscaledTime + ReadoutSeconds;
        }

        bool CanPick => clips != null && clips.Shown;

        void TogglePick()
        {
            _said = "";
            if (live.PickingClip) live.PickingClip = false;
            else if (CanPick) live.PickingClip = true;
            else Say("Show Session in the dock first", Look.Text);
        }

        void OnPicked(bool can)
        {
            if (can) _said = "";
            else Say("Only MIDI tracks have steps", Look.Text);
        }

        /// <summary>Turning a page by hand stops following, or the page would turn right back.</summary>
        void Turn(int pages)
        {
            _grid.Turn(pages);
            _follow = false;
        }

        void Resize(int bars)
        {
            float beats = _grid.Resized(bars);
            if (beats > 0f) live.Steps.SetLength(beats, Time.unscaledTime);
        }

        /// <summary>Moves the chosen sound's notes onto the steps as they are now.</summary>
        void Quantize()
        {
            if (_held >= 0) return;
            string name = "";
            foreach (var s in _sounds) if (s.Pitch == _grid.Pitch) name = s.Name;
            live.QuantizeSteps(_grid.Pitch, _grid.Step, (answer, _) => Say(
                answer == EditAnswer.Done ? $"Quantized <noparse>{name}</noparse>"
                : answer == EditAnswer.Nothing ? "Already on the steps" : EditColumn.Trouble(answer), Look.Text));
        }

        void ChooseSound(int pitch)
        {
            _choose = false;
            _grid.Pitch = pitch;
            _said = "";
        }

        bool IsDrums => live.Steps.Kind == StepClip.Drums;

        void MoveSounds(int step)
        {
            if (!CanMoveSounds(step)) return;
            if (IsDrums) _bank = NextBank(step).Value;
            else _octave += step;
        }

        bool CanMoveSounds(int step)
        {
            if (!live.Steps.Exists) return false;
            if (IsDrums) return NextBank(step) != null;
            int to = _octave + step;
            return to == StepScale.Clamp(to) && StepScale.Note(0, _key, to) <= 127 && StepScale.Note(Sounds - 1, _key, to) >= 0;
        }

        int? NextBank(int step)
        {
            int? found = null;
            foreach (int bank in live.StepDrums.Keys) // in order, lowest first
            {
                if (step > 0 && bank > _bank) return bank;
                if (step < 0 && bank < _bank) found = bank;
            }
            return found;
        }

        // -- What a finger on a step does --------------------------------------

        void PressStep(int i)
        {
            if (_grid.IsPastEnd(i))
            {
                Say("After the end of the clip", Look.Text);
                return;
            }
            bool has = _grid.TryNote(i, out var note);
            if (_mode != 0)
            {
                if (!has) Say("No note here", Look.Text);
                return;
            }
            if (has) live.Steps.Remove(note, Time.unscaledTime);
            else live.Steps.Add(_grid.NewNote(i, AppSettings.PadVelocity), Time.unscaledTime);
            Say(has ? "Removed" : "Added", Look.Text);
            ClickSound.Play();
        }

        void Grab(int i)
        {
            if (_held < 0 && _mode != 0 && _grid.TryNote(i, out _heldNote)) _held = i;
        }

        void DragTo(int i, float value)
        {
            if (i != _held) return;
            var change = ModeChanges[_mode];
            live.Steps.Preview(change, _heldNote, change == StepChange.Length ? _grid.LengthFor(_heldNote, value) : (int)(value + 0.5f));
        }

        void Release(int i)
        {
            if (i != _held) return;
            live.Steps.Commit(Time.unscaledTime);
            if (_grid.TryNote(i, out var note)) Say(_grid.Readout(i, ModeChanges[_mode], note), Look.Text);
            _held = -1;
        }

        /// <summary>The steps stand for other notes now: whatever a finger was changing stays as Live has it.</summary>
        void LetGo()
        {
            foreach (var s in _steps) if (s != null) s.Drag.Cancel();
            live.Steps.CancelPreview();
            _held = -1;
        }

        // -- Every frame -----------------------------------------------------

        void Update()
        {
            if (_grid == null || live == null) return;
            bool connected = live.Connected, known = live.StepsKnown;
            float dim = UpdateChrome(connected);
            bool usable = connected && known && Still;
            var clip = live.Steps;
            if (live.PickingClip && (!connected || !CanPick)) live.PickingClip = false;

            UpdateKey();
            FindSound(clip);
            _grid.Clamp();
            float head = live.StepHeadNow();
            if (_follow && _held < 0 && head >= 0f && head < clip.Length && !FingerNear()) _grid.Show(head);

            var view = (clip.Id, _grid.Page, _grid.Step, _grid.Pitch, _mode);
            if (!view.Equals(_view))
            {
                _view = view;
                LetGo();
            }
            else if (_held >= 0 && !_steps[_held].Drag.IsHeld) LetGo(); // its note is gone
            var drawn = (view, clip.Revision, _bank, _octave, _key.Root, live.StepDrums.Count);
            if (!drawn.Equals(_drawn))
            {
                _drawn = drawn;
                WorkOutCells();
                WorkOutSounds(clip);
            }

            UpdateButtons(clip, usable, dim);
            UpdateSounds(usable, dim);
            UpdateSteps(clip, usable, dim, head);
            UpdateReadout(clip, connected, known, dim);
        }

        /// <summary>The set's scale. Without one (Live 11), all twelve notes.</summary>
        void UpdateKey() => _key = live.ScaleIntervals.Length > 0
            ? new MusicKey(PadLayout.Mod(live.ScaleRoot, 12), live.ScaleName, live.ScaleIntervals)
            : new MusicKey(0, "Chromatic", AllTwelve);

        /// <summary>After another clip has opened: goes to the first sound with a note in it.</summary>
        void FindSound(StepClip clip)
        {
            if (clip.Id != _shownClip)
            {
                _shownClip = clip.Id;
                if (!clip.Exists) return;
                string name = clip.Kind + "/" + clip.TrackIndex + "/" + clip.SceneIndex + "/" + clip.Name;
                if (name != _shownName) _choose = true; // or else it is the same one, back after a lost connection
                _shownName = name;
                live.PickingClip = false;
            }
            if (!_choose || !clip.Exists || IsDrums && live.StepDrums.Count == 0) return;
            foreach (var n in clip.Notes)
            {
                if (!CanReach(n.Pitch)) continue;
                GoToSound(n.Pitch);
                _choose = false;
                return;
            }
            if (!CanReach(_grid.Pitch)) GoToSound(IsDrums ? FirstDrum() : PadLayout.MiddleC + _key.Root);
            else GoToSound(_grid.Pitch);
            if (clip.Complete) _choose = false;
        }

        bool CanReach(int pitch) => IsDrums ? DrumAt(pitch).Exists : pitch > 0 && _key.Contains(pitch);

        void GoToSound(int pitch)
        {
            _grid.Pitch = pitch;
            if (IsDrums) _bank = BankOf(pitch);
            else _octave = StepScale.OctaveOf(pitch, _key);
        }

        // Banks line up with C1 (36), as in remote_script/LiveVR/pads.py.
        static int BankOf(int pitch) => (pitch + 12) / LiveClient.DrumBank * LiveClient.DrumBank - 12;

        LiveClient.DrumInfo DrumAt(int pitch) =>
            pitch >= 0 && live.StepDrums.TryGetValue(BankOf(pitch), out var bank) ? bank[pitch - BankOf(pitch)] : new LiveClient.DrumInfo { Rgb = -1 };

        /// <summary>The lowest drum from C1 up, where most kits begin, or else the lowest of all.</summary>
        int FirstDrum()
        {
            for (int pitch = 36; pitch <= 127; pitch++) if (DrumAt(pitch).Exists) return pitch;
            for (int pitch = 0; pitch < 36; pitch++) if (DrumAt(pitch).Exists) return pitch;
            return 36;
        }

        /// <summary>The steps must not change under a finger that is about to press one.</summary>
        bool FingerNear()
        {
            foreach (var tip in Fingertips.Current)
            {
                var p = transform.InverseTransformPoint(tip.Position);
                float x = (p.x + Width / 2f) - GridX * Mm, z = Depth / 2f - p.z - GridY * Mm; // from the first step's far left corner
                if (p.y < NearAbove && p.y > -NearBelow && x > -NearAround && x < (StepGrid.Columns * Pitch - StepGap) * Mm + NearAround
                    && z > -NearAround && z < (StepGrid.Rows * Pitch - StepGap) * Mm + NearAround) return true;
            }
            return false;
        }

        void WorkOutCells()
        {
            bool melodic = !IsDrums;
            for (int i = 0; i < _cells.Length; i++)
            {
                var c = new Cell { PastEnd = _grid.IsPastEnd(i) };
                c.HasNote = _grid.TryNote(i, out c.Note);
                if (!c.HasNote)
                {
                    c.Tail = _grid.Tail(i, out var of);
                    if (c.Tail > 0f) c.Note = of; // for whether it is muted
                    c.Other = melodic && _grid.HasOther(i);
                }
                else if (_mode != 0) c.Number = _grid.ValueText(ModeChanges[_mode], c.Note);
                _cells[i] = c;
            }
        }

        void WorkOutSounds(StepClip clip)
        {
            for (int i = 0; i < Sounds; i++)
            {
                var s = _sounds[i];
                if (IsDrums)
                {
                    s.Pitch = _bank + i;
                    var drum = DrumAt(s.Pitch);
                    s.Exists = drum.Exists;
                    s.Name = drum.Name ?? "";
                    s.Color = LiveClient.ToColor(drum.Rgb);
                }
                else
                {
                    s.Pitch = StepScale.Note(i, _key, _octave);
                    s.Exists = clip.Exists && s.Pitch >= 0 && s.Pitch <= 127;
                    bool root = _key.IsRoot(s.Pitch);
                    s.Name = !s.Exists ? "" : PadLayout.Name(s.Pitch, _key) + (root ? PadLayout.Octave(s.Pitch).ToString() : "");
                    s.Color = root ? LiveClient.ToColor(clip.Rgb) : InKey;
                }
                s.Used = s.Exists && _grid.Uses(s.Pitch);
            }
        }

        void UpdateButtons(StepClip clip, bool usable, float dim)
        {
            bool open = usable && clip.Exists;
            Show(_pick, usable, live.PickingClip, dim);
            SetText(_pick.Text, live.PickingClip ? "Press a clip" : "Pick clip");
            SetText(_name, clip.Exists ? $"<noparse>{clip.Track}</noparse>  <color=#EBF0F2><noparse>{clip.Name}</noparse></color>" : "No clip open");
            _name.color = (clip.Exists ? Color.Lerp(LiveClient.ToColor(clip.Rgb), Color.white, 0.25f) : Look.TextDim) * dim;
            Show(_back, open && _grid.Page > 0, false, dim);
            Show(_on, open && _grid.Page < _grid.Pages - 1, false, dim);
            SetText(_page, _grid.PageText());
            _page.color = Look.Text * dim;
            Show(_followKey, usable, _follow, dim);

            SetText(_soundsName, !clip.Exists ? "" : IsDrums ? "Drums" : PadLayout.RootName(_key.Root) + " " + _key.Name);
            _soundsName.color = Look.TextDim * dim;
            Show(_soundsDown, usable && CanMoveSounds(-1), false, dim);
            Show(_soundsUp, usable && CanMoveSounds(1), false, dim);
            for (int i = 0; i < _modes.Length; i++) Show(_modes[i], usable, _mode == i, dim);
            for (int i = 0; i < _sizes.Length; i++) Show(_sizes[i], usable, _grid.Step == StepBeats[i], dim);
            for (int r = 0; r < _rows.Length; r++)
            {
                SetText(_rows[r], _grid.RowText(r));
                _rows[r].color = Look.TextDim * dim;
            }
            Show(_shorter, open && _grid.Resized(-1) > 0f, false, dim);
            Show(_longer, open && _grid.Resized(1) > 0f, false, dim);
            Show(_double, open && _grid.CanDouble, false, dim);
            Show(_quantize, open && _grid.Uses(_grid.Pitch), false, dim);
            SetText(_bars, _grid.LengthText());
            _bars.color = Look.Text * dim;
        }

        static void Show(PanelButton b, bool usable, bool on, float dim)
        {
            b.Target.interactable = usable;
            Color body = on ? Look.Cyan : Look.ButtonBody * (usable ? 1f : 0.7f);
            b.Target.baseColor = body * dim;
            b.Target.lit = on ? 0.7f : 0f;
            Color ink = (on ? Look.TextOn(body) : usable ? Look.Text : Look.Outline) * dim;
            b.SetIconColor(ink);
            if (b.Text != null) b.Text.color = ink;
        }

        void UpdateSounds(bool usable, float dim)
        {
            foreach (var s in _sounds)
            {
                var target = s.Button.Target;
                bool chosen = s.Exists && s.Pitch == _grid.Pitch;
                target.interactable = usable && s.Exists;
                target.showBody = s.Exists;
                target.baseColor = s.Color * dim;
                Color ink = Look.TextOn(s.Color) * dim;
                SetText(s.Button.Text, s.Name);
                s.Button.Text.color = ink;
                s.Outline.enabled = !s.Exists;
                Look.SetColor(s.Outline, Look.Outline * dim);
                s.Dot.enabled = s.Used;
                Look.SetColor(s.Dot, ink);
                s.Ring.enabled = chosen || s.Exists && target.IsHovered;
                Look.SetColor(s.Ring, (chosen ? Look.Cyan : Color.white) * dim);
            }
        }

        void UpdateSteps(StepClip clip, bool usable, float dim, float head)
        {
            var change = ModeChanges[_mode];
            Color color = IsDrums ? LiveClient.ToColor(DrumAt(_grid.Pitch).Rgb) : LiveClient.ToColor(clip.Rgb);
            int at = head >= 0f ? _grid.StepAt(head) : -1;
            for (int i = 0; i < _steps.Length; i++)
            {
                var t = _steps[i];
                var c = _cells[i];
                bool drag = _mode != 0 && c.HasNote;
                t.Target.interactable = usable && clip.Exists && !drag;
                var d = t.Drag;
                if (d.gameObject.activeSelf != drag) d.gameObject.SetActive(drag);
                if (drag)
                {
                    d.interactable = usable && (_held < 0 || _held == i); // one at a time: the readout shows one
                    d.pressDepth = pressDepth;
                    if (!d.IsHeld)
                    {
                        bool length = change == StepChange.Length;
                        d.horizontal = length;
                        d.min = change == StepChange.Chance ? 0f : 1f;
                        d.max = length ? StepGrid.MaxNoteSteps : change == StepChange.Chance ? 100f : 127f;
                        d.dragTravel = length ? (d.max - d.min) * LengthTravel : ValueTravel;
                        d.slowGain = length ? 1f : slowGain; // 1 cm is one step, however slowly
                        d.SetFromLive(length ? c.Note.Length / _grid.Step : change == StepChange.Chance ? c.Note.Chance : c.Note.Velocity);
                    }
                }
                t.Show(new StepTile.State
                {
                    Exists = !c.PastEnd,
                    Light = i % 4 == 0,
                    Color = color,
                    Fill = c.HasNote ? c.Note.Velocity / 127f : 0f,
                    Striped = c.HasNote && c.Note.Chance < 100,
                    Muted = c.Note.Muted,
                    Tail = c.Tail,
                    TailJoins = i % StepGrid.Columns > 0,
                    Other = c.Other,
                    Playhead = i == at,
                    Number = c.Number,
                    Held = _held == i || t.Target.IsPressed,
                    Dim = dim,
                });
            }
        }

        void UpdateReadout(StepClip clip, bool connected, bool known, float dim)
        {
            string words = "";
            Color color = Look.Text;
            float now = Time.unscaledTime;
            if (known || !connected) _knownAt = now;
            if (!connected) { }
            else if (now - _knownAt > 4f)
            {
                words = "Update the LiveVR script in Live";
                color = LostAmber;
            }
            else if (_held >= 0) words = _grid.TryNote(_held, out var n) ? _grid.Readout(_held, ModeChanges[_mode], n) : "";
            else if (_said != "" && now < _saidUntil)
            {
                words = _said;
                color = _saidColor;
            }
            else if (live.PickingClip)
            {
                words = "Press a MIDI clip or an empty slot";
                color = Look.Cyan;
            }
            else if (known && !clip.Exists) words = "Press Pick clip, then a clip";
            SetText(_readout, words);
            _readout.color = color * dim;
        }
    }
}
