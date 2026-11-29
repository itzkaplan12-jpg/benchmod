// Compile-time stubs. Never shipped. Used only to prove BenchMod.cs builds
// without the target game present. Signatures mirror Unity 2022 / MelonLoader 0.6.
using System;

namespace UnityEngine
{
    public class Object
    {
        public static T[] FindObjectsOfType<T>() where T : Object => Array.Empty<T>();
        public static Object[] FindObjectsOfType(Type t) => Array.Empty<Object>();
    }

    public class Component : Object
    {
        public Transform transform => null;
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component => Array.Empty<T>();
        public new Type GetType() => typeof(Component);
    }

    public class Collider : Component
    {
        public PhysicMaterial sharedMaterial { get; set; }
    }

    public enum PhysicMaterialCombine { Average, Minimum, Multiply, Maximum }

    public class PhysicMaterial
    {
        public PhysicMaterial(string name) { }
        public float bounciness { get; set; }
        public float friction { get; set; }
        public PhysicMaterialCombine bounceCombine { get; set; }
        public PhysicMaterialCombine frictionCombine { get; set; }
    }

    public class Behaviour : Component { }
    public class MonoBehaviour : Behaviour { }

    public class Transform : Component
    {
        public Vector3 position { get; set; }
        public Transform Find(string path) => null;
    }

    public class Camera : Behaviour
    {
        public static Camera main => null;
        public new Transform transform => null;
        public Vector3 WorldToScreenPoint(Vector3 world) => default;
    }

    public struct Vector3
    {
        public float x, y, z;
        public static float Distance(Vector3 a, Vector3 b) => 0f;
        public static Vector3 operator -(Vector3 a, Vector3 b) => default;
        public static Vector3 operator +(Vector3 a, Vector3 b) => default;
        public static Vector3 operator *(Vector3 a, float d) => default;
    }

    public struct Color
    {
        public static Color white => default;
        public static Color red => default;
        public static Color cyan => default;
    }

    public struct Rect
    {
        public Rect(float x, float y, float w, float h) { }
    }

    public static class Mathf
    {
        public static float Clamp(float v, float min, float max) => v;
        public static int Min(int a, int b) => a;
        public static float Lerp(float a, float b, float t) => a;
        public static float Abs(float f) => f;
    }

    public static class Screen { public static int height => 0; }
    public static class Time { public static float time => 0f; }

    public enum FontStyle { Normal, Bold }

    public class GUIStyleState { public Color textColor { get; set; } }

    public class GUIStyle
    {
        public GUIStyle() { }
        public GUIStyle(GUIStyle other) { }
        public int fontSize { get; set; }
        public FontStyle fontStyle { get; set; }
        public GUIStyleState normal { get; set; } = new GUIStyleState();
    }

    public class GUISkin { public GUIStyle label => new GUIStyle(); }

    public static class GUI
    {
        public delegate void WindowFunction(int id);
        public static GUISkin skin => new GUISkin();
        public static void Label(Rect r, string text, GUIStyle style) { }
        public static Rect Window(int id, Rect r, WindowFunction f, string title) => r;
        public static void DragWindow() { }
    }

    public static class GUILayout
    {
        public static void BeginVertical() { }
        public static void EndVertical() { }
        public static void Label(string text) { }
        public static void Label(string text, GUIStyle style) { }
        public static bool Toggle(bool value, string text) => value;
        public static float HorizontalSlider(float value, float left, float right) => value;
        public static void Space(float pixels) { }
        public static bool Button(string text) => false;
    }

    public static class JsonUtility
    {
        public static T FromJson<T>(string json) => default;
        public static string ToJson(object obj, bool pretty) => "";
    }

    public enum KeyCode { JoystickButton1 }

    public static class Input
    {
        public static bool GetKey(KeyCode k) => false;
    }
}

namespace UnityEngine.XR
{
    public enum XRNode { LeftHand, RightHand, Head }

    public struct InputFeatureUsage<T> { }

    public static class CommonUsages
    {
        public static InputFeatureUsage<bool> primaryButton => default;
    }

    public struct InputDevice
    {
        public bool isValid => false;
        public bool TryGetFeatureValue(InputFeatureUsage<bool> usage, out bool value) { value = false; return false; }
    }

    public static class InputDevices
    {
        public static InputDevice GetDeviceAtXRNode(XRNode node) => default;
    }
}

namespace MelonLoader
{
    [AttributeUsage(AttributeTargets.Assembly)]
    public class MelonInfoAttribute : Attribute
    {
        public MelonInfoAttribute(Type type, string name, string version, string author) { }
    }

    [AttributeUsage(AttributeTargets.Assembly)]
    public class MelonGameAttribute : Attribute
    {
        public MelonGameAttribute(string developer, string game) { }
    }

    public static class MelonEnvironment
    {
        public static string UserDataDirectory => "";
    }

    public class MelonLogger
    {
        public class Instance
        {
            public void Msg(string s) { }
            public void Warning(string s) { }
        }
        public static void Msg(string s) { }
        public static void Warning(string s) { }
    }

    public class MelonMod
    {
        public MelonLogger.Instance LoggerInstance => new MelonLogger.Instance();
        public virtual void OnInitializeMelon() { }
        public virtual void OnDeinitializeMelon() { }
        public virtual void OnUpdate() { }
        public virtual void OnGUI() { }
    }
}
