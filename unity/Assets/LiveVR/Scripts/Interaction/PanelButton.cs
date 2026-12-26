using System;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Interaction
{
    /// <summary>
    /// A small pressable button on a panel (track stop, scene launch, bank arrows):
    /// a PokeTarget with an optional icon and label on its face. The owner sets its
    /// colors and state every frame; this only draws and reports presses.
    /// </summary>
    [RequireComponent(typeof(PokeTarget))]
    public class PanelButton : MonoBehaviour
    {
        public event Action Clicked;

        public PokeTarget Target { get; private set; }
        public MeshRenderer Icon { get; private set; }
        public TextMeshPro Text { get; private set; }

        /// <summary>Makes a button lying on <paramref name="parent"/>'s XZ plane. Size is the drawn size; touches count a little outside it.</summary>
        public static PanelButton Create(Transform parent, string name, Vector3 localPos, Vector2 size, float hitMargin = 0.002f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var target = go.AddComponent<PokeTarget>();
            target.size = size;
            target.thickness = 0.006f;
            target.margin = hitMargin;
            target.tap.predict = false; // control buttons fire on contact only
            target.baseColor = Look.ButtonBody;
            var b = go.AddComponent<PanelButton>();
            b.Target = target;
            return b;
        }

        void Awake()
        {
            if (Target == null) Target = GetComponent<PokeTarget>();
            Target.Pressed += () =>
            {
                Clicked?.Invoke();
                ClickSound.Play(); // after, so that a press that changes the click plays the new one
            };
        }

        public PanelButton WithIcon(Mesh mesh, Vector3 offset = default)
        {
            Icon = Look.Shape(Target.Face, "Icon", mesh, Look.Text);
            Icon.transform.localPosition += offset;
            return this;
        }

        public PanelButton WithLabel(float capHeight, Vector3 offset = default, TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            Text = Look.Label(Target.Face, "Label", offset, new Vector2(Target.size.x - 0.004f, Target.size.y), capHeight, align, Look.Text);
            return this;
        }

        public void SetIconColor(Color c)
        {
            if (Icon != null) Look.SetColor(Icon, c);
        }
    }
}
