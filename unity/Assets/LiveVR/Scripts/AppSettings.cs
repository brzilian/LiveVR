using System;
using System.Globalization;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace LiveVR
{
    public enum ClickLevel { Off, Soft, Loud }

    /// <summary>
    /// What the settings panel changes. Remembered in the headset, the same for both workspaces.
    /// </summary>
    [AutoStaticsCleanup] // Load reads them again
    public static partial class AppSettings
    {
        /// <summary>The three pad sizes, mm.</summary>
        public static readonly int[] PadSizes = { 36, 40, 46 };
        public const int DefaultPadSize = 40, DefaultPadVelocity = 100, DefaultOpacity = 75, MinOpacity = 60;

        static int _padSize = DefaultPadSize, _padVelocity = DefaultPadVelocity, _opacity = DefaultOpacity;
        static int _dimmed, _pressLeft, _click = (int)ClickLevel.Soft;

        public static event Action Changed;

        public static int PadSize { get => _padSize; set => Set(ref _padSize, "PadSize", KnownPadSize(value)); }
        /// <summary>For pads the user hasn't set a velocity for.</summary>
        public static int PadVelocity { get => _padVelocity; set => Set(ref _padVelocity, "PadVelocity", Mathf.Clamp(value, 1, 127)); }
        /// <summary>Of the panels' glass, percent.</summary>
        public static int Opacity { get => _opacity; set => Set(ref _opacity, "Opacity", Mathf.Clamp(value, MinOpacity, 100)); }
        public static bool RoomDimmed { get => _dimmed == 1; set => Set(ref _dimmed, "RoomDimmed", value ? 1 : 0); }
        /// <summary>The hand that presses. The other one holds the palm menu and does the long recenter pinch.</summary>
        public static bool PressWithLeft { get => _pressLeft == 1; set => Set(ref _pressLeft, "PressWithLeft", value ? 1 : 0); }
        public static bool MenuOnLeft => !PressWithLeft;
        public static ClickLevel Click { get => (ClickLevel)_click; set => Set(ref _click, "Click", Mathf.Clamp((int)value, 0, 2)); }

        /// <summary>Reads what was remembered. Call once at start.</summary>
        public static void Load()
        {
            _padSize = KnownPadSize(Read("PadSize", DefaultPadSize));
            _padVelocity = Mathf.Clamp(Read("PadVelocity", DefaultPadVelocity), 1, 127);
            _opacity = Mathf.Clamp(Read("Opacity", DefaultOpacity), MinOpacity, 100);
            _dimmed = Read("RoomDimmed", 0) == 1 ? 1 : 0;
            _pressLeft = Read("PressWithLeft", 0) == 1 ? 1 : 0;
            _click = Mathf.Clamp(Read("Click", (int)ClickLevel.Soft), 0, 2);
        }

        static int KnownPadSize(int mm) => Array.IndexOf(PadSizes, mm) >= 0 ? mm : DefaultPadSize;

        const string Prefix = "LiveVR.Settings.";

        static int Read(string key, int fallback) =>
            int.TryParse(PlayerPrefs.GetString(Prefix + key, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

        static void Set(ref int field, string key, int value)
        {
            if (field == value) return;
            field = value;
            // Written to disk by Save, because a slider changes it many times in a row.
            PlayerPrefs.SetString(Prefix + key, value.ToString(CultureInfo.InvariantCulture));
            Changed?.Invoke();
        }

        public static void Save() => PlayerPrefs.Save();
    }
}
