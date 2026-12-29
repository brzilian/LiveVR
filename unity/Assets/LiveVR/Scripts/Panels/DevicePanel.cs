using LiveVR.Input;
using LiveVR.Interaction;
using LiveVR.Net;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// Every control of the device selected in Live, eight at a time. For Produce, in the place of
    /// the macros panel; a rack's macros are its first set.
    ///
    ///   Device  Produce                                              Live 120.0 BPM
    ///   [&lt;] Bass       [&gt;] | [Wobble Rack] [EQ Eight] [Auto Filter] ...    the track's devices
    ///       Track 2 of 4        Rack                    Off
    ///   Frequency  Resonance  Type       Slope     ...                      names
    ///   1.2 kHz    35 %       Low-pass   24 dB     ...                      values, Live's own text
    ///   (dial)     (dial)     [1 of 5]   [ O]      ...
    ///   [Filter] [Envelope] [LFO] [Sidechain] [More]                 [On]
    ///                        (=== move handle ===)
    ///
    /// A range is a dial, worked as on the macros panel; two quick taps put it back to its default.
    /// Two choices are a switch. More are a list, which takes the dials' place until Done.
    /// Pressing the selected rack once more goes inside it: the arrows then go through its chains.
    /// </summary>
    public class DevicePanel : GlassPanel
    {
        [Tooltip("Share of the finger's movement that counts when it moves slowly.")]
        public float slowGain = 0.35f;

        // Places and sizes in mm from the panel's far left corner, as in the design.
        const float Mm = 0.001f, LabelShare = 0.7f; // cap height of a font size, as on the design
        const float PanelW = 502f, PanelH = 155f, DialSize = 40f;
        const int ChipCount = 5, TabCount = 5;
        const float DragTravel = 0.100f;            // as on the macros panel
        const float NearPanel = 0.10f, ListAwaySeconds = 10f;

        static readonly Color Dark = new Color(0.05f, 0.05f, 0.06f);

        sealed class ChipView
        {
            public PanelButton Button;
            public TextMeshPro Sub;
            public MeshRenderer Back, Into;
            public int Device; // -1: back to the rack
        }

        sealed class Cell
        {
            public TextMeshPro Name, Value, Number;
            public TouchDial Dial;
            public SliderSender Sender;
            public PanelButton Switch, List;
            public MeshRenderer Track, TrackRim, Knob, SwitchRim, SwitchLock, ListRim, ListLock;
            public int Param;
            public readonly QuickTaps Taps = new QuickTaps();
        }

        readonly ChipView[] _chips = new ChipView[ChipCount];
        readonly PanelButton[] _tabs = new PanelButton[TabCount];
        readonly PanelButton[] _options = new PanelButton[DeviceModel.ChoicesPerPage];
        Cell[] _cells;
        PanelButton _previous, _next, _chipsBack, _chipsOn, _tabBack, _tabOn, _power, _done, _more;
        TextMeshPro _where, _count, _listTitle, _message, _advice;
        int _firstChip, _firstTab;
        float _handAt, _knownAt;
        (int, int) _view;
        (int, int) _row;

        void Start()
        {
            S = Workspace.For(workspace);
            Width = PanelW * Mm;
            Depth = PanelH * Mm;
            BuildChrome("Device", -Width / 2f + Pad, Depth / 2f - TopPad);
            BuildRow();
            _cells = new Cell[DeviceModel.PerSet];
            for (int i = 0; i < _cells.Length; i++) _cells[i] = BuildCell(i, 14f + i * 62f);
            BuildList();
            BuildFooter();
            _message = Text("Message", 60f, 60f, 382f, 14f, 8.4f, TextAlignmentOptions.Center, Look.Text);
            _advice = Text("Advice", 90f, 78f, 322f, 30f, 6.8f, TextAlignmentOptions.Top, Look.TextDim);
            _advice.textWrappingMode = TextWrappingModes.Normal;
            Targets = GetComponentsInChildren<PokeTarget>(true);
            AddPlacement("Device");
            _knownAt = Time.unscaledTime;
            live.ShowDevice(true);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (_cells != null) live.ShowDevice(true); // back from the dock
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            if (_cells == null || live == null) return;
            LetGo();
            live.Device.CloseList();
            live.ShowDevice(false);
        }

        // -- Building --------------------------------------------------------

        Vector3 At(float x, float y, float w, float h, float height = 0f) =>
            new Vector3(-Width / 2f + (x + w / 2f) * Mm, height, Depth / 2f - (y + h / 2f) * Mm);

        TextMeshPro Text(string name, float x, float y, float w, float h, float size, TextAlignmentOptions align, Color color) =>
            Look.Label(transform, name, At(x, y, w, h, GlassTop), new Vector2(w * Mm, h * Mm), size * LabelShare * Mm, align, color);

        PanelButton Key(string name, float x, float y, float w, float h, float margin = 0.002f) =>
            PanelButton.Create(transform, name, At(x, y, w, h), new Vector2(w * Mm, h * Mm), margin);

        PanelButton Arrow(string name, float x, float y, float w, int way, System.Action press)
        {
            var b = Key(name, x, y, w, 18f).WithIcon(ShapeMesh.Triangle(0.006f, new Vector2(way, 0)));
            b.Clicked += press;
            return b;
        }

        PanelButton Words(string name, float x, float y, float w, float h, float size, System.Action press)
        {
            var b = Key(name, x, y, w, h).WithLabel(size * LabelShare * Mm);
            b.Clicked += press;
            return b;
        }

        void BuildRow()
        {
            _previous = Arrow("Previous track", 14f, 27f, 26f, -1, () => live.Device.Step(-1));
            _next = Arrow("Next track", 100f, 27f, 26f, 1, () => live.Device.Step(1));
            _where = Text("Track", 41f, 26f, 58f, 11f, 7.4f, TextAlignmentOptions.Center, Look.Text);
            _count = Text("Track number", 41f, 36f, 58f, 9f, 5.8f, TextAlignmentOptions.Center, Look.TextDim);
            Look.Shape(transform, "Line", ShapeMesh.Box(0.8f * Mm, 18f * Mm), Look.Outline).transform.localPosition =
                At(130f, 27f, 0.8f, 18f, GlassTop + 0.0004f);
            for (int i = 0; i < ChipCount; i++)
            {
                var c = _chips[i] = new ChipView();
                c.Button = Key("Device " + (i + 1), 134f + i * 72f, 27f, 66f, 18f);
                c.Button.WithLabel(6.8f * LabelShare * Mm);
                var face = c.Button.Target.Face;
                c.Sub = Look.Label(face, "Kind", new Vector3(0, 0, -4.2f * Mm), new Vector2(62f * Mm, 7f * Mm), 5.6f * LabelShare * Mm,
                    TextAlignmentOptions.Center, Look.Text);
                c.Back = Look.Shape(face, "Back", ShapeMesh.Triangle(0.0045f, new Vector2(-1, 0)), Look.Text);
                c.Back.transform.localPosition += new Vector3(-28.5f * Mm, 0, 0);
                c.Into = Look.Shape(face, "Go inside", ShapeMesh.Triangle(0.0035f, new Vector2(1, 0)), Look.Text);
                c.Into.transform.localPosition += new Vector3(24f * Mm, 0, -4.2f * Mm);
                c.Button.Clicked += () =>
                {
                    LetGo();
                    live.Device.Select(c.Device); // -1 goes back to the rack
                };
            }
            // In the last button's place, when there are more devices than fit.
            _chipsBack = Arrow("Earlier devices", 422f, 27f, 30f, -1, () => _firstChip--);
            _chipsOn = Arrow("Later devices", 458f, 27f, 30f, 1, () => _firstChip++);
        }

        Cell BuildCell(int slot, float x)
        {
            var c = new Cell();
            c.Name = Text($"Control {slot} name", x - 10f, 53f, 60f, 9f, 6.8f, TextAlignmentOptions.Center, Look.Text);
            c.Value = Text($"Control {slot} value", x - 10f, 62f, 60f, 9f, 6.6f, TextAlignmentOptions.Center, Look.TextDim);

            var go = new GameObject($"Control {slot} dial");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = At(x, 75f, DialSize, DialSize);
            c.Dial = go.AddComponent<TouchDial>();
            c.Dial.size = new Vector2(DialSize * Mm, DialSize * Mm);
            c.Dial.dragTravel = DragTravel;
            c.Dial.Grabbed += () =>
            {
                c.Param = live.Device.At(slot).Param; // stays this one until let go
                c.Taps.Press(Time.unscaledTime);
            };
            c.Sender = new SliderSender(c.Dial, () => live.Device.Id, (device, v) => live.Device.Turn(device, c.Param, v));
            c.Dial.Released += () =>
            {
                if (!c.Taps.Release(Time.unscaledTime, c.Dial.Dragged) || !c.Dial.interactable) return;
                c.Sender.Cancel(); // so that the dial follows Live again at once
                live.Device.ToDefault(c.Param);
                ClickSound.Play();
            };

            float edge = DialSize * Mm;
            c.Switch = Key($"Control {slot} switch", x, 75f, DialSize, DialSize, 0.003f);
            c.Switch.Clicked += () => live.Device.Flip(slot);
            var face = c.Switch.Target.Face;
            c.TrackRim = Look.Shape(face, "Switch rim", ShapeMesh.Pill(30f * Mm, 18f * Mm), Look.Outline, 0.0002f);
            c.Track = Look.Shape(face, "Switch", ShapeMesh.Pill(28.4f * Mm, 16.4f * Mm), Dark, 0.0005f);
            c.Knob = Look.Shape(face, "Knob", ShapeMesh.Disc(6.5f * Mm), Look.Text, 0.0009f);
            c.SwitchRim = Look.Shape(face, "Hover rim", ShapeMesh.Frame(edge, edge, 1.2f * Mm), Look.Cyan, 0.0006f);
            c.SwitchLock = LockMark(face);

            c.List = Key($"Control {slot} list", x, 75f, DialSize, DialSize, 0.003f);
            c.List.WithIcon(ShapeMesh.ListIcon(17f * Mm), new Vector3(0, 0, 5f * Mm));
            c.List.Clicked += () =>
            {
                LetGo();
                _handAt = Time.unscaledTime;
                live.Device.OpenList(slot);
            };
            face = c.List.Target.Face;
            c.Number = Look.Label(face, "Which one", new Vector3(0, 0, -9.5f * Mm), new Vector2(36f * Mm, 8f * Mm), 6.6f * LabelShare * Mm,
                TextAlignmentOptions.Center, Look.Text);
            c.ListRim = Look.Shape(face, "Rim", ShapeMesh.Frame(edge, edge, 1.2f * Mm), Look.Outline, 0.0006f);
            c.ListLock = LockMark(face);
            return c;
        }

        static MeshRenderer LockMark(Transform face)
        {
            var r = Look.Shape(face, "Lock", ShapeMesh.LockIcon(8f * Mm), Look.Text, 0.0008f);
            r.transform.localPosition += new Vector3(13f * Mm, 0, 13f * Mm);
            return r;
        }

        void BuildList()
        {
            _listTitle = Text("List title", 14f, 50f, 300f, 11f, 7.4f, TextAlignmentOptions.Left, Look.Text);
            for (int i = 0; i < _options.Length; i++)
            {
                int option = i;
                _options[i] = Words("Choice " + (i + 1), 14f + i % 7 * 60f, 63f + i / 7 * 28f, 54f, 24f, 6.8f,
                    () => live.Device.Choose(live.Device.ListPage * DeviceModel.ChoicesPerPage + option));
            }
            _done = Words("Done", 434f, 63f, 54f, 24f, 7f, () => live.Device.CloseList());
            _done.Text.text = "Done";
            _more = Words("More choices", 434f, 91f, 54f, 24f, 7f, () => live.Device.NextPage());
            _more.Text.text = "More";
        }

        void BuildFooter()
        {
            _tabBack = Arrow("Previous controls", 14f, 127f, 26f, -1, () => ShowSet(live.Device.Set - 1));
            _tabOn = Arrow("Next controls", 386f, 127f, 26f, 1, () => ShowSet(live.Device.Set + 1));
            for (int i = 0; i < TabCount; i++)
            {
                int tab = i;
                _tabs[i] = Words("Controls " + (i + 1), 14f + i * 68f, 127f, 62f, 18f, 6.8f, () => ShowSet(_firstTab + tab));
            }
            _power = Key("On", 424f, 127f, 64f, 18f).WithIcon(ShapeMesh.PowerIcon(10f * Mm), new Vector3(-13f * Mm, 0, 0));
            _power.WithLabel(7f * LabelShare * Mm, new Vector3(7f * Mm, 0, 0));
            _power.Clicked += () => live.Device.SetOn(!live.Device.On);
        }

        void ShowSet(int set)
        {
            LetGo(); // before the dials stand for other controls
            live.Device.ShowSet(set);
        }

        void LetGo()
        {
            foreach (var c in _cells) c.Sender.Cancel();
        }

        // -- Every frame -----------------------------------------------------

        void Update()
        {
            if (_cells == null || live == null) return;
            var device = live.Device;
            float now = Time.unscaledTime;
            bool connected = live.Connected, known = live.DeviceKnown;
            float dim = UpdateChrome(connected);
            bool usable = connected && known && Still;
            if (known || !connected) _knownAt = now;

            var view = (device.Id, device.Set);
            if (!view.Equals(_view))
            {
                _view = view;
                LetGo();
            }
            if (device.ListSlot >= 0)
            {
                if (HandNear()) _handAt = now;
                else if (now - _handAt > ListAwaySeconds) device.CloseList();
            }

            Color color = LiveClient.ToColor(device.Rgb);
            UpdateRow(device, usable, color, dim);
            bool list = device.ListSlot >= 0;
            UpdateList(device, list, usable, color, dim);
            float controlDim = device.Active ? dim : dim * 0.4f; // off: dimmed, but it still works
            for (int i = 0; i < _cells.Length; i++) UpdateCell(_cells[i], list ? default : device.At(i), usable, color, controlDim);
            UpdateFooter(device, usable, color, dim);
            UpdateMessage(device, connected, known, now, dim);
        }

        bool HandNear()
        {
            foreach (var tip in Fingertips.Current) if (DistanceTo(tip.Position) < NearPanel) return true;
            return false;
        }

        void UpdateRow(DeviceModel device, bool usable, Color color, float dim)
        {
            Paint(_previous, usable, device.Count > 1, dim);
            Paint(_next, usable, device.Count > 1, dim);
            SetText(_where, Plain(device.RowName));
            _where.color = Color.Lerp(color, Color.white, 0.25f) * dim;
            SetText(_count, device.Count == 0 ? "" : $"{(device.Row == DeviceRow.Track ? "Track" : device.Row == DeviceRow.Drum ? "Drum" : "Chain")} {device.Number} of {device.Count}");
            _count.color = Look.TextDim * dim;

            // Inside a rack the first button goes back, wherever the others have scrolled to.
            int back = device.Inside ? 1 : 0, all = device.Chips.Length;
            bool scroll = all + back > ChipCount;
            int room = (scroll ? ChipCount - 1 : ChipCount) - back;
            var row = (device.RowId, device.Selected);
            if (!row.Equals(_row))
            {
                if (row.RowId != _row.Item1) _firstChip = 0;
                _row = row;
                if (device.Selected >= 0) _firstChip = Mathf.Clamp(_firstChip, device.Selected - room + 1, device.Selected);
            }
            _firstChip = Mathf.Clamp(_firstChip, 0, Mathf.Max(0, all - room));
            for (int i = 0; i < ChipCount; i++)
            {
                var c = _chips[i];
                bool isBack = i < back;
                int at = _firstChip + i - back;
                bool shown = isBack || i - back < room && at < all && device.Chips[at].Name != null;
                Show(c.Button, shown);
                if (!shown) continue;
                c.Device = isBack ? -1 : at;
                bool on = !isBack && at == device.Selected;
                Paint(c.Button, usable, true, dim, on);
                var info = isBack ? default : device.Chips[at];
                bool opens = on && info.Kind == DeviceKind.Rack;
                string sub = isBack ? "Back to rack" : !info.On ? "Off" : opens ? "Open rack"
                    : info.Kind == DeviceKind.Rack || info.Kind == DeviceKind.EmptyRack ? "Rack" : info.Kind == DeviceKind.PlugIn ? "Plug-in" : "";
                SetText(c.Button.Text, Plain(isBack ? device.Rack : info.Name));
                SetText(c.Sub, sub);
                Color ink = c.Button.Text.color;
                c.Sub.color = ink;
                c.Button.Text.rectTransform.localPosition = new Vector3(isBack ? 2.5f * Mm : 0f, 0.0008f, sub == "" ? 0f : 3.4f * Mm);
                c.Button.Text.rectTransform.sizeDelta = new Vector2((isBack ? 53f : 62f) * Mm, c.Button.Text.rectTransform.sizeDelta.y);
                c.Back.enabled = isBack;
                c.Into.enabled = opens;
                Look.SetColor(c.Back, ink);
                Look.SetColor(c.Into, ink);
            }
            Show(_chipsBack, scroll);
            Show(_chipsOn, scroll);
            Paint(_chipsBack, usable, _firstChip > 0, dim);
            Paint(_chipsOn, usable, _firstChip < all - room, dim);
        }

        void UpdateCell(Cell c, DeviceModel.Control info, bool usable, Color color, float dim)
        {
            bool dial = info.Kind == ControlKind.Range, flips = info.Kind == ControlKind.Switch, opens = info.Kind == ControlKind.List;
            if (c.Dial.gameObject.activeSelf != dial) c.Dial.gameObject.SetActive(dial);
            Show(c.Switch, flips);
            Show(c.List, opens);
            if (info.Locked || info.NoEffect) dim *= 0.5f;
            bool free = usable && !info.Locked;

            c.Dial.interactable = free;
            c.Dial.locked = info.Locked;
            c.Dial.pressDepth = pressDepth;
            c.Dial.slowGain = slowGain;
            c.Dial.color = color;
            c.Dial.dim = dim;
            if (dial) c.Dial.SetFromLive(info.Value);
            c.Sender.Update();

            SetText(c.Name, info.Name == null ? "" : (info.Automated ? "<color=#FF5A4D>\u2022</color> " : "") + Plain(info.Name));
            c.Name.color = Look.Text * dim;
            SetText(c.Value, Plain(info.Text));
            c.Value.color = (dial && c.Dial.IsHeld ? Look.Cyan : Look.TextDim * 1.2f) * dim;

            if (flips)
            {
                bool on = info.Value > 0.5f;
                Tile(c.Switch, free, Look.ButtonBody * 0.8f, dim);
                c.SwitchRim.enabled = c.Switch.Target.IsHovered || c.Switch.Target.IsPressed;
                Look.SetColor(c.SwitchRim, Look.Cyan * dim);
                Look.SetColor(c.TrackRim, Look.Outline * dim);
                Look.SetColor(c.Track, on ? color * dim : Dark);
                Look.SetColor(c.Knob, Color.white * dim);
                c.Knob.transform.localPosition = new Vector3((on ? 6f : -6f) * Mm, c.Knob.transform.localPosition.y, 0);
                c.SwitchLock.enabled = info.Locked;
                Look.SetColor(c.SwitchLock, Look.Text * dim);
            }
            if (opens)
            {
                bool near = c.List.Target.IsHovered || c.List.Target.IsPressed;
                Tile(c.List, free, Look.ButtonBody, dim);
                Look.SetColor(c.ListRim, (near ? Look.Cyan : Look.Outline) * dim);
                c.List.SetIconColor(Look.Text * dim);
                SetText(c.Number, $"{(int)info.Value + 1} of {info.Choices}");
                c.Number.color = Look.Text * dim;
                c.ListLock.enabled = info.Locked;
                Look.SetColor(c.ListLock, Look.Text * dim);
            }
        }

        void UpdateList(DeviceModel device, bool open, bool usable, Color color, float dim)
        {
            var info = open ? device.At(device.ListSlot) : default;
            SetText(_listTitle, open ? $"{Plain(info.Name)}  <color=#9AA0A8>{Plain(device.Name)}</color>" : "");
            _listTitle.color = Look.Text * dim;
            for (int i = 0; i < _options.Length; i++)
            {
                int choice = device.ListPage * DeviceModel.ChoicesPerPage + i;
                string name = open ? device.Choice(choice) : null;
                Show(_options[i], name != null);
                if (name == null) continue;
                Paint(_options[i], usable && !info.Locked, true, dim, choice == (int)info.Value, color);
                SetText(_options[i].Text, Plain(name));
            }
            Show(_done, open);
            Show(_more, open && device.ListPages > 1);
            Paint(_done, usable, true, dim);
            Paint(_more, usable, true, dim);
        }

        void UpdateFooter(DeviceModel device, bool usable, Color color, float dim)
        {
            int sets = device.Sets.Length;
            bool scroll = sets > TabCount;
            _firstTab = scroll ? Mathf.Clamp(device.Set - TabCount / 2, 0, sets - TabCount) : 0;
            Show(_tabBack, scroll);
            Show(_tabOn, scroll);
            Paint(_tabBack, usable, device.Set > 0, dim);
            Paint(_tabOn, usable, device.Set < sets - 1, dim);
            for (int i = 0; i < TabCount; i++)
            {
                int set = _firstTab + i;
                Show(_tabs[i], set < sets);
                if (set >= sets) continue;
                _tabs[i].transform.localPosition = At((scroll ? 46f : 14f) + i * 68f, 127f, 62f, 18f);
                Paint(_tabs[i], usable, true, dim, set == device.Set);
                SetText(_tabs[i].Text, Plain(device.Sets[set]));
            }
            Show(_power, device.HasSwitch);
            Paint(_power, usable, true, dim, device.On, color);
            SetText(_power.Text, device.On ? "On" : "Off");
        }

        void UpdateMessage(DeviceModel device, bool connected, bool known, float now, float dim)
        {
            string message = "", advice = "";
            Color color = Look.Text;
            if (!connected) { }
            else if (now - _knownAt > 4f)
            {
                message = "Update the LiveVR script in Live";
                color = LostAmber;
            }
            else if (!known || device.RowId == 0) { }
            else if (device.Chips.Length == 0)
            {
                message = device.Inside ? "No devices in this chain" : "No devices on this track";
                advice = $"Use the arrows on the left to go to another {(device.Inside ? "chain" : "track")}.";
            }
            else if (device.Id != 0 && device.Name != "" && device.Sets.Length == 0)
            {
                bool plugIn = device.Kind == DeviceKind.PlugIn;
                message = plugIn ? "Live has no controls for this plug-in yet" : "This device has no controls";
                if (plugIn) advice = "On the Mac, press Configure on the plug-in in Live, then move the controls you want. They appear here.";
            }
            SetText(_message, message);
            _message.color = color * dim;
            SetText(_advice, advice);
            _advice.color = Look.TextDim * dim;
        }

        // -- Drawing ---------------------------------------------------------

        static string Plain(string name) => string.IsNullOrEmpty(name) ? "" : "<noparse>" + name + "</noparse>"; // it may look like a TextMeshPro tag

        static void Show(PanelButton b, bool on)
        {
            if (b.gameObject.activeSelf != on) b.gameObject.SetActive(on);
        }

        static void Tile(PanelButton b, bool usable, Color body, float dim)
        {
            b.Target.interactable = usable;
            b.Target.hoverTint = false; // the rim shows it
            b.Target.baseColor = body * dim;
            b.Target.lit = 0.7f;
        }

        /// <summary>A lit button is cyan, the app's own selection, or the track's color for a state in Live.</summary>
        static void Paint(PanelButton b, bool usable, bool can, float dim, bool on = false, Color? color = null)
        {
            Color body = on ? color ?? Look.Cyan : Look.ButtonBody * (can ? 1f : 0.7f);
            b.Target.interactable = usable && can;
            b.Target.baseColor = body * dim;
            b.Target.lit = on ? 0.7f : 0f;
            Color ink = (on ? Look.TextOn(body) : can ? Look.Text : Look.Outline) * dim;
            b.SetIconColor(ink);
            if (b.Text != null) b.Text.color = ink;
        }
    }
}
