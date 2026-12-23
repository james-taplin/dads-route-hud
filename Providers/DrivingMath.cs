using System;
using System.Globalization;

namespace DvMod.HeadsUpDisplay
{
    // Pure conversions shared by telemetry and its boundary tests. SI internally.
    public static class DrivingMath
    {
        public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static float Clamp01(float value) => Math.Max(0f, Math.Min(1f, value));
        public static float SignedReverser(float value) => Clamp01(value) * 2f - 1f;
        public static float GaugePressure(float absoluteBar) => Math.Max(0f, absoluteBar - 1f);
        public static float MechanicalPower(float forceNewtons, float speedMetersPerSecond) =>
            Math.Abs(forceNewtons * speedMetersPerSecond);
        public static string Percent(float value) => (Clamp01(value) * 100f).ToString("F0", CultureInfo.InvariantCulture) + " %";
        public static string Reverser(float value)
        {
            var signed = SignedReverser(value);
            if (Math.Abs(signed) < 0.001f) return "N";
            return (signed > 0 ? "F " : "R ") + Percent(Math.Abs(signed));
        }
        /// <summary>
        /// Whether two values certainly show the same digits, so the earlier text can stay. Values
        /// too close to a rounding boundary to call answer false, and are formatted as usual.
        /// </summary>
        public static bool SameDigits(double first, double second, int precision)
        {
            if (first == second) return true;
            if (precision < 0 || precision > 6 || first == 0 || second == 0 || first < 0 != second < 0) return false;
            var scale = 1d;
            for (var digit = 0; digit < precision; digit++) scale *= 10;
            first = Math.Abs(first) * scale + 0.5;
            second = Math.Abs(second) * scale + 0.5;
            if (!(first < 1e9) || !(second < 1e9)) return false;
            var whole = Math.Floor(first);
            return whole == Math.Floor(second) && Inside(first - whole) && Inside(second - whole);
        }
        private static bool Inside(double fraction) => fraction > 1e-6 && fraction < 1 - 1e-6;

        public static string Number(float value, int precision, string unit) =>
            value.ToString("F" + precision, CultureInfo.InvariantCulture) + (unit.Length == 0 ? "" : " " + unit);
    }
}
