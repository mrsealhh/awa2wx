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
            /// <summary>Minimal AwAUI-compatible color value; awa2wx lowers chart colors to CSS hex strings at runtime.</summary>
            public readonly struct Color : System.IEquatable<Color>
            {
                public Color(float r, float g, float b, float a = 1f)
                {
                    R = r;
                    G = g;
                    B = b;
                    A = a;
                }

                public float R { get; }
                public float G { get; }
                public float B { get; }
                public float A { get; }
                public bool IsOpaque => A >= 1f;
                public bool IsTransparent => A <= 0f;

                public static Color Transparent => default;
                public static Color Black => new Color(0f, 0f, 0f);
                public static Color White => new Color(1f, 1f, 1f);

                public static Color FromRgb(byte r, byte g, byte b) => new Color(r / 255f, g / 255f, b / 255f);
                public static Color FromRgba(byte r, byte g, byte b, byte a) => new Color(r / 255f, g / 255f, b / 255f, a / 255f);
                public static Color Parse(string hex) => default;
                public static bool TryParse(string? hex, out Color color)
                {
                    color = default;
                    return false;
                }

                public Color WithAlpha(float a) => new Color(R, G, B, a);

                public bool Equals(Color other) => R == other.R && G == other.G && B == other.B && A == other.A;
                public override bool Equals(object? obj) => obj is Color other && Equals(other);
                public override int GetHashCode() => System.HashCode.Combine(R, G, B, A);
                public static bool operator ==(Color left, Color right) => left.Equals(right);
                public static bool operator !=(Color left, Color right) => !left.Equals(right);
                public override string ToString() => "#00000000";
            }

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

        namespace AwAUI.Charts
        {
            /// <summary>Minimal AwAUI.Charts model slice; emitted as a plain JS object with Label/Value/Color.</summary>
            public sealed class PieSlice
            {
                public PieSlice()
                {
                }

                public PieSlice(string label, double value, Color? color = null)
                {
                    Label = label ?? string.Empty;
                    Value = value;
                    Color = color;
                }

                public string Label { get; set; } = string.Empty;
                public double Value { get; set; }
                public Color? Color { get; set; }
            }

            public readonly struct ChartPoint
            {
                public ChartPoint(double x, double y, string? label = null, object? tag = null)
                {
                    X = x;
                    Y = y;
                    Label = label;
                    Tag = tag;
                }

                public double X { get; }
                public double Y { get; }
                public string? Label { get; }
                public object? Tag { get; }
            }

            /// <summary>Minimal AwAUI.Charts series model; values become ChartPoint list and normalize in awa2wx-canvas.js.</summary>
            public sealed class ChartSeries
            {
                public ChartSeries()
                {
                }

                public ChartSeries(string name, System.Collections.Generic.IEnumerable<double> values, Color? color = null)
                {
                    Name = name ?? string.Empty;
                    Color = color;
                    var points = new System.Collections.Generic.List<ChartPoint>();
                    int index = 0;
                    if (values != null)
                    {
                        foreach (double value in values)
                        {
                            points.Add(new ChartPoint(index++, value));
                        }
                    }
                    Points = points;
                }

                public ChartSeries(string name, System.Collections.Generic.IReadOnlyList<ChartPoint> points, Color? color = null)
                {
                    Name = name ?? string.Empty;
                    Color = color;
                    Points = points ?? System.Array.Empty<ChartPoint>();
                }

                public string Name { get; set; } = string.Empty;
                public Color? Color { get; set; }
                public System.Collections.Generic.IReadOnlyList<ChartPoint> Points { get; set; } = System.Array.Empty<ChartPoint>();
                public bool IsVisible { get; set; } = true;
                public float StrokeWidth { get; set; } = 2f;
                public bool ShowArea { get; set; }
                public float AreaOpacity { get; set; } = 0.2f;
                public bool ShowMarkers { get; set; } = true;
                public float MarkerRadius { get; set; } = 4f;
            }

            public readonly struct ChartPadding : System.IEquatable<ChartPadding>
            {
                public ChartPadding(float all)
                    : this(all, all, all, all)
                {
                }

                public ChartPadding(float horizontal, float vertical)
                    : this(horizontal, vertical, horizontal, vertical)
                {
                }

                public ChartPadding(float left, float top, float right, float bottom)
                {
                    Left = left;
                    Top = top;
                    Right = right;
                    Bottom = bottom;
                }

                public float Left { get; }
                public float Top { get; }
                public float Right { get; }
                public float Bottom { get; }

                public bool Equals(ChartPadding other) => Left == other.Left && Top == other.Top && Right == other.Right && Bottom == other.Bottom;
                public override bool Equals(object? obj) => obj is ChartPadding other && Equals(other);
                public override int GetHashCode() => System.HashCode.Combine(Left, Top, Right, Bottom);
                public static bool operator ==(ChartPadding left, ChartPadding right) => left.Equals(right);
                public static bool operator !=(ChartPadding left, ChartPadding right) => !left.Equals(right);
            }
        }
        """;
}
