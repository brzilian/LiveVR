using System;
using System.Collections.Generic;
using LiveVR.Input;
using LiveVR.Interaction;
using LiveVR.UI;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// The palm menu: turn the palm of the hand you don't press with to your face, and eight buttons
    /// appear above and beside it. The other hand presses them.
    ///
    ///   [Perform]   [Produce]   |  [Layout 1]  [Layout 2]
    ///   [Recenter]  [Settings]  |  [Layout 3]  [Save]
    ///
    /// The four on the left are nearest the hand that holds the menu; on a right palm the two halves
    /// change places. A layout button shows a small map of its panels (see <see cref="PanelLayouts"/>).
    ///
    /// The menu follows the hand and stands still when the pressing finger comes close. When it
    /// opens and closes is up to <see cref="PalmOpen"/>. For a few seconds after a recenter that
    /// button is Undo, and so it is after a layout button that made something unsaved go away; while
    /// the settings are open, theirs is Close. It works without Live, too.
    ///
    /// In the Editor, M opens and closes it.
    /// </summary>
    public partial class PalmMenu : MonoBehaviour
    {
        const float Mm = 0.001f;
        const float Width = 284f, HalfWidth = 142f, Depth = 126f, ButtonW = 56f, ButtonH = 48f, Pad = 10f, Gap = 10f; // mm
        const float GlassTop = -0.012f, GlassThickness = 0.004f, EdgeLine = 0.0008f;
        const float LabelShare = 0.7f; // cap height of a font size, as on the design
        const float FollowSpeed = 12f, GrowSeconds = 0.12f;
        const float MapWidth = 50f, MapHeight = 20f, LookEvery = 0.1f;
        const float TouchHeight = 0.03f, TouchMargin = 0.01f;
        const string LearnedKey = "LiveVR.PalmMenu.Learned";

        public IsdkHandFingertips hands;
        public float pressDepth = 0.006f;
        public PanelLayouts layouts;

        /// <summary>What the menu shows. The app says so every frame.</summary>
        [HideInInspector] public WorkspaceKind workspace;
        [HideInInspector] public bool settingsOpen;

        public event Action<WorkspaceKind> WorkspaceChosen;
        /// <summary>Settings or Close was pressed. Carries the menu's place, facing the user.</summary>
        public event Action<Pose> SettingsPressed;

        sealed class Key
        {
            public PanelButton Button;
            public TextMeshPro Sub;
            public MeshRenderer Rim;
            public int Column, Row;
        }

        sealed class LayoutKey
        {
            public Key Key;
            public MeshRenderer Dashes, Plus;
            public readonly List<MeshRenderer> Boxes = new List<MeshRenderer>();
            public Transform Map;
            public PanelLayout Drawn;
            public bool DrawnOn;
        }

        readonly PalmOpen _open = new PalmOpen();
        readonly PalmOpen _wrongHand = new PalmOpen(); // the same gesture with the hand that presses
        GameObject _hint;
        TextMeshPro _hintWords;
        Transform _body;
        Key _perform, _produce, _recenter, _settings, _save;
        readonly LayoutKey[] _layoutKeys = new LayoutKey[LayoutBook.Count];
        readonly List<Key> _keys = new List<Key>();
        float _nextLook;
        MeshFilter _recenterIcon;
        MeshFilter _saveIcon;
        Mesh _recenterMesh, _undoMesh, _saveMesh, _cancelMesh;
        PanelCover _cover;
        PokeTarget[] _targets;
        bool _left, _editorOpen, _wasOpen;
        float _size;

        [AutoStaticsCleanup] static bool? _learned;
        /// <summary>The user has opened the menu once, so the words that say how are no longer needed.</summary>
        public static bool Learned => _learned ??= PlayerPrefs.GetString(LearnedKey, "") == "1";

        static void MarkLearned()
        {
            if (Learned) return;
            _learned = true;
            PlayerPrefs.SetString(LearnedKey, "1");
            PlayerPrefs.Save();
        }

        void Awake()
        {
            _body = new GameObject("Body").transform;
            _body.SetParent(transform, false);
            float w = Width * Mm, d = Depth * Mm;

            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "Glass";
            Destroy(slab.GetComponent<Collider>()); // the Editor mouse pointer should hit buttons, not glass
            slab.transform.SetParent(_body, false);
            slab.transform.localScale = new Vector3(w, GlassThickness, d);
            slab.transform.localPosition = new Vector3(0, GlassTop - GlassThickness / 2f - 0.0005f, 0);
            var glass = slab.GetComponent<Renderer>();
            glass.sharedMaterial = Look.GlassMaterial != null ? Look.GlassMaterial : Look.Solid;
            if (Look.GlassMaterial != null) Look.MakeGlass(glass);
            else Look.SetColor(glass, new Color(0.07f, 0.07f, 0.08f));
            Look.Shape(_body, "Edge", ShapeMesh.Frame(w, d, EdgeLine), Look.Edge * 0.8f, GlassTop + 0.0002f);

            _perform = Workspaces("Perform", "Play live", 0, WorkspaceKind.Perform);
            _produce = Workspaces("Produce", "Build tracks", 1, WorkspaceKind.Produce);
            _recenterMesh = ShapeMesh.RecenterIcon(0.014f);
            _undoMesh = ShapeMesh.UndoIcon(0.014f, false);
            _recenter = Icon("Recenter", 0, _recenterMesh, Recenter);
            _recenterIcon = _recenter.Button.Icon.GetComponent<MeshFilter>();
            _settings = Icon("Settings", 1, ShapeMesh.SettingsIcon(0.014f), PressSettings);
            for (int i = 0; i < _layoutKeys.Length; i++) _layoutKeys[i] = Layout(i);
            _saveMesh = ShapeMesh.SaveIcon(0.014f);
            _cancelMesh = ShapeMesh.CloseIcon(0.014f);
            _save = Icon("Save", 3, _saveMesh, () => layouts.PressSave());
            _saveIcon = _save.Button.Icon.GetComponent<MeshFilter>();
            Look.Shape(_body, "Divider", ShapeMesh.Box(0.0008f, (Depth - 24f) * Mm), Look.Outline, GlassTop + 0.0002f);
            _targets = new PokeTarget[_keys.Count];
            for (int i = 0; i < _targets.Length; i++) _targets[i] = _keys[i].Button.Target;
            _left = AppSettings.MenuOnLeft;
            PutKeys();
            _cover = new PanelCover(transform, new Vector3(w / 2f, 0, d / 2f), new Vector3(-w / 2f, 0, -d / 2f));
            _body.gameObject.SetActive(false);
            _hint = MoveHandle.Hint(transform, "", 0.124f, out _hintWords);
        }

        /// <summary>The settings were closed with their own cross: a palm that is still up may open the menu again.</summary>
        public void Rearm() => _open.Rearm();

        Key Make(string name, int column, int row, Action press)
        {
            var size = new Vector2(ButtonW * Mm, ButtonH * Mm);
            var b = PanelButton.Create(_body, name, Vector3.zero, size, 0.003f);
            b.Target.hoverTint = false; // the rim shows it
            b.Clicked += press;
            var key = new Key { Button = b, Column = column, Row = row, Rim = Look.Shape(b.Target.Face, "Hover rim", ShapeMesh.Frame(size.x, size.y, 0.0010f), Look.Cyan, 0.0006f) };
            _keys.Add(key);
            return key;
        }

        /// <summary>The layouts go on the side the pressing hand comes from.</summary>
        void PutKeys()
        {
            foreach (var key in _keys)
            {
                bool farHalf = key.Column >= 2;
                float x = Pad + key.Column % 2 * (ButtonW + Gap) + ButtonW / 2f + (farHalf == _left ? HalfWidth : 0f);
                float y = Pad + key.Row * (ButtonH + Gap) + ButtonH / 2f;
                key.Button.transform.localPosition = new Vector3((x - Width / 2f) * Mm, 0, (Depth / 2f - y) * Mm);
            }
        }

        LayoutKey Layout(int i)
        {
            var key = Make("Layout " + (i + 1), 2 + i % 2, i / 2, () => layouts.Press(i));
            key.Button.WithLabel(7.4f * LabelShare * Mm, new Vector3(0, 0, -0.0145f));
            var face = key.Button.Target.Face;
            var map = new GameObject("Map").transform;
            map.SetParent(face, false);
            map.localPosition = new Vector3(0, 0, 0.009f);
            var plus = Look.Shape(face, "Plus", ShapeMesh.Plus(0.010f, 0.0014f), Look.Text);
            plus.transform.localPosition += new Vector3(0, 0, 0.009f);
            return new LayoutKey
            {
                Key = key, Map = map, Plus = plus,
                Dashes = Look.Shape(face, "Nothing saved", ShapeMesh.DashedFrame(ButtonW * Mm, ButtonH * Mm, 0.0007f, 0.0015f), Look.TextDim),
            };
        }

        Key Workspaces(string name, string sub, int column, WorkspaceKind kind)
        {
            var key = Make(name, column, 0, () => WorkspaceChosen?.Invoke(kind));
            key.Button.WithLabel(9f * LabelShare * Mm, new Vector3(0, 0, 0.005f));
            key.Button.Text.text = name;
            key.Sub = Look.Label(key.Button.Target.Face, "What for", new Vector3(0, 0, -0.008f), new Vector2(0.054f, 0.010f),
                5.8f * LabelShare * Mm, TextAlignmentOptions.Center, Look.TextDim);
            key.Sub.text = sub;
            return key;
        }

        Key Icon(string name, int column, Mesh icon, Action press)
        {
            var key = Make(name, column, 1, press);
            key.Button.WithIcon(icon, new Vector3(0, 0, 0.007f));
            key.Button.WithLabel(8f * LabelShare * Mm, new Vector3(0, 0, -0.010f));
            return key;
        }

        void Recenter()
        {
            if (PanelPlacement.CanUndo) layouts.Undo();
            else if (Camera.main != null) PanelPlacement.Recenter(Camera.main.transform);
        }

        void PressSettings()
        {
            SettingsPressed?.Invoke(new Pose(transform.position, transform.rotation));
            _open.Close();
            _editorOpen = false;
        }

        void Update()
        {
            var head = Camera.main != null ? Camera.main.transform : null;
            if (head == null || hands == null || layouts == null) return;
            if (_left != AppSettings.MenuOnLeft)
            {
                _left = AppSettings.MenuOnLeft;
                _open.Close();
                _wrongHand.Close();
                PutKeys();
            }

            bool tracked = hands.TryGetPalm(_left, out var palm);
            bool open = _open.Step(Time.unscaledTime, Read(head, _left, tracked, palm));
            if (Application.isEditor && !hands.HasHands && EditorPointer.MenuKeyDown())
            {
                _editorOpen = !_editorOpen;
                if (_editorOpen) Face(head, head.position + head.forward * 0.40f);
            }
            if (open && tracked && !_open.Frozen) Follow(head, palm, jump: !_wasOpen);
            _wasOpen = open;
            if (open) MarkLearned();
            open |= _editorOpen;
            PanelPlacement.PinchBlocked = open;
            Explain(head, open, tracked, palm);

            _size = Mathf.Clamp01(_size + (open ? 1f : -1f) * Time.unscaledDeltaTime / GrowSeconds);
            bool showing = _size > 0f;
            if (_body.gameObject.activeSelf != showing) _body.gameObject.SetActive(showing);
            _cover.Update(open, dim: false);
            if (!open) layouts.Book.Saving = false;
            if (!showing) return;
            float s = Mathf.Max(0.001f, _size * _size * (3f - 2f * _size));
            _body.localScale = new Vector3(s, s, s);
            foreach (var t in _targets)
            {
                t.asleep = _size < 1f; // small, it could end up right under the finger
                t.tap.pressDepth = pressDepth;
            }
            Paint();
        }

        /// <summary>A palm held up in vain gets a line of words that says what to do.</summary>
        void Explain(Transform head, bool open, bool tracked, in Palm palm)
        {
            bool otherTracked = hands.TryGetPalm(!_left, out var other);
            bool wrong = _wrongHand.Step(Time.unscaledTime, Read(head, !_left, otherTracked && !open, other)) && otherTracked && !open;
            string words = wrong ? (_left ? "The menu is on your left palm" : "The menu is on your right palm") : _open.Blocked switch
            {
                PalmOpen.Reason.NearPanel => "Move your hand away from the panel",
                PalmOpen.Reason.Busy => "This hand is holding a control",
                PalmOpen.Reason.FingersBent => "Open your fingers",
                PalmOpen.Reason.TurnedAway => "Turn your palm to your face",
                _ => "",
            };
            bool say = _size <= 0f && words.Length > 0 && (wrong || tracked);
            if (_hint.activeSelf != say) _hint.SetActive(say);
            if (!say) return;
            if (_hintWords.text != words) _hintWords.text = words;
            Face(head, ToUnity(wrong ? other.Middle : palm.Middle) + (head.position - ToUnity(wrong ? other.Middle : palm.Middle)).normalized * 0.05f); // in front of the palm
        }

        PalmOpen.Reading Read(Transform head, bool left, bool tracked, in Palm palm)
        {
            var r = new PalmOpen.Reading { Tracked = tracked, FingerDistance = float.MaxValue, PanelDistance = float.MaxValue };
            if (left == _left && _open.IsOpen && hands.TryGetIndexTip(!left, out var tip))
            {
                var p = transform.InverseTransformPoint(tip);
                float w = Width * Mm / 2f, d = Depth * Mm / 2f;
                r.FingerDistance = PalmOpen.Distance(p.x, p.z, p.y, -w, w, -d, d);
                r.Touching = Mathf.Abs(p.x) <= w + TouchMargin && Mathf.Abs(p.z) <= d + TouchMargin && Mathf.Abs(p.y) <= TouchHeight;
            }
            if (!tracked) return r;
            Vector3 at = ToUnity(palm.Middle), toHead = head.position - at;
            r.FacingDegrees = Vector3.Angle(ToUnity(palm.Normal), toHead);
            r.ViewDegrees = Vector3.Angle(head.forward, -toHead);
            // The menu is wide: looking at its far end is not looking away from the hand.
            if (left == _left && _open.IsOpen) r.ViewDegrees = Mathf.Min(r.ViewDegrees, Vector3.Angle(head.forward, Beside(head, palm) - head.position));
            r.Fingers = palm.Fingers;
            r.Busy = Fingertips.IsCapturedByOther(left ? 0 : 1, null);
            if (left == _left && _open.IsOpen) return r;
            r.PanelDistance = NearestPanel(at);
            if (hands.TryGetIndexTip(left, out var finger)) r.PanelDistance = Mathf.Min(r.PanelDistance, NearestPanel(finger));
            return r;
        }

        static float NearestPanel(Vector3 at)
        {
            float nearest = float.MaxValue;
            foreach (var panel in GlassPanel.All)
                if (!panel.OnTop) nearest = Mathf.Min(nearest, panel.DistanceTo(at)); // nobody plays the settings, and they open right by the hand
            return nearest;
        }

        static Vector3 ToUnity(System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);

        /// <summary>Keeps the menu high and to the side of the hand, away from the thumb, facing the user.</summary>
        void Follow(Transform head, in Palm palm, bool jump)
        {
            float k = jump ? 1f : 1f - Mathf.Exp(-FollowSpeed * Time.unscaledDeltaTime);
            Face(head, Vector3.Lerp(transform.position, Beside(head, palm), k));
        }

        Vector3 Beside(Transform head, in Palm palm)
        {
            var at = ToUnity(palm.Middle);
            var turn = Facing(head, at); // its x and z are right and up as the user sees them
            var tip = Quaternion.Inverse(turn) * (ToUnity(palm.FarTip) - at);
            var (right, up) = PalmOpen.Place(_left, tip.x, Width * Mm, Depth * Mm);
            return at + turn * new Vector3(right, 0, up);
        }

        void Face(Transform head, Vector3 at) => transform.SetPositionAndRotation(at, Facing(head, at));

        /// <summary>Upright, with its front to the user's eyes.</summary>
        static Quaternion Facing(Transform head, Vector3 at)
        {
            var toHead = (head.position - at).normalized;
            var up = Vector3.ProjectOnPlane(Vector3.up, toHead);
            if (up.sqrMagnitude < 0.01f) up = Vector3.ProjectOnPlane(head.up, toHead); // right above or below the head
            return Quaternion.LookRotation(up.normalized, toHead);
        }

        void Paint()
        {
            Paint(_perform, workspace == WorkspaceKind.Perform);
            Paint(_produce, workspace == WorkspaceKind.Produce);
            bool undo = PanelPlacement.CanUndo;
            _recenterIcon.sharedMesh = undo ? _undoMesh : _recenterMesh;
            Say(_recenter, undo ? "Undo" : "Recenter");
            Paint(_recenter, undo);
            Say(_settings, settingsOpen ? "Close" : "Settings");
            Paint(_settings, settingsOpen);

            if (Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + LookEvery;
                layouts.Look();
            }
            var book = layouts.Book;
            _saveIcon.sharedMesh = book.Saving ? _cancelMesh : _saveMesh;
            Say(_save, book.Saving ? "Cancel" : "Save");
            Paint(_save, book.Saving);
            for (int i = 0; i < _layoutKeys.Length; i++) Paint(_layoutKeys[i], i, book);
        }

        void Paint(LayoutKey k, int i, LayoutBook book)
        {
            var now = layouts.Now;
            if (now == null) return; // the panels are changing: leave it as it is for a moment
            var state = book.StateOf(i, now);
            bool empty = state == LayoutBook.State.Empty, on = state == LayoutBook.State.Current && !book.Saving;
            Paint(k.Key, on);
            var target = k.Key.Button.Target;
            bool near = target.IsHovered || target.IsPressed;
            bool marked = state == LayoutBook.State.Changed || book.Saving;
            if (empty) target.baseColor = Look.ButtonBody * 0.5f;
            k.Key.Rim.enabled = near || marked;
            Look.SetColor(k.Key.Rim, near && (marked || on) ? Color.white : Look.Cyan);
            k.Dashes.enabled = empty && !k.Key.Rim.enabled;
            k.Plus.enabled = empty;
            Say(k.Key, book.Label(i, now));
            if (state == LayoutBook.State.Changed && !book.Saving) k.Key.Button.Text.color = Look.Cyan;
            if (k.Drawn == book[i] && k.DrawnOn == on) return;
            k.Drawn = book[i];
            k.DrawnOn = on;
            DrawMap(k, on);
        }

        static void DrawMap(LayoutKey k, bool on)
        {
            var marks = k.Drawn != null ? k.Drawn.Map(MapWidth * Mm, MapHeight * Mm) : new List<PanelLayout.Mark>();
            while (k.Boxes.Count < marks.Count) k.Boxes.Add(Look.Shape(k.Map, "Panel", ShapeMesh.Box(1f, 1f), Look.Text));
            for (int i = 0; i < k.Boxes.Count; i++)
            {
                k.Boxes[i].enabled = i < marks.Count;
                if (i >= marks.Count) continue;
                var m = marks[i];
                // The one in front lies a hair above the others.
                k.Boxes[i].transform.localPosition = new Vector3(m.X, 0.0003f + 0.0001f * i, m.Y);
                k.Boxes[i].transform.localScale = new Vector3(Mathf.Max(0.001f, m.Width), 1f, Mathf.Max(0.001f, m.Height));
                Look.SetColor(k.Boxes[i], m.InFront ? (on ? Look.TextOn(Look.Cyan) : Color.white) : on ? new Color(0.25f, 0.45f, 0.47f) : Look.TextDim);
            }
        }

        static void Say(Key key, string words)
        {
            if (key.Button.Text.text != words) key.Button.Text.text = words;
        }

        static void Paint(Key key, bool on)
        {
            var target = key.Button.Target;
            target.baseColor = on ? Look.Cyan : Look.ButtonBody;
            target.lit = 0.7f; // draws the color as it is
            key.Rim.enabled = target.IsHovered || target.IsPressed;
            Color ink = on ? Look.TextOn(Look.Cyan) : Look.Text;
            key.Button.SetIconColor(ink);
            key.Button.Text.color = ink;
            if (key.Sub != null) key.Sub.color = on ? ink : Look.TextDim;
        }

        void OnDisable()
        {
            _cover?.Clear();
            PanelPlacement.PinchBlocked = false;
        }
    }
}
