using LiveVR.Input;
using TMPro;
using UnityEngine;

namespace LiveVR.UI
{
    /// <summary>
    /// The bar you pinch to move a panel. It floats just outside the panel's near edge, in the
    /// middle, where the Quest puts a window's control bar.
    ///
    /// It shows how to use it before you touch it: with a free hand within 8 cm it brightens,
    /// grows, gets a cyan rim and says "Pinch and move". The words stop once you have moved a
    /// panel. While a hand holds it, the bar is cyan.
    ///
    /// Two hands turn the panel left or right. The bar is too short for them, so it opens while one
    /// hand holds it and shows a grip with a turn arrow at each end. Until you have turned a panel,
    /// words under the free grip say what it is for.
    ///
    /// Its origin is the middle of the bar, +Z toward the panel. PanelPlacement does the moving.
    /// </summary>
    public class MoveHandle : MonoBehaviour
    {
        const float Width = 0.110f, Depth = 0.018f, BarInset = 0.016f, BarDepth = 0.006f, Rim = 0.0008f;
        /// <summary>The bar's outline, meters.</summary>
        public static readonly Vector2 Size = new Vector2(Width, Depth);
        /// <summary>Clear space between the panel's edge and the handle.</summary>
        const float Gap = 0.012f;
        /// <summary>From the panel's edge to the middle of the handle.</summary>
        public const float FromEdge = Gap + Depth / 2f;
        /// <summary>Room to leave under a panel's edge, so that the next thing is clear of the pinch area.</summary>
        public const float Clearance = 2f * FromEdge;

        // Where a pinch may start. It ends at the panel's edge, so a pinch over the panel's own
        // controls never moves it.
        const float GrabHalfWidth = 0.070f, GrabHalfDepth = FromEdge, GrabHeight = 0.040f;
        // A little further to leave than to enter, so the look doesn't flicker at the limit.
        const float NearEnter = 0.080f, NearExit = 0.095f;
        const float GrowBy = 0.10f;

        // Open, while a hand holds it.
        const float OpenWidth = 0.320f, GripAt = 0.135f, GripWidth = 0.056f, GripDepth = 0.032f;
        const float GripReach = 0.170f; // half the width of the pinch area while open
        const float OpenSpeed = 14f;

        const string LearnedKey = "LiveVR.MoveHandle.Learned", TurnLearnedKey = "LiveVR.MoveHandle.TurnLearned";

        static readonly Color IdleBar = new Color(0.76f, 0.79f, 0.82f);
        static readonly Color Backing = new Color(0.07f, 0.07f, 0.08f);

        [HideInInspector] public bool covered; // another panel has opened over it: can't be pinched

        PanelPlacement _placement;
        Transform _body;
        GameObject _hint, _turnHint;
        MeshRenderer _bar, _rim;
        Mesh _glassMesh, _rimMesh, _barMesh; // its own, because they change length
        readonly Transform[] _grips = new Transform[2]; // left, right
        readonly MeshRenderer[] _gripFaces = new MeshRenderer[2];
        bool _near;
        float _lit;  // 0 idle, 1 a hand is near
        float _open; // 0 closed, 1 open for the second hand
        bool _closeNow;

        public static MoveHandle Create(Transform panel, Vector3 localPos)
        {
            var go = new GameObject("Move handle");
            go.transform.SetParent(panel, false);
            go.transform.localPosition = localPos;
            var h = go.AddComponent<MoveHandle>();
            h.Build();
            return h;
        }

        void Build()
        {
            _body = new GameObject("Body").transform;
            _body.SetParent(transform, false);
            _glassMesh = new Mesh { name = "Move handle glass" };
            _rimMesh = new Mesh { name = "Move handle rim" };
            _barMesh = new Mesh { name = "Move handle bar" };
            Glass(_body, _glassMesh);
            _rim = Look.Shape(_body, "Rim", _rimMesh, Look.Edge * 0.8f, 0.0004f);
            _bar = Look.Shape(_body, "Bar", _barMesh, IdleBar, 0.0008f);
            SetLength(Width);

            for (int h = 0; h < 2; h++)
            {
                var grip = new GameObject(h == 0 ? "Left grip" : "Right grip").transform;
                grip.SetParent(transform, false);
                _gripFaces[h] = Look.Shape(grip, "Face", ShapeMesh.Pill(GripWidth, GripDepth), Color.white, 0.0012f);
                Look.Shape(grip, "Turn", ShapeMesh.TurnIcon(0.030f), Backing, 0.0016f);
                grip.gameObject.SetActive(false);
                _grips[h] = grip;
            }

            _hint = Hint(transform, "Pinch and move", 0.060f, out _);
            _hint.transform.localPosition = new Vector3(0, 0, -0.019f);
            _turnHint = Hint(transform, "Other hand here to turn", 0.084f, out _);
        }

        void OnDestroy()
        {
            Destroy(_glassMesh);
            Destroy(_rimMesh);
            Destroy(_barMesh);
        }

        /// <summary>A line of words on a small piece of glass.</summary>
        public static GameObject Hint(Transform parent, string words, float width, out TextMeshPro text)
        {
            var hint = new GameObject("Hint");
            hint.transform.SetParent(parent, false);
            Glass(hint.transform, ShapeMesh.Pill(width, 0.011f));
            text = Look.Label(hint.transform, "Words", Vector3.zero, new Vector2(width - 0.004f, 0.010f), 0.004f,
                TextAlignmentOptions.Center, Look.Text);
            text.text = words;
            hint.SetActive(false);
            return hint;
        }

