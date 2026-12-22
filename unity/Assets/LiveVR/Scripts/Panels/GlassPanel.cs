using System.Collections.Generic;
using LiveVR.Input;
using LiveVR.Interaction;
using LiveVR.Net;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// What every LiveVR panel shares: the smoked glass slab with its light edge, the title
    /// row (name, workspace, connection status, grab bar), window arrows, remembered
    /// placement, and dimming while Live is away.
    ///
    /// A panel lies in its local XZ plane, tops of tiles at y = 0 facing +Y, reading from the
    /// far edge (+Z) toward the user.
    /// </summary>
    public abstract class GlassPanel : MonoBehaviour
    {
        public LiveClient live;
        public IsdkHandFingertips hands;
        public WorkspaceKind workspace = WorkspaceKind.Perform;
        [Tooltip("How far past a tile's surface a fingertip must go to press, meters. 0 if the panel sits on a desk.")]
        public float pressDepth = 0.006f;
        [Tooltip("Optional: on first use, open to the left of this panel.")]
        public GlassPanel leftOf;

        protected const float Pad = 0.014f, TopPad = 0.009f, BottomPad = 0.010f, TitleRow = 0.012f, TitleGap = 0.006f, HeaderRow = 0.009f;
        protected const float NavButtonW = 0.022f, NavGap = 0.006f;
        protected const float GlassThickness = 0.004f, TileThickness = 0.012f;
        protected const float GlassTop = -TileThickness;

        static readonly Color Amber = new Color(1f, 0.69f, 0.23f);

        protected Workspace.Sizes S;
        protected float Width, Depth;
        /// <summary>Every button and tile on the panel, so they share the press depth.</summary>
        protected PokeTarget[] Targets = new PokeTarget[0];
        protected readonly List<(PanelButton button, int dTracks, int dScenes)> Nav = new List<(PanelButton, int, int)>();

        MeshRenderer _edge, _grabBar;
        TextMeshPro _status;
        Transform _grab;

        public PanelPlacement Placement { get; private set; }

        /// <summary>Builds the glass and the title row (set Width and Depth first). Returns z below the title.</summary>
        protected float BuildChrome(string title, float left, float z)
        {
            BuildGlass();

            float titleZ = z - TitleRow / 2f;
            Look.Label(transform, "Title", new Vector3(left + 0.06f, GlassTop, titleZ), new Vector2(0.12f, TitleRow),
                S.LabelCap, TextAlignmentOptions.Left, Look.Text).text =
                $"{title}  <color=#9AA0A8>{(workspace == WorkspaceKind.Perform ? "Perform" : "Produce")}</color>";
            float grabW = 0.056f;
            _grab = new GameObject("Grab bar").transform;
            _grab.SetParent(transform, false);
            _grab.localPosition = new Vector3(Width / 2f - Pad - grabW / 2f, GlassTop, titleZ);
            _grabBar = Look.Shape(_grab, "Bar", ShapeMesh.Box(grabW, 0.007f), Look.Edge, 0.001f);
            _status = Look.Label(transform, "Status", new Vector3(Width / 2f - Pad - grabW - 0.008f - 0.08f, GlassTop, titleZ),
                new Vector2(0.16f, TitleRow), S.LabelCap * 0.8f, TextAlignmentOptions.Right, Look.TextDim);
            return z - TitleRow - TitleGap;
        }

        void BuildGlass()
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "Glass";
            Destroy(slab.GetComponent<Collider>()); // the Editor mouse pointer should hit tiles, not glass
            slab.transform.SetParent(transform, false);
            slab.transform.localScale = new Vector3(Width, GlassThickness, Depth);
            slab.transform.localPosition = new Vector3(0, GlassTop - GlassThickness / 2f - 0.0005f, 0);
            var r = slab.GetComponent<Renderer>();
            if (Look.GlassMaterial != null) r.sharedMaterial = Look.GlassMaterial;
            else if (Look.Solid != null) r.sharedMaterial = Look.Solid; // no glass material: an opaque dark slab
            Look.SetColor(r, Look.GlassMaterial != null ? Look.Glass : new Color(0.07f, 0.07f, 0.08f));
            _edge = Look.Shape(transform, "Edge", ShapeMesh.Frame(Width, Depth, 0.0008f), Look.Edge * 0.8f, GlassTop + 0.0002f);
        }

        /// <summary>Makes the panel movable and remembers its place under this id. Call after BuildChrome.</summary>
        protected void AddPlacement(string id)
        {
            Placement = gameObject.AddComponent<PanelPlacement>();
            Placement.panelId = id;
            Placement.hands = hands;
            Placement.grabBar = _grab;
            Placement.size = new Vector2(Width, Depth);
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
            var b = PanelButton.Create(transform, name, new Vector3(x, 0, z), new Vector2(NavButtonW, S.Button));
            b.WithIcon(icon);
            b.Clicked += () => live.MoveRing(dTracks, dScenes);
            Nav.Add((b, dTracks, dScenes));
        }

        /// <summary>Status, edge and press depth. Returns how bright to draw: 1, or 0.4 while Live is away.</summary>
        protected float UpdateChrome(bool connected)
        {
            // Here and not in Start, because the panels start in any order.
            if (Placement != null && leftOf != null) Placement.leftOf = leftOf.Placement;
            foreach (var t in Targets) t.tap.pressDepth = pressDepth; // tunable while playing

            bool grabbed = Placement != null && Placement.IsGrabbed;
            Look.SetColor(_edge, grabbed ? Look.Cyan : Look.Edge * 0.8f);
            Look.SetColor(_grabBar, grabbed ? Look.Cyan : Look.Edge);

            if (connected)
            {
                _status.text = $"<color=#5BD17A>Live</color>   {live.Tempo:0.0} BPM";
                _status.color = Look.TextDim;
            }
            else
            {
                _status.text = "Reconnecting to Live...";
                _status.color = Amber;
            }
            return connected ? 1f : 0.4f; // spec: on a drop, panels dim to 40% and ignore touches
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
