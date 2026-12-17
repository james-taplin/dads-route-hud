using System;
using System.Collections.Generic;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>
    /// Splits a wide table into stacked bands that each fit the window, keeping column order.
    /// Every band repeats the key column so a row is still identifiable. Nothing is dropped:
    /// a single column wider than the window still gets a band of its own.
    /// </summary>
    public static class TableBands
    {
        public static IReadOnlyList<IReadOnlyList<int>> Split(IReadOnlyList<float> widths, float keyWidth, float available, float gap)
        {
            if (widths == null) throw new ArgumentNullException(nameof(widths));
            var bands = new List<IReadOnlyList<int>>();
            var current = new List<int>();
            var used = keyWidth;
            for (var index = 0; index < widths.Count; index++)
            {
                var need = gap + Math.Max(0, widths[index]);
                if (current.Count > 0 && used + need > available)
                {
                    bands.Add(current);
                    current = new List<int>();
                    used = keyWidth;
                }
                current.Add(index);
                used += need;
            }
            if (current.Count > 0) bands.Add(current);
            return bands;
        }
    }
}
