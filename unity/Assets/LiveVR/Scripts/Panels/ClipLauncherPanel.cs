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
    /// The clip launcher (Session mode, spec SES-1 to SES-6): an 8-track by 8-scene window
    /// onto Live's Session view, on a smoked glass panel.
    ///
    ///   Session · Perform                          Live 120.0 BPM   [grab bar]
    ///   Drums    Bass     Keys    ...                                 Scenes
    ///   [clip]   [clip]   [clip]  ...                                 [scene 1]
    ///   ...                                                           ...
    ///   [stop]   [stop]   [stop]  ...                                 [stop all]
    ///   [<<] [<] [>] [>>]    Tracks 1-8 of 12 · Scenes 1-8 of 20     [^^] [^] [v] [vv]
    ///
    /// Tap a clip to launch it with Live's launch quantization, tap a scene to launch the
    /// row, tap a track's stop button to stop it. The arrows move the window by one track
    /// or scene, the double arrows by a bank of eight. Live draws the same window as a
    /// colored box in its Session view.
    ///
    /// The panel lies in its local XZ plane, tile tops at y = 0 facing +Y, scenes running
    /// from the far edge (+Z) toward you, like Live's Session view read top to bottom.
    /// </summary>
    public class ClipLauncherPanel : MonoBehaviour
    {
        public LiveClient live;
        public IsdkHandFingertips hands;
        public WorkspaceKind workspace = WorkspaceKind.Perform;
        [Tooltip("How far past a tile's surface a fingertip must go to press, meters. 0 if the panel sits on a desk.")]
        public float pressDepth = 0.006f;

        const float Pad = 0.014f, TopPad = 0.009f, BottomPad = 0.010f, TitleRow = 0.012f, HeaderRow = 0.009f;
        const float SceneGapExtra = 0.004f, NavButtonW = 0.022f, NavGap = 0.006f;
        const float GlassThickness = 0.004f, TileThickness = 0.012f;

        static readonly Color Amber = new Color(1f, 0.69f, 0.23f);

        Workspace.Sizes _s;
        float _width, _depth;
        float GlassTop => -TileThickness;

        MeshRenderer _edge, _grabBar;
        TextMeshPro _status, _position;
        TextMeshPro[] _trackNames;
        MeshRenderer[] _trackBars;
        ClipTile[,] _tiles;
        PokeTarget[,] _tileTargets;
        PanelButton[] _stops;
        PanelButton[] _scenes;
        TextMeshPro[] _sceneNames;
        PanelButton _stopAll;
        readonly List<(PanelButton button, int dTracks, int dScenes)> _nav = new List<(PanelButton, int, int)>();
        PanelPlacement _placement;
        PokeTarget[] _allTargets;

        public PanelPlacement Placement => _placement;

        void Start()
        {
            _s = Workspace.For(workspace);
            int cols = live.width, rows = live.height;
            float pitchX = _s.ClipW + _s.ClipGap, pitchZ = _s.ClipD + _s.ClipGap;
            float gridW = cols * pitchX + SceneGapExtra + _s.ClipW;   // tracks + scene column
            float gridD = rows * _s.ClipD + (rows - 1) * _s.ClipGap;
            _width = gridW + 2 * Pad;
            _depth = TopPad + TitleRow + 0.006f + HeaderRow + 0.004f + gridD + _s.ClipGap + _s.Button + _s.ClipGap + _s.Button + BottomPad;

            float left = -_width / 2f + Pad;
            float colX(int c) => left + _s.ClipW / 2f + c * pitchX;
            float sceneX = left + cols * pitchX + SceneGapExtra + _s.ClipW / 2f;
            float z = _depth / 2f - TopPad; // running cursor from the far edge toward the user

            BuildGlass();

            // Title row: name and workspace, connection status, grab bar.
            float titleZ = z - TitleRow / 2f;
            Look.Label(transform, "Title", new Vector3(left + 0.06f, GlassTop, titleZ), new Vector2(0.12f, TitleRow),
                _s.LabelCap, TextAlignmentOptions.Left, Look.Text).text =
                workspace == WorkspaceKind.Perform ? "Session  <color=#9AA0A8>Perform</color>" : "Session  <color=#9AA0A8>Produce</color>";
            float grabW = 0.056f;
            var grab = new GameObject("Grab bar").transform;
            grab.SetParent(transform, false);
            grab.localPosition = new Vector3(_width / 2f - Pad - grabW / 2f, GlassTop, titleZ);
            _grabBar = Look.Shape(grab, "Bar", ShapeMesh.Box(grabW, 0.007f), Look.Edge, 0.001f);
            _status = Look.Label(transform, "Status", new Vector3(_width / 2f - Pad - grabW - 0.008f - 0.08f, GlassTop, titleZ),
                new Vector2(0.16f, TitleRow), _s.LabelCap * 0.8f, TextAlignmentOptions.Right, Look.TextDim);
            z -= TitleRow + 0.006f;

            // Track names in their color, with a thin color bar.
            float headerZ = z - HeaderRow / 2f;
            _trackNames = new TextMeshPro[cols];
            _trackBars = new MeshRenderer[cols];
            for (int c = 0; c < cols; c++)
            {
                _trackNames[c] = Look.Label(transform, $"Track {c}", new Vector3(colX(c), GlassTop, headerZ + 0.0015f),
                    new Vector2(_s.ClipW, HeaderRow), _s.LabelCap * 0.8f, TextAlignmentOptions.Left, Look.Text);
                var bar = new GameObject($"Track {c} color").transform;
                bar.SetParent(transform, false);
                bar.localPosition = new Vector3(colX(c), GlassTop, z - HeaderRow + 0.001f);
                _trackBars[c] = Look.Shape(bar, "Bar", ShapeMesh.Box(_s.ClipW, 0.0015f), Look.Outline, 0.001f);
            }
            Look.Label(transform, "Scenes", new Vector3(sceneX, GlassTop, headerZ + 0.0015f), new Vector2(_s.ClipW, HeaderRow),
                _s.LabelCap * 0.8f, TextAlignmentOptions.Left, Look.TextDim).text = "Scenes";
            z -= HeaderRow + 0.004f;

            // The clip grid and the scene column.
            _tiles = new ClipTile[cols, rows];
            _tileTargets = new PokeTarget[cols, rows];
            _scenes = new PanelButton[rows];
            _sceneNames = new TextMeshPro[rows];
            for (int r = 0; r < rows; r++)
            {
                float rz = z - _s.ClipD / 2f - r * pitchZ;
                for (int c = 0; c < cols; c++)
                {
                    var go = new GameObject($"Clip {c},{r}");
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = new Vector3(colX(c), 0, rz);
                    var target = go.AddComponent<PokeTarget>();
                    target.size = new Vector2(_s.ClipW, _s.ClipD);
                    target.thickness = TileThickness;
                    target.margin = 0.002f; // with an 8 mm gap, neighbors' touch areas don't overlap
                    target.hoverTint = false;
                    // Clip launches stay on contact only: a false early launch is worse than a late one.
                    target.tap.predict = false;
                    var tile = go.AddComponent<ClipTile>();
                    tile.live = live;
                    tile.column = c;
                    tile.row = r;
                    tile.capHeight = _s.LabelCap * 0.7f;
                    _tiles[c, r] = tile;
                    _tileTargets[c, r] = target;
                }
                int row = r;
                var scene = PanelButton.Create(transform, $"Scene {r}", new Vector3(sceneX, 0, rz), new Vector2(_s.ClipW, _s.ClipD));
                scene.Target.thickness = TileThickness;
                scene.WithIcon(ShapeMesh.Triangle(0.0055f, new Vector2(1, 0)), new Vector3(-_s.ClipW / 2f + 0.0065f, 0, -_s.ClipD / 2f + 0.0065f));
                scene.Clicked += () => live.FireScene(row);
                _scenes[r] = scene;
                _sceneNames[r] = Look.Label(scene.Target.Face, "Name", new Vector3(0.001f, 0, _s.ClipD / 2f - 0.0065f),
                    new Vector2(_s.ClipW - 0.005f, 0.008f), _s.LabelCap * 0.7f, TextAlignmentOptions.Left, Look.Text);
            }
            z -= gridD + _s.ClipGap;

            // Stop buttons, and Stop all under the scenes.
            float stopZ = z - _s.Button / 2f;
            _stops = new PanelButton[cols];
            var square = ShapeMesh.Box(0.0055f, 0.0055f);
            for (int c = 0; c < cols; c++)
            {
                int col = c;
                var b = PanelButton.Create(transform, $"Stop {c}", new Vector3(colX(c), 0, stopZ), new Vector2(_s.ClipW, _s.Button));
                b.WithIcon(square);
                b.Clicked += () => live.StopTrack(col);
                _stops[c] = b;
            }
            _stopAll = PanelButton.Create(transform, "Stop all", new Vector3(sceneX, 0, stopZ), new Vector2(_s.ClipW, _s.Button));
            _stopAll.WithIcon(square, new Vector3(-_s.ClipW / 2f + 0.0065f, 0, 0))
                    .WithLabel(_s.LabelCap * 0.6f, new Vector3(0.004f, 0, 0));
            _stopAll.Text.text = "Stop all";
            _stopAll.Clicked += () => live.StopAllClips();
            z -= _s.Button + _s.ClipGap;

            // Bank arrows: one step or a bank of eight.
            float navZ = z - _s.Button / 2f;
            float right = _width / 2f - Pad;
            AddNav("Tracks -8", left, navZ, ShapeMesh.DoubleTriangle(0.008f, new Vector2(-1, 0)), -8, 0, 0);
            AddNav("Tracks -1", left, navZ, ShapeMesh.Triangle(0.006f, new Vector2(-1, 0)), -1, 0, 1);
            AddNav("Tracks +1", left, navZ, ShapeMesh.Triangle(0.006f, new Vector2(1, 0)), 1, 0, 2);
            AddNav("Tracks +8", left, navZ, ShapeMesh.DoubleTriangle(0.008f, new Vector2(1, 0)), 8, 0, 3);
            float sceneNavLeft = right - 4 * NavButtonW - 3 * NavGap;
            AddNav("Scenes -8", sceneNavLeft, navZ, ShapeMesh.DoubleTriangle(0.008f, new Vector2(0, 1)), 0, -8, 0);
            AddNav("Scenes -1", sceneNavLeft, navZ, ShapeMesh.Triangle(0.006f, new Vector2(0, 1)), 0, -1, 1);
            AddNav("Scenes +1", sceneNavLeft, navZ, ShapeMesh.Triangle(0.006f, new Vector2(0, -1)), 0, 1, 2);
            AddNav("Scenes +8", sceneNavLeft, navZ, ShapeMesh.DoubleTriangle(0.008f, new Vector2(0, -1)), 0, 8, 3);
            float navMid = (left + 4 * NavButtonW + 3 * NavGap + sceneNavLeft) / 2f;
            _position = Look.Label(transform, "Position", new Vector3(navMid, GlassTop, navZ),
                new Vector2(sceneNavLeft - (left + 4 * NavButtonW + 3 * NavGap) - 0.01f, _s.Button),
                _s.LabelCap * 0.7f, TextAlignmentOptions.Center, Look.TextDim);

            var all = new List<PokeTarget>();
            foreach (var t in _tileTargets) all.Add(t);
            foreach (var b in _scenes) all.Add(b.Target);
            foreach (var b in _stops) all.Add(b.Target);
            all.Add(_stopAll.Target);
            foreach (var n in _nav) all.Add(n.button.Target);
            _allTargets = all.ToArray();

            _placement = gameObject.AddComponent<PanelPlacement>();
            _placement.panelId = "ClipLauncher";
            _placement.hands = hands;
            _placement.grabBar = grab;
        }

        void AddNav(string name, float x0, float z, Mesh icon, int dTracks, int dScenes, int index)
        {
            float x = x0 + NavButtonW / 2f + index * (NavButtonW + NavGap);
            var b = PanelButton.Create(transform, name, new Vector3(x, 0, z), new Vector2(NavButtonW, _s.Button));
            b.WithIcon(icon);
            b.Clicked += () => live.MoveRing(dTracks, dScenes);
            _nav.Add((b, dTracks, dScenes));
        }

        void BuildGlass()
        {
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "Glass";
            Destroy(slab.GetComponent<Collider>()); // the Editor mouse pointer should hit tiles, not glass
            slab.transform.SetParent(transform, false);
            slab.transform.localScale = new Vector3(_width, GlassThickness, _depth);
            slab.transform.localPosition = new Vector3(0, GlassTop - GlassThickness / 2f - 0.0005f, 0);
            var r = slab.GetComponent<Renderer>();
            if (Look.GlassMaterial != null) r.sharedMaterial = Look.GlassMaterial;
            else if (Look.Solid != null) r.sharedMaterial = Look.Solid; // no glass material: an opaque dark slab
            Look.SetColor(r, Look.GlassMaterial != null ? Look.Glass : new Color(0.07f, 0.07f, 0.08f));
            _edge = Look.Shape(transform, "Edge", ShapeMesh.Frame(_width, _depth, 0.0008f), Look.Edge * 0.8f, GlassTop + 0.0002f);
        }

        void Update()
        {
            if (_tiles == null || live == null) return;
            bool connected = live.Connected;
            foreach (var t in _allTargets) t.tap.pressDepth = pressDepth; // tunable while playing
            float dim = connected ? 1f : 0.4f; // spec: on a drop, panels dim to 40% and ignore touches

            bool grabbed = _placement != null && _placement.IsGrabbed;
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

            bool beatOn = BeatOn();
            int cols = live.width, rows = live.height;
            for (int c = 0; c < cols; c++)
            {
                var track = live.Tracks[c];
                bool exists = track.Exists;
                var color = LiveClient.ToColor(track.Rgb);
                SetText(_trackNames[c], track.Name);
                _trackNames[c].color = (exists ? Color.Lerp(color, Color.white, 0.25f) : Look.TextDim) * dim;
                _trackBars[c].enabled = exists;
                Look.SetColor(_trackBars[c], color * dim);

                for (int r = 0; r < rows; r++)
                {
                    _tiles[c, r].dim = dim;
                    _tileTargets[c, r].interactable = connected && exists;
                }

                var stop = _stops[c];
                stop.Target.interactable = connected && exists;
                stop.Target.showBody = exists;
                if (stop.Icon != null) stop.Icon.enabled = exists;
                bool playing = track.Stop == LiveClient.TrackStop.Playing;
                bool stopping = track.Stop == LiveClient.TrackStop.Stopping;
                // Lit while there is something to stop; blinks once a stop is queued.
                bool hot = playing || (stopping && beatOn);
                stop.Target.baseColor = (hot ? color * 0.55f : Look.ButtonBody) * dim;
                stop.SetIconColor((hot ? Color.white : Look.TextDim) * dim);
            }

            for (int r = 0; r < rows; r++)
            {
                var scene = live.Scenes[r];
                var b = _scenes[r];
                b.Target.interactable = connected && scene.Exists;
                b.Target.showBody = scene.Exists;
                Color body = scene.Rgb >= 0 ? LiveClient.ToColor(scene.Rgb) * 0.55f : Look.ButtonBody;
                if (scene.Queued && beatOn) body = scene.Rgb >= 0 ? LiveClient.ToColor(scene.Rgb) : Color.Lerp(Look.ButtonBody, Color.white, 0.35f);
                b.Target.baseColor = body * dim;
                var ink = Look.TextOn(body);
                if (b.Icon != null) b.Icon.enabled = scene.Exists;
                b.SetIconColor(ink * dim);
                SetText(_sceneNames[r], scene.Exists ? scene.Name : "");
                _sceneNames[r].color = ink * dim;
            }

            _stopAll.Target.interactable = connected;
            _stopAll.Target.baseColor = Look.ButtonBody * dim;
            _stopAll.SetIconColor(Look.Text * dim);
            _stopAll.Text.color = Look.Text * dim;

            foreach (var (button, dt, ds) in _nav)
            {
                bool can = connected && live.CanMove(dt, ds);
                button.Target.interactable = can;
                button.Target.baseColor = Look.ButtonBody * dim;
                button.SetIconColor((can ? Look.Text : Look.Outline) * dim);
            }

            if (live.TrackCount > 0 || live.SceneCount > 0)
            {
                int t0 = live.TrackOffset + 1, t1 = Mathf.Min(live.TrackOffset + cols, live.TrackCount);
                int s0 = live.SceneOffset + 1, s1 = Mathf.Min(live.SceneOffset + rows, live.SceneCount);
                SetText(_position, $"Tracks {t0}-{t1} of {live.TrackCount}     Scenes {s0}-{s1} of {live.SceneCount}");
            }
            else SetText(_position, "");
        }

        bool BeatOn()
        {
            float phase = live.BeatPhase();
            if (phase < 0f) phase = Mathf.Repeat(Time.unscaledTime * 2f, 1f);
            return phase < 0.5f;
        }

        static void SetText(TextMeshPro t, string s)
        {
            if (t != null && t.text != s) t.text = s ?? "";
        }
    }
}
