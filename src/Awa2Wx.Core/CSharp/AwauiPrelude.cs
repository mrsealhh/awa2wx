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
        """;
}
