using System.Collections.Generic;
using LiveVR.Input;
using LiveVR.Interaction;
using LiveVR.Net;
using LiveVR.Panels;
using LiveVR.UI;
using UnityEngine;

namespace LiveVR
{
    /// <summary>
    /// The LiveVR app in one component (Phase 1). Add it to an empty GameObject in a
    /// scene with the Meta camera rig, passthrough and hand tracking, and press Play.
    ///
    /// The first time it opens only the connection panel, to pair with the Mac. After that it
    /// connects to the bridge and the LiveVR Remote Script by itself, and opens the workspace's
    /// panels: the clip launcher, the mixer, the device macros (in Produce the whole device), the pads, the transport bar, in Produce the step sequencer, and the
    /// dock that hides them. The palm menu switches between the two workspaces and opens the settings.
    /// Use it instead of SpikeRig (turn the SpikeRig GameObject off, or use another scene):
    /// both open the same network ports.
    /// </summary>
    public class LiveVRApp : MonoBehaviour
    {
        [Header("Network")]
        [Tooltip("Mac IP, for a network where the app doesn't find your Mac. You can type it in the headset, too.")]
        public string macAddress = "";

        [Header("Workspace")]
        [Tooltip("Perform locks editing actions and uses large targets. The app starts in this one; the palm menu switches it.")]
        public WorkspaceKind workspace = WorkspaceKind.Perform;

        [Header("Panels")]
        public bool showClipLauncher = true;
        public bool showMixer = true;
        [Tooltip("The macros of the selected rack. In Produce the device panel takes their place: every control of the selected device.")]
        public bool showMacros = true;
        [Tooltip("Drum and note pads.")]
        public bool showPads = true;
        [Tooltip("The step sequencer. Only in Produce, straight ahead; the clips are then on its right.")]
        public bool showSequencer = true;
        [Tooltip("The transport bar: play, stop, tempo, and behind More recording, overdub, metronome, tap, undo and launch quantization.")]
        public bool showTransport = true;
        [Tooltip("The dock: an icon per panel that hides it or brings it back.")]
        public bool showDock = true;
        [Tooltip("The palm menu: workspaces, Recenter and settings, beside the hand you don't press with.")]
        public bool showPalmMenu = true;
        [Tooltip("Shrink the mixer to faders and meters while no hand is near it. Untick for the full mixer all the time.")]
        public bool compactMixer = true;
        [Tooltip("Pan sliders on the mixer. The spec keeps pan for Produce; untick to match it.")]
        public bool mixerPan = true;
        [Tooltip("Fader and macro dial feel: how much of a slow finger movement counts. Lower = finer and calmer, 1 = the fader follows your finger exactly. Fast strokes always count in full.")]
        [Range(0.1f, 1f)] public float faderSlowGain = 0.35f;
        [Tooltip("How far past a tile a fingertip must go to press a tile or button or take hold of a fader or dial, mm. Use 0 if you rest the panel on a desk.")]
        [Range(0f, 15f)] public float pressDepthMm = 6f;

        [Header("Hand tracking (applied at start)")]
        [Tooltip("Ask for Fast Motion Mode (high-frequency hand tracking). Also set OVR Manager > Quest Features > Hand Tracking Frequency to High.")]
        public bool fastMotionMode = true;
        [Tooltip("Display refresh rate to request, Hz (Quest 3: 72, 80, 90, 120). 0 leaves the default.")]
        public float displayRefreshHz = 90f;

        [Header("Look (filled in automatically in the Editor; save the scene after)")]
        [Tooltip("Opaque URP Lit material for tiles, buttons and icons.")]
        public Material tileMaterial;
        [Tooltip("Transparent URP material for the smoked glass panels. Made as Assets/LiveVR/Materials/LiveVR Glass.mat.")]
        public Material glassMaterial;

        [Header("Debug")]
        [Tooltip("Show the latency readout under the panel.")]
        public bool showReadout;

