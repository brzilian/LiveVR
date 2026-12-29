using System;
using System.Collections.Generic;
using System.Net;
using LiveVR.Interaction;
using LiveVR.Music;
using UnityEngine;

namespace LiveVR.Net
{
    /// <summary>
    /// OSC link to the LiveVR Remote Script inside Live: commands out, set state in.
    /// Uses the Mac address the BridgeClient found. Keeps a mirror of the session ring
    /// (tracks, scenes and clip slots in view) so panels never wait on the network to draw.
    /// </summary>
    public class LiveClient : MonoBehaviour
    {
        public BridgeClient bridge;
        public int replyPort = 9011;
        [Tooltip("Session ring size. Change it with SetRingSize before the first frame.")]
        public int width = 4, height = 4;

        public enum ClipState { Empty = 0, Stopped = 1, Queued = 2, Playing = 3, Recording = 4 }
        public enum TrackStop { Idle = 0, Playing = 1, Stopping = 2 }

        public struct ClipInfo
        {
            public ClipState State;
            public string Name;
            public int Rgb; // -1 when there is no clip
            /// <summary>0..1 through the loop when the update arrived, and when that was.</summary>
            public float Progress, ProgressAt;
            public float LoopBeats;
        }

        public struct TrackInfo
        {
            public string Name;
            public int Rgb;      // -1: no track in this column
            public int Arm;      // 1 armed, 0 not, -1 can't be armed
            public TrackStop Stop;
            public bool Midi;    // its clips hold notes
            public bool Exists => Rgb >= 0 || !string.IsNullOrEmpty(Name);
        }

        /// <summary>One mixer strip, as Live shows it.</summary>
        public struct MixerInfo
        {
            public float Volume;        // Live's fader position 0..1, 0.85 = 0 dB; -1: no fader
            public string VolumeText;   // e.g. "-6.0 dB"
            public float Pan;           // -1..1
            public string PanText;      // e.g. "C" or "20L"
            public bool Mute, Solo;
            public bool MutedBySolo;    // silent because another track is soloed
            public bool HasFader => Volume >= 0f;
        }

        /// <summary>How much of a track goes to one return track.</summary>
        public struct SendInfo
        {
            public float Level;         // 0..1, 1 = 0 dB
            public string Text;         // e.g. "-12.0 dB"
        }

        public struct ReturnInfo
        {
            public string Name;         // Live's own, e.g. "A-Reverb"
            public int Rgb;
            public MixerInfo Mix;
            public float Level;         // the output meter 0..1; -1: none
        }

        /// <summary>The rack whose macros the script reports: the one selected in Live.</summary>
        public struct RackInfo
        {
            public int Id;          // changes whenever another rack is shown
            public int MacroCount;  // 1..16; 0: no rack to show
            public string Track, Name;
            public int Rgb;         // the track's color
            public bool On;
            public bool Exists => MacroCount > 0;
        }

        public struct MacroInfo
        {
            public float Value;     // 0..1
            public string Text;     // Live's own, e.g. "64" or "1.20 kHz"
            public string Name;
            public bool Enabled;    // false: another rack's macro controls it
            public bool Mapped;     // false: it moves nothing
        }

        /// <summary>What the drum and note pads play now, as the script reports it.</summary>
        public struct PadsTrackInfo
        {
            public int Id;          // changes whenever another track, Drum Rack or set is shown
            public int Mode;        // PadsDrum or PadsNote; -1: not reported yet
            public string Name;
            public int Rgb;         // -1: no track in the set fits
            public string Instrument;
            public bool Armed;
            public bool Exists => Rgb >= 0;
        }

        public struct DrumInfo
        {
            public string Name;
            public int Rgb;         // -1: an empty pad
            public bool Exists => Rgb >= 0;
        }

        /// <summary>A note in the clip that plays on the pads' track. Times are Time.unscaledTime.</summary>
        public struct ClipNote
        {
            public int Pitch;
            public float From, To;
        }

        public struct SceneInfo
        {
            public string Name;
            public int Rgb;      // -1: uncolored
            public bool Exists;
            public bool Queued;
        }

        /// <summary>
        /// Live can be busy for a second or two, so it gets 3 s. When the bridge has just gone quiet
        /// too it is the network, and there is no need to wait that long.
        /// </summary>
        public bool Connected => Time.unscaledTime - _lastMessage <
            (bridge != null && bridge.State == BridgeClient.LinkState.Lost && bridge.LostFor < 3f ? BridgeClient.QuietAfter : 3f);
        public float Tempo { get; private set; } = 120f;
        public bool IsPlaying { get; private set; }
        public int Beat { get; private set; } = -1;
        public float LastBeatAt { get; private set; } = -100f;
        public LatencyStats ControlRoundTrip { get; } = new LatencyStats(100);

