using UnityEngine;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>
    /// Stacks a window's content from the top down. Every HUD height is already known, so this
    /// replaces GUILayout, which allocates for each element on every GUI event.
    /// </summary>
    internal static class HudFlow
    {
        public static float Width { get; private set; }
        public static float Height { get; private set; }

        public static void Begin() { Width = 0; Height = 0; }
        public static void Space(float height) => Height += height;

        /// <summary>Reserves the next strip, on whole pixels as GUILayout does.</summary>
        public static Rect Take(float width, float height)
        {
            var area = new Rect(0, Mathf.Round(Height), width, Mathf.Round(height));
            Height += height;
            Width = Mathf.Max(Width, width);
            return area;
        }
    }
}
