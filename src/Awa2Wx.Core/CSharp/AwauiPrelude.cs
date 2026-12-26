namespace Awa2Wx.Core.CSharp;

/// <summary>
/// Minimal AwAUI compatibility surface appended to the C# prelude so <c>@code</c> blocks and
/// AwAUI-style component classes can compile semantically. These types are never emitted to JS:
/// the emitter drops external base classes and the runtime maps lifecycle names directly.
/// </summary>
internal static class AwauiPrelude
{
    public const string Source = """
        namespace AwAUI
        {
            [System.AttributeUsage(System.AttributeTargets.Field)]
            public sealed class StateAttribute : System.Attribute
            {
            }

            public class InputEvent
            {
                public string Value { get; set; } = string.Empty;
            }

            public class PointerEvent
            {
                public double X { get; set; }
                public double Y { get; set; }
            }

            public class WheelEvent
            {
                public double DeltaY { get; set; }
                public bool Handled { get; set; }
                public void PreventDefault() { Handled = true; }
            }
        }

        namespace AwAUI.UI
        {
            /// <summary>Minimal AwAUI-compatible State&lt;T&gt; cell (value holder; no fine-grained reactivity in the mini-program shim).</summary>
            public class State<T>
            {
                public State()
                {
                }

                public State(T value)
                {
                    Value = value;
                }

                public T Value { get; set; }

                public T Peek()
                {
                    return Value;
                }

                public void Set(T value)
                {
                    Value = value;
                }

                public void Update(System.Func<T, T> updater)
                {
                    Value = updater(Value);
                }
            }

            /// <summary>Reactive batching shim: awa2wx executes the action synchronously (no-op batch).</summary>
            public static class Reactive
            {
                public static void Batch(System.Action action)
                {
                    action();
                }

                public static T Batch<T>(System.Func<T> action)
                {
                    return action();
                }
            }

            public abstract class Component
            {
                protected virtual void OnMount()
                {
                }

                protected virtual void OnUnmount()
                {
                }

                protected virtual void OnUpdate()
                {
                }

                public void TriggerEvent(string name, object detail)
                {
                }

                public void TriggerEvent(string name)
                {
                }

                /// <summary>Ask the host to re-read public view members and flush changes after asynchronous/background state updates.</summary>
                public void Invalidate()
                {
                }
            }
        }

        namespace AwAUI.Platform
        {
            /// <summary>Minimal preferences shim mapped by awa2wx to a synchronous memory/storage cache (see csharp-runtime __cs.prefs).</summary>
            public class PreferencesStore
            {
                public bool IsSupported => true;

                public bool ContainsKey(string key) { return false; }

                public string GetString(string key, string defaultValue) { return defaultValue; }

                public void SetString(string key, string value) { }

                public string Get(string key, string defaultValue) { return defaultValue; }

                public void Set(string key, string value) { }

                public int GetInt(string key, int defaultValue) { return defaultValue; }

                public void SetInt(string key, int value) { }

                public long GetLong(string key, long defaultValue) { return defaultValue; }

                public void SetLong(string key, long value) { }

                public double GetDouble(string key, double defaultValue) { return defaultValue; }

                public void SetDouble(string key, double value) { }

                public bool GetBool(string key, bool defaultValue) { return defaultValue; }

                public void SetBool(string key, bool value) { }

                public bool Remove(string key) { return false; }

                public void Clear() { }

                public void Flush() { }
            }
        }
        """;
}
