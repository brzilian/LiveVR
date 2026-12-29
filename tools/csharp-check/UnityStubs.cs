// Minimal stand-ins for the UnityEngine and Oculus.Interaction types the LiveVR scripts use.
// Signatures only; nothing here runs.
#pragma warning disable
using System;
namespace UnityEngine {
  public class Object { public string name; public static T[] FindObjectsByType<T>() where T:Object => null; public static void Destroy(Object o){}
    public static bool operator==(Object a, Object b)=>true; public static bool operator!=(Object a, Object b)=>false; public override bool Equals(object o)=>false; public override int GetHashCode()=>0; }
  public class Component : Object { public GameObject gameObject; public Transform transform; public T GetComponent<T>() => default; public T GetComponentInParent<T>() => default; public T[] GetComponentsInChildren<T>() => null; public T[] GetComponentsInChildren<T>(bool includeInactive) => null; }
  public class Behaviour : Component { public bool enabled; public bool isActiveAndEnabled; }
  public class MonoBehaviour : Behaviour { }
  public class GameObject : Object { public GameObject(string n){} public Transform transform; public T AddComponent<T>() where T:Component => default; public T GetComponent<T>() => default; public bool activeInHierarchy, activeSelf; public void SetActive(bool on){} public static GameObject CreatePrimitive(PrimitiveType t)=>null; }
  public enum PrimitiveType { Cube, Cylinder }
  public class Transform : Component { public Vector3 position, localPosition, localScale; public Quaternion rotation, localRotation; public Vector3 forward, up, right;
    public void SetParent(Transform p, bool w){} public Vector3 InverseTransformPoint(Vector3 p)=>p; public Vector3 TransformPoint(Vector3 p)=>p; public void SetPositionAndRotation(Vector3 p, Quaternion q){} }
  public struct Vector2 { public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} public static Vector2 zero; public static implicit operator Vector3(Vector2 v)=>new Vector3(v.x,v.y,0); }
  public struct Vector3 { public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} public static Vector3 up, forward, zero; public static float Angle(Vector3 a, Vector3 b)=>0;
    public static float Distance(Vector3 a, Vector3 b)=>0; public static Vector3 Lerp(Vector3 a, Vector3 b, float t)=>a; public static Vector3 Cross(Vector3 a, Vector3 b)=>a;
    public static Vector3 operator-(Vector3 a)=>a;
    public float sqrMagnitude=>0; public float magnitude=>0; public Vector3 normalized=>this; public void Normalize(){}
    public static Vector3 operator+(Vector3 a,Vector3 b)=>a; public static Vector3 operator-(Vector3 a,Vector3 b)=>a; public static Vector3 operator*(Vector3 a,float b)=>a; public static Vector3 operator*(float b,Vector3 a)=>a;
    public static Vector3 ProjectOnPlane(Vector3 a, Vector3 n)=>a;
    public static bool operator==(Vector3 a,Vector3 b)=>true; public static bool operator!=(Vector3 a,Vector3 b)=>false; public override bool Equals(object o)=>false; public override int GetHashCode()=>0; }
  public struct Quaternion { public float x,y,z,w; public Quaternion(float x,float y,float z,float w){this.x=x;this.y=y;this.z=z;this.w=w;} public static Quaternion identity;
    public static Quaternion Euler(float x,float y,float z)=>default; public static Quaternion LookRotation(Vector3 f, Vector3 u)=>default; public static Quaternion operator*(Quaternion a,Quaternion b)=>a;
    public static Vector3 operator*(Quaternion a,Vector3 v)=>v; public static Quaternion Inverse(Quaternion q)=>q; public static Quaternion Slerp(Quaternion a,Quaternion b,float t)=>a; }
  public struct Color { public float r,g,b,a; public Color(float r,float g,float b){this.r=r;this.g=g;this.b=b;a=1;} public Color(float r,float g,float b,float a){this.r=r;this.g=g;this.b=b;this.a=a;} public static Color white;
    public static Color operator*(Color c,float f)=>c; public static Color Lerp(Color a,Color b,float t)=>a; public static implicit operator Color(Color32 c)=>default; }
  public struct Color32 { public Color32(byte r,byte g,byte b,byte a){} }
  public struct Pose { public Vector3 position; public Quaternion rotation; public Pose(Vector3 p, Quaternion r){position=p;rotation=r;} }
  public struct Bounds { public Vector3 min, max; }
  public static class Mathf { public const float PI = 3.14159f, Rad2Deg = 57.29578f; public static float Clamp(float v,float a,float b)=>v; public static float Atan2(float y,float x)=>0; public static float Abs(float f)=>f; public static float Lerp(float a,float b,float t)=>a; public static float Max(float a,float b)=>a; public static int Max(int a,int b)=>a; public static float Min(float a,float b)=>a; public static int Min(int a,int b)=>a;
    public static int Clamp(int v,int a,int b)=>v; public static float Clamp01(float v)=>v; public static float Repeat(float t,float l)=>t; public static float Exp(float f)=>f; public static float Sin(float f)=>f; public static float Cos(float f)=>f; public static float Sqrt(float f)=>f; public static int CeilToInt(float f)=>0; }
  public static class Time { public static float unscaledTime, unscaledDeltaTime, timeSinceLevelLoad; public static int frameCount; }
  public static class PlayerPrefs { public static string GetString(string k, string d)=>d; public static void SetString(string k, string v){} public static void DeleteKey(string k){} public static void Save(){} }
  public class ContextMenu : Attribute { public ContextMenu(string s){} }
  public class Mesh : Object { public Vector3[] vertices, normals; public int[] triangles; public void SetVertices(System.Collections.Generic.List<Vector3> v){} public void SetTriangles(System.Collections.Generic.List<int> t, int s){} public void RecalculateBounds(){} public void Clear(){} }
  public class MeshFilter : Component { public Mesh sharedMesh; }
  public static class Debug { public static void Log(object o){} public static void LogWarning(object o){} }
  public static class Application { public static RuntimePlatform platform; public static bool runInBackground; public static bool isEditor; }
  public class AudioClip : Object {}
  public class AudioListener : Behaviour { public static float volume; public static bool pause; }
  public struct AudioConfiguration {}
  public static class AudioSettings { public static double dspTime; public static AudioConfiguration GetConfiguration()=>default; public static bool Reset(AudioConfiguration c)=>true; }
  public class AndroidJavaObject : IDisposable { public T Call<T>(string n, params object[] a)=>default; public T GetStatic<T>(string n)=>default; public void Dispose(){} }
  public class AndroidJavaClass : AndroidJavaObject { public AndroidJavaClass(string n){} }
  public enum RuntimePlatform { Android }
  public class AudioSource : Behaviour { public bool playOnAwake; public float spatialBlend; public void PlayOneShot(AudioClip c, float volume){} }
  public class Camera : Behaviour { public static Camera main; public Color backgroundColor; public Ray ScreenPointToRay(Vector3 p)=>default; }
  public struct Ray { public Vector3 GetPoint(float d)=>default; }
  public struct Plane { public Plane(Vector3 n, Vector3 p){} public bool Raycast(Ray r, out float d){d=0;return false;} }
  public struct RaycastHit { public Collider collider; }
  public class Collider : Component {}
  public static class Physics { public static bool Raycast(Ray r, out RaycastHit h, float d){h=default;return false;} }
  public class Renderer : Component { public Material sharedMaterial; public bool enabled, forceRenderingOff; public Bounds localBounds; public void GetPropertyBlock(MaterialPropertyBlock b){} public void SetPropertyBlock(MaterialPropertyBlock b){} }
  public class MeshRenderer : Renderer {}
  public class Material : Object { public Material(Shader s){} public int renderQueue; public void SetFloat(string n, float v){} public void SetColor(string n, Color c){} public void SetOverrideTag(string t, string v){} public void EnableKeyword(string k){} }
  public class Shader : Object { public static Shader Find(string n)=>null; }
  public class RectTransform : Transform { public Vector2 pivot, sizeDelta; }
  public class MaterialPropertyBlock { public void SetColor(string n, Color c){} }
  public class Font : Object { public Material material; }
  public static class Resources { public static T GetBuiltinResource<T>(string p)=>default; public static T Load<T>(string p) where T:Object => null; }
  public enum TextAnchor { LowerLeft }
  public class TextMesh : Component { public Font font; public int fontSize; public float characterSize; public TextAnchor anchor; public Color color; public string text; }
  public enum KeyCode { Alpha1, M }
  public static class Input { public static bool GetMouseButtonDown(int b)=>false; public static bool GetMouseButtonUp(int b)=>false; public static Vector3 mousePosition; public static bool GetKeyDown(KeyCode k)=>false; public static bool GetKeyUp(KeyCode k)=>false; }
  public class TooltipAttribute : Attribute { public TooltipAttribute(string s){} }
  public class HideInInspector : Attribute {}
  public class HeaderAttribute : Attribute { public HeaderAttribute(string s){} }
  public class RangeAttribute : Attribute { public RangeAttribute(float a,float b){} }
  public class RequireComponent : Attribute { public RequireComponent(Type t){} }
  public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int o){} }
}
namespace Unity.Scripting.LifecycleManagement {
  // Unity generates the code that resets these; here they only have to be known.
  public sealed class AutoStaticsCleanupAttribute : Attribute {}
  public sealed class NoAutoStaticsCleanupAttribute : Attribute {}
}
namespace Oculus.Interaction.Input {
  public enum Handedness { Left, Right }
  public enum HandJointId { HandWristRoot, HandIndex1, HandIndexTip, HandMiddle1, HandMiddleTip, HandRing1, HandRingTip, HandPinky1 }
  public interface IHand { Handedness Handedness {get;} bool IsTrackedDataValid {get;} bool GetJointPose(HandJointId id, out UnityEngine.Pose pose); bool GetIndexFingerIsPinching(); }
  public class Hand : UnityEngine.MonoBehaviour, IHand { public Handedness Handedness=>0; public bool IsTrackedDataValid=>false; public bool GetJointPose(HandJointId id, out UnityEngine.Pose p){p=default;return false;} public bool GetIndexFingerIsPinching()=>false; }
}

