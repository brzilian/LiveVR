using System.Collections.Generic;
using LiveVR.Input;
using LiveVR.Interaction;
using LiveVR.Net;
using LiveVR.UI;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// What every LiveVR panel shares: the smoked glass slab with its light edge, the title
    /// row (name, workspace, connection status), the move handle below the near edge, window
    /// arrows, remembered placement, dimming while Live is away, and shrinking into the dock.
    ///
    /// A panel lies in its local XZ plane, tops of tiles at y = 0 facing +Y, reading from the
    /// far edge (+Z) toward the user.
    /// </summary>
    public abstract partial class GlassPanel : MonoBehaviour
    {
        public LiveClient live;
        public IsdkHandFingertips hands;
        public WorkspaceKind workspace = WorkspaceKind.Perform;
        [Tooltip("How far past a tile's surface a fingertip must go to press, meters. 0 if the panel sits on a desk.")]
        public float pressDepth = 0.006f;
        [Tooltip("Optional: on first use, open to the left of this panel.")]
        public GlassPanel leftOf;
        [Tooltip("Optional: on first use, open to the right of this panel.")]
        public GlassPanel rightOf;
        [Tooltip("Optional: on first use, open above this panel, clear of its far edge.")]
        public GlassPanel aboveOf;
        [Tooltip("Optional: on first use, open below this panel, clear of its move handle.")]
        public GlassPanel belowOf;

        protected const float Pad = 0.014f, TopPad = 0.009f, BottomPad = 0.010f, TitleRow = 0.012f, TitleGap = 0.006f, HeaderRow = 0.009f;
        protected const float NavButtonW = 0.022f, NavGap = 0.006f;
        protected const float GlassThickness = 0.004f, TileThickness = 0.012f;
        protected const float GlassTop = -TileThickness;

        const float BelowGap = 0.010f; // more than Clearance, so the handle's hint fits too
        /// <summary>To shrink away for another workspace, and to come up in the new one.</summary>
        public const float SwapSeconds = 0.13f;
        const float ShowSeconds = 0.28f, ShrunkTo = 0.08f, EdgeLine = 0.0008f;

        public static readonly Color LostAmber = new Color(1f, 0.69f, 0.23f);

        protected Workspace.Sizes S;
        protected float Width, Depth;
        /// <summary>How much narrower than Width the glass is now. It comes off the right side; the left edge stays put.</summary>
        protected float Trim { get; private set; }
        /// <summary>Every button and tile on the panel, so they share the press depth.</summary>
        protected PokeTarget[] Targets = new PokeTarget[0];
        protected readonly List<(PanelButton button, int dTracks, int dScenes)> Nav = new List<(PanelButton, int, int)>();

        /// <summary>Every panel that is showing.</summary>
        [AutoStaticsCleanup] public static readonly List<GlassPanel> All = new List<GlassPanel>();

        readonly MeshRenderer[] _edge = new MeshRenderer[4]; // far, near, left, right
        TextMeshPro _status;
        MoveHandle _handle;

        public PanelPlacement Placement { get; private set; }
        /// <summary>The slab itself.</summary>
        public Renderer Glass { get; private set; }
        /// <summary>The far right corner at full size, from the panel's origin.</summary>
        public virtual Vector3 Corner => new Vector3(Width / 2f, 0, Depth / 2f);
        /// <summary>The near left corner at full size, from the panel's origin.</summary>
        public Vector3 NearCorner => new Vector3(-Width / 2f, 0, -Depth / 2f);
        /// <summary>How far a point in the room is from the glass as it is drawn now, meters.</summary>
        public float DistanceTo(Vector3 point)
        {
            if (Glass == null) return float.MaxValue; // not built yet
            var p = transform.InverseTransformPoint(point);
            Vector3 at = Glass.transform.localPosition, half = Glass.transform.localScale * 0.5f;
            return PalmOpen.Distance(p.x, p.z, p.y, at.x - half.x, at.x + half.x, at.z - half.z, at.z + half.z);
        }
        /// <summary>1, or less while another panel has opened over this one (see <see cref="PanelCover"/>).</summary>
        public float CoverDim { get; set; } = 1f;
        /// <summary>Open here instead of at the remembered place. Set it before the panel starts.</summary>
        [System.NonSerialized] public Pose? OpenAt;
        /// <summary>It opens over the others: they give way to it, never the other way round.</summary>
        public virtual bool OnTop => false;
        /// <summary>Its other state, if it has one, that a saved layout keeps: pinned, or with more controls open.</summary>
        public virtual bool Opened => false;
        public virtual void SetOpened(bool open) { }
        /// <summary>Off: hidden in the dock.</summary>
        public bool Shown { get; private set; } = true;

        /// <summary>Where the title, status and arrows go: the panel itself unless a panel shows them only sometimes.</summary>
        protected virtual Transform Controls => transform;
        /// <summary>The far edge while nobody uses the panel, from its origin.</summary>
        protected virtual float RestFar => Depth / 2f;
        /// <summary>Draws the edge in cyan: a hand is using the panel.</summary>
        protected bool Focused;

        bool _moving, _startHidden;
        float _show = 1f; // 0 shrunk into its icon, 1 in place
        Transform _icon;
        Vector3 _homePosition;
        Quaternion _homeRotation;

        float _size = 1f, _sizeTo = 1f; // of a panel that comes or goes with its workspace

        /// <summary>Not being carried, shown or hidden: a panel on the move would drag its own faders.</summary>
        protected bool Still => !_moving && !_startHidden && _size == 1f && Placement != null && !Placement.IsGrabbed && !Placement.Gliding;

        protected virtual void OnEnable() => All.Add(this);

        protected virtual void OnDisable() => All.Remove(this);

        /// <summary>Hidden from the start. The panel still sets itself up and finds its place first, unseen.</summary>
        public void StartHidden()
        {
            Shown = false;
            _startHidden = true;
            _size = _sizeTo = 1f;
            transform.localScale = new Vector3(0.001f, 0.001f, 0.001f);
        }

        /// <summary>Comes up in its place, unseen until it has found it. Call right after making the panel.</summary>
        public void GrowIn()
        {
            _size = 0f;
            _sizeTo = 1f;
            transform.localScale = new Vector3(0.001f, 0.001f, 0.001f);
        }

        /// <summary>Shrinks away where it is. The app then takes it down.</summary>
        public void ShrinkOut()
        {
            if (!_moving && !_startHidden) _sizeTo = 0f;
        }

        void Resize()
        {
            if (_sizeTo == 1f && (Placement == null || !Placement.IsPlaced)) return;
            _size = Mathf.Clamp01(_size + (_sizeTo - 0.5f) * 2f * Time.unscaledDeltaTime / SwapSeconds);
            float s = Mathf.Max(0.001f, _size * _size * (3f - 2f * _size));
            transform.localScale = new Vector3(s, s, s);
        }

        /// <summary>Shrinks the panel into its dock icon, or brings it back to its place.</summary>
        public void SetShown(bool show, Transform icon)
        {
            if (show == Shown) return;
            if (_startHidden)
            {
                _startHidden = false;
                Shown = true;
                transform.localScale = new Vector3(1f, 1f, 1f);
                return;
            }
            if (Placement == null || !Placement.IsPlaced)
            {
                StartHidden();
                return;
            }
            Shown = show;
            _icon = icon;
            Placement.Arrive();
            if (!_moving)
            {
                if (show)
                {
                    Placement.enabled = true; // takes note of a recenter it missed
                    gameObject.SetActive(true);
                }
                _homePosition = transform.position;
                _homeRotation = transform.rotation;
                _show = show ? 0f : 1f;
                _moving = true;
                Placement.enabled = false; // lets go of the handle, too
            }
            Animate();
        }

        void LateUpdate()
        {
            if (_startHidden && Placement != null && Placement.IsPlaced)
            {
                _startHidden = false;
                transform.localScale = new Vector3(1f, 1f, 1f);
                Placement.enabled = false;
                gameObject.SetActive(false);
                return;
            }
            if (_size != _sizeTo) Resize();
            if (!_moving) return;
            _show = Mathf.Clamp01(_show + (Shown ? 1f : -1f) * Time.unscaledDeltaTime / ShowSeconds);
            Animate();
            if (_show != (Shown ? 1f : 0f)) return;

            _moving = false;
            transform.SetPositionAndRotation(_homePosition, _homeRotation);
            transform.localScale = new Vector3(1f, 1f, 1f);
            if (Shown) Placement.enabled = true;
            else gameObject.SetActive(false);
        }

        void Animate()
        {
            float t = _show * _show * (3f - 2f * _show), s = Mathf.Lerp(ShrunkTo, 1f, t);
            transform.SetPositionAndRotation(Vector3.Lerp(_icon.position, _homePosition, t), _homeRotation);
            transform.localScale = new Vector3(s, s, s);
        }

        /// <summary>Builds the glass and the title row (set Width and Depth first). Returns z below the title.</summary>
        protected float BuildChrome(string title, float left, float z)
        {
            BuildFrame();

            float titleZ = z - TitleRow / 2f;
            Look.Label(Controls, "Title", new Vector3(left + 0.06f, GlassTop, titleZ), new Vector2(0.12f, TitleRow),
                S.LabelCap, TextAlignmentOptions.Left, Look.Text).text =
                $"{title}  <color=#9AA0A8>{(workspace == WorkspaceKind.Perform ? "Perform" : "Produce")}</color>";
            _status = Look.Label(Controls, "Status", new Vector3(Width / 2f - Pad - 0.08f, GlassTop, titleZ),
                new Vector2(0.16f, TitleRow), S.LabelCap * 0.8f, TextAlignmentOptions.Right, Look.TextDim);
            return z - TitleRow - TitleGap;
        }

        /// <summary>The glass, its light edge and the move handle (set Width and Depth first).</summary>
        protected void BuildFrame()
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "Glass";
            Destroy(slab.GetComponent<Collider>()); // the Editor mouse pointer should hit tiles, not glass
            slab.transform.SetParent(transform, false);
            var r = slab.GetComponent<Renderer>();
            if (Look.GlassMaterial != null) r.sharedMaterial = Look.GlassMaterial;
            else if (Look.Solid != null) r.sharedMaterial = Look.Solid; // no glass material: an opaque dark slab
            if (Look.GlassMaterial != null) Look.MakeGlass(r);
            else Look.SetColor(r, new Color(0.07f, 0.07f, 0.08f));
            Glass = r;
            for (int i = 0; i < 4; i++) _edge[i] = Look.Shape(transform, "Edge", ShapeMesh.Box(1f, 1f), Look.Edge * 0.8f);
            _handle = MoveHandle.Create(transform, Vector3.zero);
            SetExtent(Depth / 2f, -Depth / 2f);
        }

        /// <summary>Sizes the glass to reach from its far to its near edge. The handle follows the near one.</summary>
        protected void SetExtent(float far, float near)
        {
            float middle = (far + near) / 2f, depth = far - near, y = GlassTop + 0.0002f;
            float width = Width - Trim, x = -Trim / 2f, side = (width - EdgeLine) / 2f;
            Glass.transform.localScale = new Vector3(width, GlassThickness, depth);
            Glass.transform.localPosition = new Vector3(x, GlassTop - GlassThickness / 2f - 0.0005f, middle);
            SetEdge(0, new Vector3(x, y, far - EdgeLine / 2f), width, EdgeLine);
            SetEdge(1, new Vector3(x, y, near + EdgeLine / 2f), width, EdgeLine);
            SetEdge(2, new Vector3(x - side, y, middle), EdgeLine, depth);
            SetEdge(3, new Vector3(x + side, y, middle), EdgeLine, depth);
            _handle.transform.localPosition = new Vector3(x, GlassTop, near - MoveHandle.FromEdge);
        }

        /// <summary>Makes the glass narrower by this much, and moves the status and the handle along.</summary>
        protected void SetTrim(float trim)
        {
            if (_status != null) _status.transform.localPosition += new Vector3(Trim - trim, 0, 0);
            Trim = trim;
            SetExtent(Depth / 2f, -Depth / 2f);
        }

        void SetEdge(int i, Vector3 at, float w, float d)
        {
            _edge[i].transform.localPosition = at;
            _edge[i].transform.localScale = new Vector3(w, 1f, d);
        }

        /// <summary>Makes the panel movable and remembers its place under this id. Call after BuildChrome.</summary>
        protected void AddPlacement(string id, bool remembered = true)
        {
            Placement = gameObject.AddComponent<PanelPlacement>();
            Placement.panelId = id;
            Placement.hands = hands;
            Placement.handle = _handle;
            _handle.Attach(Placement);
            Placement.size = new Vector2(Width, Depth);
            Placement.remembered = remembered;
            if (OpenAt != null) Placement.PutAt(OpenAt.Value);
        }

        /// <summary>The four arrows that move the window over the tracks: a bank back, one back, one on, a bank on.</summary>
        protected void AddTrackNav(float left, float z)
        {
            AddNav("Tracks -8", left, z, ShapeMesh.DoubleTriangle(0.008f, new Vector2(-1, 0)), -8, 0, 0);
            AddNav("Tracks -1", left, z, ShapeMesh.Triangle(0.006f, new Vector2(-1, 0)), -1, 0, 1);
            AddNav("Tracks +1", left, z, ShapeMesh.Triangle(0.006f, new Vector2(1, 0)), 1, 0, 2);
            AddNav("Tracks +8", left, z, ShapeMesh.DoubleTriangle(0.008f, new Vector2(1, 0)), 8, 0, 3);
        }

        protected void AddNav(string name, float x0, float z, Mesh icon, int dTracks, int dScenes, int index)
        {
            float x = x0 + NavButtonW / 2f + index * (NavButtonW + NavGap);
            var b = PanelButton.Create(Controls, name, new Vector3(x, 0, z), new Vector2(NavButtonW, S.Button));
            b.WithIcon(icon);
            b.Clicked += () => live.MoveRing(dTracks, dScenes);
            Nav.Add((b, dTracks, dScenes));
        }

        /// <summary>Status, edge and press depth. Returns how bright to draw: 1, or 0.4 while Live is away.</summary>
        protected float UpdateChrome(bool connected)
        {
            // Here and not in Start, because the panels start in any order.
            if (Placement != null && leftOf != null) Placement.leftOf = leftOf.Placement;
            if (Placement != null && rightOf != null) Placement.rightOf = rightOf.Placement;
            if (Placement != null) Attach();
            bool underWay = _moving || _startHidden || _size != 1f || (Placement != null && Placement.Gliding);
            foreach (var t in Targets) t.asleep = underWay; // small, it could end up right under the finger
            foreach (var t in Targets) t.tap.pressDepth = pressDepth; // tunable while playing

            bool grabbed = Placement != null && Placement.IsGrabbed;
            foreach (var e in _edge) Look.SetColor(e, grabbed || Focused ? Look.Cyan : Look.Edge * 0.8f);

            if (_status == null) return CoverDim;
            if (connected)
            {
                _status.text = $"<color=#5BD17A>Live</color>   {live.Tempo:0.0} BPM";
                _status.color = Look.TextDim;
            }
            else
            {
                _status.text = "Reconnecting";
                _status.color = LostAmber;
            }
            return (connected ? 1f : 0.4f) * CoverDim; // spec: on a drop, panels dim to 40% and ignore touches
        }

        /// <summary>Tells the placement where this panel goes when it stands above or below another.</summary>
        void Attach()
        {
            if (aboveOf != null && aboveOf.Placement != null)
            {
                float room = aboveOf.RestFar + MoveHandle.Clearance;
                Placement.attachTo = aboveOf.Placement;
                Placement.attachAt = room + Depth / 2f;
                // The pair lines up with the far edge of the panel beside it, so this one isn't out of reach.
                if (aboveOf.leftOf != null) aboveOf.Placement.slide = Mathf.Max(0f, room + Depth - aboveOf.leftOf.Depth / 2f);
            }
            else if (belowOf != null && belowOf.Placement != null)
            {
                Placement.attachTo = belowOf.Placement;
                Placement.attachAt = -(belowOf.Depth / 2f + MoveHandle.Clearance + BelowGap + Depth / 2f);
            }
        }

        protected void UpdateNav(bool connected, float dim)
        {
            foreach (var (button, dt, ds) in Nav)
            {
                bool can = connected && live.CanMove(dt, ds);
                button.Target.interactable = can;
                button.Target.baseColor = Look.ButtonBody * dim;
                button.SetIconColor((can ? Look.Text : Look.Outline) * dim);
            }
        }

        protected static void SetText(TextMeshPro t, string s)
        {
            if (t != null && t.text != s) t.text = s ?? "";
        }
    }
}
