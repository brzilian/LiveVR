using LiveVR.Interaction;
using LiveVR.Net;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// The macros of the rack selected in Live, eight dials in a row (spec WSP-5; the full
    /// device panel, with parameter banks and the device chain, is Phase 2).
    ///
    ///   Macros · Perform                                       Live 120.0 BPM
    ///   Bass  Wobble Rack
    ///   Cutoff   Reso     Drive    ...                                  names
    ///   1.2 kHz  35 %     64       ...                                  values, Live's own text
    ///   (dial)   (dial)   (dial)   ...
    ///   [&lt;] [&gt;]  Rack         how to use the dials          [1-8] [9-16]
    ///                        (=== move handle ===)
    ///
    /// Press down on a dial with one finger and drag up or down. Names and values stand above
    /// the dials, where the hand doesn't cover them. The arrows select the rack before or after
    /// this one in the set, in Live too, so there is no need to go back to the Mac.
    /// </summary>
    public class MacrosPanel : GlassPanel
    {
        [Tooltip("Share of the finger's movement that counts when it moves slowly.")]
        public float slowGain = 0.35f;

        const int Dials = 8;
        const float DialGap = 0.014f;       // between dials, as between the mixer's strips
        const float ButtonGap = 0.010f;     // between buttons, as on the mixer
        const float RackRow = 0.012f, TextRow = 0.009f, RowGap = 0.004f, FooterGap = 0.014f;
        const float DragTravel = 0.100f;    // finger travel for the full range on a fast stroke
        const float PageButtonW = 0.030f;

        const string LearnedKey = "LiveVR.Dial.Learned";

        sealed class Dial
        {
            public TextMeshPro Name, Value;
            public SliderSender Sender;
        }

        Dial[] _dials;
        PanelButton _previous, _next;
        readonly PanelButton[] _pages = new PanelButton[2];
        TextMeshPro _rackName, _rackLabel, _hint;
        int _page, _shownRack = -1;
        bool _learned;

        void Start()
        {
            S = Workspace.For(workspace);
            float dial = workspace == WorkspaceKind.Perform ? 0.048f : 0.040f; // spec
            float pitch = dial + DialGap;
            Width = Dials * pitch - DialGap + 2 * Pad;
            Depth = TopPad + TitleRow + TitleGap + RackRow + RowGap + 2 * TextRow + RowGap + dial + FooterGap + S.Button + BottomPad;
            float left = -Width / 2f + Pad;
            float z = BuildChrome("Macros", left, Depth / 2f - TopPad);
            _learned = PlayerPrefs.GetString(LearnedKey, "") == "1";

            _rackName = Look.Label(transform, "Rack name", new Vector3(0, GlassTop, z - RackRow / 2f),
                new Vector2(Width - 2 * Pad, RackRow), S.LabelCap, TextAlignmentOptions.Left, Look.Text);
            z -= RackRow + RowGap;

            _dials = new Dial[Dials];
            for (int i = 0; i < Dials; i++) _dials[i] = BuildDial(i, left + dial / 2f + i * pitch, z, dial);

            float footer = -Depth / 2f + BottomPad + S.Button / 2f;
            _previous = Button("Previous rack", left + NavButtonW / 2f, footer, NavButtonW).WithIcon(ShapeMesh.Triangle(0.006f, new Vector2(-1, 0)));
            _previous.Clicked += () => live.MoveRack(-1);
            float nextX = left + NavButtonW * 1.5f + ButtonGap;
            _next = Button("Next rack", nextX, footer, NavButtonW).WithIcon(ShapeMesh.Triangle(0.006f, new Vector2(1, 0)));
            _next.Clicked += () => live.MoveRack(1);
            _rackLabel = Look.Label(transform, "Rack arrows label", new Vector3(nextX + NavButtonW / 2f + 0.006f + 0.02f, GlassTop, footer),
                new Vector2(0.04f, S.Button), S.LabelCap * 0.8f, TextAlignmentOptions.Left, Look.TextDim);
            _rackLabel.text = "Rack";
            _hint = Look.Label(transform, "Hint", new Vector3(0, GlassTop, footer), new Vector2(0.24f, S.Button),
                S.LabelCap * 0.8f, TextAlignmentOptions.Center, Look.Text);

            for (int p = 0; p < 2; p++)
            {
                int page = p;
                float x = Width / 2f - Pad - PageButtonW / 2f - (1 - p) * (PageButtonW + ButtonGap);
                _pages[p] = Button("Macros page " + (p + 1), x, footer, PageButtonW).WithLabel(S.LabelCap * 0.8f);
                _pages[p].Text.text = p == 0 ? "1-8" : "9-16";
                _pages[p].Clicked += () => ShowPage(page);
            }
            Targets = new[] { _previous.Target, _next.Target, _pages[0].Target, _pages[1].Target };
            AddPlacement("Macros");
        }

        Dial BuildDial(int slot, float x, float z, float dial)
        {
            var d = new Dial();
            var box = new Vector2(dial + DialGap - 0.004f, TextRow);
            d.Name = Look.Label(transform, $"Macro {slot} name", new Vector3(x, GlassTop, z - TextRow / 2f), box,
                S.LabelCap * 0.8f, TextAlignmentOptions.Center, Look.Text);
            d.Value = Look.Label(transform, $"Macro {slot} value", new Vector3(x, GlassTop, z - TextRow * 1.5f), box,
                S.LabelCap * 0.8f, TextAlignmentOptions.Center, Look.TextDim);

            var go = new GameObject($"Macro {slot} dial");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(x, 0, z - 2 * TextRow - RowGap - dial / 2f);
            var touch = go.AddComponent<TouchDial>();
            touch.size = new Vector2(dial, dial);
            touch.dragTravel = DragTravel;
            touch.Changed += v => Learned();
            d.Sender = new SliderSender(touch, () => live.Rack.Id, (rack, v) => live.SetMacro(rack, _page * Dials + slot, v));
            return d;
        }

        PanelButton Button(string name, float x, float z, float width) =>
            PanelButton.Create(transform, name, new Vector3(x, 0, z), new Vector2(width, S.Button),
                Mathf.Max(0.002f, (0.022f - S.Button) / 2f)); // spec: at least 22 mm of touch area

        /// <summary>They have turned a dial, so the words are no longer needed.</summary>
        void Learned()
        {
            if (_learned) return;
            _learned = true;
            PlayerPrefs.SetString(LearnedKey, "1");
            PlayerPrefs.Save();
        }

        void ShowPage(int page)
        {
            if (page == _page) return;
            LetGo(); // before the dials stand for other macros
            _page = page;
        }

        void LetGo()
        {
            foreach (var d in _dials) d.Sender.Cancel();
        }

        void Update()
        {
            if (_dials == null || live == null) return;
            bool connected = live.Connected;
            float dim = UpdateChrome(connected);
            var rack = live.Rack;
            if (rack.Id != _shownRack)
            {
                LetGo();
                _shownRack = rack.Id;
                _page = 0;
            }
            if (rack.MacroCount <= Dials) ShowPage(0);

            Color color = LiveClient.ToColor(rack.Rgb);
            SetText(_rackName, rack.Exists ? $"<color=#9AA0A8><noparse>{rack.Track}</noparse></color>  <noparse>{rack.Name}</noparse>" +
                (rack.On ? "" : "  <color=#9AA0A8>(off)</color>") : connected ? "No rack on this track" : "");
            _rackName.color = Color.Lerp(color, Color.white, 0.25f) * dim;

            bool still = connected && !Placement.IsGrabbed; // a moving panel would turn its own dials
            float dialDim = rack.On ? dim : dim * 0.4f;     // spec: an off device dims its dials
            for (int i = 0; i < Dials; i++) UpdateDial(_dials[i], _page * Dials + i, still, color, dialDim);

            SetText(_hint, !rack.Exists ? (connected ? "Select a rack in Live, or use the arrows" : "")
                : _learned ? "" : "Press a dial with one finger, then drag up or down");
            _hint.color = Look.Text * dim;
            _rackLabel.color = Look.TextDim * dim;
            UpdateButton(_previous, connected, true, false, dim);
            UpdateButton(_next, connected, true, false, dim);
            for (int p = 0; p < 2; p++) UpdateButton(_pages[p], connected, rack.MacroCount > Dials, _page == p, dim);
        }

        void UpdateDial(Dial d, int macro, bool still, Color color, float dim)
        {
            var info = live.Macros[macro];
            bool exists = macro < live.Rack.MacroCount && info.Name != null; // null: not reported yet
            var touch = d.Sender.Slider;
            touch.gameObject.SetActive(exists);
            touch.interactable = still && info.Enabled;
            touch.pressDepth = pressDepth;
            touch.slowGain = slowGain;
            touch.color = color;
            // Unmapped: it can be turned, as in Live, but moves nothing. Not enabled: another rack holds it.
            if (!info.Mapped || !info.Enabled) dim *= 0.5f;
            touch.dim = dim;
            if (exists) touch.SetFromLive(info.Value);
            d.Sender.Update();
            SetText(d.Name, exists ? info.Name : "");
            d.Name.color = Look.Text * dim;
            SetText(d.Value, exists ? info.Text : "");
            d.Value.color = Look.TextDim * dim;
        }

        static void UpdateButton(PanelButton b, bool connected, bool shown, bool selected, float dim)
        {
            b.Target.interactable = connected && shown;
            b.Target.showBody = shown;
            b.Target.baseColor = (selected ? Look.Cyan : Look.ButtonBody) * dim; // cyan: the app's own selection
            b.Target.lit = selected ? 0.7f : 0f;
            Color ink = (selected ? Look.TextOn(Look.Cyan) : Look.Text) * dim;
            b.SetIconColor(ink);
            if (b.Text == null) return;
            b.Text.enabled = shown;
            b.Text.color = ink;
        }
    }
}
