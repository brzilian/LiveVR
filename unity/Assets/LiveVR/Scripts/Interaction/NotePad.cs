using LiveVR.Net;
using UnityEngine;

namespace LiveVR.Interaction
{
    /// <summary>A drum or note pad: note on when pressed, note off when released, fixed velocity.</summary>
    [RequireComponent(typeof(PokeTarget))]
    public class NotePad : MonoBehaviour
    {
        public BridgeClient bridge;
        [Range(0, 127)] public int note = 36;
        [Range(1, 127)] public int velocity = 100;
        [Range(0, 15)] public int channel = 0;

        public PokeTarget Target { get; private set; }

        void Awake()
        {
            Target = GetComponent<PokeTarget>();
            Target.Pressed += OnPressed;
            Target.Released += OnReleased;
        }

        void OnDestroy()
        {
            Target.Pressed -= OnPressed;
            Target.Released -= OnReleased;
        }

        // Send straight from the press event, in the same frame it was detected.
        void OnPressed() => bridge?.SendNote(note, velocity, channel);
        void OnReleased() => bridge?.SendNote(note, 0, channel);
    }
}