        public int TrackOffset { get; private set; }
        public int SceneOffset { get; private set; }
        public int TrackCount { get; private set; }
        public int SceneCount { get; private set; }

        public TrackInfo[] Tracks { get; private set; }
        public SceneInfo[] Scenes { get; private set; }
        public ClipInfo[,] Clips { get; private set; }
        /// <summary>The ring's tracks, then the master at index <see cref="width"/>.</summary>
        public MixerInfo[] Mixer { get; private set; }
        /// <summary>Output levels 0..1 in the same order; -1 = no meter.</summary>
        public float[] Meters { get; private set; }
        /// <summary>Track index for mixer commands to the master.</summary>
        public const int Master = -1;
        /// <summary>Track index for mixer commands to a return track, counted from 0.</summary>
        public static int Return(int index) => -2 - index;

        public const int MaxReturns = 12;
        /// <summary>-1: not reported. If it stays so, the script in Live is older than the sends.</summary>
        public int ReturnCount { get; private set; } = -1;
        public ReturnInfo[] Returns { get; } = new ReturnInfo[MaxReturns];
        /// <summary>By column, then by send.</summary>
        public SendInfo[,] Sends { get; private set; }
        /// <summary>How many sends the track in each column has: one per return track, or none without audio.</summary>
        public int[] SendCounts { get; private set; }

        public enum ClipRecord { Idle = 0, Recording = 1, Starting = 2 }

        /// <summary>The transport's switches, as Live has them now.</summary>
        public struct TransportInfo
        {
            /// <summary>False until the script has sent it. A script from before the transport bar never does.</summary>
            public bool Known;
            public bool Record, Overdub, Metronome, CanUndo, CanRedo;
            /// <summary>Recording a new clip, as opposed to the Arrangement (<see cref="Record"/>).</summary>
            public ClipRecord Clip;
            /// <summary>Some track is armed, so there is something to record a clip on.</summary>
            public bool Armed;
            /// <summary>Live's launch quantization, see <see cref="LiveVR.Interaction.LaunchQuantization"/>.</summary>
            public int Quantization;
            public int Numerator, Denominator;
        }

        public TransportInfo Transport { get; private set; } = new TransportInfo { Quantization = 4, Numerator = 4, Denominator = 4 };
        /// <summary>The song position as Live shows it, counted from 1. Beats are the time signature's.</summary>
        public int Bar { get; private set; } = 1;
        public int BeatInBar { get; private set; } = 1;
        public int Sixteenth { get; private set; } = 1;

        public RackInfo Rack { get; private set; }
        public const int MaxMacros = 16;
        public MacroInfo[] Macros { get; } = new MacroInfo[MaxMacros];

        public const int PadsDrum = 0, PadsNote = 1, DrumBank = 16;
        public PadsTrackInfo PadsTrack { get; private set; } = new PadsTrackInfo { Mode = -1, Rgb = -1 };
        /// <summary>The Drum Rack's drums, 16 to a bank, by the bank's lowest note. Banks without drums are left out.</summary>
        public SortedDictionary<int, DrumInfo[]> DrumBanks { get; } = new SortedDictionary<int, DrumInfo[]>();
        /// <summary>Notes that sound now or will within a moment.</summary>
        public List<ClipNote> ClipNotes { get; } = new List<ClipNote>();
        /// <summary>The set's scale in Live. No intervals: not reported (yet).</summary>
        public int ScaleRoot { get; private set; }
        public string ScaleName { get; private set; } = "";
        public int[] ScaleIntervals { get; private set; } = new int[0];

        /// <summary>The selected device, with one set of its controls.</summary>
        public DeviceModel Device { get; } = new DeviceModel();
        /// <summary>Live reports the device. If this stays false, the script there is older than the device panel.</summary>
        public bool DeviceKnown => _deviceOn && Connected && Time.unscaledTime - Device.LastReport < PadsQuietAfter;
        bool _deviceOn;
        float _nextDeviceShow;

        /// <summary>The clip that the step sequencer has open.</summary>
        public StepClip Steps { get; } = new StepClip();
        /// <summary>That clip's Drum Rack, like <see cref="DrumBanks"/>.</summary>
        public SortedDictionary<int, DrumInfo[]> StepDrums { get; } = new SortedDictionary<int, DrumInfo[]>();
        /// <summary>The sequencer waits for a press on a clip to open; the clip launcher then doesn't launch.</summary>
        public bool PickingClip { get; set; }
        /// <summary>A clip was pressed for the sequencer. False: it can't open that one.</summary>
        public event Action<bool> ClipPicked;
        /// <summary>Live reports the sequencer's clip. If this stays false, the script there is older than the sequencer.</summary>
        public bool StepsKnown => _stepsOn && Connected && Time.unscaledTime - _lastSteps < PadsQuietAfter;
        bool _stepsOn;
        float _lastSteps = -100f, _nextStepsShow;
        float _headAt, _headBeats;
        bool _headMoves;

