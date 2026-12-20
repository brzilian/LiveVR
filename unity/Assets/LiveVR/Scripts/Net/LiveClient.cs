using System;
using System.Net;
using UnityEngine;

namespace LiveVR.Net
{
    /// <summary>
    /// OSC link to the LiveVR Remote Script inside Live: commands out, set state in.
    /// Uses the Mac address the BridgeClient found.
    /// </summary>
    public class LiveClient : MonoBehaviour
    {
        public BridgeClient bridge;
        public int replyPort = 9011;
        public int width = 4, height = 4;

        public enum ClipState { Empty = 0, Stopped = 1, Queued = 2, Playing = 3, Recording = 4 }

        public struct ClipInfo
        {
            public ClipState State;
            public string Name;
            public int Rgb; // -1 when there is no clip
        }

        public bool Connected => Time.unscaledTime - _lastMessage < 3f;
        public float Tempo { get; private set; }
        public bool IsPlaying { get; private set; }
        public int Beat { get; private set; } = -1;
        public float LastBeatAt { get; private set; } = -100f;
        public LatencyStats ControlRoundTrip { get; } = new LatencyStats(100);

        public string[] TrackNames { get; private set; }
        public int[] TrackColors { get; private set; }
        public ClipInfo[,] Clips { get; private set; }

        /// <summary>(column, row) of a clip slot whose state changed.</summary>
        public event Action<int, int> ClipChanged;

        UdpEndpoint _udp;
        float _lastMessage = -100f, _nextHello, _nextPing;
        int _pingSeq;
        readonly System.Collections.Generic.Dictionary<int, long> _pings = new System.Collections.Generic.Dictionary<int, long>();

        void Awake()
        {
            TrackNames = new string[width];
            TrackColors = new int[width];
            Clips = new ClipInfo[width, height];
            for (int c = 0; c < width; c++)
            {
                TrackNames[c] = "";
                TrackColors[c] = -1;
                for (int r = 0; r < height; r++) Clips[c, r] = new ClipInfo { State = ClipState.Empty, Name = "", Rgb = -1 };
            }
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
        public void Play() => Send("/livevr/transport/play");
        public void Stop() => Send("/livevr/transport/stop");

        void Update()
        {
            if (_udp == null) return;
            float now = Time.unscaledTime;
            while (_udp.Inbox.TryDequeue(out var d))
            {
                if (Osc.TryDecode(d.Data, d.Length, out var address, out var args))
                {
                    _lastMessage = now;
                    Handle(address, args, d.ReceivedMicros);
                }
            }

            if (Target == null) return;
            // Say hello until the script answers, and again if it goes quiet (e.g. Live restarted).
            if (!Connected && now >= _nextHello)
            {
                _nextHello = now + 2f;
                Send("/livevr/hello", replyPort, width, height);
            }
            if (now >= _nextPing)
            {
                _nextPing = now + 1f;
                _pings[++_pingSeq] = MonoClock.NowMicros;
                if (_pings.Count > 20) _pings.Clear();
                Send("/livevr/ping", _pingSeq);
            }
        }

        void Handle(string address, System.Collections.Generic.List<object> a, long receivedMicros)
        {
            switch (address)
            {
                case "/livevr/tempo": Tempo = Osc.Float(a, 0); break;
                case "/livevr/playing": IsPlaying = Osc.Int(a, 0) != 0; break;
                case "/livevr/beat":
                    Beat = Osc.Int(a, 0);
                    LastBeatAt = Time.unscaledTime;
                    break;
                case "/livevr/pong":
                    int seq = Osc.Int(a, 0);
                    if (_pings.TryGetValue(seq, out long sent))
                    {
                        _pings.Remove(seq);
                        ControlRoundTrip.Add((receivedMicros - sent) / 1000.0);
                    }
                    break;
                case "/livevr/track":
                {
                    int c = Osc.Int(a, 0);
                    if (c < 0 || c >= width) break;
                    TrackNames[c] = Osc.Str(a, 1);
                    TrackColors[c] = Osc.Int(a, 2, -1);
                    for (int r = 0; r < height; r++) ClipChanged?.Invoke(c, r);
                    break;
                }
                case "/livevr/clip":
                {
                    int c = Osc.Int(a, 0), r = Osc.Int(a, 1);
                    if (c < 0 || c >= width || r < 0 || r >= height) break;
                    Clips[c, r] = new ClipInfo
                    {
                        State = (ClipState)Mathf.Clamp(Osc.Int(a, 2), 0, 4),
                        Name = Osc.Str(a, 3),
                        Rgb = Osc.Int(a, 4, -1),
                    };
                    ClipChanged?.Invoke(c, r);
                    break;
                }
            }
        }

        public static Color ToColor(int rgb, float brightness = 1f)
        {
            if (rgb < 0) return new Color(0.25f, 0.25f, 0.28f);
            return new Color(((rgb >> 16) & 0xFF) / 255f * brightness, ((rgb >> 8) & 0xFF) / 255f * brightness,
                (rgb & 0xFF) / 255f * brightness);
        }
    }
}
