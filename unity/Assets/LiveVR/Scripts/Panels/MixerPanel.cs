using System;
using System.Collections.Generic;
using LiveVR.Interaction;
using LiveVR.Net;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// The mixer (Mix mode, spec MIX-1 to MIX-3 without sends): one strip for each of the
    /// eight tracks the clip launcher shows, and the master.
    ///
    ///   Mix · Perform                                         Live 120.0 BPM
    ///   Drums    Bass     Keys    ...                                  Master
    ///   C        20L      C                                            pan, as text
    ///   [--|--]  [-|---]  [--|--]                                      pan slider
    ///   -6.0 dB  0.0 dB   -inf dB                                      volume, as text
    ///   [fader]  [fader]  [fader]  with a meter beside each            [fader]
    ///   [M][S]   [M][S]   [M][S]
    ///   [arm][stop] ...
    ///   [&lt;&lt;] [&lt;] [&gt;] [&gt;&gt;]    Tracks 1-8 of 12
    ///                        (=== move handle ===)
    ///
    /// Press down on a fader anywhere with one finger and slide. The arrows
    /// move the same window as the clip launcher's, so both always show the same tracks.
    /// Nothing here is locked in Perform; mixing is what Perform is for (spec WSP-2).
    /// </summary>
    public class MixerPanel : GlassPanel
    {
        [Tooltip("The spec keeps pan for the Produce workspace. Untick to match it.")]
        public bool showPan = true;
        [Tooltip("Share of the finger's movement that counts when it moves slowly.")]
        public float slowGain = 0.35f;

        // Buttons are 18 mm with 10 mm between them, and strips stand 14 mm apart, so each
        // strip reads as one group and a finger on Mute can't reach Solo.
        const float ButtonPitch = 0.028f, StripWidth = 0.046f, StripPitch = 0.060f, MasterGap = 0.006f;
        const float RowGap = 0.012f;       // between pan, fader and buttons
        const float TextRow = 0.009f, PanDepth = 0.018f, FaderWidth = 0.028f, FaderLength = 0.130f, MeterWidth = 0.005f;
        const float FaderX = -0.005f, MeterX = 0.0165f;
        const float ButtonHitMargin = 0.002f; // spec: at least 22 mm of touch area
        const float ZeroDb = 0.85f;        // Live's fader position for 0 dB
        const float MeterHot = 0.85f;      // the column turns yellow above this
        const float MeterFallPerSecond = 1.5f;
        const float SendInterval = 1f / 30f, ResendAfter = 0.1f;

        static readonly Color MuteYellow = new Color(0.95f, 0.78f, 0.20f);
        static readonly Color SoloBlue = new Color(0.27f, 0.55f, 1f);
        static readonly Color MeterGreen = new Color(0.36f, 0.82f, 0.48f);

        /// <summary>
        /// Sends a slider's moves to Live: at most 30 a second, always the last one, and that
        /// one twice, because UDP may drop it and the fader would then spring back.
        /// </summary>
        sealed class Sender
        {
            public readonly TouchSlider Slider;
            readonly Func<int> _currentTrack;
            readonly Action<int, float> _send;
            int _track;
            bool _dirty, _moved;
            float _next, _resendAt = -1f;

            public Sender(TouchSlider slider, Func<int> currentTrack, Action<int, float> send)
            {
                Slider = slider;
                _currentTrack = currentTrack;
                _send = send;
                slider.Grabbed += () =>
                {
                    _track = _currentTrack(); // stays this track until let go
                    _dirty = _moved = false;
                    _resendAt = -1f;
                };
                slider.Changed += v => _dirty = _moved = true;
                slider.Released += () =>
                {
                    if (!_moved) return;
                    _dirty = false;
                    _send(_track, Slider.Value);
                    _resendAt = Time.unscaledTime + ResendAfter;
                };
            }

            public void Update()
            {
                float now = Time.unscaledTime;
                if (_dirty && now >= _next)
                {
                    _dirty = false;
                    _next = now + SendInterval;
                    _send(_track, Slider.Value);
                }
                if (_resendAt > 0f && now >= _resendAt)
                {
                    _resendAt = -1f;
                    _send(_track, Slider.Value);
                }
            }

            /// <summary>The strip now shows another track: let go, and send nothing more.</summary>
            public void Cancel()
            {
                _dirty = _moved = false;
                _resendAt = -1f;
                Slider.Cancel();
            }
        }

        sealed class Strip
        {
            public int Slot;
            public bool Master;
            public TextMeshPro Name, PanText, VolumeText;
            public MeshRenderer Bar, MeterBack, Meter;
            public Sender Pan, Volume;
            public PanelButton Mute, Solo, Arm, Stop;
            public float Level, MeterFootZ;
        }

        Strip[] _strips;
        TextMeshPro _position;
        int _shownOffset = -1, _shownCount = -1;

        void Start()
        {
            S = Workspace.For(workspace);
            int cols = live.width;
            float panRows = showPan ? TextRow + PanDepth + RowGap : 0f;
            float buttons = ButtonPitch + S.Button;
            Width = (cols + 1) * StripPitch + MasterGap + 2 * Pad;
            Depth = TopPad + TitleRow + TitleGap + HeaderRow + 0.005f + panRows + TextRow + FaderLength + RowGap +
                    buttons + RowGap + S.Button + BottomPad;
            float left = -Width / 2f + Pad;
            float top = BuildChrome("Mix", left, Depth / 2f - TopPad);

            var all = new List<PokeTarget>();
            _strips = new Strip[cols + 1];
            for (int i = 0; i <= cols; i++)
            {
                bool master = i == cols;
                float x = left + (i + 0.5f) * StripPitch + (master ? MasterGap : 0f);
                _strips[i] = BuildStrip(i, master, x, top, all);
            }

            float navZ = -Depth / 2f + BottomPad + S.Button / 2f;
            AddTrackNav(left, navZ);
            foreach (var n in Nav) all.Add(n.button.Target);
            _position = Look.Label(transform, "Position", new Vector3(left + 4 * NavButtonW + 3 * NavGap + 0.07f, GlassTop, navZ),
                new Vector2(0.12f, S.Button), S.LabelCap * 0.7f, TextAlignmentOptions.Left, Look.TextDim);
            Targets = all.ToArray();
            AddPlacement("Mixer");
        }

        Strip BuildStrip(int slot, bool master, float x, float z, List<PokeTarget> all)
        {
            const float w = StripWidth;
            string id = master ? "Master" : $"Strip {slot}";
            var s = new Strip { Slot = slot, Master = master };

            s.Name = Look.Label(transform, id + " name", new Vector3(x, GlassTop, z - HeaderRow / 2f + 0.0015f),
                new Vector2(w, HeaderRow), S.LabelCap * 0.8f, TextAlignmentOptions.Left, Look.Text);
            s.Bar = Flat(id + " color", x, z - HeaderRow + 0.001f, ShapeMesh.Box(w, 0.0015f), 0.001f);
            z -= HeaderRow + 0.005f;

            if (showPan)
            {
                s.PanText = Look.Label(transform, id + " pan text", new Vector3(x, GlassTop, z - TextRow / 2f),
                    new Vector2(w, TextRow), S.LabelCap * 0.8f, TextAlignmentOptions.Center, Look.TextDim);
                z -= TextRow;
                var pan = Slider(id + " pan", x, z - PanDepth / 2f, new Vector2(w, PanDepth));
                pan.horizontal = true;
                pan.min = -1f;
                pan.fillFrom = pan.detent = 0f;
                pan.detentWidth = 0.03f;
                pan.dragTravel = 0.06f; // twice the drawn length, for finer steps
                s.Pan = new Sender(pan, () => TrackOf(s), (track, v) => live.SetPan(track, v));
                z -= PanDepth + RowGap;
            }

            s.VolumeText = Look.Label(transform, id + " volume text", new Vector3(x, GlassTop, z - TextRow / 2f),
                new Vector2(w, TextRow), S.LabelCap * 0.8f, TextAlignmentOptions.Center, Look.Text);
            z -= TextRow;
            var fader = Slider(id + " fader", x + FaderX, z - FaderLength / 2f, new Vector2(FaderWidth, FaderLength));
            fader.detent = ZeroDb;
            s.Volume = new Sender(fader, () => TrackOf(s), (track, v) => live.SetVolume(track, v));
            s.MeterBack = Flat(id + " meter back", x + MeterX, z - FaderLength / 2f, ShapeMesh.Box(MeterWidth, FaderLength), 0.0006f);
            Look.SetColor(s.MeterBack, new Color(0.05f, 0.05f, 0.06f));
            s.Meter = Flat(id + " meter", x + MeterX, z, ShapeMesh.Box(MeterWidth, 1f), 0.0010f);
            s.MeterFootZ = z - FaderLength;
            z -= FaderLength + RowGap;

            if (master) return s;
            float x0 = x - ButtonPitch / 2f, x1 = x + ButtonPitch / 2f;
            float z0 = z - S.Button / 2f, z1 = z0 - ButtonPitch;
            s.Mute = Button(id + " mute", x0, z0, all).WithLabel(S.LabelCap);
            s.Mute.Text.text = "M";
            s.Mute.Clicked += () => live.SetMute(TrackOf(s), !live.Mixer[slot].Mute);
            s.Solo = Button(id + " solo", x1, z0, all).WithLabel(S.LabelCap);
            s.Solo.Text.text = "S";
            s.Solo.Clicked += () => live.SetSolo(TrackOf(s), !live.Mixer[slot].Solo);
            s.Arm = Button(id + " arm", x0, z1, all).WithIcon(ShapeMesh.Disc(0.0035f));
            s.Arm.Clicked += () => live.SetArm(TrackOf(s), live.Tracks[slot].Arm != 1);
            s.Stop = Button(id + " stop", x1, z1, all).WithIcon(ShapeMesh.Box(0.0055f, 0.0055f));
            s.Stop.Clicked += () => live.StopTrack(slot);
            return s;
        }

        MeshRenderer Flat(string name, float x, float z, Mesh mesh, float lift)
        {
            var r = Look.Shape(transform, name, mesh, Look.Outline);
            r.transform.localPosition = new Vector3(x, GlassTop + lift, z);
            return r;
        }

        TouchSlider Slider(string name, float x, float z, Vector2 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(x, 0, z);
            var slider = go.AddComponent<TouchSlider>();
            slider.size = size;
            return slider;
        }

        PanelButton Button(string name, float x, float z, List<PokeTarget> all)
        {
            var b = PanelButton.Create(transform, name, new Vector3(x, 0, z), new Vector2(S.Button, S.Button),
                Mathf.Max(ButtonHitMargin, (0.022f - S.Button) / 2f));
            all.Add(b.Target);
            return b;
        }

        int TrackOf(Strip s) => s.Master ? LiveClient.Master : live.TrackOffset + s.Slot;

        void Update()
        {
            if (_strips == null || live == null) return;
            bool connected = live.Connected;
            float dim = UpdateChrome(connected);
            UpdateNav(connected, dim);

            // The strips now stand for other tracks: a drag in progress must not carry over.
            if (live.TrackOffset != _shownOffset || live.TrackCount != _shownCount)
            {
                _shownOffset = live.TrackOffset;
                _shownCount = live.TrackCount;
                foreach (var s in _strips)
                {
                    if (s.Master) continue;
                    s.Volume.Cancel();
                    s.Pan?.Cancel();
                    s.Level = 0f;
                }
            }

            bool still = connected && !Placement.IsGrabbed; // a moving panel would drag its own faders
            foreach (var s in _strips) UpdateStrip(s, connected, still, dim);

            int last = Mathf.Min(live.TrackOffset + live.width, live.TrackCount);
            SetText(_position, live.TrackCount > 0 ? $"Tracks {live.TrackOffset + 1}-{last} of {live.TrackCount}" : "");
        }

        void UpdateStrip(Strip s, bool connected, bool still, float dim)
        {
            var mix = live.Mixer[s.Slot];
            var track = s.Master ? default : live.Tracks[s.Slot];
            bool exists = s.Master || track.Exists;
            bool fader = exists && mix.HasFader;
            bool silent = mix.Mute || mix.MutedBySolo;
            Color color = s.Master ? Look.Edge : LiveClient.ToColor(track.Rgb);

            SetText(s.Name, s.Master ? "Master" : track.Name);
            s.Name.color = (exists ? Color.Lerp(color, Color.white, 0.25f) : Look.TextDim) * dim;
            s.Bar.enabled = exists;
            Look.SetColor(s.Bar, color * dim);

            Color column = color * (silent ? 0.35f : 1f); // a silent track's column goes dark
            UpdateSlider(s.Volume, fader, still, mix.Volume, column, dim);
            SetText(s.VolumeText, fader ? mix.VolumeText : exists && connected ? "No audio" : "");
            s.VolumeText.color = (fader ? Look.Text : Look.TextDim) * dim;
            if (s.Pan != null)
            {
                UpdateSlider(s.Pan, fader, still, mix.Pan, column, dim);
                SetText(s.PanText, fader ? mix.PanText : "");
                s.PanText.color = Look.TextDim * dim;
            }
            UpdateMeter(s, fader && connected, dim);

            if (s.Master) return;
            Toggle(s.Mute, connected, exists, mix.Mute, MuteYellow, dim);
            Toggle(s.Solo, connected, exists, mix.Solo, SoloBlue, dim);
            Toggle(s.Arm, connected, exists && track.Arm >= 0, track.Arm == 1, Look.Record, dim);
            Toggle(s.Stop, connected, exists, track.Stop == LiveClient.TrackStop.Playing, color * 0.55f, dim);
        }

        void UpdateSlider(Sender sender, bool usable, bool still, float value, Color color, float dim)
        {
            var slider = sender.Slider;
            slider.gameObject.SetActive(usable);
            slider.interactable = still;
            slider.pressDepth = pressDepth;
            slider.slowGain = slowGain;
            slider.color = color;
            slider.dim = dim;
            if (usable) slider.SetFromLive(value);
            sender.Update();
        }

        void UpdateMeter(Strip s, bool on, float dim)
        {
            float target = on ? Mathf.Clamp01(live.Meters[s.Slot]) : 0f;
            // Live reports about ten times a second: jump up at once, fall smoothly in between.
            s.Level = Mathf.Max(target, s.Level - MeterFallPerSecond * Time.unscaledDeltaTime);
            float length = s.Level * FaderLength;
            s.MeterBack.enabled = on;
            s.Meter.enabled = on && length > 0.0005f;
            if (!s.Meter.enabled) return;
            var p = s.Meter.transform.localPosition;
            s.Meter.transform.localPosition = new Vector3(p.x, p.y, s.MeterFootZ + length / 2f);
            s.Meter.transform.localScale = new Vector3(1f, 1f, length);
            Look.SetColor(s.Meter, (s.Level > MeterHot ? MuteYellow : MeterGreen) * dim);
        }

        static void Toggle(PanelButton b, bool connected, bool usable, bool on, Color lit, float dim)
        {
            b.Target.interactable = connected && usable;
            b.Target.showBody = usable;
            Color body = on ? lit : Look.ButtonBody;
            b.Target.baseColor = body * dim;
            b.Target.lit = on ? 0.7f : 0f;
            Color ink = (on ? Look.TextOn(lit) : Look.TextDim) * dim;
            if (b.Icon != null)
            {
                b.Icon.enabled = usable;
                b.SetIconColor(ink);
            }
            if (b.Text != null)
            {
                b.Text.enabled = usable;
                b.Text.color = ink;
            }
        }
    }
}
