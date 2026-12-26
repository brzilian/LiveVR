using LiveVR.Interaction;
using UnityEngine;

namespace LiveVR.Input
{
    /// <summary>
    /// Mouse and keyboard stand-in for hands, so the whole loop (pads, bridge, Live)
    /// can be tested from the Unity Editor on the Mac. Click a pad or tile, drag a fader, or hold
    /// keys 1-4 for the four pads. M opens and closes the palm menu.
    /// </summary>
    public class EditorPointer : MonoBehaviour
    {
        public NotePad[] keyPads = new NotePad[0];
        PokeTarget _held;
        TouchSlider _slider;

        void Update()
        {
            var cam = Camera.main;
            if (cam == null) return;

            if (MouseDown())
            {
                var ray = cam.ScreenPointToRay(MousePosition());
                if (Physics.Raycast(ray, out var hit, 10f))
                {
                    _held = hit.collider.GetComponentInParent<PokeTarget>();
                    if (_held != null) _held.SetPointerPressed(true);
                    _slider = hit.collider.GetComponentInParent<TouchSlider>();
                    if (_slider != null && OnSurface(cam, _slider.transform, out var start)) _slider.PointerDown(start);
                }
            }
            if (_slider != null)
            {
                if (MouseUp())
                {
                    _slider.PointerUp();
                    _slider = null;
                }
                else if (OnSurface(cam, _slider.transform, out var at)) _slider.PointerMove(at);
            }
            if (MouseUp() && _held != null)
            {
                _held.SetPointerPressed(false);
                _held = null;
            }

            for (int i = 0; i < keyPads.Length && i < 9; i++)
            {
                if (keyPads[i] == null) continue;
                if (KeyDown(i)) keyPads[i].Target.SetPointerPressed(true);
                if (KeyUp(i)) keyPads[i].Target.SetPointerPressed(false);
            }
        }

        /// <summary>M was pressed: the palm menu, for want of a palm.</summary>
        public static bool MenuKeyDown() => KeyMDown();

        /// <summary>Where the mouse points on a panel, for panels that react to a hand nearby.</summary>
        public static bool TryPoint(Transform surface, out Vector3 point)
        {
            point = default;
            var cam = Camera.main;
            return cam != null && OnSurface(cam, surface, out point);
        }

        /// <summary>Where the mouse points on a control's surface, also past its edges.</summary>
        static bool OnSurface(Camera cam, Transform surface, out Vector3 point)
        {
            var ray = cam.ScreenPointToRay(MousePosition());
            bool hit = new Plane(surface.up, surface.position).Raycast(ray, out float distance);
            point = hit ? ray.GetPoint(distance) : default;
            return hit;
        }

#if ENABLE_INPUT_SYSTEM
        static bool MouseDown() => UnityEngine.InputSystem.Mouse.current?.leftButton.wasPressedThisFrame ?? false;
        static bool MouseUp() => UnityEngine.InputSystem.Mouse.current?.leftButton.wasReleasedThisFrame ?? false;
        static Vector3 MousePosition() => UnityEngine.InputSystem.Mouse.current?.position.ReadValue() ?? Vector2.zero;
        static UnityEngine.InputSystem.Controls.KeyControl DigitKey(int i) =>
            UnityEngine.InputSystem.Keyboard.current?[UnityEngine.InputSystem.Key.Digit1 + i];
        static bool KeyDown(int i) => DigitKey(i)?.wasPressedThisFrame ?? false;
        static bool KeyUp(int i) => DigitKey(i)?.wasReleasedThisFrame ?? false;
        static bool KeyMDown() => UnityEngine.InputSystem.Keyboard.current?.mKey.wasPressedThisFrame ?? false;
#elif ENABLE_LEGACY_INPUT_MANAGER
        static bool MouseDown() => UnityEngine.Input.GetMouseButtonDown(0);
        static bool MouseUp() => UnityEngine.Input.GetMouseButtonUp(0);
        static Vector3 MousePosition() => UnityEngine.Input.mousePosition;
        static bool KeyDown(int i) => UnityEngine.Input.GetKeyDown(KeyCode.Alpha1 + i);
        static bool KeyUp(int i) => UnityEngine.Input.GetKeyUp(KeyCode.Alpha1 + i);
        static bool KeyMDown() => UnityEngine.Input.GetKeyDown(KeyCode.M);
#else
        static bool MouseDown() => false;
        static bool MouseUp() => false;
        static Vector3 MousePosition() => Vector3.zero;
        static bool KeyDown(int i) => false;
        static bool KeyUp(int i) => false;
        static bool KeyMDown() => false;
#endif
    }
}
