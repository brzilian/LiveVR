using System.Globalization;
using System.Linq;
using LiveVR.Input;
using UnityEngine;

namespace LiveVR.UI
{
    /// <summary>
    /// Makes a panel movable by hand and remembers where it was put (spec SPA-2, SPA-3).
    ///
    /// Pinch the move handle (just below the panel, in the middle) with either hand and move: the panel
    /// follows the pinch, keeps its tilt, and turns as you carry it round you, so it keeps facing you. Let go and its place is
    /// saved for this workspace. On the next launch it comes back to the same place.
    /// Hold a pinch with the left hand for 1.5 s anywhere else to bring the panel back in
    /// front of you (Recenter), e.g. after the headset's floor or boundary was reset.
    ///
    /// Places are saved in the headset's tracking space (PlayerPrefs). That holds while the
    /// Quest keeps the same boundary; spatial anchors (SPA-3) can replace it later.
    /// </summary>
    public class PanelPlacement : MonoBehaviour
    {
        [Tooltip("Key for the saved place, e.g. ClipLauncher. The workspace is added to it.")]
        public string panelId = "Panel";
        public IsdkHandFingertips hands;
        [Tooltip("The move handle. Pinches that start on it move the panel.")]
        public MoveHandle handle;

        [Header("First placement")]
        [Tooltip("Spec: panels float 42-46 cm from the user.")]
        public float distance = 0.44f;
        public float belowEyes = 0.26f;
        [Tooltip("How far the far edge tips up toward you, degrees. 0 = flat like a table, 90 = upright.")]
        public float tiltDegrees = 40f;

        [Header("Beside another panel")]
        [Tooltip("Optional: start to the left of this panel instead of straight ahead.")]
        public PanelPlacement leftOf;
        [Tooltip("Optional: start to the right of this panel. Left Of wins if both are set.")]
        public PanelPlacement rightOf;
        [Tooltip("Optional: start above or below this panel, in its plane. Wins over the two above.")]
        public PanelPlacement attachTo;
        [Tooltip("How far up the other panel's plane this one stands, from middle to middle, meters. Negative = below.")]
        public float attachAt;
        [Tooltip("Start this much nearer than the panel beside it, down the tilt, meters.")]
        public float slide;
        [Tooltip("The panel's width (x) and depth (y), meters, so neighbors don't overlap.")]
        public Vector2 size = new Vector2(0.43f, 0.3f);

        [Tooltip("Hold a left-hand pinch this long (not on the move handle) to recenter. 0 turns it off.")]
        public float recenterPinchSeconds = 1.5f;

        public bool IsGrabbed => _grabHand >= 0;
        /// <summary>It has found its place, saved or new.</summary>
        public bool IsPlaced => _placed;

        static float _recenteredAt = -1f; // the last time the panels were recentered
        static Pose _recenteredHead;      // and where the head was then
        float _offSince = -1f;            // since when this one hasn't been listening

        int _grabHand = -1;               // 0 left, 1 right
        Vector3 _grabOffset;              // panel position from the pinch, in the head-to-pinch yaw frame
        Quaternion _grabTurn;             // the panel's rotation in that frame, so grabbing doesn't jolt it
        Vector3 _grabbedFrom;             // where the panel was when the hand took hold
        readonly bool[] _wasPinching = new bool[2];
        float _recenterStart = -1f;
        bool _placed;
        Vector3 _targetPos;
        Quaternion _targetRot;

        PanelPlacement Neighbor => leftOf != null ? leftOf : rightOf;
        /// <summary>Which way round the user this panel lies from its neighbor: -1 left, 1 right.</summary>
        float Side => leftOf != null ? -1f : 1f;

        string Key => $"LiveVR.Panel.{panelId}.{Workspace.Id}";

