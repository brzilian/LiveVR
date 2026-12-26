using UnityEngine;

namespace LiveVR.UI
{
    /// <summary>
    /// Darkens the room behind the panels. Passthrough shows wherever the camera's picture is
    /// see-through, so a background that is partly black lets only part of the room in.
    /// </summary>
    public class RoomDim : MonoBehaviour
    {
        const float Dimmed = 0.55f, Seconds = 0.3f;

        Camera _camera;
        Color _clear; // the scene's own background
        float _dim;

        void Update()
        {
            float to = AppSettings.RoomDimmed ? Dimmed : 0f;
            if (_camera == null)
            {
                _camera = Camera.main;
                if (_camera == null) return;
                _clear = _camera.backgroundColor;
                _dim = 0f;
            }
            if (_dim == to) return;
            float step = Dimmed * Time.unscaledDeltaTime / Seconds;
            _dim = to > _dim ? Mathf.Min(to, _dim + step) : Mathf.Max(to, _dim - step);
            _camera.backgroundColor = _dim > 0f ? new Color(0f, 0f, 0f, Mathf.Max(_dim, _clear.a)) : _clear;
        }
    }
}
