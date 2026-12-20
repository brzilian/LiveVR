using LiveVR.Input;
using LiveVR.Interaction;
using LiveVR.Net;
using LiveVR.UI;
using UnityEngine;

namespace LiveVR
{
    /// <summary>
    /// Phase 0 spike in one component. Add it to an empty GameObject in a scene that
    /// has the Meta camera rig, passthrough and hand tracking, and press Play.
    ///
    /// It builds a small panel: four drum pads (notes 36-39) in front, a 4x4 clip
    /// window behind them, and a latency readout on top. Pinch and hold with the LEFT
    /// hand for 0.8 s to move the panel so the pads sit at your RIGHT index fingertip
    /// (put that fingertip on a desk first for the desk test).
    /// </summary>
    public class SpikeRig : MonoBehaviour
    {
        [Header("Network")]
        [Tooltip("Mac IP. Leave empty to find the bridge automatically.")]
        public string macAddress = "";

        [Header("Pads")]
        public int[] padNotes = { 36, 37, 38, 39 };
        [Range(1, 127)] public int padVelocity = 100;
        [Tooltip("Spec, Perform workspace: 40 mm pads with 12 mm gaps.")]
        public float padSize = 0.04f, padGap = 0.012f;
        [Tooltip("How far past the pad surface a fingertip must go to play, in millimeters. " +
                 "Use 0 for the desk test, where the desk stops the finger at the surface.")]
        [Range(0f, 15f)] public float pressDepthMm = 6f;

        [Header("Look")]
        [Tooltip("URP material for the pads and tiles. Filled in automatically in the Editor; save the scene after.")]
        public Material tileMaterial;

        [Header("Placement")]
        public float distance = 0.42f, belowEyes = 0.28f, tiltDegrees = 35f;
        public float pinchHoldSeconds = 0.8f;

        static readonly Color[] PadColors =
        {
            new Color32(0xFF, 0x5A, 0x4E, 0xFF), new Color32(0xFF, 0xB0, 0x3B, 0xFF),
            new Color32(0x5B, 0xD1, 0x7A, 0xFF), new Color32(0x6A, 0x8C, 0xFF, 0xFF),
        };

        BridgeClient _bridge;
        LiveClient _live;
        IsdkHandFingertips _hands;
        Transform _panel;
        float _pinchStart = -1f;
        bool _placed;

#if UNITY_EDITOR
        // Runs in the Editor when the component is added or the scene loads. Assigning the
        // material here saves it into the scene, so the build includes it.
        void OnValidate()
        {
            if (tileMaterial != null) return;
            tileMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Lit.mat");
            if (tileMaterial == null)
                Debug.LogWarning("[LiveVR] Assign a URP Lit material to SpikeRig > Tile Material.");
            else
                UnityEditor.EditorUtility.SetDirty(this); // so saving the scene keeps it
        }
#endif

        void Awake()
        {
            Application.runInBackground = true;
            if (tileMaterial == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader != null) tileMaterial = new Material(shader);
                Debug.LogWarning("[LiveVR] SpikeRig has no Tile Material; pads may render pink on the Quest.");
            }
            PokeTarget.SharedMaterial = tileMaterial;

            _bridge = gameObject.AddComponent<BridgeClient>();
            _bridge.manualHost = macAddress;
            _live = gameObject.AddComponent<LiveClient>();
            _live.bridge = _bridge;
            _hands = gameObject.AddComponent<IsdkHandFingertips>();

            _panel = new GameObject("LiveVR Panel").transform;
            var pads = BuildPads();
            BuildClipWindow();
            BuildHud();

            var pointer = gameObject.AddComponent<EditorPointer>();
            pointer.keyPads = pads;
        }