        void Update()
        {
            var head = Camera.main != null ? Camera.main.transform : null;
            if (head == null) return;

            if (!_placed)
            {
                if (Time.timeSinceLevelLoad < 1f) return; // let tracking settle
                if (!Restore(head))
                {
                    if (attachTo != null)
                    {
                        if (!attachTo._placed) return;
                        Place(Attached(new Pose(attachTo.transform.position, attachTo.transform.rotation)));
                    }
                    else if (Neighbor == null) PlaceInFront(head);
                    else if (Neighbor._placed) PlaceBeside(head); // it may have been moved: go where it is
                    else return;
                }
                _placed = true;
            }
            if (hands == null) return;

            for (int h = 0; h < 2; h++)
            {
                bool left = h == 0;
                bool pinching = hands.IsPinching(left);
                bool started = pinching && !_wasPinching[h];
                _wasPinching[h] = pinching;

                if (started && _grabHand < 0 && !Fingertips.IsCapturedByOther(h, this) && handle != null && hands.TryGetIndexTip(left, out var tip) &&
                    handle.CanGrab(tip))
                {
                    _grabHand = h;
                    Fingertips.Capture(h, this);
                    var frame = HeadYaw(head, tip, transform.rotation);
                    _grabOffset = Quaternion.Inverse(frame) * (transform.position - tip);
                    _grabTurn = Quaternion.Inverse(frame) * transform.rotation;
                    _recenterStart = -1f;
                    _grabbedFrom = transform.position;
                }
                if (_grabHand == h && !pinching)
                {
                    _grabHand = -1;
                    Fingertips.ReleaseCapture(h, this);
                    if (Vector3.Distance(transform.position, _grabbedFrom) > 0.02f) MoveHandle.MarkLearned();
                    Save();
                }
            }

            if (_grabHand >= 0 && hands.TryGetIndexTip(_grabHand == 0, out var p))
            {
                // Turn with the hand around the user so the panel keeps facing them, and keep its tilt.
                var frame = HeadYaw(head, p, transform.rotation);
                _targetRot = frame * _grabTurn;
                _targetPos = p + frame * _grabOffset;
                // Light smoothing hides hand tracking jitter without feeling laggy.
                float k = 1f - Mathf.Exp(-25f * Time.unscaledDeltaTime);
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, _targetPos, k),
                    Quaternion.Slerp(transform.rotation, _targetRot, k));
            }

