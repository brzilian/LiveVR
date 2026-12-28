using System.Text;
using LiveVR.Input;
using LiveVR.Net;
using TMPro;
using UnityEngine;

namespace LiveVR.UI
{
    /// <summary>World-space text above the pads with link state and the latency numbers.</summary>
    public class LatencyHud : MonoBehaviour
    {
        public BridgeClient bridge;
        public LiveClient live;
        public IsdkHandFingertips hands;

        TextMeshPro _text;
        float _next;
        readonly StringBuilder _sb = new StringBuilder(512);

        void Start()
        {
            // TextMeshPro, not the legacy TextMesh: its shader renders in both eyes on the
            // Quest (single-pass instanced). Needs TMP Essential Resources imported once.
            _text = gameObject.AddComponent<TextMeshPro>();
            _text.fontSize = 0.07f; // world-space TMP: 10 pt is about 1 m, so ~5 mm capitals
            _text.color = new Color(0.92f, 0.94f, 0.95f);
            _text.alignment = TextAlignmentOptions.BottomLeft;
            _text.rectTransform.pivot = new Vector2(0f, 0f);
            _text.rectTransform.sizeDelta = new Vector2(0.32f, 0.12f);
        }

        static string Ms(double v) => double.IsNaN(v) ? "-" : v.ToString("0.0");

        void Update()
        {
            if (_text == null || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.2f;
            _sb.Clear();

            if (bridge == null) _sb.AppendLine("No BridgeClient");
            else
            {
                switch (bridge.State)
                {
                    case BridgeClient.LinkState.Connected:
                        _sb.Append("Bridge: ").Append(bridge.BridgeName).Append(" (").Append(bridge.Bridge.Address).Append(')');
                        _sb.Append("   ping ").Append(Ms(bridge.PingRoundTrip.Median)).Append(" ms").AppendLine();
                        break;
                    case BridgeClient.LinkState.Lost:
                        _sb.AppendLine("Bridge: LOST, searching again");
                        break;
                    default:
                        _sb.AppendLine(bridge.Mac == null ? "Bridge: not paired yet (use the LiveVR App component)" : "Bridge: waiting for reply...");
                        break;
                }
                var p = bridge.PressToMidi;
                _sb.Append("Press > MIDI  last ").Append(Ms(p.Last)).Append("  median ").Append(Ms(p.Median))
                   .Append("  p95 ").Append(Ms(p.P95)).Append(" ms   n=").Append(p.Count).AppendLine();
                if (p.Count >= 20)
                {
                    bool pass = p.Median < 20 && p.P95 < 35;
                    _sb.AppendLine(pass ? "Gate: PASS (median < 20, p95 < 35)" : "Gate: FAIL (median < 20, p95 < 35)");
                }
                _sb.Append("Note round trip median ").Append(Ms(bridge.NoteRoundTrip.Median)).Append(" ms   clock +/-")
                   .Append((bridge.Clock.BestRttMicros / 2000.0).ToString("0.0")).Append(" ms").AppendLine();
            }

            if (hands != null)
            {
                _sb.AppendLine(hands.Status);
                if (hands.QuestSettings.Length > 0) _sb.AppendLine(hands.QuestSettings);
            }
            _sb.Append("Hits ").Append(Interaction.PokeTarget.PressCount)
               .Append("   early ").Append(Interaction.PokeTarget.PredictedCount)
               .Append("   early but shallow ").Append(Interaction.PokeTarget.ShallowCount).AppendLine();
            var early = Interaction.PokeTarget.EarlyByMs;
            var speed = Interaction.PokeTarget.SpeedAtHit;
            _sb.Append("Fired before tracked contact  last ").Append(Ms(early.Last)).Append("  median ").Append(Ms(early.Median))
               .Append(" ms   n=").Append(early.Count)
               .Append("   finger speed at hit ").Append(double.IsNaN(speed.Median) ? "-" : speed.Median.ToString("0.00")).Append(" m/s").AppendLine();

            if (live != null)
            {
                if (live.Connected)
                {
                    bool beatOn = Time.unscaledTime - live.LastBeatAt < 0.12f;
                    _sb.Append("Live: ").Append(live.Tempo.ToString("0.0")).Append(" BPM  ")
                       .Append(live.IsPlaying ? "playing " : "stopped ").Append(beatOn ? "[*]" : "[ ]")
                       .Append("   control ").Append(Ms(live.ControlRoundTrip.Median)).Append(" ms");
                }
                else _sb.Append("Live: no reply from the LiveVR script");
            }
            _text.text = _sb.ToString();
        }
    }
}
