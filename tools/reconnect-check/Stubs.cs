// The few UnityEngine types the Net scripts use, with a clock the check can move.
using System;

namespace UnityEngine
{
    public class MonoBehaviour { public bool isActiveAndEnabled = true; }
    public class TooltipAttribute : Attribute { public TooltipAttribute(string s) { } }
    public class HeaderAttribute : Attribute { public HeaderAttribute(string s) { } }
    public class RangeAttribute : Attribute { public RangeAttribute(float a, float b) { } }
    public static class Time { public static float unscaledTime; }
    public static class Application { public static bool isEditor => true; }
    public static class Debug { public static void Log(object o) { } public static void LogWarning(object o) { } }

    /// <summary>Remembers only until the check ends.</summary>
    public static class PlayerPrefs
    {
        static readonly System.Collections.Generic.Dictionary<string, string> Kept = new System.Collections.Generic.Dictionary<string, string>();
        public static string GetString(string key, string none) => Kept.TryGetValue(key, out var v) ? v : none;
        public static void SetString(string key, string value) => Kept[key] = value;
        public static void Save() { }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }

    public static class Mathf
    {
        public static float Clamp01(float v) => Math.Clamp(v, 0f, 1f);
        public static float Clamp(float v, float a, float b) => Math.Clamp(v, a, b);
        public static int Clamp(int v, int a, int b) => Math.Clamp(v, a, b);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static int Max(int a, int b) => Math.Max(a, b);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static int Min(int a, int b) => Math.Min(a, b);
        public static float Repeat(float t, float length) => t - MathF.Floor(t / length) * length;
    }
}
