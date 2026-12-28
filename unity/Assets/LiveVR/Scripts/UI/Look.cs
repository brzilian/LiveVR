using System.Collections.Generic;
using TMPro;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace LiveVR.UI
{
    /// <summary>
    /// The smoked glass design language from the spec, in one place: colors, materials,
    /// and helpers that make flat shapes and labels on a panel.
    ///
    /// Panels lie in their local XZ plane facing +Y (like PokeTarget), so "up" on the
    /// panel is +Z and text is laid flat with Euler(90, 0, 0).
    /// </summary>
    public static partial class Look
    {
        /// <summary>The app's own color: hover, focus, selection, beat. Never a clip state.</summary>
        public static readonly Color Cyan = new Color32(0x8F, 0xE3, 0xE8, 0xFF);
        /// <summary>Panel glass, #101114. 75% unless the settings say otherwise.</summary>
        [AutoStaticsCleanup]
        public static Color Glass { get; private set; } = new Color(0x10 / 255f, 0x11 / 255f, 0x14 / 255f, 0.75f);
        public static readonly Color Edge = new Color(0.62f, 0.65f, 0.70f);
        public static readonly Color Text = new Color(0.92f, 0.94f, 0.95f);
        public static readonly Color TextDim = new Color(0.58f, 0.61f, 0.66f);
        public static readonly Color Outline = new Color(0.36f, 0.38f, 0.42f);
        public static readonly Color ButtonBody = new Color(0.20f, 0.21f, 0.24f);
        /// <summary>Red means recording only.</summary>
        public static readonly Color Record = new Color(0.92f, 0.18f, 0.16f);

        /// <summary>Opaque URP Lit, for tiles, buttons and icons (set by LiveVRApp).</summary>
        [AutoStaticsCleanup] public static Material Solid;
        /// <summary>Transparent URP material for the glass slab (set by LiveVRApp).</summary>
        [AutoStaticsCleanup] public static Material GlassMaterial;

        [NoAutoStaticsCleanup] static MaterialPropertyBlock _props; // scratch: filled anew at each use
        [AutoStaticsCleanup] static readonly List<Renderer> _glass = new List<Renderer>();

        /// <summary>Gives a panel's slab, or the like, the color of the glass, now and when its opacity changes.</summary>
        public static void MakeGlass(Renderer r)
        {
            _glass.RemoveAll(g => g == null); // panels are rebuilt now and then
            _glass.Add(r);
            SetColor(r, Glass);
        }

        /// <summary>How much the glass hides of the room, 0..1. Changes every panel at once.</summary>
        public static void SetOpacity(float opacity)
        {
            if (Glass.a == opacity) return;
            Glass = new Color(Glass.r, Glass.g, Glass.b, opacity);
            foreach (var r in _glass) if (r != null) SetColor(r, Glass);
        }

        public static void SetColor(Renderer r, Color c)
        {
            if (r == null) return;
            if (_props == null) _props = new MaterialPropertyBlock();
            r.GetPropertyBlock(_props);
            _props.SetColor("_BaseColor", c); // URP
            _props.SetColor("_Color", c);     // Built-in
            r.SetPropertyBlock(_props);
        }

        /// <summary>A flat mesh object lying on the parent's XZ plane, a hair above it.</summary>
        public static MeshRenderer Shape(Transform parent, string name, Mesh mesh, Color color, float lift = 0.0004f, Material material = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0, lift, 0);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material != null ? material : Solid;
            SetColor(r, color);
            return r;
        }

        /// <summary>Fills a tile from left to right while a finger holds it. Goes on its Face.</summary>
        public static MeshRenderer HoldFill(Transform face)
        {
            var r = Shape(face, "Hold", ShapeMesh.Box(1f, 1f), Cyan, 0.0002f);
            r.enabled = false;
            return r;
        }

        public static void ShowHold(MeshRenderer r, float fill, Vector2 size, Color color)
        {
            if (r == null) return;
            r.enabled = fill > 0f;
            if (fill <= 0f) return;
            r.transform.localScale = new Vector3(Mathf.Max(0.0001f, size.x * fill), 1f, size.y);
            r.transform.localPosition = new Vector3(-size.x * (1f - fill) / 2f, 0.0002f, 0);
            SetColor(r, color);
        }

        /// <summary>
        /// A line of TMP's default font is about 1.6 cap heights tall with its accents and tails.
        /// In a lower box, TMP's ellipsis mode drops the whole text instead of shortening it.
        /// </summary>
        const float LinePerCap = 1.8f;

        /// <summary>
        /// World-space TextMeshPro lying flat on the parent, reading along +X with its top
        /// toward +Z. <paramref name="capHeight"/> is in meters (spec: 5 mm Perform, 4 mm Produce).
        /// Text is centered up and down in the box, which grows if it is too low for a line.
        /// </summary>
        public static TextMeshPro Label(Transform parent, string name, Vector3 localPos, Vector2 box, float capHeight,
            TextAlignmentOptions align, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos + new Vector3(0, 0.0008f, 0);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var t = go.AddComponent<TextMeshPro>();
            // World-space TMP: cap height is about 0.07 x font size (in meters).
            t.fontSize = capHeight / 0.07f;
            t.color = color;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.rectTransform.sizeDelta = new Vector2(box.x, Mathf.Max(box.y, capHeight * LinePerCap));
            t.text = "";
            return t;
        }

        /// <summary>Black or white, whichever reads better on this background.</summary>
        public static Color TextOn(Color bg)
        {
            float l = 0.2126f * bg.r + 0.7152f * bg.g + 0.0722f * bg.b;
            return l > 0.45f ? new Color(0.06f, 0.06f, 0.07f) : Text;
        }
    }
}
