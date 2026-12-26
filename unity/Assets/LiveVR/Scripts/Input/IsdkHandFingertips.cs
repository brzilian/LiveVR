using LiveVR.Interaction;
using Oculus.Interaction.Input;
using UnityEngine;

namespace LiveVR.Input
{
    /// <summary>
    /// Reads index fingertips from the Meta Interaction SDK hands and reports them to
    /// <see cref="Fingertips"/>. Also tells whether a hand is pinching, for placement.
    ///
    /// This is the only file that depends on the Meta XR SDK. If an SDK update breaks
    /// it, fix it here, or delete it and use <see cref="TransformFingertips"/>.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class IsdkHandFingertips : MonoBehaviour
    {
        [Tooltip("Optional: a component implementing IHand for each hand. Found automatically if empty.")]
        public MonoBehaviour leftHand, rightHand;

        [Tooltip("Ask the Quest for Fast Motion Mode (high-frequency hand tracking, about 60 Hz instead of 30) at start. " +
                 "Only a hint: also set OVR Manager > Quest Features > Hand Tracking Frequency to High, or the headset's developer override.")]
        public bool fastMotionMode = true;
        [Tooltip("Display refresh rate to request at start, Hz (Quest 3: 72, 80, 90, 120). 0 leaves it alone. Higher = less wait per frame, more battery.")]
        public float displayRefreshHz = 90f;

        IHand _left, _right;
        float _nextSearch;

        // Hand data rate: how often the right index tip actually changes.
        Vector3 _lastTip;
        int _changes;
        float _rateStart;

        /// <summary>New hand samples per second seen by the app (right hand), or 0 before the first second.</summary>
        public float HandDataHz { get; private set; }

        public bool HasHands => _left != null || _right != null;

        /// <summary>One line for the readout: were the hands found, and are they tracked now.</summary>
        public string Status =>
            $"Hands: left {State(_left)}, right {State(_right)}, fingertips {Fingertips.Current.Count}, data {HandDataHz:0} Hz";

        static string State(IHand hand) =>
            hand == null ? "not found" : hand.IsTrackedDataValid ? "tracked" : "found, not tracked";

        void Awake()
        {
            _left = leftHand as IHand;
            _right = rightHand as IHand;
        }

        string _fmm = "", _hzAsked = "";
        bool _hzOffered;
        float _hzRetryAt = -1f;

        void Start()
        {
            if (Application.isEditor) return;
            _fmm = "off";
            try
            {
                if (fastMotionMode) _fmm = OVRPlugin.RequestFastMotionMode(true).ToString();
            }
            catch (System.Exception e) { _fmm = "failed (" + e.GetType().Name + ")"; }
            RequestDisplayRate();
            _hzRetryAt = Time.unscaledTime + 3f; // the change lands a few frames later; ask once more if it didn't
            Debug.Log("[LiveVR] " + QuestSettings);
        }

        void RequestDisplayRate()
        {
            if (displayRefreshHz <= 0f) { _hzAsked = "not changed"; return; }
            try
            {
                var offered = new System.Text.StringBuilder();
                _hzOffered = false;
                foreach (var f in OVRPlugin.systemDisplayFrequenciesAvailable)
                {
                    if (Mathf.Abs(f - displayRefreshHz) < 0.5f) _hzOffered = true;
                    offered.Append(offered.Length > 0 ? "/" : "").Append(f.ToString("0"));
                }
                if (_hzOffered) OVRPlugin.systemDisplayFrequency = displayRefreshHz;
                _hzAsked = "asked " + displayRefreshHz.ToString("0") + (_hzOffered ? "" : ", not offered: " + offered);
            }
            catch (System.Exception e) { _hzAsked = "request failed (" + e.GetType().Name + ")"; }
        }

        /// <summary>Fast Motion Mode answer and the display rate right now (read live: a rate change lands a few frames after the request).</summary>
        public string QuestSettings
        {
            get
            {
                if (_fmm.Length == 0) return "";
                string now;
                try { now = OVRPlugin.systemDisplayFrequency.ToString("0"); }
                catch (System.Exception) { now = "?"; }
                return $"Fast motion request: {_fmm}   display {now} Hz ({_hzAsked})";
            }
        }

        void Update()
        {
            if ((_left == null || _right == null) && Time.unscaledTime >= _nextSearch)
            {
                _nextSearch = Time.unscaledTime + 1f;
                FindHands();
            }
            ReportTip(_left, 0);
            ReportTip(_right, 1);
            MeasureRate();
            if (_hzRetryAt > 0f && Time.unscaledTime >= _hzRetryAt)
            {
                _hzRetryAt = -1f;
                if (_hzOffered && Mathf.Abs(OVRPlugin.systemDisplayFrequency - displayRefreshHz) > 0.5f) RequestDisplayRate();
            }
        }

        void MeasureRate()
        {
            if (_right != null && _right.IsTrackedDataValid && _right.GetJointPose(HandJointId.HandIndexTip, out Pose pose))
            {
                if (pose.position != _lastTip) _changes++;
                _lastTip = pose.position;
            }
            float elapsed = Time.unscaledTime - _rateStart;
            if (elapsed >= 1f)
            {
                HandDataHz = _changes / elapsed;
                _changes = 0;
                _rateStart = Time.unscaledTime;
            }
        }

        void FindHands()
        {
            // Prefer the plain Hand component; fall back to anything that implements IHand.
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (!(mb is IHand hand) || !mb.isActiveAndEnabled) continue;
                bool preferred = mb is Hand;
                if (hand.Handedness == Handedness.Left && (_left == null || (preferred && !(_left is Hand)))) _left = hand;
                if (hand.Handedness == Handedness.Right && (_right == null || (preferred && !(_right is Hand)))) _right = hand;
            }
        }

