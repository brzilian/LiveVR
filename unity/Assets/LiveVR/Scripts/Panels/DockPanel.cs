using System.Collections.Generic;
using LiveVR.Interaction;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// The dock: one icon per panel. One press hides the panel, one more brings it back where it
    /// was. A lit tile with a cyan bar is a panel that shows; an outline is a hidden one.
    ///
    /// The dock stays put in the room like the panels and has the same move handle. What is
    /// hidden is remembered for the workspace. It works without Live, too.
    /// </summary>
    public class DockPanel : GlassPanel
    {
        // Spec sizes for this panel: 48 mm tiles with 10 mm between them.
        const float Tile = 0.048f, TileGap = 0.010f, Padding = 0.010f;
        public const float IconSize = 0.019f;
        const float LabelCap = 0.0045f;

        static readonly Color OpenBody = new Color(0.24f, 0.26f, 0.29f);

        sealed class Item
        {
            public GlassPanel Panel;
            public string Id, Label;
            public Mesh Icon;
            public PanelButton Button;
            public MeshRenderer Bar, Outline, Rim;
        }

        readonly List<Item> _items = new List<Item>();

        /// <summary>Adds a panel's icon. Call before the dock starts. Hides the panel if it was hidden last time.</summary>
        public void Add(GlassPanel panel, string id, string label, Mesh icon)
        {
            _items.Add(new Item { Panel = panel, Id = id, Label = label, Icon = icon });
            if (PlayerPrefs.GetString(Key(id), "") == "1") panel.StartHidden();
        }

        string Key(string id) => $"LiveVR.Dock.Hidden.{id}.{(workspace == WorkspaceKind.Perform ? "perform" : "produce")}";

        void Start()
        {
            S = Workspace.For(workspace);
            int n = _items.Count;
            Width = 2 * Pad + n * Tile + (n - 1) * TileGap;
            Depth = 2 * Padding + Tile;
            BuildFrame();

            Targets = new PokeTarget[n];
            for (int i = 0; i < n; i++)
            {
                var item = _items[i];
                float x = -Width / 2f + Pad + Tile / 2f + i * (Tile + TileGap);
                var b = PanelButton.Create(transform, item.Label + " icon", new Vector3(x, 0, 0), new Vector2(Tile, Tile), 0.003f);
                b.WithIcon(item.Icon, new Vector3(0, 0, 0.0065f));
                b.WithLabel(LabelCap, new Vector3(0, 0, -0.0105f), TextAlignmentOptions.Center);
                b.Text.text = item.Label;
                b.Target.hoverTint = false; // the rim shows it
                item.Bar = Look.Shape(b.Target.Face, "Showing", ShapeMesh.Pill(0.016f, 0.0018f), Look.Cyan);
                item.Bar.transform.localPosition += new Vector3(0, 0, -0.0185f);
                item.Outline = Look.Shape(b.Target.Face, "Outline", ShapeMesh.Frame(Tile, Tile, 0.0006f), Look.Outline);
                item.Rim = Look.Shape(b.Target.Face, "Hover rim", ShapeMesh.Frame(Tile, Tile, 0.0010f), Look.Cyan, 0.0006f);
                b.Clicked += () => Toggle(item);
                item.Button = b;
                Targets[i] = b.Target;
            }
            AddPlacement("Dock");
        }

        void Toggle(Item item)
        {
            bool show = !item.Panel.Shown;
            item.Panel.SetShown(show, item.Button.transform);
            PlayerPrefs.SetString(Key(item.Id), show ? "" : "1");
            PlayerPrefs.Save();
        }

        void Update()
        {
            if (Placement == null) return;
            UpdateChrome(true);
            foreach (var item in _items)
            {
                bool on = item.Panel.Shown;
                var target = item.Button.Target;
                target.interactable = !Placement.IsGrabbed;
                target.showBody = on;
                target.baseColor = OpenBody * CoverDim;
                target.lit = 0.7f;
                item.Button.SetIconColor((on ? Color.white : Look.TextDim) * CoverDim);
                item.Button.Text.color = (on ? Color.white : Look.TextDim) * CoverDim;
                item.Bar.enabled = on;
                item.Outline.enabled = !on;
                item.Rim.enabled = target.IsHovered || target.IsPressed;
            }
        }
    }
}