        // Older readers (the Phase 0 SpikeRig HUD and tiles).
        public string[] TrackNames { get; private set; }
        public int[] TrackColors { get; private set; }

        /// <summary>(column, row) of a clip slot whose state changed.</summary>
        public event Action<int, int> ClipChanged;
        /// <summary>The ring moved or the set's size changed.</summary>
        public event Action RingChanged;

        /// <summary>The workspace name sent to the script ("perform" or "produce"), which locks editing in Perform.</summary>
        public string workspace = "perform";

        UdpEndpoint _udp;
        float _lastMessage = -100f, _nextHello, _nextPing;
        IPAddress _mac;
        bool _wasConnected;
        int _padsMode = -1; // what the pads panel asked for; -1: there is no such panel
        float _nextPadsMode, _lastPads;
        int _padsId;        // the script's own id for the shown track; it starts from 1 in each set
        int _padsShown;     // goes up each time another track is shown, over all sets
        bool _padsQuiet;    // the script stopped reporting the pads
        // It reports them about every 1.2 s, so this is more than one lost packet.
        const float PadsQuietAfter = 2.7f;
        int _pingSeq;
        readonly Dictionary<int, long> _pings = new Dictionary<int, long>();

        void Awake()
        {
            Allocate();
            Device.Send = (address, args) => Send(address, args);
            Steps.Send = SendStep;
            Steps.SendLength = beats => Send("/livevr/seq/clip_length", Steps.Id, beats);
            Steps.SendDouble = beats => Send("/livevr/seq/double", Steps.Id, beats);
        }

        /// <summary>Sets the session ring size (e.g. 8 x 8) and asks the script for a fresh copy.</summary>
        public void SetRingSize(int w, int h)
        {
            width = Mathf.Clamp(w, 1, 16);
            height = Mathf.Clamp(h, 1, 16);
            Allocate();
            _lastMessage = -100f; // say hello again with the new size
            _nextHello = 0f;
        }

        void Allocate()
        {
            Tracks = new TrackInfo[width];
            Scenes = new SceneInfo[height];
            TrackNames = new string[width];
            TrackColors = new int[width];
            Clips = new ClipInfo[width, height];
            Mixer = new MixerInfo[width + 1];
            Meters = new float[width + 1];
            Sends = new SendInfo[width, MaxReturns];
            SendCounts = new int[width];
            for (int i = 0; i <= width; i++)
            {
                Mixer[i] = new MixerInfo { Volume = -1f, VolumeText = "", PanText = "" };
                Meters[i] = -1f;
            }
            for (int c = 0; c < width; c++)
            {
                Tracks[c] = new TrackInfo { Name = "", Rgb = -1, Arm = -1 };
                TrackNames[c] = "";
                TrackColors[c] = -1;
                for (int r = 0; r < height; r++) Clips[c, r] = new ClipInfo { State = ClipState.Empty, Name = "", Rgb = -1 };
            }
            for (int r = 0; r < height; r++) Scenes[r] = new SceneInfo { Name = "", Rgb = -1 };
        }

        void OnEnable() { _udp = new UdpEndpoint(replyPort); }

        void OnDisable()
        {
            _udp?.Dispose();
            _udp = null;
        }

        IPEndPoint Target =>
            bridge != null && bridge.Bridge != null ? new IPEndPoint(bridge.Bridge.Address, bridge.OscPort) : null;

        void Send(string address, params object[] args)
        {
            var t = Target;
            if (t != null && _udp != null) _udp.Send(Osc.Encode(address, args), t);
        }

        public void FireClip(int col, int row) => Send("/livevr/clip/fire", col, row);
        public void StopTrack(int col) => Send("/livevr/track/stop", col);
        public void FireScene(int row) => Send("/livevr/scene/fire", row);
        public void StopAllClips() => Send("/livevr/stop_all");
        /// <summary>Moves the session ring; Live keeps it inside the set.</summary>
        public void MoveRing(int dTracks, int dScenes) => Send("/livevr/ring/move", dTracks, dScenes);

        // Mixer commands take the track's place in the set (TrackOffset + column), not the
        // column, so a drag can't land on another track if the window moves meanwhile.
        public void SetVolume(int track, float value) => Send("/livevr/mixer/volume", track, value);
        public void SetPan(int track, float value) => Send("/livevr/mixer/pan", track, value);
        /// <summary>How much of a track goes to a return track, 0..1.</summary>
        public void SetSend(int track, int send, float value) => Send("/livevr/mixer/send", track, send, value);
        public void SetMute(int track, bool on) => Send("/livevr/mixer/mute", track, on ? 1 : 0);
        public void SetSolo(int track, bool on) => Send("/livevr/mixer/solo", track, on ? 1 : 0);
        public void SetArm(int track, bool on) => Send("/livevr/mixer/arm", track, on ? 1 : 0);

