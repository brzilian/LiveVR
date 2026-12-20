using UnityEngine;

namespace LiveVR.Input
{
    /// <summary>
    /// Reports any transforms as fingertips. A fallback if the Interaction SDK hands
    /// are not available, e.g. OVRSkeleton bone transforms or a test object.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class TransformFingertips : MonoBehaviour
    {
        public Transform[] tips = new Transform[0];

        void Update()
        {
            for (int i = 0; i < tips.Length; i++)
                if (tips[i] != null && tips[i].gameObject.activeInHierarchy)
                    Fingertips.Report(100 + i, tips[i].position);
        }
    }
}