        static void ReportTip(IHand hand, int id)
        {
            if (hand == null || !hand.IsTrackedDataValid) return;
            if (hand.GetJointPose(HandJointId.HandIndexTip, out Pose pose))
                Fingertips.Report(id, pose.position);
        }

        public bool IsPinching(bool left)
        {
            var hand = left ? _left : _right;
            return hand != null && hand.IsTrackedDataValid && hand.GetIndexFingerIsPinching();
        }

        // Joint names that the Interaction SDK's old and new hand skeletons share. For a finger, 1 is its knuckle.
        static readonly HandJointId[] Knuckles = { HandJointId.HandIndex1, HandJointId.HandMiddle1, HandJointId.HandRing1 };
        static readonly HandJointId[] Tips = { HandJointId.HandIndexTip, HandJointId.HandMiddleTip, HandJointId.HandRingTip };
        readonly System.Numerics.Vector3[] _knuckles = new System.Numerics.Vector3[3], _tips = new System.Numerics.Vector3[3];

        /// <summary>
        /// Where a hand's palm is and which way it faces. Worked out from where the joints are, not
        /// how they are turned, because that differs between the SDK's hand skeletons.
        /// </summary>
        public bool TryGetPalm(bool left, out Palm palm)
        {
            palm = default;
            var hand = left ? _left : _right;
            if (hand == null || !hand.IsTrackedDataValid) return false;
            if (!TryGetJoint(hand, HandJointId.HandWristRoot, out var wrist) || !TryGetJoint(hand, HandJointId.HandPinky1, out var little)) return false;
            for (int i = 0; i < 3; i++)
                if (!TryGetJoint(hand, Knuckles[i], out _knuckles[i]) || !TryGetJoint(hand, Tips[i], out _tips[i])) return false;
            return Palm.TryRead(left, wrist, little, _knuckles, _tips, out palm);
        }

        static bool TryGetJoint(IHand hand, HandJointId id, out System.Numerics.Vector3 at)
        {
            bool known = hand.GetJointPose(id, out Pose pose);
            at = new System.Numerics.Vector3(pose.position.x, pose.position.y, pose.position.z);
            return known;
        }

        public bool TryGetIndexTip(bool left, out Vector3 position)
        {
            position = default;
            var hand = left ? _left : _right;
            if (hand == null || !hand.IsTrackedDataValid || !hand.GetJointPose(HandJointId.HandIndexTip, out Pose pose))
                return false;
            position = pose.position;
            return true;
        }
    }
}