        BridgeClient _bridge;
        LiveClient _live;
        IsdkHandFingertips _hands;
        ClipLauncherPanel _clips;
        MixerPanel _mixer;
        MacrosPanel _macros;    // in Perform
        DevicePanel _device;    // in its place in Produce
        PadsPanel _pads;
        SequencerPanel _sequencer;
        TransportPanel _transport;
        DockPanel _dock;
        PalmMenu _menu;
        SettingsPanel _settings;
        ConnectionPanel _connection;
        ConnectionBanner _banner;
        GlassPanel _bannerOn;
        readonly ConnectionWatch _watch = new ConnectionWatch();
        bool _started;            // the panels are up; not before it is paired
        bool _byHand;             // the connection panel was opened from the settings, or to pair
        float _refusedSince = -1f;

        PanelLayouts _layouts;
        WorkspaceKind _built;  // the workspace whose panels are up
        float _swapAt = -1f;   // when the old ones have shrunk away
        int _padsBuiltFor;     // pad size, mm

        public LiveClient Live => _live;

#if UNITY_EDITOR
        const string GlassPath = "Assets/LiveVR/Materials/LiveVR Glass.mat";

        // Runs in the Editor when the component is added or the scene loads. Assigning the
        // materials here saves them into the scene, so the build includes them (a material
        // made at runtime renders pink on the Quest).
        void OnValidate()
        {
            if (tileMaterial == null)
            {
                tileMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                    "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Lit.mat");
                if (tileMaterial != null) UnityEditor.EditorUtility.SetDirty(this);
                else Debug.LogWarning("[LiveVR] Assign a URP Lit material to LiveVRApp > Tile Material.");
            }
            if (glassMaterial == null) UnityEditor.EditorApplication.delayCall += MakeGlassMaterial;
        }

        void MakeGlassMaterial()
        {
            if (this == null || glassMaterial != null) return;
            var m = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(GlassPath);
            if (m == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (shader == null)
                {
                    Debug.LogWarning("[LiveVR] URP Unlit shader not found; make a transparent material for LiveVRApp > Glass Material.");
                    return;
                }
                m = new Material(shader) { name = "LiveVR Glass" };
                MakeTransparent(m);
                if (!UnityEditor.AssetDatabase.IsValidFolder("Assets/LiveVR")) UnityEditor.AssetDatabase.CreateFolder("Assets", "LiveVR");
                if (!UnityEditor.AssetDatabase.IsValidFolder("Assets/LiveVR/Materials")) UnityEditor.AssetDatabase.CreateFolder("Assets/LiveVR", "Materials");
                UnityEditor.AssetDatabase.CreateAsset(m, GlassPath);
                UnityEditor.AssetDatabase.SaveAssets();
                Debug.Log("[LiveVR] Made " + GlassPath + ". Save the scene so the build keeps it.");
            }
            glassMaterial = m;
            UnityEditor.EditorUtility.SetDirty(this);
        }
#endif

        const int GlassQueue = 2900;

        /// <summary>URP Unlit or Lit, alpha blended, drawn after opaque objects.</summary>
        public static void MakeTransparent(Material m)
        {
            m.SetFloat("_Surface", 1f);       // Transparent
            m.SetFloat("_Blend", 0f);         // Alpha
            m.SetFloat("_SrcBlend", 5f);      // SrcAlpha
            m.SetFloat("_DstBlend", 10f);     // OneMinusSrcAlpha
            m.SetFloat("_SrcBlendAlpha", 1f); // One: keeps alpha for passthrough to show through
            m.SetFloat("_DstBlendAlpha", 10f);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            // Before other transparent things (text is transparent too), so labels on the glass aren't darkened by it.
            m.renderQueue = GlassQueue;
            m.SetColor("_BaseColor", Look.Glass);
        }