        /// <summary>Turns a macro, 0..1. The script ignores it if Live shows another rack by now.</summary>
        public void SetMacro(int rackId, int macro, float value) => Send("/livevr/macro/set", rackId, macro, value);
        /// <summary>Selects the next (1) or previous (-1) rack in the set, in Live too.</summary>
        public void MoveRack(int step) => Send("/livevr/rack/move", step);

        /// <summary>The device panel is up. Only then does the script report the device.</summary>
        public void ShowDevice(bool on)
        {
            _deviceOn = on;
            _nextDeviceShow = Time.unscaledTime + 1f;
            Send("/livevr/device/show", on ? 1 : 0);
        }

        /// <summary>Drums or notes on the pads. <paramref name="arm"/> also arms their track in Live.</summary>
        public void SetPadsMode(int mode, bool arm)
        {
            if (mode != _padsMode) ForgetPads();
            _padsMode = mode;
            _nextPadsMode = Time.unscaledTime + 1f;
            Send("/livevr/pads/mode", mode, arm ? 1 : 0);
        }
        void ForgetPads()
        {
            PadsTrack = new PadsTrackInfo { Mode = -1, Rgb = -1 };
            DrumBanks.Clear();
            ClipNotes.Clear();
        }

        /// <summary>The pads' next (1) or previous (-1) track. Live arms it.</summary>
        public void MovePadsTrack(int step) => Send("/livevr/pads/step", step);
        public void ArmPadsTrack() => Send("/livevr/pads/arm");

        /// <summary>The step sequencer is up. Only then does the script report its clip.</summary>
        public void ShowSteps(bool on)
        {
            _stepsOn = on;
            _nextStepsShow = Time.unscaledTime + 1f;
            if (!on) PickingClip = false;
            Send("/livevr/seq/show", on ? 1 : 0);
        }

        void ForgetSteps()
        {
            Steps.Forget();
            StepDrums.Clear();
            _headMoves = false;
            _lastSteps = -100f;
        }

        /// <summary>A press on a clip in the launcher: launches it, or opens it in the sequencer if that waits for one.</summary>
        public void PressClip(int col, int row)
        {
            if (!PickingClip)
            {
                FireClip(col, row);
                return;
            }
            bool can = CanPick(col, row);
            if (can)
            {
                PickingClip = false;
                Send("/livevr/seq/open", col, row);
            }
            ClipPicked?.Invoke(can);
        }

        /// <summary>The sequencer can open this slot, or make a clip in it.</summary>
        public bool CanPick(int col, int row) => Tracks[col].Midi && Scenes[row].Exists;

        void SendStep(StepChange change, StepNote n, float value)
        {
            switch (change)
            {
                case StepChange.Add: Send("/livevr/seq/add", Steps.Id, n.Pitch, n.Start, n.Length, n.Velocity); break;
                case StepChange.Remove: Send("/livevr/seq/remove", Steps.Id, n.Pitch, n.Start); break;
                case StepChange.Velocity: Send("/livevr/seq/velocity", Steps.Id, n.Pitch, n.Start, (int)value); break;
                case StepChange.Chance: Send("/livevr/seq/chance", Steps.Id, n.Pitch, n.Start, (int)value); break;
                case StepChange.Length: Send("/livevr/seq/length", Steps.Id, n.Pitch, n.Start, value); break;
            }
        }

        /// <summary>Where that clip plays now, in beats from the start of its loop, run forward like <see cref="ClipProgressNow"/>. -1: it doesn't play.</summary>
        public float StepHeadNow()
        {
            if (!_headMoves || !IsPlaying || !Steps.Exists || !Connected) return -1f;
            float at = _headBeats + (Time.unscaledTime - _headAt) * Tempo / 60f, length = Steps.Length;
            return _headBeats < length && at >= length && length > 0f ? Mathf.Repeat(at, length) : at;
        }

        public void Play() => Send("/livevr/transport/play");
        public void Stop() => Send("/livevr/transport/stop");
        public void SetTempo(float bpm) => Send("/livevr/transport/tempo", bpm);
        /// <summary>Live's Arrangement Record button.</summary>
        public void SetRecord(bool on) => Send("/livevr/transport/record", on ? 1 : 0);
        /// <summary>Records a new clip on the armed tracks. While one records: ends it, and it loops.</summary>
        public void RecordClip() => Send("/livevr/transport/record_clip");
        public void SetOverdub(bool on) => Send("/livevr/transport/overdub", on ? 1 : 0);
        public void SetMetronome(bool on) => Send("/livevr/transport/metronome", on ? 1 : 0);
        public void SetQuantization(int value) => Send("/livevr/transport/quantization", value);
        public void Undo() => Send("/livevr/transport/undo");
        public void Redo() => Send("/livevr/transport/redo");

