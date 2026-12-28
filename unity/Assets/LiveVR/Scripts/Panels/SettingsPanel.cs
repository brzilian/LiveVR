using System;
using System.Collections.Generic;
using System.Globalization;
using LiveVR.Interaction;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// The settings, opened from the palm menu: pad size, pad velocity, panel opacity, the room,
    /// the pressing hand and the click sound, and which Mac it is connected to. Changes
    /// apply at once and are remembered, the same for both workspaces (see <see cref="AppSettings"/>).
    /// It works without Live, too.
    ///
    /// The panel opens where the menu was, over whatever is there: that part of the other panels
    /// ignores touches until this one closes or moves away. It has the usual move handle, but its
    /// place isn't remembered.
    /// </summary>
    public class SettingsPanel : GlassPanel
    {
        const float Mm = 0.001f;
        const float PanelWidth = 340f, PanelDepth = 280f, FirstRow = 40f, Pitch = 34f, Row = 24f; // mm
        const float ChoicesX = 120f, ChoicesWidth = 206f, ChoiceGap = 8f, SliderX = 126f, SliderWidth = 156f;
        const float LabelShare = 0.7f; // cap height of a font size, as on the design

        [Tooltip("Slider feel: share of the finger's movement that counts when it moves slowly.")]
        public float slowGain = 0.35f;

        /// <summary>The Mac on the last row, and whether everything on it answers.</summary>
        public Func<(string name, bool ok)> connection;
        /// <summary>Details was pressed: show the connection panel.</summary>
        public event Action ConnectionPressed;

        /// <summary>The cross was pressed.</summary>
        public event Action Closed;

        sealed class Choice
        {
            public PanelButton Button;
            public MeshRenderer Rim;
            public Func<bool> Chosen;
        }

        sealed class Setting
        {
            public TouchSlider Slider;
            public TextMeshPro Text;
            public Func<int> Value;
            public string Unit;
        }

        readonly List<Choice> _choices = new List<Choice>();
        readonly List<Setting> _sliders = new List<Setting>();
        PanelCover _cover;
        TextMeshPro _sound; // what became of the click, after its setting was touched
        bool _soundTouched;
        TextMeshPro _mac;
        MeshRenderer _macOk, _macWait;

        public override bool OnTop => true;

        void Start()
        {
            S = Workspace.For(workspace);
            Width = PanelWidth * Mm;
            Depth = PanelDepth * Mm;
            BuildFrame();
            Label("Settings", 14f, 9f, 200f, 20f, 9f);
            var close = Button("Close settings", PanelWidth - 14f - 30f, 9f, 30f, 22f, null, () => false, () => Closed?.Invoke());
            close.Button.WithIcon(ShapeMesh.CloseIcon(0.010f));

            string[] sizes = Array.ConvertAll(AppSettings.PadSizes, mm => mm.ToString(CultureInfo.InvariantCulture) + " mm");
            Choices(0, "Pad size", sizes, () => Array.IndexOf(AppSettings.PadSizes, AppSettings.PadSize), i => AppSettings.PadSize = AppSettings.PadSizes[i]);
            Slider(1, "Pad velocity", 1, 127, AppSettings.DefaultPadVelocity, "", () => AppSettings.PadVelocity, v => AppSettings.PadVelocity = v);
            Slider(2, "Panel opacity", AppSettings.MinOpacity, 100, AppSettings.DefaultOpacity, " %", () => AppSettings.Opacity, v => AppSettings.Opacity = v);
            Choices(3, "Room", new[] { "Clear", "Dimmed" }, () => AppSettings.RoomDimmed ? 1 : 0, i => AppSettings.RoomDimmed = i == 1);
            Choices(4, "I press with", new[] { "Left hand", "Right hand" }, () => AppSettings.PressWithLeft ? 0 : 1, i => AppSettings.PressWithLeft = i == 0);
            Choices(5, "Click sound", new[] { "Off", "Soft", "Loud" }, () => (int)AppSettings.Click, i =>
            {
                AppSettings.Click = (ClickLevel)i;
                _soundTouched = true;
                ClickSound.ReadVolume();
            });
            _sound = Label("", 80f, 9f, 206f, 20f, 5.8f, TextAlignmentOptions.Right);
            _sound.color = Look.TextDim;

            Label("Connection", 14f, RowY(6), 100f, Row, 7.6f);
            var icon = At(ChoicesX, RowY(6), 14f, Row, GlassTop);
            _macOk = Look.Shape(transform, "Connected", ShapeMesh.CheckIcon(0.014f), ConnectionPanel.Green);
            _macWait = Look.Shape(transform, "Not connected", ShapeMesh.WaitIcon(0.014f), LostAmber);
            _macOk.transform.localPosition = _macWait.transform.localPosition = icon + new Vector3(0, 0.0004f, 0);
            _mac = Label("", 140f, RowY(6), 110f, Row, 7.6f);
            Button("Connection details", 257f, RowY(6), 69f, Row, "Details", () => false, () => ConnectionPressed?.Invoke());

            Targets = _choices.ConvertAll(c => c.Button.Target).ToArray();
            _cover = new PanelCover(this);
            AddPlacement("Settings", remembered: false);
        }

        // Places and sizes are in mm from the panel's far left corner, as in the design.
        Vector3 At(float x, float y, float w, float h, float height = 0f) =>
            new Vector3((x + w / 2f) * Mm - Width / 2f, height, Depth / 2f - (y + h / 2f) * Mm);

        TextMeshPro Label(string words, float x, float y, float w, float h, float size, TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            var t = Look.Label(transform, words, At(x, y, w, h, GlassTop), new Vector2(w * Mm, h * Mm), size * LabelShare * Mm, align, Look.Text);
            t.text = words;
            return t;
        }

        static float RowY(int row) => FirstRow + row * Pitch;

        Choice Button(string name, float x, float y, float w, float h, string label, Func<bool> chosen, Action press)
        {
            var b = PanelButton.Create(transform, name, At(x, y, w, h), new Vector2(w * Mm, h * Mm));
            if (label != null)
            {
                b.WithLabel(7.4f * LabelShare * Mm);
                b.Text.text = label;
            }
            b.Target.hoverTint = false; // the rim shows it
            b.Clicked += press;
            var c = new Choice { Button = b, Chosen = chosen, Rim = Look.Shape(b.Target.Face, "Hover rim", ShapeMesh.Frame(w * Mm, h * Mm, 0.0008f), Look.Cyan, 0.0006f) };
            _choices.Add(c);
            return c;
        }

        void Choices(int row, string name, string[] words, Func<int> chosen, Action<int> choose)
        {
            Label(name, 14f, RowY(row), 100f, Row, 7.6f);
            float w = (ChoicesWidth - ChoiceGap * (words.Length - 1)) / words.Length;
            for (int i = 0; i < words.Length; i++)
            {
                int n = i;
                Button(name + ": " + words[i], ChoicesX + i * (w + ChoiceGap), RowY(row), w, Row, words[i], () => chosen() == n, () =>
                {
                    choose(n);
                    AppSettings.Save();
                });
            }
        }

        void Slider(int row, string name, int min, int max, int normal, string unit, Func<int> value, Action<int> change)
        {
            Label(name, 14f, RowY(row), 100f, Row, 7.6f);
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = At(SliderX, RowY(row), SliderWidth, Row);
            var slider = go.AddComponent<TouchSlider>();
            slider.size = new Vector2(SliderWidth * Mm, Row * Mm);
            slider.horizontal = true;
            slider.min = slider.fillFrom = min;
            slider.max = max;
            slider.detent = normal;
            slider.detentWidth = 0.02f;
            slider.color = Look.Text * 0.8f;
            slider.SetFromLive(value());
            slider.Changed += v => change((int)(v + 0.5f));
            slider.Released += AppSettings.Save;
            var text = Label(name + " value", 290f, RowY(row), 36f, Row, 8f, TextAlignmentOptions.Right);
            _sliders.Add(new Setting { Slider = slider, Text = text, Value = value, Unit = unit });
        }

        void Update()
        {
            if (Placement == null) return;
            UpdateChrome(true);
            _cover.Update(Still, dim: false);
            string sound = _soundTouched ? ClickSound.Report() : "";
            if (sound.Length == 0) _soundTouched = false;
            SetText(_sound, sound);
            var mac = connection != null ? connection() : ("", false);
            SetText(_mac, mac.Item1);
            _macOk.enabled = mac.Item2;
            _macWait.enabled = !mac.Item2;
            foreach (var c in _choices)
            {
                var target = c.Button.Target;
                bool on = c.Chosen();
                target.interactable = Still;
                target.baseColor = on ? Look.Cyan : Look.ButtonBody;
                target.lit = 0.7f; // draws the color as it is
                Color ink = on ? Look.TextOn(Look.Cyan) : Look.Text;
                if (c.Button.Text != null) c.Button.Text.color = ink;
                c.Button.SetIconColor(ink);
                c.Rim.enabled = target.IsHovered || target.IsPressed;
            }
            foreach (var s in _sliders)
            {
                s.Slider.interactable = Still;
                s.Slider.pressDepth = pressDepth;
                s.Slider.slowGain = slowGain;
                s.Slider.SetFromLive(s.Value());
                SetText(s.Text, s.Value().ToString(CultureInfo.InvariantCulture) + s.Unit);
            }
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _cover?.Clear();
            AppSettings.Save(); // closed with a finger still on a slider
        }
    }
}