        void Awake()
        {
            Application.runInBackground = true;
            Workspace.Current = workspace;
            AppSettings.Load();
            Look.SetOpacity(AppSettings.Opacity / 100f);

            if (tileMaterial == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader != null) tileMaterial = new Material(shader);
                Debug.LogWarning("[LiveVR] LiveVRApp has no Tile Material; tiles may render pink on the Quest.");
            }
            if (glassMaterial == null)
                Debug.LogWarning("[LiveVR] LiveVRApp has no Glass Material; the panel will be an opaque dark slab.");
            PokeTarget.SharedMaterial = tileMaterial;
            Look.Solid = tileMaterial;
            if (glassMaterial != null) glassMaterial.renderQueue = GlassQueue;
            Look.GlassMaterial = glassMaterial;

            _bridge = gameObject.AddComponent<BridgeClient>();
            _bridge.manualHost = macAddress;
            _live = gameObject.AddComponent<LiveClient>();
            _live.bridge = _bridge;
            _live.SetRingSize(8, 8);
            _live.workspace = Workspace.Id;
            _hands = gameObject.AddComponent<IsdkHandFingertips>();
            _hands.fastMotionMode = fastMotionMode;
            _hands.displayRefreshHz = displayRefreshHz;
            ClickSound.Attach(gameObject);
            gameObject.AddComponent<RoomDim>();

