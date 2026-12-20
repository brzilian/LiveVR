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

        IHand _left, _right;
        float _nextSearch;

        public bool HasHands => _left != null || _right != null;

        /// <summary>One line for the readout: were the hands found, and are they tracked now.</summary>
        public string Status =>
            $"Hands: left {State(_left)}, right {State(_right)}, fingertips {Fingertips.Current.Count}";

        static string State(IHand hand) =>
            hand == null ? "not found" : hand.IsTrackedDataValid ? "tracked" : "found, not tracked";

        void Awake()
        {
            _left = leftHand as IHand;
            _right = rightHand as IHand;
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