        static void Glass(Transform parent, Mesh shape)
        {
            bool glass = Look.GlassMaterial != null;
            var r = Look.Shape(parent, "Glass", shape, Backing, 0f, Look.GlassMaterial);
            if (glass) Look.MakeGlass(r);
        }

        void SetLength(float width)
        {
            ShapeMesh.PillInto(_glassMesh, width, Depth);
            ShapeMesh.PillFrameInto(_rimMesh, width, Depth, Rim);
            ShapeMesh.PillInto(_barMesh, width - BarInset, BarDepth);
        }

        public void Attach(PanelPlacement placement) => _placement = placement;

        /// <summary>Whether a pinch with the fingertip here takes hold of the handle.</summary>
        public bool CanGrab(Vector3 tip)
        {
            if (covered) return false;
            var p = transform.InverseTransformPoint(tip);
            float halfWidth = _placement != null && _placement.IsGrabbed ? GripReach : GrabHalfWidth;
            return Mathf.Abs(p.x) <= halfWidth && Mathf.Abs(p.z) <= GrabHalfDepth && Mathf.Abs(p.y) <= GrabHeight;
        }

        /// <summary>The user has moved a panel, so the words are no longer needed on any of them.</summary>
        public static void MarkLearned()
        {
            if (Learned) return;
            PlayerPrefs.SetString(LearnedKey, "1");
            PlayerPrefs.Save();
        }

        /// <summary>The user has turned a panel with two hands.</summary>
        public static void MarkTurnLearned()
        {
            if (TurnLearned) return;
            PlayerPrefs.SetString(TurnLearnedKey, "1");
            PlayerPrefs.Save();
        }

        static bool Learned => PlayerPrefs.GetString(LearnedKey, "") == "1";
        static bool TurnLearned => PlayerPrefs.GetString(TurnLearnedKey, "") == "1";

        void Update()
        {
            if (_placement == null) return;
            bool held = _placement.IsGrabbed;
            bool wasNear = _near;
            _near = held || HandWithin(wasNear ? NearExit : NearEnter);

            _lit = Mathf.Lerp(_lit, _near ? 1f : 0f, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            float s = 1f + GrowBy * _lit * (1f - _open);
            _body.localScale = new Vector3(s, 1f, s);
            Look.SetColor(_bar, held ? Look.Cyan : Color.Lerp(IdleBar, Color.white, _lit));
            Look.SetColor(_rim, held ? Look.Cyan : Color.Lerp(Look.Edge * 0.8f, Look.Cyan, _lit));

            if (held) _hint.SetActive(false);
            else if (_near != wasNear) _hint.SetActive(_near && !Learned);
            Open(held);
        }

        /// <summary>Opens the bar for the second hand while one holds it, and closes it again.</summary>
        void Open(bool held)
        {
            float was = _open;
            if (_closeNow && !held) _open = 0f;
            _closeNow = false;
            _open = Mathf.Lerp(_open, held ? 1f : 0f, 1f - Mathf.Exp(-OpenSpeed * Time.unscaledDeltaTime));
            if (Mathf.Abs(_open - (held ? 1f : 0f)) < 0.002f) _open = held ? 1f : 0f;
            if (_open != was)
            {
                SetLength(Mathf.Lerp(Width, OpenWidth, _open));
                for (int h = 0; h < 2; h++)
                {
                    _grips[h].gameObject.SetActive(_open > 0.05f);
                    _grips[h].localPosition = new Vector3((h == 0 ? -1f : 1f) * Mathf.Lerp(0.03f, GripAt, _open), 0, 0);
                    _grips[h].localScale = new Vector3(_open, 1f, _open);
                }
            }

            bool left = held && _placement.IsHeldBy(0), right = held && _placement.IsHeldBy(1), both = left && right;
            if (_open > 0f)
                for (int h = 0; h < 2; h++) Look.SetColor(_gripFaces[h], both ? Look.Cyan : Color.white);

            bool say = held && !both && _open > 0.9f && !TurnLearned;
            if (say != _turnHint.activeSelf) _turnHint.SetActive(say);
            if (say) _turnHint.transform.localPosition = new Vector3(left ? GripAt : -GripAt, 0, -0.024f);
        }

        // Hidden in the dock, perhaps from the hand: come back closed. The next Update does it,
        // because Unity doesn't let children be switched on or off while their panel is.
        void OnDisable() => _closeNow = true;

        /// <summary>A hand that isn't busy with a fader or another panel is this close to the bar.</summary>
        bool HandWithin(float reach)
        {
            var hands = _placement.hands;
            if (hands == null || covered) return false;
            for (int h = 0; h < 2; h++)
            {
                if (Fingertips.IsCapturedByOther(h, _placement) || !hands.TryGetIndexTip(h == 0, out var tip)) continue;
                var p = transform.InverseTransformPoint(tip);
                p.x = Mathf.Max(0f, Mathf.Abs(p.x) - Width / 2f);
                if (p.magnitude <= reach) return true;
            }
            return false;
        }
    }
}
