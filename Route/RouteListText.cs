using System;
using System.Collections.Generic;
using System.Linq;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>The driving list uses readable names; raw source evidence stays in the inspector.</summary>
    public static class RouteListText
    {
        // A track entry at the route origin represents the track under the bogie.
        // Listing it as upcoming makes it appear on each rebase and vanish on movement.
        /// <summary>
        /// Unsigned yard structure ("[Y]_..." objects and diverging switch stubs) is left out of
        /// the list and map. The captured catalogue and inspector keep it.
        /// </summary>
        public static bool IsHiddenTrack(RouteEvent item) => item.Kind == RouteEventKind.Track
            && !item.NamedTrack && (item.Label.StartsWith("[Y]", System.StringComparison.OrdinalIgnoreCase)
                || item.Label == "Diverging track");

        public static bool IsUpcoming(RouteEvent item) => item.Kind != RouteEventKind.Track || item.Distance > 0;

        /// <summary>A signal with no lit aspect carries no instruction for the driver.</summary>
        public static bool IsInactiveSignal(RouteEvent item) => item.Kind == RouteEventKind.Signal
            && (item.Aspect.Trim().Equals("off", StringComparison.OrdinalIgnoreCase)
                || item.Aspect.Trim().Equals("inactive", StringComparison.OrdinalIgnoreCase));

        /// <summary>Sign poles and their accessories have no reading; the inspector keeps them.</summary>
        public static bool IsAuxiliarySign(RouteEvent item) => item.Kind == RouteEventKind.OtherSign
            && (item.Label.StartsWith("Sign pole", StringComparison.OrdinalIgnoreCase)
                || item.Label.StartsWith("Accessory", StringComparison.OrdinalIgnoreCase));

        /// <summary>Rows left out of the driving list and map; the captured catalogue keeps them.</summary>
        public static bool IsHiddenRow(RouteEvent item) => IsHiddenTrack(item) || IsInactiveSignal(item) || IsAuxiliarySign(item);

        private const string AgainstSuffix = " - set against you";
        private const string OtherSecondLine = "#8E78B0";
        private const string DimColor = "#6F8296";

        /// <summary>
        /// One short bold line per row: "40 km/h", "Down -1.4 %", "1074 - Clear", "<- Switch to MF".
        /// A switch adds an italic second line naming the other roads; a track or signal adds one
        /// italic state line such as "Occupied, Reserved by you". Text is plain ASCII. Provenance
        /// and long wording stay in the inspector.
        /// </summary>
        public static string Description(RouteEvent item)
        {
            var label = ShortLabel(item);
            var second = "";
            var lineBreak = label.IndexOf('\n');
            if (lineBreak >= 0) { second = label.Substring(lineBreak + 1); label = label.Substring(0, lineBreak); }
            var text = Escape(label);
            var aspect = item.Kind == RouteEventKind.Signal && !string.IsNullOrWhiteSpace(item.Aspect) ? Escape(item.Aspect) : "";
            if (item.Kind == RouteEventKind.Grade)
            {
                if (text.StartsWith("+", StringComparison.Ordinal)) text = "Up " + text;
                else if (text.StartsWith("-", StringComparison.Ordinal)) text = "Down " + text;
            }
            if (item.Kind != RouteEventKind.Junction || (!label.Contains("<-") && !label.Contains("->") && !label.Contains("^")))
            {
                if (item.Marker == RouteTurn.LeftMarker) text = "<- " + text;
                else if (item.Marker == RouteTurn.RightMarker) text = "-> " + text;
                else if (item.Marker == RouteTurn.AheadMarker) text = "^ " + text;
            }
            var color = item.Kind == RouteEventKind.Signal || item.AppliesToTravel ? KindColor(item) : DimColor;
            // A track without a station code is structure, not a place: italic marks it apart from white station tracks.
            var structure = item.Kind == RouteEventKind.Track && !item.NamedTrack;
            if (item.Kind == RouteEventKind.Junction && text.EndsWith(AgainstSuffix, StringComparison.Ordinal))
                text = "<color=" + color + "><b>" + text.Substring(0, text.Length - AgainstSuffix.Length)
                    + "</b></color><color=#FF7B5C><b>" + AgainstSuffix + "</b></color>";
            else if (aspect.Length > 0)
                text = "<color=" + color + "><b>" + text + " - <i>" + aspect + "</i></b></color>";
            else text = "<color=" + color + ">" + (structure ? "<b><i>" + text + "</i></b>" : "<b>" + text + "</b>") + "</color>";
            if (!item.AppliesToTravel) text += "<color=" + DimColor + "><i> - other direction</i></color>";
            if (second.Length > 0) text += "\n<color=" + OtherSecondLine + "><i>" + Escape(second) + "</i></color>";
            // A track's or signal's Fact is its live occupancy/reservation state. Other kinds
            // keep provenance there, which belongs to the inspector rather than the driving list.
            if ((item.Kind == RouteEventKind.Signal || item.Kind == RouteEventKind.Track)
                && !string.IsNullOrWhiteSpace(item.Fact))
                text += "\n<color=#FFBD59><i>" + Escape(item.Fact) + "</i></color>";
            return text;
        }

        public static string Description(RouteEvent item, double? speedKph)
        {
            if (item.Kind != RouteEventKind.Speed || !item.SpeedLimitKph.HasValue || !item.AppliesToTravel)
                return Description(item);
            // Preserve the exact measured glyphs; only colour tags change with speed.
            var text = Escape(ShortLabel(item));
            var primary = RouteSpeed.Number(item.SpeedLimitKph.Value);
            var secondary = item.AlternateSpeedLimitKph.HasValue ? "/" + RouteSpeed.Number(item.AlternateSpeedLimitKph.Value) : "";
            var reading = primary + secondary;
            var at = text.IndexOf(reading, StringComparison.Ordinal);
            if (at < 0) return Description(item);
            var coloured = "<color=" + RouteSpeed.ColorHex(RouteSpeed.Compare(speedKph, item.SpeedLimitKph)) + ">" + primary + "</color>";
            if (secondary.Length > 0)
                coloured += "/<color=" + RouteSpeed.ColorHex(RouteSpeed.Compare(speedKph, item.AlternateSpeedLimitKph))
                    + ">" + secondary.Substring(1) + "</color>";
            var before = text.Substring(0, at);
            var after = text.Substring(at + reading.Length);
            return "<b>" + (before.Length > 0 ? "<color=" + SpeedBase + ">" + before + "</color>" : "") + coloured
                + (after.Length > 0 ? "<color=" + SpeedBase + ">" + after + "</color>" : "") + "</b>";
        }

        /// <summary>The row's main words with no kind prefix: "40 km/h", "-1.4 %", "level",
        /// "S66 - Hp 1". A native board with no usable number keeps its own name, such as
        /// "Speed limit dual - 4/6", because that name is what identifies it.</summary>
        public static string ShortLabel(RouteEvent item)
        {
            var label = item.Label;
            switch (item.Kind)
            {
                case RouteEventKind.Speed:
                    return item.SpeedLimitKph.HasValue ? Unprefix(label, "Limit") : label;
                case RouteEventKind.Grade: return Unprefix(label, "Grade");
                case RouteEventKind.Signal: return Unprefix(label, "Signal");
                default: return label;
            }
        }

        /// <summary>Moving distances and inspector-only provenance do not change a wrapped description.</summary>
        public static bool SameDescription(RouteEvent first, RouteEvent second) => first.Kind == second.Kind
            && first.Label == second.Label && first.Marker == second.Marker && first.OtherBranch == second.OtherBranch
            && first.TrailingSetForRoute == second.TrailingSetForRoute && first.NamedTrack == second.NamedTrack
            && first.AppliesToTravel == second.AppliesToTravel
            && first.SpeedLimitKph == second.SpeedLimitKph && first.AlternateSpeedLimitKph == second.AlternateSpeedLimitKph
            && (first.Kind != RouteEventKind.Signal || (first.Aspect == second.Aspect && first.ColorHex == second.ColorHex))
            && ((first.Kind != RouteEventKind.Signal && first.Kind != RouteEventKind.Track) || first.Fact == second.Fact);

        /// <summary>A gap between observations is not evidence that the intervening line is clear.</summary>
        public static string CoverageWarning(string coverage)
        {
            return coverage.IndexOf("partial", StringComparison.OrdinalIgnoreCase) >= 0
                || coverage.IndexOf("unavailable", StringComparison.OrdinalIgnoreCase) >= 0
                ? "Sign coverage incomplete - speed limits or grades may be missing" : "";
        }

        public static string SignalCoverageWarning(string coverage)
        {
            if (coverage.IndexOf("unavailable", StringComparison.OrdinalIgnoreCase) >= 0
                || coverage.IndexOf("not sampled", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Signals: unavailable (see UMM)";
            if (coverage.Length == 0 || coverage.IndexOf("pending", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Signals: awaiting sample";
            return coverage.IndexOf("partial", StringComparison.OrdinalIgnoreCase) >= 0
                || coverage.IndexOf("uncertain", StringComparison.OrdinalIgnoreCase) >= 0
                ? "Signals: partial coverage (see UMM)" : "";
        }

        public static string Termination(RouteWalkTermination termination)
        {
            switch (termination)
            {
                case RouteWalkTermination.HorizonReached: return "end of captured range";
                case RouteWalkTermination.LoopClosed: return "route loops here";
                case RouteWalkTermination.EndOfTrack: return "end of selected route";
                case RouteWalkTermination.InProgress: return "collecting route";
                case RouteWalkTermination.MissingGeometry: return "track geometry unavailable";
                case RouteWalkTermination.InvalidGeometry: return "track geometry invalid";
                case RouteWalkTermination.InvalidStart: return "no usable starting track";
                case RouteWalkTermination.InvalidDistance: return "route range invalid";
                case RouteWalkTermination.NoProgress: return "route could not advance";
                default: return "route collection interrupted";
            }
        }

        /// <summary>Drops a leading kind word, keeping the label whole if nothing would remain.</summary>
        private static string Unprefix(string value, string prefix)
        {
            if (!value.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase)) return value;
            var rest = value.Substring(prefix.Length).TrimStart(' ', '\u00B7', ':');
            return rest.Length > 0 ? rest : value;
        }

        private const string SpeedBase = "#7CC4FF";

        private static string KindColor(RouteEvent item)
        {
            switch (item.Kind)
            {
                case RouteEventKind.Track: return item.NamedTrack ? "#FFFFFF" : "#8FA3B5";
                case RouteEventKind.Speed: return SpeedBase;
                case RouteEventKind.Grade: return "#D9B38C";
                case RouteEventKind.Junction: return "#C9A0FF";
                case RouteEventKind.Signal: return AspectColor(item.ColorHex);
                default: return "#9AA5B1";
            }
        }

        /// <summary>
        /// Keeps native text from becoming rich-text markup: "&lt;" becomes "[" and "&gt;" becomes "]",
        /// except the "&lt;-" and "-&gt;" arrows this mod writes, which are not tags. Newlines flatten.
        /// </summary>
        internal static string Escape(string value)
        {
            // Most text needs no change, so return it as it is instead of copying it.
            var clean = true;
            foreach (var c in value)
                if (c == '<' || c == '>' || c == '\r' || c == '\n' || c == '\t') { clean = false; break; }
            if (clean) return value;
            var result = new System.Text.StringBuilder(value.Length);
            for (var index = 0; index < value.Length; index++)
            {
                var c = value[index];
                if (c == '<') result.Append(index + 1 < value.Length && value[index + 1] == '-' ? '<' : '[');
                else if (c == '>') result.Append(index > 0 && value[index - 1] == '-' ? '>' : ']');
                else result.Append(c == '\r' || c == '\n' || c == '\t' ? ' ' : c);
            }
            return result.ToString();
        }

        private static string AspectColor(string value)
        {
            var hex = value.Trim().TrimStart('#');
            return (hex.Length == 6 || hex.Length == 8) && hex.All(c =>
                (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))
                ? "#" + hex : "#C0C0C0";
        }
    }

    /// <summary>Offsets for every wrapped row, with a binary search into the scroll viewport.</summary>
    public sealed class RouteListLayout
    {
        private float[] offsets = Array.Empty<float>();
        public int Count { get; private set; }
        public float Height => offsets[Count];

        public RouteListLayout(IReadOnlyList<float> rowHeights) => Reset(rowHeights);

        internal void Reset(IReadOnlyList<float> rowHeights)
        {
            Count = rowHeights.Count;
            if (offsets.Length <= Count) offsets = new float[Math.Max(Count + 1, offsets.Length * 2)];
            for (var index = 0; index < rowHeights.Count; index++)
            {
                var height = rowHeights[index];
                if (float.IsNaN(height) || float.IsInfinity(height) || height <= 0)
                    throw new ArgumentOutOfRangeException(nameof(rowHeights));
                offsets[index + 1] = offsets[index] + height;
            }
        }

        public float Top(int row) => (uint)row <= (uint)Count ? offsets[row] : throw new IndexOutOfRangeException();

        /// <summary>Returns all intersecting rows; nothing is removed from the scroll extent.</summary>
        public (int first, int count) VisibleRows(float top, float bottom)
        {
            if (Count == 0 || bottom < 0 || top > Height || bottom < top) return (0, 0);
            var lo = 0;
            var hi = Count;
            while (lo < hi)
            {
                var middle = lo + (hi - lo) / 2;
                if (offsets[middle + 1] < top) lo = middle + 1;
                else hi = middle;
            }
            var first = lo;
            hi = Count;
            while (lo < hi)
            {
                var middle = lo + (hi - lo) / 2;
                if (offsets[middle] <= bottom) lo = middle + 1;
                else hi = middle;
            }
            return (first, lo - first);
        }
    }
}