namespace TMPro {
  public enum TextAlignmentOptions { Top, TopLeft, BottomLeft, Left, Center, Right }
  public enum TextWrappingModes { NoWrap, Normal }
  public enum TextOverflowModes { Overflow, Ellipsis }
  public class TextMeshPro : UnityEngine.MonoBehaviour { public string text; public float fontSize; public UnityEngine.Color color; public TextAlignmentOptions alignment; public UnityEngine.RectTransform rectTransform;
    public TextWrappingModes textWrappingMode; public TextOverflowModes overflowMode; }
}
namespace UnityEditor {
  public static class AssetDatabase { public static T LoadAssetAtPath<T>(string p) where T : UnityEngine.Object => null; public static bool IsValidFolder(string p)=>true; public static string CreateFolder(string a, string b)=>""; public static void CreateAsset(UnityEngine.Object o, string p){} public static void SaveAssets(){} }
  public static class EditorApplication { public static System.Action delayCall; }
  public static class EditorUtility { public static void SetDirty(UnityEngine.Object o){} }
}
// Meta XR Core SDK (global namespace).
public static class OVRPlugin {
  public enum Result { Success = 0, Failure = -1000 }
  public static Result RequestFastMotionMode(bool enable) => Result.Success;
  public static float systemDisplayFrequency { get; set; }
  public static float[] systemDisplayFrequenciesAvailable => new float[0];
}