            // Recenter: a long left pinch that didn't grab anything. A finger on a fader or on
            // another panel's handle can look like a pinch; that one doesn't count.
            if (recenterPinchSeconds > 0f && _grabHand < 0 && hands.IsPinching(left: true) &&
                !Fingertips.IsCapturedByOther(0, this))
            {
                if (_recenterStart < 0f) _recenterStart = Time.unscaledTime;
                if (Time.unscaledTime - _recenterStart >= recenterPinchSeconds)
                {
                    PlaceInFront(head);
                    Save();
                    _recenteredHead = new Pose(head.position, head.rotation);
                    _recenteredAt = Time.unscaledTime;
                    _recenterStart = float.MaxValue; // once per pinch
                }
            }
            else if (!hands.IsPinching(left: true)) _recenterStart = -1f;
            else _recenterStart = float.MaxValue; // this pinch is doing something else; wait for the next one
        }

        static Quaternion HeadYaw(Transform head, Vector3 point, Quaternion fallback)
        {
            var flat = Vector3.ProjectOnPlane(point - head.position, Vector3.up);
            return flat.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : Yaw(fallback);
        }

        static Quaternion Yaw(Quaternion q)
        {
            var f = Vector3.ProjectOnPlane(q * Vector3.forward, Vector3.up);
            if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(q * Vector3.up, Vector3.up);
            return f.sqrMagnitude < 1e-6f ? Quaternion.identity : Quaternion.LookRotation(f.normalized, Vector3.up);
        }

        public void PlaceInFront(Transform head) => Place(FrontPose(new Pose(head.position, head.rotation)));

        void Place(Pose at) => transform.SetPositionAndRotation(at.position, at.rotation);

        /// <summary>Above or below the other panel, in the same plane.</summary>
        Pose Attached(Pose other) => new Pose(other.position + other.rotation * new Vector3(0, 0, attachAt), other.rotation);

        /// <summary>This panel's place in the layout in front of the user, wherever the others are now.</summary>
        Pose FrontPose(Pose head)
        {
            if (attachTo != null) return Attached(attachTo.FrontPose(head));
            var flat = Vector3.ProjectOnPlane(head.rotation * Vector3.forward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            flat.Normalize();
            if (Neighbor != null) flat = Quaternion.Euler(0, Side * BesideDegrees(distance), 0) * flat;
            var pos = head.position + flat * distance - Vector3.up * belowEyes;
            float tilt = hands != null && hands.HasHands ? tiltDegrees : 70f; // steeper in the Editor so the mouse can reach
            var rot = Quaternion.LookRotation(flat, Vector3.up) * Quaternion.Euler(-tilt, 0, 0);
            return new Pose(pos - rot * new Vector3(0, 0, slide), rot);
        }

        /// <summary>
        /// How far round the user to turn so this panel and its neighbor don't overlap. Tilted
        /// panels come closest at the near edge of the shallower one, so measure there.
        /// </summary>
        float BesideDegrees(float distance)
        {
            float closer = Mathf.Min(size.y / 2f + slide, Neighbor.size.y / 2f) * Mathf.Cos(tiltDegrees * Mathf.PI / 180f);
            float near = Mathf.Max(0.2f, distance - closer);
            return (Mathf.Atan2(size.x / 2f, near) + Mathf.Atan2(Neighbor.size.x / 2f, near)) * Mathf.Rad2Deg + 2f;
        }

        void PlaceBeside(Transform head)
        {
            var from = Neighbor.transform.position - head.position;
            float flat = Vector3.ProjectOnPlane(from, Vector3.up).magnitude;
            var turn = Quaternion.Euler(0, Side * BesideDegrees(flat), 0);
            var rot = turn * Neighbor.transform.rotation;
            transform.SetPositionAndRotation(head.position + turn * from - rot * new Vector3(0, 0, slide), rot);
        }

        void OnEnable()
        {
            // Hidden in the dock during a recenter: its old place may be anywhere by now.
            // Take the place it would have had then, among the others.
            if (!_placed || _recenteredAt <= _offSince) return;
            Place(FrontPose(_recenteredHead));
            Save();
        }

        void OnDisable()
        {
            _offSince = Time.unscaledTime;
            if (_grabHand >= 0) Fingertips.ReleaseCapture(_grabHand, this);
            _grabHand = -1;
        }

        void Save()
        {
            var p = transform.position;
            var r = transform.rotation;
            PlayerPrefs.SetString(Key, string.Join(",", new[] { p.x, p.y, p.z, r.x, r.y, r.z, r.w }
                .Select(v => v.ToString("R", CultureInfo.InvariantCulture))));
            PlayerPrefs.Save();
        }

        bool Restore(Transform head)
        {
            var s = PlayerPrefs.GetString(Key, "");
            if (string.IsNullOrEmpty(s)) return false;
            var parts = s.Split(',');
            if (parts.Length != 7) return false;
            var v = new float[7];
            for (int i = 0; i < 7; i++)
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return false;
            var pos = new Vector3(v[0], v[1], v[2]);
            // A place far away means the tracking origin moved (new boundary): start in front instead.
            if (Vector3.Distance(pos, head.position) > 2.5f) return false;
            transform.SetPositionAndRotation(pos, new Quaternion(v[3], v[4], v[5], v[6]));
            return true;
        }

        [ContextMenu("Forget saved place")]
        public void ForgetPlace()
        {
            PlayerPrefs.DeleteKey(Key);
            _placed = false;
        }
    }
}