        // Editing actions. Live answers each one; without an answer it is asked again.
        readonly EditRequests _edits = new EditRequests(new System.Random().Next(1, 1 << 30));

        void Edit(string what, EditTarget t, Action<EditAnswer, int> done) => _edits.Ask(Time.unscaledTime, n =>
        {
            if (t.IsScene) Send("/livevr/scene/" + what, n, t.Scene, t.Name);
            else Send("/livevr/clip/" + what, n, t.Track, t.Scene, t.Name);
        }, done);

        /// <summary>The answer comes with the scene the copy is in.</summary>
        public void Duplicate(EditTarget t, Action<EditAnswer, int> done) => Edit("duplicate", t, done);
        public void Delete(EditTarget t, Action<EditAnswer, int> done) => Edit("delete", t, done);
        /// <summary>How many clips a scene has, on all tracks in the set.</summary>
        public void CountClips(EditTarget scene, Action<EditAnswer, int> done) => Edit("clips", scene, done);
        /// <summary>Moves a clip's notes toward the grid (in beats), all the way at 100 percent.</summary>
        public void Quantize(EditTarget t, float grid, int percent, Action<EditAnswer, int> done) =>
            _edits.Ask(Time.unscaledTime, n => Send("/livevr/clip/quantize", n, t.Track, t.Scene, t.Name, grid, percent), done);
        /// <summary>Moves one sound's notes in the sequencer's clip onto its steps.</summary>
        public void QuantizeSteps(int pitch, float grid, Action<EditAnswer, int> done)
        {
            int clip = Steps.Id;
            _edits.Ask(Time.unscaledTime, n => Send("/livevr/seq/quantize", n, clip, pitch, grid), done);
        }

        public void SetWorkspace(string name)
        {
            workspace = name;
            Send("/livevr/workspace", name);
        }

        public bool CanMove(int dTracks, int dScenes)
        {
            if (dTracks < 0 && TrackOffset <= 0) return false;
            if (dTracks > 0 && TrackOffset + width >= TrackCount) return false;
            if (dScenes < 0 && SceneOffset <= 0) return false;
            if (dScenes > 0 && SceneOffset + height >= SceneCount) return false;
            return dTracks != 0 || dScenes != 0;
        }

        /// <summary>
        /// How far a playing clip is through its loop now, 0..1. Live reports it about 10 times
        /// a second; in between this runs it forward from the tempo so the ring fills smoothly.
        /// </summary>
        public float ClipProgressNow(int col, int row)
        {
            var c = Clips[col, row];
            if (c.State != ClipState.Playing && c.State != ClipState.Recording) return 0f;
            if (c.LoopBeats <= 0f) return c.Progress;
            float beats = (Time.unscaledTime - c.ProgressAt) * Tempo / 60f;
            return Mathf.Repeat(c.Progress + beats / c.LoopBeats, 1f);
        }

        /// <summary>0..1 through the current beat, from Live's beat messages and the tempo; -1 when stopped.</summary>
        public float BeatPhase()
        {
            if (!IsPlaying || Beat < 0) return -1f;
            float p = (Time.unscaledTime - LastBeatAt) * Tempo / 60f;
            return p > 1.5f ? -1f : Mathf.Repeat(p, 1f);
        }

        void Update()
        {
            if (_udp == null) return;
            float now = Time.unscaledTime;
            var mac = Target?.Address;
            if (!Equals(mac, _mac)) // paired with another Mac, or this one has a new address
            {
                _mac = mac;
                _lastMessage = -100f;
                _nextHello = 0f;
            }
            while (_udp.Inbox.TryDequeue(out var d))
            {
                // The Mac it was paired with before may still be sending.
                if (d.From != null && !d.From.Address.Equals(mac)) continue;
                if (Osc.TryDecode(d.Data, d.Length, out var address, out var args))
                {
                    _lastMessage = now;
                    Handle(address, args, d.ReceivedMicros);
                }
            }

            bool connected = Connected;
            if (connected && !_wasConnected)
            {
                Send("/livevr/workspace", workspace);
                _nextPadsMode = 0f;
                _nextStepsShow = 0f;
                _nextDeviceShow = 0f;
                ForgetPads(); // Live may have restarted and count its ids from 1 again
            }
            else if (!connected && _wasConnected) // and not when it is back: the fresh copy may be here already
            {
                Device.Forget();
                ForgetSteps();
            }
            _wasConnected = connected;
            // Opening a set starts the script afresh, and it then waits to be told about the pads.
            // That can be too quick to show as a lost connection; only their reports stop.
            if (connected && !_padsQuiet && PadsTrack.Mode >= 0 && now - _lastPads > PadsQuietAfter)
            {
                _padsQuiet = true;
                _nextPadsMode = 0f;
                SayHello();
                Send("/livevr/workspace", workspace);
            }
            // Ask until the script shows that mode: the message may have been lost.
            if (connected && _padsMode >= 0 && (_padsQuiet || PadsTrack.Mode != _padsMode) && now >= _nextPadsMode) SetPadsMode(_padsMode, false);
            ClipNotes.RemoveAll(n => n.To < now);
            // As for the pads: the message may have been lost, or the script started afresh.
            if (connected && _stepsOn && !StepsKnown && now >= _nextStepsShow)
            {
                ForgetSteps();
                ShowSteps(true);
            }
            if (connected && _deviceOn && !DeviceKnown && now >= _nextDeviceShow)
            {
                Device.Forget();
                ShowDevice(true);
            }
            Device.Update(now);
            Steps.Update(now);
            _edits.Step(now);

            if (Target == null) return;
            // Say hello until the script answers, and again if it goes quiet (e.g. Live restarted).
            if (!connected && now >= _nextHello)
            {
                _nextHello = now + 2f;
                SayHello();
            }
            if (now >= _nextPing)
            {
                _nextPing = now + 1f;
                _pings[++_pingSeq] = MonoClock.NowMicros;
                if (_pings.Count > 20) _pings.Clear();
                Send("/livevr/ping", _pingSeq);
            }
        }

