using System.Collections.Generic;
using System.Globalization;
using LiveVR.Interaction;
using LiveVR.Net;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// The transport bar: play, stop and tempo, just above the view of the clip launcher. More
    /// opens a part above it; the bar and its handle stay where they are.
    ///
    ///   Position 17.2.3  Meter 4/4      Clips launch every [&lt;] 1 Bar [&gt;]
    ///   [Record     ][Record  ][Overdub]  [Click][Tap]  [Undo][Redo]
    ///   -----------------------------------------------------------------
    ///   [Play] [Hold to stop]   [-1]  120.00  [+1]  [1  ]   [More]
    ///                                 o o o o       [0.1]
    ///                       (=== move handle ===)
    ///
    /// A stray touch must not stop the music: Play does nothing while playing, and Stop has to
    /// be held. Everything shows what Live reports, also when it was changed on the Mac.
    /// Nothing here is locked in Perform.
    /// </summary>
    public class TransportPanel : GlassPanel
    {
        // Laid out in millimeters from the left end and from the top of the bar, or of the part above it.
        const float BarWidth = 440f, BarDepth = 66f, MoreDepth = 100f;
        const float OpenSeconds = 0.2f, Hit = 0.003f;
        // Its middle is this far below the eyes, so its near edge clears the view of the farthest
        // clips. It leans as a panel moved to that height does.
        const float OpensBelow = 0.022f, OpensTilt = 86f;
        const int MostDots = 32;
        const float NoteSeconds = 1.4f;

        static readonly Color Green = new Color32(0x5B, 0xE0, 0x8A, 0xFF);
        static readonly Color OffBody = new Color32(0x24, 0x26, 0x2B, 0xFF), OffInk = new Color32(0x85, 0x8B, 0x96, 0xFF);
        static readonly Color DarkDot = new Color32(0x45, 0x49, 0x52, 0xFF);

        sealed class Key
        {
            public PanelButton Button;
            public TextMeshPro Sub;
            public MeshRenderer Rim;
        }

        readonly List<Key> _keys = new List<Key>();
        Key _play, _stop, _minus, _plus, _one, _tenth, _more;
        Key _record, _clip, _overdub, _click, _tapKey, _undo, _redo, _less, _oftener;
        TextMeshPro _live, _bpm, _tempo, _lost, _lost2, _position, _meter, _quantization;
        readonly List<TextMeshPro> _captions = new List<TextMeshPro>();
        readonly MeshRenderer[] _dots = new MeshRenderer[MostDots];
        MeshRenderer _stopFill, _recording;
        MeshFilter _chevron;
        Transform _part;    // what shows only while open
        int _dotCount;

        readonly HoldButton _hold = new HoldButton();
        readonly TapTempo _tap = new TapTempo();
        readonly LaunchQuantization _launch = new LaunchQuantization();
        TempoControl _tempoControl;
        bool _wantOpen;
        float _open, _drawnOpen = -1f; // 0 only the bar, 1 open
        bool _wasRecordingClip;
        float _loopingUntil = -1f, _armUntil = -1f;

        string OpenKey => "LiveVR.Transport.Open." + (workspace == WorkspaceKind.Perform ? "perform" : "produce");

        public override Vector3 Corner => new Vector3(Width / 2f, 0, Depth / 2f + (_open > 0f ? MoreDepth / 1000f : 0f));

        void Start()
        {
            S = Workspace.For(workspace);
            Width = BarWidth / 1000f;
            Depth = BarDepth / 1000f;
            BuildFrame();
            _part = new GameObject("More controls").transform;
            _part.SetParent(transform, false);
            _tempoControl = new TempoControl(live.SetTempo);
            BuildBar();
            BuildPart();

            Targets = new PokeTarget[_keys.Count];
            for (int i = 0; i < Targets.Length; i++) Targets[i] = _keys[i].Button.Target;
            AddPlacement("Transport");
            Placement.OpensAt = (OpensBelow, OpensTilt);

            // Not chosen yet: closed for playing live, open for building tracks.
            string saved = PlayerPrefs.GetString(OpenKey, "");
            _wantOpen = saved == "" ? workspace == WorkspaceKind.Produce : saved == "1";
            _open = _wantOpen ? 1f : 0f;
            DrawOpen();
        }

        /// <summary>Millimeters from the top left of the bar, or of the part above it, to the panel's own space.</summary>
        static Vector3 At(float x, float y, bool part, float height = 0f) =>
            new Vector3((x - BarWidth / 2f) / 1000f, height, (BarDepth / 2f + (part ? MoreDepth : 0f) - y) / 1000f);

        Key AddKey(string name, float x, float y, float w, float h, bool part)
        {
            var size = new Vector2(w / 1000f, h / 1000f);
            var b = PanelButton.Create(part ? _part : transform, name, At(x + w / 2f, y + h / 2f, part), size, Hit);
            b.Target.hoverTint = false; // the rim shows it
            var key = new Key { Button = b };
            key.Rim = Look.Shape(b.Target.Face, "Hover rim", ShapeMesh.Frame(size.x, size.y, 0.0008f), Look.Cyan, 0.0006f);
            _keys.Add(key);
            return key;
        }

        /// <summary>A large button: icon, label and, in the part above the bar, a smaller line below that.</summary>
        Key AddLarge(string name, float x, float w, Mesh icon, string label, bool part)
        {
            var key = AddKey(name, x, part ? 50f : 10f, w, 46f, part);
            key.Button.WithIcon(icon, new Vector3(0, 0, part ? 0.009f : 0.007f));
            key.Button.WithLabel(0.0049f, new Vector3(0, 0, part ? -0.0065f : -0.011f));
            key.Button.Text.text = label;
            if (part)
                key.Sub = Look.Label(key.Button.Target.Face, "State", new Vector3(0, 0, -0.015f), new Vector2(w / 1000f - 0.002f, 0.008f),
                    0.0039f, TextAlignmentOptions.Center, Look.Text);
            return key;
        }

        /// <summary>A small button with only a number on it.</summary>
        Key AddNumber(string name, float x, float y, float w, float h, float cap)
        {
            var key = AddKey(name, x, y, w, h, false);
            key.Button.WithLabel(cap);
            return key;
        }

        TextMeshPro Words(string name, float x, float y, float w, float h, float cap, TextAlignmentOptions align, Color color, bool part) =>
            Look.Label(part ? _part : transform, name, At(x + w / 2f, y + h / 2f, part, GlassTop), new Vector2(w / 1000f, h / 1000f), cap, align, color);

        void BuildBar()
        {
            _play = AddLarge("Play", 14f, 48f, ShapeMesh.Triangle(0.013f, new Vector2(1, 0)), "Play", false);
            _play.Button.Clicked += () => live.Play();
            _stop = AddLarge("Stop", 78f, 48f, ShapeMesh.Box(0.0115f, 0.0115f), "Stopped", false);
            _stop.Button.Target.Pressed += () => _hold.Press(Time.unscaledTime);
            _stop.Button.Target.Released += () => _hold.Release(Time.unscaledTime);
            _stopFill = Look.Shape(_stop.Button.Target.Face, "Hold", ShapeMesh.Box(1f, 1f), Look.Cyan, 0f);

            _minus = AddNumber("Tempo down", 150f, 10f, 40f, 46f, 0.0092f);
            _plus = AddNumber("Tempo up", 290f, 10f, 40f, 46f, 0.0092f);
            foreach (var (key, direction) in new[] { (_minus, -1), (_plus, 1) })
            {
                key.Button.Target.Pressed += () => _tempoControl.Press(Time.unscaledTime, direction, live.Tempo);
                key.Button.Target.Released += () => _tempoControl.Release();
            }
            _one = AddNumber("Step 1 BPM", 344f, 10f, 34f, 18f, 0.0049f);
            _one.Button.Text.text = "1";
            _one.Button.Clicked += () => _tempoControl.Tenths = false;
            _tenth = AddNumber("Step 0.1 BPM", 344f, 38f, 34f, 18f, 0.0049f);
            _tenth.Button.Text.text = "0.1";
            _tenth.Button.Clicked += () => _tempoControl.Tenths = true;

            _more = AddLarge("More", 392f, 34f, ShapeMesh.ChevronIcon(0.013f, true), "More", false);
            _chevron = _more.Button.Icon.GetComponent<MeshFilter>();
            _recording = Look.Shape(_more.Button.Target.Face, "Recording", ShapeMesh.Disc(0.003f), Look.Record);
            _recording.transform.localPosition += new Vector3(0, 0, 0.0175f);
            _more.Button.Clicked += () => SetOpened(!_wantOpen);

            _live = Words("Live", 200f, 9f, 40f, 8f, 0.0043f, TextAlignmentOptions.Left, Green, false);
            _live.text = "Live";
            _bpm = Words("BPM", 240f, 9f, 40f, 8f, 0.0043f, TextAlignmentOptions.Right, Look.TextDim, false);
            _bpm.text = "BPM";
            _tempo = Words("Tempo", 198f, 17f, 84f, 24f, 0.016f, TextAlignmentOptions.Center, Look.Text, false);
            _lost = Words("Reconnecting", 198f, 20f, 84f, 10f, 0.006f, TextAlignmentOptions.Center, LostAmber, false);
            _lost.text = "Reconnecting";
            _lost2 = Words("to Live", 198f, 32f, 84f, 10f, 0.006f, TextAlignmentOptions.Center, LostAmber, false);
            _lost2.text = "to Live...";
            for (int i = 0; i < MostDots; i++)
            {
                _dots[i] = Look.Shape(transform, "Beat " + (i + 1), ShapeMesh.Disc(0.5f), DarkDot);
                _dots[i].enabled = false;
            }
        }

        /// <summary>Its other part shows, or is about to.</summary>
        public override bool Opened => _wantOpen;

        public override void SetOpened(bool open)
        {
            _wantOpen = open;
            PlayerPrefs.SetString(OpenKey, _wantOpen ? "1" : "0");
            PlayerPrefs.Save();
        }

        void BuildPart()
        {
            Caption("Position", 14f, 34f, TextAlignmentOptions.Left);
            _position = Words("Song position", 48f, 10f, 66f, 26f, 0.0092f, TextAlignmentOptions.Left, Look.Text, true);
            Caption("Meter", 116f, 26f, TextAlignmentOptions.Left);
            _meter = Words("Time signature", 142f, 10f, 44f, 26f, 0.0092f, TextAlignmentOptions.Left, Look.Text, true);
            Caption("Clips launch every", 196f, 98f, TextAlignmentOptions.Right);
            _less = AddKey("Launch less often", 302f, 10f, 26f, 26f, true);
            _less.Button.WithIcon(ShapeMesh.Triangle(0.008f, new Vector2(-1, 0)));
            _less.Button.Clicked += () => MoveQuantization(-1);
            _quantization = Words("Launch quantization", 330f, 10f, 68f, 26f, 0.0078f, TextAlignmentOptions.Center, Look.Text, true);
            _oftener = AddKey("Launch more often", 400f, 10f, 26f, 26f, true);
            _oftener.Button.WithIcon(ShapeMesh.Triangle(0.008f, new Vector2(1, 0)));
            _oftener.Button.Clicked += () => MoveQuantization(1);

            const float icon = 0.016f;
            _record = AddLarge("Record into the Arrangement", 14f, 48f, ShapeMesh.Disc(0.0053f), "Record", true);
            _record.Button.Clicked += () => live.SetRecord(!live.Transport.Record);
            _clip = AddLarge("Record a new clip", 72f, 48f, ShapeMesh.RecordClipIcon(icon), "Record", true);
            _clip.Button.Clicked += () =>
            {
                // Without an armed track Live would do nothing; say why.
                if (!live.Transport.Armed) _armUntil = Time.unscaledTime + NoteSeconds;
                else live.RecordClip();
            };
            _overdub = AddLarge("Overdub", 130f, 48f, ShapeMesh.Plus(0.0125f, 0.0026f), "Overdub", true);
            _overdub.Button.Clicked += () => live.SetOverdub(!live.Transport.Overdub);
            _click = AddLarge("Metronome", 194f, 48f, ShapeMesh.MetronomeIcon(icon), "Click", true);
            _click.Button.Clicked += () => live.SetMetronome(!live.Transport.Metronome);
            _tapKey = AddLarge("Tap tempo", 252f, 48f, ShapeMesh.TapIcon(icon), "Tap", true);
            _tapKey.Button.Clicked += () =>
            {
                double bpm = _tap.Tap(Time.unscaledTime);
                if (bpm > 0) _tempoControl.SetRounded(Time.unscaledTime, bpm);
            };
            _undo = AddLarge("Undo", 316f, 48f, ShapeMesh.UndoIcon(icon, false), "Undo", true);
            _undo.Button.Clicked += () => live.Undo();
            _redo = AddLarge("Redo", 374f, 48f, ShapeMesh.UndoIcon(icon, true), "Redo", true);
            _redo.Button.Clicked += () => live.Redo();
        }

        void Caption(string words, float x, float w, TextAlignmentOptions align)
        {
            var t = Words(words, x, 10f, w, 26f, 0.0045f, align, Look.TextDim, true);
            t.text = words;
            _captions.Add(t);
        }

        void MoveQuantization(int step)
        {
            int next = _launch.Move(Time.unscaledTime, live.Transport.Quantization, step);
            if (next >= 0) live.SetQuantization(next);
        }

        void Update()
        {
            if (Placement == null || live == null) return;
            float now = Time.unscaledTime;
            bool connected = live.Connected, playing = live.IsPlaying;
            float dim = UpdateChrome(connected) * (connected ? 1f : 0.4f);
            _open = Mathf.Clamp01(_open + (_wantOpen ? 1f : -1f) * Time.unscaledDeltaTime / OpenSeconds);
            DrawOpen();

            _tempoControl.Step(now, live.Tempo);
            _tap.Step(now);
            if (_hold.Step(now)) live.Stop();

            bool can = connected && Still;
            UpdateBar(now, can, connected, playing, dim);
            if (_part.gameObject.activeSelf) UpdatePart(now, can, playing, dim);
        }

        void UpdateBar(float now, bool can, bool connected, bool playing, float dim)
        {
            // Lit, but not a button, while playing: a second press would start the song again.
            Paint(_play, can && !playing, playing ? Green : Look.ButtonBody, dim);
            SetText(_play.Button.Text, playing ? "Playing" : "Play");
            PaintOrOff(_stop, can, playing, dim);
            SetText(_stop.Button.Text, !playing ? "Stopped" : _hold.Hint(now) ? "Keep holding" : "Hold to stop");
            var size = _stop.Button.Target.size;
            float width = size.x, fill = playing ? _hold.Fill : 0f;
            _stopFill.enabled = fill > 0f;
            _stopFill.transform.localScale = new Vector3(Mathf.Max(0.0001f, width * fill), 1f, size.y);
            _stopFill.transform.localPosition = new Vector3(-width * (1f - fill) / 2f, 0, 0);
            Look.SetColor(_stopFill, Color.Lerp(Look.ButtonBody, Look.Cyan, 0.4f) * dim);

            bool tenths = _tempoControl.Tenths;
            Paint(_minus, can, Look.ButtonBody, dim);
            Paint(_plus, can, Look.ButtonBody, dim);
            // An en dash: as wide as a minus sign, which the default font may not have.
            SetText(_minus.Button.Text, tenths ? "\u20130.1" : "\u20131");
            SetText(_plus.Button.Text, tenths ? "+0.1" : "+1");
            Paint(_one, can, tenths ? Look.ButtonBody : Look.Cyan, dim);
            Paint(_tenth, can, tenths ? Look.Cyan : Look.ButtonBody, dim);

            var t = live.Transport;
            Paint(_more, Still, _wantOpen ? Look.Cyan : Look.ButtonBody, dim); // it works without Live, too
            SetText(_more.Button.Text, _wantOpen ? "Less" : "More");
            _chevron.sharedMesh = ShapeMesh.ChevronIcon(0.013f, !_wantOpen);
            _recording.enabled = !_wantOpen && (t.Record || t.Overdub || t.Clip != LiveClient.ClipRecord.Idle);
            Look.SetColor(_recording, Look.Record * dim);

            _live.enabled = _bpm.enabled = _tempo.enabled = connected;
            _lost.enabled = _lost2.enabled = !connected;
            _live.color = Green * dim;
            _bpm.color = Look.TextDim * dim;
            SetText(_tempo, _tempoControl.Tempo(live.Tempo).ToString("0.00", CultureInfo.InvariantCulture));
            _tempo.color = (_tempoControl.Changed(now) ? Look.Cyan : Look.Text) * dim;
            UpdateDots(connected, playing, dim);
        }

        /// <summary>One dot per beat of the bar, whatever the time signature.</summary>
        void UpdateDots(bool connected, bool playing, float dim)
        {
            int count = Mathf.Min(live.Transport.Numerator, MostDots);
            if (count != _dotCount)
            {
                _dotCount = count;
                float size = Mathf.Min(10f, 64f / count), pitch = count > 1 ? (74f - size) / (count - 1) : 0f;
                for (int i = 0; i < count; i++)
                {
                    float x = count > 1 ? 203f + size / 2f + i * pitch : 240f;
                    _dots[i].transform.localPosition = At(x, 51f, false, GlassTop + 0.0006f);
                    _dots[i].transform.localScale = new Vector3(size / 1000f, 1f, size / 1000f);
                }
            }
            int now = playing ? Mathf.Min(live.BeatInBar, count) - 1 : -1;
            for (int i = 0; i < MostDots; i++)
            {
                _dots[i].enabled = connected && i < count;
                if (!_dots[i].enabled) continue;
                Look.SetColor(_dots[i], (i != now ? DarkDot : i == 0 ? Color.white : Look.Cyan) * dim);
            }
        }

        void UpdatePart(float now, bool can, bool playing, float dim)
        {
            var t = live.Transport;
            can &= t.Known; // a Remote Script from before this bar: only the bar itself works
            foreach (var c in _captions) c.color = Look.TextDim * dim;
            _position.color = _meter.color = _quantization.color = Look.Text * dim;
            SetText(_position, t.Known ? $"{live.Bar}.{live.BeatInBar}.{live.Sixteenth}" : "");
            SetText(_meter, t.Known ? $"{t.Numerator}/{t.Denominator}" : "");
            int launch = _launch.Value(now, t.Quantization);
            SetText(_quantization, t.Known ? LaunchQuantization.Name(launch) : "");
            PaintOrOff(_less, can, LaunchQuantization.Next(launch, -1) >= 0, dim);
            PaintOrOff(_oftener, can, LaunchQuantization.Next(launch, 1) >= 0, dim);

            Paint(_record, can, t.Record ? Look.Record : Look.ButtonBody, dim);
            SetText(_record.Sub, !t.Record ? "Arrangement" : playing ? "Recording" : "Ready");

            bool recording = t.Clip == LiveClient.ClipRecord.Recording;
            if (_wasRecordingClip && !recording && playing) _loopingUntil = now + 2f;
            _wasRecordingClip = recording;
            Paint(_clip, can, t.Clip != LiveClient.ClipRecord.Idle ? Look.Record : Look.ButtonBody, dim);
            SetText(_clip.Sub, recording ? "Recording" : t.Clip == LiveClient.ClipRecord.Starting ? "Starting" :
                now < _armUntil ? "Arm a track" : now < _loopingUntil && playing ? "Looping" : "New clip");

            Paint(_overdub, can, t.Overdub ? Look.Text : Look.ButtonBody, dim);
            SetText(_overdub.Sub, t.Overdub ? "On" : "Playing clip");
            Paint(_click, can, t.Metronome ? Look.Text : Look.ButtonBody, dim);
            SetText(_click.Sub, t.Metronome ? "On" : "Metronome");
            int taps = _tap.Count;
            Paint(_tapKey, can, taps > 0 ? Look.Cyan : Look.ButtonBody, dim);
            SetText(_tapKey.Sub, taps == 0 ? "4 times" : taps < TapTempo.Needed ? $"{taps} of {TapTempo.Needed}" : "Tempo set");
            PaintOrOff(_undo, can, t.CanUndo, dim);
            PaintOrOff(_redo, can, t.CanRedo, dim);
        }

        /// <summary>A button that has nothing to do now is dark and ignores touches.</summary>
        static void PaintOrOff(Key key, bool can, bool usable, float dim)
        {
            if (usable) Paint(key, can, Look.ButtonBody, dim);
            else Paint(key, false, OffBody, OffInk, dim);
        }

        static void Paint(Key key, bool can, Color body, float dim) =>
            Paint(key, can, body, body.r == Look.ButtonBody.r ? Look.Text : Look.TextOn(body), dim);

        static void Paint(Key key, bool can, Color body, Color ink, float dim)
        {
            var target = key.Button.Target;
            target.interactable = can;
            target.baseColor = body * dim;
            target.lit = 0.7f; // draws the color as it is
            key.Rim.enabled = can && (target.IsHovered || target.IsPressed);
            key.Button.SetIconColor(ink * dim);
            if (key.Button.Text != null) key.Button.Text.color = ink * dim;
            if (key.Sub != null) key.Sub.color = ink * dim;
        }

        /// <summary>The glass grows upward from the bar; the controls show once it is fully open.</summary>
        void DrawOpen()
        {
            if (_open == _drawnOpen) return;
            _drawnOpen = _open;
            float t = _open * _open * (3f - 2f * _open);
            SetExtent(Depth / 2f + t * MoreDepth / 1000f, -Depth / 2f);
            _part.gameObject.SetActive(_open >= 1f);
        }
    }
}
