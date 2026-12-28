using LiveVR.Interaction;
using TMPro;
using UnityEngine;

namespace LiveVR.UI
{
    /// <summary>
    /// A small sign over the middle of a panel that says the connection is gone, or back. It only
    /// covers what can't be pressed just then, and never takes a touch itself.
    /// </summary>
    public class ConnectionBanner : MonoBehaviour
    {
        const float Mm = 0.001f, Width = 212f, Depth = 40f, LabelShare = 0.7f;
        const float Above = 0.012f; // clear of tiles that lift under a finger
        static readonly Color Backing = new Color(0.09f, 0.094f, 0.106f);

        MeshRenderer _rim, _ok, _wait;
        TextMeshPro _title, _words;

        /// <summary>Lies on <paramref name="panel"/>, in its middle.</summary>
        public static ConnectionBanner Create(Transform panel)
        {
            var go = new GameObject("Connection banner");
            go.transform.SetParent(panel, false);
            go.transform.localPosition = new Vector3(0, Above, 0);
            return go.AddComponent<ConnectionBanner>();
        }

        void Awake()
        {
            float w = Width * Mm, d = Depth * Mm;
            Look.Shape(transform, "Backing", ShapeMesh.Box(w, d), Backing, 0f);
            _rim = Look.Shape(transform, "Rim", ShapeMesh.Frame(w, d, 0.0012f), Look.Text, 0.0003f);
            var icon = new Vector3((19f - Width / 2f) * Mm, 0.0006f, 0);
            _ok = Look.Shape(transform, "Back", ShapeMesh.CheckIcon(0.016f), Look.Text);
            _wait = Look.Shape(transform, "Waiting", ShapeMesh.WaitIcon(0.016f), Look.Text);
            _ok.transform.localPosition = _wait.transform.localPosition = icon;
            var box = new Vector2((Width - 42f) * Mm, 0.012f);
            float x = 36f * Mm + box.x / 2f - w / 2f;
            _title = Look.Label(transform, "Title", new Vector3(x, 0, 0.007f), box, 8.4f * LabelShare * Mm, TextAlignmentOptions.Left, Look.Text);
            _words = Look.Label(transform, "Words", new Vector3(x, 0, -0.007f), box, 6.8f * LabelShare * Mm, TextAlignmentOptions.Left, Look.Text);
        }

        public void Show(string title, string words, bool ok, Color color)
        {
            if (_title.text != title) _title.text = title;
            if (_words.text != words) _words.text = words;
            _title.color = color;
            Look.SetColor(_rim, color);
            Look.SetColor(_ok, color);
            Look.SetColor(_wait, color);
            _ok.enabled = ok;
            _wait.enabled = !ok;
            Turn(_wait.transform);
        }

        /// <summary>Turns a <see cref="ShapeMesh.WaitIcon"/>, once every four seconds.</summary>
        public static void Turn(Transform icon) => icon.localRotation = Quaternion.Euler(0, Time.unscaledTime % 4f * 90f, 0);
    }
}