            gameObject.AddComponent<EditorPointer>();
            Workspace.Changed += OnWorkspaceChanged;
            if (_bridge.Mac != null) StartPanels();
            else OpenConnection(choosing: true);
        }

        void StartPanels()
        {
            _started = true;
            BuildPanels();
            _layouts = new PanelLayouts(Panels, () => _dock);
            if (showPalmMenu)
            {
                _menu = new GameObject("Palm menu").AddComponent<PalmMenu>();
                _menu.hands = _hands;
                _menu.layouts = _layouts;
                _menu.WorkspaceChosen += kind => workspace = kind;
                _menu.SettingsPressed += ToggleSettings;
            }
        }

        void BuildPanels()
        {
            _built = workspace;
            if (showSequencer && workspace == WorkspaceKind.Produce)
            {
                MakeRoomForSequencer();
                _sequencer = OpenPanel<SequencerPanel>("Sequencer");
            }
            if (showClipLauncher)
            {
                if (workspace == WorkspaceKind.Produce) MakeRoomForEditing();
                _clips = OpenPanel<ClipLauncherPanel>("Clip launcher");
                _clips.rightOf = _sequencer;
                if (_sequencer != null) _sequencer.clips = _clips;
            }
            if (showMixer)
            {
                _mixer = OpenPanel<MixerPanel>("Mixer");
                _mixer.showPan = mixerPan;
                _mixer.compact = compactMixer;
                _mixer.leftOf = _sequencer != null ? (GlassPanel)_sequencer : _clips;
            }
            if (showMacros)
            {
                if (workspace == WorkspaceKind.Produce) _device = OpenPanel<DevicePanel>("Device");
                else _macros = OpenPanel<MacrosPanel>("Device macros");
                if (_mixer != null && compactMixer) Controls.aboveOf = _mixer; // it fits above the compact mixer
                else Controls.rightOf = _clips != null ? (GlassPanel)_clips : _mixer;
            }

            if (showPads)
            {
                _pads = OpenPads();
            }

            if (showTransport) _transport = OpenPanel<TransportPanel>("Transport");

            GlassPanel panel = _sequencer;
            if (panel == null) panel = _clips;
            if (panel == null) panel = _mixer;
            if (panel == null) panel = Controls;
            if (panel == null) panel = _pads;
            if (panel == null) panel = _transport;
            if (showDock && panel != null)
            {
                _dock = OpenPanel<DockPanel>("Dock");
                _dock.belowOf = panel;
                _dock.explainMenu = showPalmMenu;
                if (_mixer != null) _dock.Add(_mixer, "Mixer", "Mixer", ShapeMesh.MixerIcon(DockPanel.IconSize));
                if (_clips != null) _dock.Add(_clips, "ClipLauncher", "Session", ShapeMesh.SessionIcon(DockPanel.IconSize));
                if (_sequencer != null) _dock.Add(_sequencer, "Sequencer", "Steps", ShapeMesh.StepsIcon(DockPanel.IconSize));
                if (_macros != null) _dock.Add(_macros, "Macros", "Macros", ShapeMesh.MacrosIcon(DockPanel.IconSize));
                if (_device != null) _dock.Add(_device, "Device", "Device", ShapeMesh.MacrosIcon(DockPanel.IconSize));
                if (_pads != null) _dock.Add(_pads, "Pads", "Pads", ShapeMesh.PadsIcon(DockPanel.IconSize), hiddenAtFirst: _sequencer != null);
                if (_transport != null) _dock.Add(_transport, "Transport", "Transport", ShapeMesh.TransportIcon(DockPanel.IconSize));
            }

            if (showReadout && panel != null)
            {
                var go = new GameObject("Latency readout");
                go.transform.SetParent(panel.transform, false);
                go.transform.localPosition = new Vector3(-0.2f, -0.012f, -0.215f);
                go.transform.localRotation = Quaternion.Euler(90f, 0, 0);
                var hud = go.AddComponent<LatencyHud>();
                hud.bridge = _bridge;
                hud.live = _live;
                hud.hands = _hands;
            }
        }

        /// <summary>
        /// The sequencer goes where the clips were. A place saved before there was one would lie
        /// under it, so the first time the panels of Produce start from the new layout.
        /// </summary>
        void MakeRoomForSequencer()
        {
            const string made = "LiveVR.Sequencer.RoomMade";
            if (PlayerPrefs.GetString(made, "") == "1") return;
            PanelPlacement.ForgetPlaces(Workspace.Id, "ClipLauncher", "Mixer", "Macros", "Pads", "Dock", "Transport");
            PlayerPrefs.SetString(made, "1");
            PlayerPrefs.Save();
        }

        /// <summary>The clip launcher became wider for the editing actions: kept in its old place it would lie over the sequencer.</summary>
        void MakeRoomForEditing()
        {
            const string made = "LiveVR.Edit.RoomMade";
            if (PlayerPrefs.GetString(made, "") == "1") return;
            PanelPlacement.ForgetPlaces(Workspace.Id, "ClipLauncher");
            PlayerPrefs.SetString(made, "1");
            PlayerPrefs.Save();
        }

        /// <summary>The macros panel, or the device panel that stands in its place.</summary>
        GlassPanel Controls => _device != null ? (GlassPanel)_device : _macros;

        PadsPanel OpenPads()
        {
            var pads = OpenPanel<PadsPanel>("Pads");
            pads.bridge = _bridge;
            // Without the compact mixer the macros are already on that side.
            pads.rightOf = Controls != null && Controls.rightOf != null ? Controls : _clips != null ? (GlassPanel)_clips : _mixer;
            _padsBuiltFor = AppSettings.PadSize;
            return pads;
        }

        /// <summary>The workspace's panels. The settings aren't among them: they stay open through a switch.</summary>
        IEnumerable<GlassPanel> Panels()
        {
            if (_sequencer != null) yield return _sequencer;
            if (_clips != null) yield return _clips;
            if (_mixer != null) yield return _mixer;
            if (Controls != null) yield return Controls;
            if (_pads != null) yield return _pads;
            if (_transport != null) yield return _transport;
            if (_dock != null) yield return _dock;
        }

        /// <summary>
        /// Panels size themselves once, when they start. So the old ones shrink away and new ones come
        /// up, each in this workspace's place. What they show is kept in LiveClient; Live plays on.
        /// </summary>
        void UpdateWorkspace()
        {
            if (!_started) return;
            if (_swapAt < 0f)
            {
                if (workspace == _built) return;
                PanelPlacement.ForgetUndo(); // it was for the other workspace's panels
                foreach (var p in Panels()) p.ShrinkOut();
                _swapAt = Time.unscaledTime + GlassPanel.SwapSeconds;
            }
            if (Time.unscaledTime < _swapAt) return;
            _swapAt = -1f;
            foreach (var p in Panels()) TakeDown(p);
            _sequencer = null;
            _clips = null;
            _mixer = null;
            _macros = null;
            _device = null;
            _pads = null;
            _transport = null;
            _dock = null;
            Workspace.Current = workspace;
            BuildPanels();
            foreach (var p in Panels()) if (p.Shown) p.GrowIn();
        }

        /// <summary>Switched off first, so that it lets go of its notes and fingers now and not at the end of the frame.</summary>
        static void TakeDown(GlassPanel panel)
        {
            panel.gameObject.SetActive(false);
            Destroy(panel.gameObject);
        }

        /// <summary>Another pad size makes another pads panel. Its left edge stays where it was.</summary>
        void UpdatePadSize()
        {
            if (_pads == null || _swapAt >= 0f || _padsBuiltFor == AppSettings.PadSize) return;
            var old = _pads;
            if (old.Placement == null || !old.Placement.IsPlaced) return; // still finding its place
            PanelPlacement.ForgetUndo();
            var at = old.Placement.Here;
            float wider = PadsPanel.FullWidth(AppSettings.PadSize) - PadsPanel.FullWidth(_padsBuiltFor);
            _pads = OpenPads();
            if (old.Shown) _pads.OpenAt = new Pose(at.position + at.rotation * new Vector3(wider / 2f, 0, 0), at.rotation);
            if (_dock != null)
            {
                _dock.Replace("Pads", _pads);
                if (_dock.belowOf == old) _dock.belowOf = _pads;
            }
            TakeDown(old);
        }

        void ToggleSettings(Pose at)
        {
            if (_settings != null)
            {
                CloseSettings();
                return;
            }
            _settings = OpenPanel<SettingsPanel>("Settings");
            _settings.OpenAt = at;
            _settings.Closed += () =>
            {
                CloseSettings();
                _menu.Rearm();
            };
            _settings.connection = () => (_bridge.BridgeName, _watch.Shown == Missing.Nothing);
            _settings.ConnectionPressed += () =>
            {
                CloseSettings();
                _menu.Rearm();
                OpenConnection(choosing: false, byHand: true);
            };
            _settings.GrowIn();
        }

        // -- The connection ----------------------------------------------------

        void OpenConnection(bool choosing, bool byHand = false)
        {
            CloseConnection();
            _byHand = choosing || byHand;
            _connection = OpenPanel<ConnectionPanel>("Connection");
            _connection.bridge = _bridge;
            _connection.choosing = choosing;
            _connection.missing = _watch.Shown;
            _connection.Closed += () =>
            {
                CloseConnection();
                _watch.Close();
                _refusedSince = float.MaxValue; // asked and turned down: not again until it has worked
                if (!_started && _bridge.Mac != null) StartPanels();
            };
            _connection.GrowIn();
        }

        void CloseConnection()
        {
            if (_connection == null) return;
            TakeDown(_connection);
            _connection = null;
        }

        void UpdateConnection()
        {
            float now = Time.unscaledTime;
            if (!_started) return; // the panel leads the way
            bool bridgeUp = _bridge.State == BridgeClient.LinkState.Connected;
            _watch.Step(now, bridgeUp, _live.Connected);

            if (!_bridge.Refused) _refusedSince = -1f;
            else if (_refusedSince < 0f) _refusedSince = now;
            else if (now - _refusedSince > 2f && now >= _refusedSince && (_connection == null || !_byHand)) OpenConnection(choosing: true);

            if (_connection != null)
            {
                _connection.missing = _watch.Shown;
                if (!_byHand && !_watch.Panel && !_connection.Busy) CloseConnection();
            }
            else if (_watch.Panel) OpenConnection(choosing: false);
            UpdateBanner();
        }

        /// <summary>It lies on the panel you most likely look at: the pads if only they stopped.</summary>
        void UpdateBanner()
        {
            GlassPanel on = null;
            if (_connection == null && (_watch.Banner || _watch.Back) && _swapAt < 0f)
            {
                if (_watch.Shown == Missing.Bridge) on = _pads != null && _pads.Shown ? _pads : null;
                else foreach (var p in Panels()) if (p.Shown) { on = p; break; }
                if (on != null && (on.Placement == null || !on.Placement.IsPlaced)) on = null;
            }
            if (_bannerOn != on || on != null && _banner == null)
            {
                if (_banner != null) Destroy(_banner.gameObject);
                _banner = on != null ? ConnectionBanner.Create(on.transform) : null;
                _bannerOn = on;
            }
            if (_banner == null) return;
            if (_watch.Back) _banner.Show("Connected again", "Everything shows what Live has now.", true, ConnectionPanel.Green);
            else if (_watch.Shown == Missing.Live) _banner.Show("Waiting for Live", "It connects when Live answers.", false, GlassPanel.LostAmber);
            else if (_watch.Shown == Missing.Bridge) _banner.Show("Waiting for the bridge", "Clips and the mixer still work.", false, GlassPanel.LostAmber);
            else if (_watch.WasUp) _banner.Show("Reconnecting to " + _bridge.BridgeName, "Held notes were let go. Live plays on.", false, GlassPanel.LostAmber);
            else _banner.Show("Connecting to " + _bridge.BridgeName, "This takes a moment.", false, GlassPanel.LostAmber);
        }

        void CloseSettings()
        {
            if (_settings == null) return;
            TakeDown(_settings);
            _settings = null;
        }

        T OpenPanel<T>(string title) where T : GlassPanel
        {
            var panel = new GameObject(title).AddComponent<T>();
            panel.live = _live;
            panel.hands = _hands;
            panel.workspace = workspace;
            return panel;
        }

        void OnDestroy() { Workspace.Changed -= OnWorkspaceChanged; }

        void OnWorkspaceChanged(WorkspaceKind kind) => _live.SetWorkspace(Workspace.Id);

        void Update()
        {
            if (_clips != null) _clips.pressDepth = pressDepthMm / 1000f;
            if (_sequencer != null)
            {
                _sequencer.pressDepth = pressDepthMm / 1000f;
                _sequencer.slowGain = faderSlowGain;
            }
            if (_mixer != null)
            {
                _mixer.pressDepth = pressDepthMm / 1000f;
                _mixer.slowGain = faderSlowGain;
            }
            if (_macros != null)
            {
                _macros.pressDepth = pressDepthMm / 1000f;
                _macros.slowGain = faderSlowGain;
            }
            if (_device != null)
            {
                _device.pressDepth = pressDepthMm / 1000f;
                _device.slowGain = faderSlowGain;
            }
            if (_pads != null)
            {
                _pads.pressDepth = pressDepthMm / 1000f;
                _pads.slowGain = faderSlowGain;
            }
            if (_transport != null) _transport.pressDepth = pressDepthMm / 1000f;
            if (_dock != null) _dock.pressDepth = pressDepthMm / 1000f;
            if (_settings != null)
            {
                _settings.pressDepth = pressDepthMm / 1000f;
                _settings.slowGain = faderSlowGain;
            }
            if (_connection != null) _connection.pressDepth = pressDepthMm / 1000f;
            if (_menu != null)
            {
                _menu.pressDepth = pressDepthMm / 1000f;
                _menu.workspace = workspace;
                _menu.settingsOpen = _settings != null;
            }
            Look.SetOpacity(AppSettings.Opacity / 100f);
            UpdateWorkspace(); // the menu changes the field, and so can you in the Inspector while playing
            UpdatePadSize();
            _layouts?.Step(_built, ready: _swapAt < 0f && workspace == _built);
            UpdateConnection();
        }
    }
}
