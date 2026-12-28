using System;
using System.Collections.Generic;
using System.Net;
using LiveVR.Input;
using LiveVR.Interaction;
using LiveVR.Net;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// The connection panel: find the Mac, pair once with a code, and see what is missing when
    /// something doesn't answer. It opens by itself when there is no pairing yet or a drop lasts
    /// (see <see cref="ConnectionWatch"/>), and from the settings.
    ///
    /// It always opens straight ahead at eye level, upright, wherever the other panels are
    /// (see <see cref="EyeLevel"/>).
    ///
    /// One panel with several pages. Which one shows follows from the <see cref="BridgeClient"/>;
    /// only the typed address and "Use another Mac" are up to the user.
    /// </summary>
    public class ConnectionPanel : GlassPanel
    {
        const float Mm = 0.001f;
        const float PanelWidth = 340f, PanelDepth = 246f; // mm, as on the design
        const float LabelShare = 0.7f;                     // cap height of a font size, as on the design
        const float LookFor = 8f, DoneFor = 2f, GiveLive = 5f; // s
        const int Rows = 2;                                // Macs on the list
        const float Near = 0.08f; // m; a finger this close is about to press
        const float Body = 8.2f, Small = 7.8f;

        public static readonly Color Green = new Color(0.36f, 0.82f, 0.48f);
        static readonly Color Well = new Color(0.15f, 0.157f, 0.176f);

        public BridgeClient bridge;
        /// <summary>What to say is missing. Nothing: this is the status page.</summary>
        [NonSerialized] public Missing missing;
        /// <summary>Start with the list of Macs: not paired yet, or no longer.</summary>
        [NonSerialized] public bool choosing;

        /// <summary>In the middle of pairing, or saying that it worked: not to be closed for the user.</summary>
        public bool Busy => choosing || _done;

        /// <summary>The cross was pressed, or pairing is done and seen.</summary>
        public event Action Closed;

        enum Page { Looking, Found, None, Code, Address, Done, Status, Lost, Live, Bridge }

        sealed class Key
        {
            public PanelButton Button;
            public MeshRenderer Rim;
            public Func<bool> Usable;
            public bool Main; // the cyan one
        }

        /// <summary>One half of the connection: what it is for, and whether it answers.</summary>
        sealed class Link
        {
            public MeshRenderer Ok, Wait;
            public TextMeshPro Word, Time;
            public bool IsLive;
        }

        sealed class MacRow
        {
            public Key Key;
            public TextMeshPro Name, Words;
        }

        readonly Dictionary<Page, Transform> _pages = new Dictionary<Page, Transform>();
        readonly List<Key> _keys = new List<Key>();
        readonly List<Link> _links = new List<Link>();
        readonly List<Transform> _turning = new List<Transform>();
        readonly MacRow[] _macs = new MacRow[Rows];
        readonly TextMeshPro[] _digits = new TextMeshPro[BridgeProtocol.CodeDigits];
        readonly MeshRenderer[] _digitRims = new MeshRenderer[BridgeProtocol.CodeDigits];
        TextMeshPro _title, _foundWords, _codeWords, _codeNote, _address, _addressNote, _statusWords, _doneWords;
        Key _close;
        PanelCover _cover;
        EyeLevel _place;
        Transform _building; // the page that new things go on
        Page _page;
        string _code = "", _typed = "";
        bool _typing, _done;
        BridgeClient.PairingState _heard;
        PairedMac _before; // the pairing there was when a new one was started
        IPAddress _asked;
        float _askedAt, _lookingSince, _doneSince, _upSince = -1f;

        public override bool OnTop => true;

        void Start()
        {
            S = Workspace.For(workspace);
            Width = PanelWidth * Mm;
            Depth = PanelDepth * Mm;
            BuildFrame();
            _building = transform;
            _title = Label("", 14f, 9f, 270f, 20f, 9f);
            _close = Press("Close connection", PanelWidth - 44f, 9f, 30f, 22f, null, () => Closed?.Invoke());
            _close.Button.WithIcon(ShapeMesh.CloseIcon(0.010f));

            BuildLooking();
            BuildFound();
            BuildNone();
            BuildCode();
            BuildAddress();
            BuildStatus();
            BuildMissing();
            foreach (var page in _pages.Values) page.gameObject.SetActive(false);

            Targets = _keys.ConvertAll(k => k.Button.Target).ToArray();
            _cover = new PanelCover(this);
            _lookingSince = Time.unscaledTime;
            AddPlacement("Connection", remembered: false);
            Placement.OpensAt = (0f, 90f); // at eye level, upright
            _place = new EyeLevel(Placement.distance);
        }

        // -- Building. Places and sizes are in mm from the panel's far left corner, as in the design.

        void On(Page page)
        {
            _building = new GameObject(page.ToString()).transform;
            _building.SetParent(transform, false);
            _pages[page] = _building;
        }

        static Vector3 At(float x, float y, float w, float h, float height = 0f) =>
            new Vector3((x + w / 2f - PanelWidth / 2f) * Mm, height, (PanelDepth / 2f - y - h / 2f) * Mm);

        TextMeshPro Label(string words, float x, float y, float w, float h, float size, TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            var t = Look.Label(_building, words, At(x, y, w, h, GlassTop), new Vector2(w * Mm, h * Mm), size * LabelShare * Mm, align, Look.Text);
            t.text = words;
            return t;
        }

        /// <summary>Words that go on to the next line where they have to.</summary>
        TextMeshPro Words(string words, float x, float y, float w, float h, float size, bool dim = false)
        {
            var t = Label(words, x, y, w, h, size, TextAlignmentOptions.TopLeft);
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Overflow;
            if (dim) t.color = Look.TextDim;
            return t;
        }

        MeshRenderer Plate(float x, float y, float w, float h, Color color)
        {
            var r = Look.Shape(_building, "Plate", ShapeMesh.Box(w * Mm, h * Mm), color);
            r.transform.localPosition = At(x, y, w, h, GlassTop + 0.0002f);
            return r;
        }

        MeshRenderer Rim(float x, float y, float w, float h, Color color)
        {
            var r = Look.Shape(_building, "Rim", ShapeMesh.Frame(w * Mm, h * Mm, 0.0012f), color);
            r.transform.localPosition = At(x, y, w, h, GlassTop + 0.0004f);
            return r;
        }

        MeshRenderer Icon(Mesh mesh, float x, float y, float size, Color color)
        {
            var r = Look.Shape(_building, "Icon", mesh, color);
            r.transform.localPosition = At(x, y, size, size, GlassTop + 0.0006f);
            return r;
        }

        Key Press(string name, float x, float y, float w, float h, string label, Action press, float size = 7.6f)
        {
            var b = PanelButton.Create(_building, name, At(x, y, w, h), new Vector2(w * Mm, h * Mm));
            if (label != null)
            {
                b.WithLabel(size * LabelShare * Mm);
                b.Text.text = label;
            }
            b.Target.hoverTint = false; // the rim shows it
            b.Target.lit = 0.7f;        // draws the color as it is
            b.Clicked += press;
            var key = new Key { Button = b, Rim = Look.Shape(b.Target.Face, "Hover rim", ShapeMesh.Frame(w * Mm, h * Mm, 0.0010f), Look.Cyan, 0.0006f) };
            _keys.Add(key);
            return key;
        }

        void BuildLooking()
        {
            On(Page.Looking);
            Words("Looking for Macs that run the bridge...", 14f, 40f, 312f, 12f, Body);
            Rim(14f, 66f, 312f, 48f, Look.Outline);
            _turning.Add(Icon(ShapeMesh.WaitIcon(0.018f), 161f, 81f, 18f, Look.Cyan).transform);
            Words("Start the bridge in Terminal on your Mac. Both need the same Wi-Fi.", 14f, 128f, 312f, 24f, Small, dim: true);
            Press("Type the address", 14f, 204f, 150f, 28f, "Type the address", TypeAddress);
        }

        void BuildFound()
        {
            On(Page.Found);
            _foundWords = Words("", 14f, 40f, 312f, 24f, Body);
            for (int i = 0; i < Rows; i++)
            {
                int n = i;
                var key = Press("Mac " + (i + 1), 14f, 66f + i * 58f, 312f, 48f, null, () => Choose(n));
                var face = key.Button.Target.Face;
                key.Button.WithIcon(ShapeMesh.MacIcon(0.024f), new Vector3(-0.132f, 0, 0));
                Look.Shape(face, "Next", ShapeMesh.NextIcon(0.014f), Look.TextDim).transform.localPosition += new Vector3(0.142f, 0, 0);
                _macs[i] = new MacRow
                {
                    Key = key,
                    Name = Look.Label(face, "Name", new Vector3(0.008f, 0, 0.007f), new Vector2(0.236f, 0.014f), 10f * LabelShare * Mm, TextAlignmentOptions.Left, Look.Text),
                    Words = Look.Label(face, "Words", new Vector3(0.008f, 0, -0.009f), new Vector2(0.236f, 0.012f), 7.4f * LabelShare * Mm, TextAlignmentOptions.Left, Look.Text),
                };
                key.Usable = () => n < bridge.Found.Count && bridge.Found[n].CanPair;
            }
            Press("Type the address", 14f, 204f, 150f, 28f, "Type the address", TypeAddress);
        }

        void BuildNone()
        {
            On(Page.None);
            Words("Three things to check. It keeps looking while you do.", 14f, 40f, 312f, 12f, Body);
            Checks(68f, "Start the bridge in Terminal, and leave that window open.", "Use the same Wi-Fi on both, not a guest network.",
                "On the Mac, allow Terminal under Privacy & Security, Local Network.");
            Words("Still nothing? The bridge prints the Mac's address when it starts.", 14f, 172f, 312f, 24f, Small, dim: true);
            Press("Type the address", 14f, 204f, 150f, 28f, "Type the address", TypeAddress);
        }

        void Checks(float y, params string[] items)
        {
            for (int i = 0; i < items.Length; i++)
            {
                Label((i + 1).ToString(), 14f, y + i * 32f, 18f, 18f, 7.4f, TextAlignmentOptions.Center);
                var disc = Look.Shape(_building, "Number", ShapeMesh.Disc(0.009f), Well);
                disc.transform.localPosition = At(14f, y + i * 32f, 18f, 18f, GlassTop + 0.0002f);
                Words(items[i], 40f, y + i * 32f + 3f, 286f, 24f, Body);
            }
        }

        void Keypad(bool point, Action<char> type, Action delete)
        {
            for (int i = 0; i < 12; i++)
            {
                char c = "123456789<0."[i];
                if (c == '.' && !point) continue;
                float x = 188f + i % 3 * 48f, y = 40f + i / 3 * 50f;
                if (c == '<') Press("Delete", x, y, 42f, 42f, null, delete).Button.WithIcon(ShapeMesh.DeleteIcon(0.014f));
                else Press("Key " + c, x, y, 42f, 42f, c.ToString(), () => type(c), 13f);
            }
        }

        void BuildCode()
        {
            On(Page.Code);
            _codeWords = Words("", 14f, 40f, 160f, 40f, Body);
            for (int i = 0; i < _digits.Length; i++)
            {
                float x = 14f + i * 25f + (i > 2 ? 6f : 0f);
                Plate(x, 88f, 22f, 32f, Well);
                _digitRims[i] = Rim(x, 88f, 22f, 32f, Look.Outline);
                _digits[i] = Label("", x, 88f, 22f, 32f, 15f, TextAlignmentOptions.Center);
            }
            _codeNote = Words("", 14f, 130f, 160f, 60f, 8f);
            _codeNote.color = LostAmber;
            Press("Back", 14f, 204f, 70f, 28f, "Back", Back);
            Keypad(false, TypeDigit, () => { if (CanType && _code.Length > 0) _code = _code.Substring(0, _code.Length - 1); });
        }

        void BuildAddress()
        {
            On(Page.Address);
            Words("Type the address that the bridge prints after \u201CThis Mac\u201D.", 14f, 40f, 160f, 40f, Body);
            Plate(14f, 88f, 158f, 32f, Well);
            Rim(14f, 88f, 158f, 32f, Look.Cyan);
            _address = Label("", 22f, 88f, 146f, 32f, 12f);
            _addressNote = Words("", 14f, 130f, 160f, 60f, 8f);
            Press("Back", 14f, 204f, 70f, 28f, "Back", Back);
            Press("Connect", 92f, 204f, 80f, 28f, "Connect", AskAddress).Main = true;
            Keypad(true, c => { if (_typed.Length < 15) _typed += c; Forget(); },
                () => { if (_typed.Length > 0) _typed = _typed.Substring(0, _typed.Length - 1); Forget(); });
        }

        void AddLinks()
        {
            AddLink(44f, "Pads", "through the bridge", false);
            AddLink(92f, "Clips, mixer, macros, transport", "through Live", true);
        }

        void AddLink(float y, string what, string via, bool isLive)
        {
            Plate(14f, y, 312f, 40f, Well);
            Label(what, 50f, y + 6f, 170f, 14f, 8.8f);
            Label(via, 50f, y + 21f, 150f, 12f, 7.4f).color = Look.TextDim;
            var link = new Link
            {
                IsLive = isLive,
                Ok = Icon(ShapeMesh.CheckIcon(0.016f), 24f, y + 12f, 16f, Green),
                Wait = Icon(ShapeMesh.WaitIcon(0.016f), 24f, y + 12f, 16f, LostAmber),
                Word = Label("", 226f, y + 6f, 90f, 14f, 8.8f, TextAlignmentOptions.Right),
                Time = Label("", 226f, y + 21f, 90f, 12f, 7.4f, TextAlignmentOptions.Right),
            };
            link.Time.color = Look.TextDim;
            _turning.Add(link.Wait.transform);
            _links.Add(link);
        }

        void BuildStatus()
        {
            On(Page.Done);
            AddLinks();
            Words("Paired. From now on it connects by itself.", 14f, 150f, 312f, 12f, 8.4f);
            _doneWords = Words("", 14f, 168f, 312f, 24f, Small, dim: true);
            On(Page.Status);
            AddLinks();
            _statusWords = Words("", 14f, 146f, 312f, 24f, Small, dim: true);
            Press("Use another Mac", 14f, 204f, 150f, 28f, "Use another Mac", ChooseAnother);
        }

        void BuildMissing()
        {
            On(Page.Lost);
            Words("It looks again every second and connects by itself.", 14f, 40f, 312f, 12f, Body);
            Checks(68f, "Is the headset still on your Wi-Fi?", "Is the Mac awake, on the same Wi-Fi?", "Is the bridge still running in Terminal?");
            Press("Use another Mac", 14f, 204f, 150f, 28f, "Use another Mac", ChooseAnother);
            On(Page.Live);
            AddLinks();
            Checks(150f, "Open Live on your Mac.", "In Live's Settings, Link, Tempo & MIDI, choose LiveVR as a control surface.");
            On(Page.Bridge);
            AddLinks();
            Checks(150f, "Start the bridge again in Terminal. The pads come back by themselves.");
        }

        // -- What the buttons do ---------------------------------------------

        bool CanType => bridge.Pairing == BridgeClient.PairingState.TypeCode || bridge.Pairing == BridgeClient.PairingState.Wrong ||
            bridge.Pairing == BridgeClient.PairingState.NewCode;

        void Choose(int row)
        {
            if (row >= bridge.Found.Count) return;
            _code = "";
            _typing = false;
            _before = bridge.Mac;
            bridge.StartPairing(bridge.Found[row]);
        }

        void TypeDigit(char c)
        {
            if (!CanType) return;
            _code += c;
            if (_code.Length == _digits.Length) bridge.TryCode(_code);
        }

        void TypeAddress()
        {
            _typing = true;
            _typed = "";
            Forget();
        }

        void Forget()
        {
            _asked = null;
            _askedAt = 0f;
        }

        void AskAddress()
        {
            if (!BridgeClient.TryTyped(_typed, out _asked))
            {
                _askedAt = -100f; // not an address: say so at once
                return;
            }
            _askedAt = Time.unscaledTime;
            bridge.LookAt(_asked);
        }

        void Back()
        {
            _typing = false;
            _code = "";
            bridge.CancelPairing();
            _lookingSince = Time.unscaledTime;
        }

        void ChooseAnother()
        {
            choosing = true;
            Back();
        }

        // -- Every frame -----------------------------------------------------

        void Update()
        {
            if (Placement == null) return;
            StayInFront();
            UpdateChrome(true);
            _cover.Update(Still, dim: false);
            Follow();
            var page = Which();
            if (page != _page || !_pages[page].gameObject.activeSelf)
            {
                _pages[_page].gameObject.SetActive(false);
                _page = page;
                _pages[page].gameObject.SetActive(true);
            }
            SetText(_title, Title());
            foreach (var t in _turning) ConnectionBanner.Turn(t);
            UpdateLinks();
            UpdatePage();

            // Until it is paired once there is nothing behind the panel to go back to.
            _close.Button.gameObject.SetActive(bridge.Mac != null && !(_done && _page == Page.Done));
            foreach (var k in _keys)
            {
                bool can = Still && (k.Usable == null || k.Usable());
                var target = k.Button.Target;
                target.interactable = can;
                target.baseColor = k.Main ? Look.Cyan : Look.ButtonBody;
                Color ink = k.Main ? Look.TextOn(Look.Cyan) : Look.Text;
                if (k.Button.Text != null) k.Button.Text.color = ink;
                k.Button.SetIconColor(ink);
                k.Rim.enabled = can && (target.IsHovered || target.IsPressed);
            }
        }

        void StayInFront()
        {
            var head = Camera.main != null ? Camera.main.transform : null;
            if (head == null || !Placement.IsPlaced) return;
            bool touched = Placement.IsGrabbed;
            foreach (var tip in Fingertips.Current) touched |= DistanceTo(tip.Position) < Near;
            Vector3 at = head.position, gaze = head.forward;
            _place.Step(Time.unscaledTime, new System.Numerics.Vector3(at.x, at.y, at.z), new System.Numerics.Vector3(gaze.x, gaze.y, gaze.z), touched);
            if (_place.Settled) return;
            var to = new Vector3(_place.Position.X, _place.Position.Y, _place.Position.Z);
            var turn = Quaternion.Euler(0, _place.Yaw, 0) * Quaternion.Euler(-90f, 0, 0);
            float k = _place.Snap ? 1f : 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, to, k), Quaternion.Slerp(transform.rotation, turn, k));
        }

        /// <summary>Takes note of what came of the pairing, and closes when it is done.</summary>
        void Follow()
        {
            bridge.lookForOthers = choosing;
            var state = bridge.Pairing;
            if (state != _heard)
            {
                if (state == BridgeClient.PairingState.Wrong || state == BridgeClient.PairingState.NewCode) _code = "";
                if (_heard == BridgeClient.PairingState.Checking && state == BridgeClient.PairingState.None && bridge.Mac != _before)
                {
                    _done = true;
                    choosing = false;
                    _doneSince = Time.unscaledTime;
                    _upSince = -1f;
                }
                _heard = state;
            }
            if (_typing && _asked != null)
            {
                int row = bridge.Found.FindIndex(m => m.Notes.Address.Equals(_asked) && m.SeenAt >= _askedAt);
                if (row >= 0 && bridge.Found[row].CanPair) Choose(row);
                else if (Time.unscaledTime - _askedAt < 2.5f && Time.frameCount % 30 == 0) bridge.LookAt(_asked); // one may get lost
            }
            if (!_done) return;
            bool up = live.Connected && bridge.State == BridgeClient.LinkState.Connected;
            if (!up) _upSince = -1f;
            else if (_upSince < 0f) _upSince = Time.unscaledTime;
            if (up && Time.unscaledTime - _upSince >= DoneFor) Closed?.Invoke();
        }

        Page Which()
        {
            if (_done)
            {
                bool waited = Time.unscaledTime - _doneSince > GiveLive;
                if (!waited || live.Connected && bridge.State == BridgeClient.LinkState.Connected) return Page.Done;
                return bridge.State != BridgeClient.LinkState.Connected ? live.Connected ? Page.Bridge : Page.Lost : Page.Live;
            }
            if (choosing)
            {
                if (bridge.Pairing != BridgeClient.PairingState.None) return Page.Code;
                if (_typing) return Page.Address;
                if (bridge.Found.Count > 0) return Page.Found;
                return Time.unscaledTime - _lookingSince > LookFor ? Page.None : Page.Looking;
            }
            switch (missing)
            {
                case Missing.Everything: return Page.Lost;
                case Missing.Live: return Page.Live;
                case Missing.Bridge: return Page.Bridge;
                default: return Page.Status;
            }
        }

        string Title()
        {
            switch (_page)
            {
                case Page.None: return "No Mac found yet";
                case Page.Code: return bridge.PairingWith != null ? "Pair with " + bridge.PairingWith.Name : "";
                case Page.Address: return "Type the address";
                case Page.Done: return "Paired with " + bridge.BridgeName;
                case Page.Status: return bridge.BridgeName;
                case Page.Lost: return "Lost " + bridge.BridgeName;
                case Page.Live: return "Live isn't answering";
                case Page.Bridge: return "The bridge isn't answering";
                default: return "Connect to your Mac";
            }
        }

        void UpdateLinks()
        {
            foreach (var l in _links)
            {
                bool ok = l.IsLive ? live.Connected : bridge.State == BridgeClient.LinkState.Connected;
                var times = l.IsLive ? live.ControlRoundTrip : bridge.PingRoundTrip;
                l.Ok.enabled = ok;
                l.Wait.enabled = !ok;
                SetText(l.Word, ok ? "Connected" : _page == Page.Done ? "Connecting" : "No answer");
                l.Word.color = ok ? Green : LostAmber;
                SetText(l.Time, ok && times.Count > 0 ? $"{times.Median:0} ms" : "");
            }
        }

        void UpdatePage()
        {
            switch (_page)
            {
                case Page.Found: UpdateFound(); break;
                case Page.Code: UpdateCode(); break;
                case Page.Address:
                    SetText(_address, _typed);
                    bool waiting = _asked != null && Time.unscaledTime - _askedAt < 3f;
                    bool old = _asked != null && bridge.Found.Exists(m => m.Notes.Address.Equals(_asked) && !m.CanPair);
                    SetText(_addressNote, old ? "That bridge is an older version. Update it on the Mac." : waiting ? "Asking..."
                        : _asked != null ? "No bridge answers there. Check the address." : _askedAt < 0f ? "An address has four numbers, like 192.168.1.20" : "");
                    _addressNote.color = waiting && !old ? Look.TextDim : LostAmber;
                    break;
                case Page.Done:
                    SetText(_doneWords, _upSince >= 0f ? "This closes by itself, and your panels open." : "Waiting for both to answer.");
                    break;
                case Page.Status:
                    SetText(_statusWords, bridge.Bridge != null ? $"Address {bridge.Bridge.Address}. Paired, so it connects by itself each time you open the app." : "");
                    break;
            }
        }

        void UpdateFound()
        {
            SetText(_foundWords, bridge.Refused ? "Your Mac no longer knows this headset. Pair them again." : "Choose the Mac that runs Live.");
            for (int i = 0; i < Rows; i++)
            {
                bool there = i < bridge.Found.Count;
                _macs[i].Key.Button.gameObject.SetActive(there);
                if (!there) continue;
                var mac = bridge.Found[i];
                bool ours = bridge.Mac != null && mac.Id == bridge.Mac.Id && !bridge.Refused;
                SetText(_macs[i].Name, mac.Name);
                SetText(_macs[i].Words, !mac.CanPair ? "Update the bridge on this Mac first" : ours ? "Paired with this one now" : "Ready to pair");
            }
        }

        void UpdateCode()
        {
            var state = bridge.Pairing;
            bool bad = _code.Length == 0 && (state == BridgeClient.PairingState.Wrong || state == BridgeClient.PairingState.NewCode);
            SetText(_codeWords, state == BridgeClient.PairingState.Asking ? "Asking the Mac for a code..." : "Type the code that the bridge shows in Terminal on your Mac.");
            SetText(_codeNote, state == BridgeClient.PairingState.NoAnswer ? "The Mac stopped answering. Go back and choose it again."
                : !bad ? "" : state == BridgeClient.PairingState.NewCode ? "Not that one. Terminal has a new code now." : "That is not the code. Try again.");
            for (int i = 0; i < _digits.Length; i++)
            {
                SetText(_digits[i], i < _code.Length ? _code[i].ToString() : "");
                Look.SetColor(_digitRims[i], bad ? LostAmber : i == _code.Length && CanType ? Look.Cyan : Look.Outline);
            }
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            _cover?.Clear();
            if (bridge == null) return;
            bridge.lookForOthers = false;
            bridge.CancelPairing();
        }
    }
}