        void SayHello() => Send("/livevr/hello", replyPort, width, height, bridge.Mac?.Key ?? "");

        static MixerInfo ReadStrip(List<object> a, int at) => new MixerInfo
        {
            Volume = Osc.Float(a, at, -1f),
            VolumeText = Osc.Str(a, at + 1),
            Pan = Osc.Float(a, at + 2),
            PanText = Osc.Str(a, at + 3),
            Mute = Osc.Int(a, at + 4) != 0,
            Solo = Osc.Int(a, at + 5) != 0,
            MutedBySolo = Osc.Int(a, at + 6) != 0,
        };

        void Handle(string address, List<object> a, long receivedMicros)
        {
            const string device = "/livevr/device/";
            if (address.StartsWith(device, StringComparison.Ordinal))
            {
                Device.Handle(address.Substring(device.Length), a, Time.unscaledTime);
                return;
            }
            switch (address)
            {
                case "/livevr/tempo": Tempo = Osc.Float(a, 0); break;
                case "/livevr/playing": IsPlaying = Osc.Int(a, 0) != 0; break;
                case "/livevr/beat":
                    Beat = Osc.Int(a, 0);
                    LastBeatAt = Time.unscaledTime;
                    break;
                case "/livevr/transport":
                    Transport = new TransportInfo
                    {
                        Known = true,
                        Record = Osc.Int(a, 0) != 0,
                        Clip = (ClipRecord)Mathf.Clamp(Osc.Int(a, 1), 0, 2),
                        Armed = Osc.Int(a, 2) != 0,
                        Overdub = Osc.Int(a, 3) != 0,
                        Metronome = Osc.Int(a, 4) != 0,
                        CanUndo = Osc.Int(a, 5) != 0,
                        CanRedo = Osc.Int(a, 6) != 0,
                        Quantization = Osc.Int(a, 7),
                        Numerator = Mathf.Max(1, Osc.Int(a, 8, 4)),
                        Denominator = Mathf.Max(1, Osc.Int(a, 9, 4)),
                    };
                    break;
                case "/livevr/position":
                    Bar = Osc.Int(a, 0, 1);
                    BeatInBar = Osc.Int(a, 1, 1);
                    Sixteenth = Osc.Int(a, 2, 1);
                    break;
                case "/livevr/pong":
                    int seq = Osc.Int(a, 0);
                    if (_pings.TryGetValue(seq, out long sent))
                    {
                        _pings.Remove(seq);
                        ControlRoundTrip.Add((receivedMicros - sent) / 1000.0);
                    }
                    break;
                case "/livevr/ring":
                    // width height track_offset scene_offset num_tracks num_scenes
                    TrackOffset = Osc.Int(a, 2);
                    SceneOffset = Osc.Int(a, 3);
                    TrackCount = Osc.Int(a, 4);
                    SceneCount = Osc.Int(a, 5);
                    RingChanged?.Invoke();
                    break;
                case "/livevr/track":
                {
                    int c = Osc.Int(a, 0);
                    if (c < 0 || c >= width) break;
                    Tracks[c] = new TrackInfo
                    {
                        Name = Osc.Str(a, 1),
                        Rgb = Osc.Int(a, 2, -1),
                        Arm = Osc.Int(a, 3, -1),
                        Stop = (TrackStop)Mathf.Clamp(Osc.Int(a, 4), 0, 2),
                        Midi = Osc.Int(a, 5) != 0,
                    };
                    TrackNames[c] = Tracks[c].Name;
                    TrackColors[c] = Tracks[c].Rgb;
                    for (int r = 0; r < height; r++) ClipChanged?.Invoke(c, r);
                    break;
                }
                case "/livevr/mixer":
                {
                    int i = Osc.Int(a, 0);
                    if (i < 0 || i > width) break;
                    Mixer[i] = ReadStrip(a, 1);
                    break;
                }
                case "/livevr/returns":
                    ReturnCount = Mathf.Clamp(Osc.Int(a, 0), 0, MaxReturns);
                    break;
                case "/livevr/return":
                {
                    int i = Osc.Int(a, 0);
                    if (i < 0 || i >= MaxReturns) break;
                    Returns[i].Name = Osc.Str(a, 1);
                    Returns[i].Rgb = Osc.Int(a, 2, -1);
                    Returns[i].Mix = ReadStrip(a, 3);
                    break;
                }
                case "/livevr/returns/meters":
                    for (int i = 0; i < MaxReturns; i++) Returns[i].Level = Osc.Float(a, i, -1f);
                    break;
                case "/livevr/sends":
                {
                    int c = Osc.Int(a, 0);
                    if (c < 0 || c >= width) break;
                    SendCounts[c] = Mathf.Min((a.Count - 1) / 2, MaxReturns);
                    for (int i = 0; i < SendCounts[c]; i++)
                        Sends[c, i] = new SendInfo { Level = Osc.Float(a, 1 + 2 * i), Text = Osc.Str(a, 2 + 2 * i) };
                    break;
                }
                case "/livevr/meters":
                    for (int i = 0; i <= width; i++) Meters[i] = Osc.Float(a, i, -1f);
                    break;
                case "/livevr/rack":
                    // Sent again every second, so only another id clears the macros.
                    if (Osc.Int(a, 0) != Rack.Id) Array.Clear(Macros, 0, MaxMacros);
                    Rack = new RackInfo
                    {
                        Id = Osc.Int(a, 0),
                        MacroCount = Mathf.Clamp(Osc.Int(a, 1), 0, MaxMacros),
                        Track = Osc.Str(a, 2),
                        Name = Osc.Str(a, 3),
                        Rgb = Osc.Int(a, 4, -1),
                        On = Osc.Int(a, 5) != 0,
                    };
                    break;
                case "/livevr/macro":
                {
                    int i = Osc.Int(a, 1);
                    if (Osc.Int(a, 0) != Rack.Id || i < 0 || i >= MaxMacros) break;
                    Macros[i] = new MacroInfo
                    {
                        Value = Osc.Float(a, 2),
                        Text = Osc.Str(a, 3),
                        Name = Osc.Str(a, 4),
                        Enabled = Osc.Int(a, 5) != 0,
                        Mapped = Osc.Int(a, 6) != 0,
                    };
                    break;
                }
                case "/livevr/pads/track":
                    if (Osc.Int(a, 1) != _padsMode) break; // sent before the script heard of the change
                    var shown = new PadsTrackInfo
                    {
                        Id = PadsTrack.Id,
                        Mode = Osc.Int(a, 1),
                        Name = Osc.Str(a, 2),
                        Rgb = Osc.Int(a, 3, -1),
                        Instrument = Osc.Str(a, 4),
                        Armed = Osc.Int(a, 5) != 0,
                    };
                    // After a silence the same id can mean another set's track. If it looks the same,
                    // a packet or two was lost: keep its notes sounding, but take its drums anew.
                    bool other = _padsQuiet && (shown.Name != PadsTrack.Name || shown.Instrument != PadsTrack.Instrument);
                    if (PadsTrack.Mode < 0 || Osc.Int(a, 0) != _padsId || other)
                    {
                        ForgetPads();
                        shown.Id = ++_padsShown;
                    }
                    else if (_padsQuiet) DrumBanks.Clear();
                    _padsId = Osc.Int(a, 0);
                    _padsQuiet = false;
                    _lastPads = Time.unscaledTime;
                    PadsTrack = shown;
                    break;
                case "/livevr/pads/bank":
                    if (Osc.Int(a, 0) == _padsId && PadsTrack.Mode == _padsMode) SetBank(DrumBanks, a);
                    break;
                case "/livevr/pads/note":
                {
                    if (PadsTrack.Mode != _padsMode) break;
                    float from = Time.unscaledTime + Osc.Float(a, 1) * 60f / Mathf.Max(20f, Tempo);
                    // A drum hit can be shorter than a glance; keep every note lit long enough to see.
                    float length = Mathf.Max(0.12f, Osc.Float(a, 2) * 60f / Mathf.Max(20f, Tempo));
                    ClipNotes.Add(new ClipNote { Pitch = Osc.Int(a, 0), From = from, To = from + length });
                    break;
                }
                case "/livevr/scale":
                {
                    ScaleRoot = Osc.Int(a, 0);
                    ScaleName = Osc.Str(a, 1);
                    var steps = new int[Mathf.Max(0, a.Count - 2)];
                    for (int i = 0; i < steps.Length; i++) steps[i] = Osc.Int(a, i + 2);
                    ScaleIntervals = steps;
                    break;
                }
                case "/livevr/seq/clip":
                    _lastSteps = Time.unscaledTime;
                    if (Osc.Int(a, 0) != Steps.Id)
                    {
                        StepDrums.Clear();
                        _headMoves = false;
                    }
                    Steps.SetInfo(Osc.Int(a, 0), Osc.Int(a, 1, StepClip.NoClip), Osc.Str(a, 2), Osc.Int(a, 3, -1), Osc.Str(a, 4),
                        Osc.Float(a, 5), Osc.Float(a, 6, 4f), Osc.Float(a, 7, 1f), Osc.Int(a, 8, -1), Osc.Int(a, 9, -1));
                    break;
                case "/livevr/seq/bank":
                    if (Osc.Int(a, 0) == Steps.Id) SetBank(StepDrums, a);
                    break;
                case "/livevr/seq/head":
                    if (Osc.Int(a, 0) != Steps.Id) break;
                    _headBeats = Osc.Float(a, 1);
                    _headMoves = Osc.Int(a, 2) != 0;
                    _headAt = Time.unscaledTime;
                    break;
                case "/livevr/seq/notes":
                {
                    var notes = new StepNote[Mathf.Max(0, (a.Count - 4) / 6)];
                    for (int i = 0; i < notes.Length; i++)
                    {
                        int k = 4 + 6 * i;
                        notes[i] = new StepNote
                        {
                            Pitch = Osc.Int(a, k), Start = Osc.Float(a, k + 1), Length = Osc.Float(a, k + 2),
                            Velocity = Osc.Int(a, k + 3), Chance = Osc.Int(a, k + 4), Muted = Osc.Int(a, k + 5) != 0,
                        };
                    }
                    Steps.SetNotes(Osc.Int(a, 0), Osc.Int(a, 1), Osc.Int(a, 2), Osc.Int(a, 3, 1), notes);
                    break;
                }
                case "/livevr/edit": _edits.Answer(Osc.Int(a, 0), Osc.Int(a, 1), Osc.Int(a, 2)); break;
                case "/livevr/scene":
                {
                    int r = Osc.Int(a, 0);
                    if (r < 0 || r >= height) break;
                    int state = Osc.Int(a, 3, -1);
                    Scenes[r] = new SceneInfo
                    {
                        Name = Osc.Str(a, 1),
                        Rgb = Osc.Int(a, 2, -1),
                        Exists = state >= 0,
                        Queued = state == 1,
                    };
                    break;
                }
                case "/livevr/clip":
                {
                    int c = Osc.Int(a, 0), r = Osc.Int(a, 1);
                    if (c < 0 || c >= width || r < 0 || r >= height) break;
                    var old = Clips[c, r];
                    var state = (ClipState)Mathf.Clamp(Osc.Int(a, 2), 0, 4);
                    bool keepProgress = state == ClipState.Playing && old.State == ClipState.Playing;
                    Clips[c, r] = new ClipInfo
                    {
                        State = state,
                        Name = Osc.Str(a, 3),
                        Rgb = Osc.Int(a, 4, -1),
                        Progress = keepProgress ? old.Progress : 0f,
                        ProgressAt = keepProgress ? old.ProgressAt : Time.unscaledTime,
                        LoopBeats = keepProgress ? old.LoopBeats : 0f,
                    };
                    ClipChanged?.Invoke(c, r);
                    break;
                }
                case "/livevr/clip/progress":
                {
                    int c = Osc.Int(a, 0), r = Osc.Int(a, 1);
                    if (c < 0 || c >= width || r < 0 || r >= height) break;
                    var info = Clips[c, r];
                    info.Progress = Osc.Float(a, 2);
                    info.LoopBeats = Osc.Float(a, 3);
                    info.ProgressAt = Time.unscaledTime;
                    Clips[c, r] = info;
                    break;
                }
            }
        }

        static void SetBank(SortedDictionary<int, DrumInfo[]> banks, List<object> a)
        {
            var bank = new DrumInfo[DrumBank];
            bool any = false;
            for (int i = 0; i < DrumBank; i++)
            {
                bank[i] = new DrumInfo { Name = Osc.Str(a, 2 + 2 * i), Rgb = Osc.Int(a, 3 + 2 * i, -1) };
                any |= bank[i].Exists;
            }
            if (any) banks[Osc.Int(a, 1)] = bank;
            else banks.Remove(Osc.Int(a, 1));
        }

        public static Color ToColor(int rgb, float brightness = 1f)
        {
            if (rgb < 0) return new Color(0.25f, 0.25f, 0.28f);
            return new Color(((rgb >> 16) & 0xFF) / 255f * brightness, ((rgb >> 8) & 0xFF) / 255f * brightness,
                (rgb & 0xFF) / 255f * brightness);
        }
    }
}
