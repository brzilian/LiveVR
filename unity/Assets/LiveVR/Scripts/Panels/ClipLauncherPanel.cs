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
    ///   Session · Perform                                     Live 120.0 BPM
    ///   Drums    Bass     Keys    ...                                 Scenes
    ///   [clip]   [clip]   [clip]  ...                                 [scene 1]
    ///   ...                                                           ...
    ///   [stop]   [stop]   [stop]  ...                                 [stop all]
    ///   [<<] [<] [>] [>>]    Tracks 1-8 of 12 · Scenes 1-8 of 20     [^^] [^] [v] [vv]
    ///                        (=== move handle ===)
    ///
    /// Tap a clip to launch it with Live's launch quantization, tap a scene to launch the
    /// row, tap a track's stop button to stop it. The arrows move the window by one track
    /// or scene, the double arrows by a bank of eight. Live draws the same window as a
    /// colored box in its Session view.
    ///
    /// The panel lies in its local XZ plane, tile tops at y = 0 facing +Y, scenes running
    /// from the far edge (+Z) toward you, like Live's Session view read top to bottom.
    /// </summary>
    public class ClipLauncherPanel : GlassPanel
    {
        const float SceneGapExtra = 0.004f;

        TextMeshPro _position;
        TextMeshPro[] _trackNames;
        MeshRenderer[] _trackBars;
        ClipTile[,] _tiles;
        PokeTarget[,] _tileTargets;
        PanelButton[] _stops;
        PanelButton[] _scenes;
        TextMeshPro[] _sceneNames;
        PanelButton _stopAll;

        void Start()
        {
            S = Workspace.For(workspace);
            int cols = live.width, rows = live.height;
            float pitchX = S.ClipW + S.ClipGap, pitchZ = S.ClipD + S.ClipGap;
            float gridW = cols * pitchX + SceneGapExtra + S.ClipW;   // tracks + scene column
            float gridD = rows * S.ClipD + (rows - 1) * S.ClipGap;
            Width = gridW + 2 * Pad;
            Depth = TopPad + TitleRow + 0.006f + HeaderRow + 0.004f + gridD + S.ClipGap + S.Button + S.ClipGap + S.Button + BottomPad;

            float left = -Width / 2f + Pad;
            float colX(int c) => left + S.ClipW / 2f + c * pitchX;
            float sceneX = left + cols * pitchX + SceneGapExtra + S.ClipW / 2f;
            float z = Depth / 2f - TopPad; // running cursor from the far edge toward the user

            z = BuildChrome("Session", left, z);

            // Track names in their color, with a thin color bar.
            float headerZ = z - HeaderRow / 2f;
            _trackNames = new TextMeshPro[cols];
            _trackBars = new MeshRenderer[cols];
            for (int c = 0; c < cols; c++)
            {
                _trackNames[c] = Look.Label(transform, $"Track {c}", new Vector3(colX(c), GlassTop, headerZ + 0.0015f),
                    new Vector2(S.ClipW, HeaderRow), S.LabelCap * 0.8f, TextAlignmentOptions.Left, Look.Text);
                var bar = new GameObject($"Track {c} color").transform;
                bar.SetParent(transform, false);
                bar.localPosition = new Vector3(colX(c), GlassTop, z - HeaderRow + 0.001f);
                _trackBars[c] = Look.Shape(bar, "Bar", ShapeMesh.Box(S.ClipW, 0.0015f), Look.Outline, 0.001f);
            }
            Look.Label(transform, "Scenes", new Vector3(sceneX, GlassTop, headerZ + 0.0015f), new Vector2(S.ClipW, HeaderRow),
                S.LabelCap * 0.8f, TextAlignmentOptions.Left, Look.TextDim).text = "Scenes";
            z -= HeaderRow + 0.004f;

            // The clip grid and the scene column.
            _tiles = new ClipTile[cols, rows];
            _tileTargets = new PokeTarget[cols, rows];
            _scenes = new PanelButton[rows];
            _sceneNames = new TextMeshPro[rows];
            for (int r = 0; r < rows; r++)
            {
                float rz = z - S.ClipD / 2f - r * pitchZ;
                for (int c = 0; c < cols; c++)
                {
                    var go = new GameObject($"Clip {c},{r}");
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = new Vector3(colX(c), 0, rz);
                    var target = go.AddComponent<PokeTarget>();
                    target.size = new Vector2(S.ClipW, S.ClipD);
                    target.thickness = TileThickness;
                    target.margin = 0.002f; // with an 8 mm gap, neighbors' touch areas don't overlap
                    target.hoverTint = false;
                    // Clip launches stay on contact only: a false early launch is worse than a late one.
                    target.tap.predict = false;
                    var tile = go.AddComponent<ClipTile>();
                    tile.live = live;
                    tile.column = c;
                    tile.row = r;
                    tile.capHeight = S.LabelCap * 0.7f;
                    _tiles[c, r] = tile;
                    _tileTargets[c, r] = target;
                }
                int row = r;
                var scene = PanelButton.Create(transform, $"Scene {r}", new Vector3(sceneX, 0, rz), new Vector2(S.ClipW, S.ClipD));
                scene.Target.thickness = TileThickness;
                scene.WithIcon(ShapeMesh.Triangle(0.0055f, new Vector2(1, 0)), new Vector3(-S.ClipW / 2f + 0.0065f, 0, -S.ClipD / 2f + 0.0065f));
                scene.Clicked += () => live.FireScene(row);
                _scenes[r] = scene;
                _sceneNames[r] = Look.Label(scene.Target.Face, "Name", new Vector3(0.001f, 0, S.ClipD / 2f - 0.0065f),
                    new Vector2(S.ClipW - 0.005f, 0.008f), S.LabelCap * 0.7f, TextAlignmentOptions.Left, Look.Text);
            }
            z -= gridD + S.ClipGap;

            // Stop buttons, and Stop all under the scenes.
            float stopZ = z - S.Button / 2f;
            _stops = new PanelButton[cols];
            var square = ShapeMesh.Box(0.0055f, 0.0055f);
            for (int c = 0; c < cols; c++)
            {
                int col = c;
                var b = PanelButton.Create(transform, $"Stop {c}", new Vector3(colX(c), 0, stopZ), new Vector2(S.ClipW, S.Button));
                b.WithIcon(square);
                b.Clicked += () => live.StopTrack(col);
                _stops[c] = b;
            }
            _stopAll = PanelButton.Create(transform, "Stop all", new Vector3(sceneX, 0, stopZ), new Vector2(S.ClipW, S.Button));
            _stopAll.WithIcon(square, new Vector3(-S.ClipW / 2f + 0.0065f, 0, 0))
                    .WithLabel(S.LabelCap * 0.6f, new Vector3(0.004f, 0, 0));
            _stopAll.Text.text = "Stop all";
            _stopAll.Clicked += () => live.StopAllClips();
            z -= S.Button + S.ClipGap;

            // Bank arrows: one step or a bank of eight.
            float navZ = z - S.Button / 2f;
            float right = Width / 2f - Pad;
            AddTrackNav(left, navZ);
            float sceneNavLeft = right - 4 * NavButtonW - 3 * NavGap;
            AddNav("Scenes -8", sceneNavLeft, navZ, ShapeMesh.DoubleTriangle(0.008f, new Vector2(0, 1)), 0, -8, 0);
            AddNav("Scenes -1", sceneNavLeft, navZ, ShapeMesh.Triangle(0.006f, new Vector2(0, 1)), 0, -1, 1);
            AddNav("Scenes +1", sceneNavLeft, navZ, ShapeMesh.Triangle(0.006f, new Vector2(0, -1)), 0, 1, 2);
            AddNav("Scenes +8", sceneNavLeft, navZ, ShapeMesh.DoubleTriangle(0.008f, new Vector2(0, -1)), 0, 8, 3);
            float navMid = (left + 4 * NavButtonW + 3 * NavGap + sceneNavLeft) / 2f;
            _position = Look.Label(transform, "Position", new Vector3(navMid, GlassTop, navZ),
                new Vector2(sceneNavLeft - (left + 4 * NavButtonW + 3 * NavGap) - 0.01f, S.Button),
                S.LabelCap * 0.7f, TextAlignmentOptions.Center, Look.TextDim);

            var all = new List<PokeTarget>();
            foreach (var t in _tileTargets) all.Add(t);
            foreach (var b in _scenes) all.Add(b.Target);
            foreach (var b in _stops) all.Add(b.Target);
            all.Add(_stopAll.Target);
            foreach (var n in Nav) all.Add(n.button.Target);
            Targets = all.ToArray();

            AddPlacement("ClipLauncher");
        }

        void Update()
        {
            if (_tiles == null || live == null) return;
            bool connected = live.Connected;
            float dim = UpdateChrome(connected);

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

            UpdateNav(connected, dim);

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
    }
}
