using UnityEngine;

namespace LiveVR.Interaction
{
    /// <summary>
    /// Sets a pad's velocity: press the pad and drag up or down, the same gesture as a fader.
    /// It lies over the pad and draws nothing; the pad shows the number. The sequencer's steps
    /// use it too, also for chance, and sideways for length.
    /// </summary>
    public class VelocityDrag : TouchSlider
    {
        protected override void Build()
        {
            // Only for the Editor's mouse, which should hit this and not the pad under it.
            Block("Mouse area", new Vector3(size.x, 0.001f, size.y), out var area).enabled = false;
            area.localPosition = new Vector3(0, 0.001f, 0);
        }

        protected override void Draw() { }
    }
}
