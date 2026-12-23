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
    /// Its origin is the middle of the bar, +Z toward the panel. PanelPlacement does the moving.
    /// </summary>
    public class MoveHandle : MonoBehaviour
    {
        const float Width = 0.110f, Depth = 0.018f, BarWidth = 0.094f, BarDepth = 0.006f, Rim = 0.0008f;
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

        const string LearnedKey = "LiveVR.MoveHandle.Learned";

        static readonly Color IdleBar = new Color(0.76f, 0.79f, 0.82f);
        static readonly Color Backing = new Color(0.07f, 0.07f, 0.08f);

        [HideInInspector] public bool covered; // another panel has opened over it: can't be pinched

        PanelPlacement _placement;
        Transform _body;
        GameObject _hint;
        MeshRenderer _bar, _rim;
        bool _near;
        float _lit; // 0 idle, 1 a hand is near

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
            Glass(_body, "Glass", Width, Depth);
            _rim = Look.Shape(_body, "Rim", ShapeMesh.PillFrame(Width, Depth, Rim), Look.Edge * 0.8f, 0.0004f);
            _bar = Look.Shape(_body, "Bar", ShapeMesh.Pill(BarWidth, BarDepth), IdleBar, 0.0008f);

            _hint = new GameObject("Hint");
            _hint.transform.SetParent(transform, false);
            _hint.transform.localPosition = new Vector3(0, 0, -0.019f);
            Glass(_hint.transform, "Glass", 0.060f, 0.011f);
            Look.Label(_hint.transform, "Words", Vector3.zero, new Vector2(0.056f, 0.010f), 0.004f,
                TextAlignmentOptions.Center, Look.Text).text = "Pinch and move";
            _hint.SetActive(false);
        }

        static void Glass(Transform parent, string name, float w, float d)
        {
            bool glass = Look.GlassMaterial != null;
            Look.Shape(parent, name, ShapeMesh.Pill(w, d), glass ? Look.Glass : Backing, 0f, Look.GlassMaterial);
        }

        public void Attach(PanelPlacement placement) => _placement = placement;

        /// <summary>Whether a pinch with the fingertip here takes hold of the handle.</summary>
        public bool CanGrab(Vector3 tip)
        {
            if (covered) return false;
            var p = transform.InverseTransformPoint(tip);
            return Mathf.Abs(p.x) <= GrabHalfWidth && Mathf.Abs(p.z) <= GrabHalfDepth && Mathf.Abs(p.y) <= GrabHeight;
        }

        /// <summary>The user has moved a panel, so the words are no longer needed on any of them.</summary>
        public static void MarkLearned()
        {
            if (Learned) return;
            PlayerPrefs.SetString(LearnedKey, "1");
            PlayerPrefs.Save();
        }

        static bool Learned => PlayerPrefs.GetString(LearnedKey, "") == "1";

        void Update()
        {
            if (_placement == null) return;
            bool held = _placement.IsGrabbed;
            bool wasNear = _near;
            _near = held || HandWithin(wasNear ? NearExit : NearEnter);

            _lit = Mathf.Lerp(_lit, _near ? 1f : 0f, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
            float s = 1f + GrowBy * _lit;
            _body.localScale = new Vector3(s, 1f, s);
            Look.SetColor(_bar, held ? Look.Cyan : Color.Lerp(IdleBar, Color.white, _lit));
            Look.SetColor(_rim, held ? Look.Cyan : Color.Lerp(Look.Edge * 0.8f, Look.Cyan, _lit));

            if (held) _hint.SetActive(false);
            else if (_near != wasNear) _hint.SetActive(_near && !Learned);
        }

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