        NotePad[] BuildPads()
        {
            var pads = new NotePad[padNotes.Length];
            float pitch = padSize + padGap;
            float x0 = -(padNotes.Length - 1) * pitch / 2f;
            for (int i = 0; i < padNotes.Length; i++)
            {
                var go = new GameObject($"Pad {padNotes[i]}");
                go.transform.SetParent(_panel, false);
                go.transform.localPosition = new Vector3(x0 + i * pitch, 0, 0);
                var target = go.AddComponent<PokeTarget>();
                target.size = new Vector2(padSize, padSize);
                target.baseColor = PadColors[i % PadColors.Length];
                target.pressDepth = pressDepthMm / 1000f;
                // Release 3 mm above the press point, so tracking jitter can't retrigger.
                // At press depth 0 that is 3 mm above the surface (a negative depth).
                target.releaseDepth = target.pressDepth - 0.003f;
                var pad = go.AddComponent<NotePad>();
                pad.bridge = _bridge;
                pad.note = padNotes[i];
                pad.velocity = padVelocity;
                pads[i] = pad;
            }
            return pads;
        }

        void BuildClipWindow()
        {
            // Clip tiles, Perform size 36 x 28 mm. Row 0 (first scene) is farthest away,
            // so the grid reads top to bottom like Live's Session view.
            const float w = 0.036f, d = 0.028f, gap = 0.008f;
            float zNear = padSize / 2f + 0.03f + d / 2f;
            for (int col = 0; col < _live.width; col++)
            for (int row = 0; row < _live.height; row++)
            {
                var go = new GameObject($"Clip {col},{row}");
                go.transform.SetParent(_panel, false);
                go.transform.localPosition = new Vector3(
                    (col - (_live.width - 1) / 2f) * (w + gap), 0,
                    zNear + (_live.height - 1 - row) * (d + gap));
                var target = go.AddComponent<PokeTarget>();
                target.size = new Vector2(w, d);
                target.thickness = 0.008f;
                var tile = go.AddComponent<ClipTile>();
                tile.live = _live;
                tile.column = col;
                tile.row = row;
            }
        }

        void BuildHud()
        {
            var go = new GameObject("Latency HUD");
            go.transform.SetParent(_panel, false);
            float zFar = padSize / 2f + 0.03f + _live.height * 0.036f + 0.02f;
            go.transform.localPosition = new Vector3(-0.11f, 0.01f, zFar);
            go.transform.localRotation = Quaternion.Euler(45f, 0, 0); // lean the text back so it faces up toward the eyes
            var hud = go.AddComponent<LatencyHud>();
            hud.bridge = _bridge;
            hud.live = _live;
            hud.hands = _hands;
        }

        void Update()
        {
            var head = Camera.main != null ? Camera.main.transform : null;
            if (head == null) return;

            // First placement once tracking has settled.
            if (!_placed && Time.timeSinceLevelLoad > 1f)
            {
                PlaceInFront(head);
                _placed = true;
            }

            // Left pinch held: move the pads to the right index fingertip, level, facing you.
            if (_hands.IsPinching(left: true))
            {
                if (_pinchStart < 0) _pinchStart = Time.unscaledTime;
                if (Time.unscaledTime - _pinchStart >= pinchHoldSeconds &&
                    _hands.TryGetIndexTip(left: false, out var tip))
                {
                    var flatForward = Vector3.ProjectOnPlane(tip - head.position, Vector3.up);
                    if (flatForward.sqrMagnitude < 1e-4f) flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
                    // The tip joint sits inside the finger; the pad surface goes at the finger pad.
                    _panel.SetPositionAndRotation(tip - Vector3.up * 0.007f, Quaternion.LookRotation(flatForward.normalized, Vector3.up));
                    _pinchStart = float.MaxValue; // once per pinch
                }
            }
            else _pinchStart = -1f;
        }

        void PlaceInFront(Transform head)
        {
            var flatForward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (flatForward.sqrMagnitude < 1e-4f) flatForward = Vector3.forward;
            flatForward.Normalize();
            var pos = head.position + flatForward * distance - Vector3.up * belowEyes;
            // Tilt the far edge up so the surface faces the user, like an instrument on a stand.
            float tilt = _hands.HasHands ? tiltDegrees : 70f; // steeper in the Editor so the mouse can reach
            _panel.SetPositionAndRotation(pos, Quaternion.LookRotation(flatForward, Vector3.up) * Quaternion.Euler(-tilt, 0, 0));
        }
    }
}
