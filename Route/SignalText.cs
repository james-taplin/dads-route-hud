using System;
using System.Linq;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>Readable signal names and aspects. Pure, so the optional adapter can use it alone.</summary>
    public static class SignalText
    {
        // Warm signal passes repeat the same few strings; remembering them keeps those passes allocation-free.
        private static readonly System.Collections.Generic.Dictionary<string, string> aspects = new System.Collections.Generic.Dictionary<string, string>();
        private static readonly System.Collections.Generic.Dictionary<string, string> names = new System.Collections.Generic.Dictionary<string, string>();

        /// <summary>
        /// Makes a native aspect id readable: "CLEAR" is "Clear", "NEXT_STOP" is "Expect stop".
        /// Text that already mixes case is a written label and is left alone.
        /// </summary>
        public static string AspectText(string? aspect)
        {
            if (aspect == null) return "";
            if (aspects.TryGetValue(aspect, out var known)) return known;
            if (aspects.Count > 256) aspects.Clear();
            return aspects[aspect] = BuildAspect(aspect);
        }

        // Aspect ids defined by the installed DVSignals DEFAULT pack, worded from what each
        // aspect's condition checks (Signals.Game.Aspects), not from its colour.
        private static string? KnownAspect(string id)
        {
            switch (id)
            {
                case "STOP": return "Stop";
                case "STOP_DETECTED": return "Stop - train in block";
                case "STOP_RESERVED": return "Stop - reserved by another";
                case "RESERVED_SELF": return "Stop - own reservation";
                case "AGAINST_PATH": return "Stop - points set against";
                case "SHUNTING_DISALLOWED": return "Stop - no shunting";
                case "STOP_SPECIAL": return "Stop - special rule";
                case "DEPARTURE": return "Departure";
                default: return null;
            }
        }

        private static string BuildAspect(string? aspect)
        {
            var text = Trim(aspect);
            var known = KnownAspect(text);
            if (known != null) return known;
            if (text.Length == 0 || text.Any(char.IsLower) || !text.Any(char.IsLetter)) return text;
            var words = text.Replace('_', ' ').Replace('-', ' ').Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(word => word.ToLowerInvariant()).ToList();
            if (words.Count > 1 && words[0] == "next") words[0] = "expect";
            return Capitalise(string.Join(" ", words));
        }

        /// <summary>A signal's own name without Unity clone suffixes or underscore codes.</summary>
        public static string SignalName(string? name)
        {
            if (name == null) return "Signal";
            if (names.TryGetValue(name, out var known)) return known;
            if (names.Count > 256) names.Clear();
            return names[name] = BuildName(name);
        }

        private static string BuildName(string? name)
        {
            // Pack name formats such as "{1}\\n{3}" keep a literal backslash-n between parts.
            var text = Trim(name).Replace("\\n", " ").Replace('\r', ' ').Replace('\n', ' ');
            while (text.Contains("  ")) text = text.Replace("  ", " ");
            text = text.Trim();
            while (text.EndsWith("(Clone)", StringComparison.OrdinalIgnoreCase)) text = text.Substring(0, text.Length - 7).TrimEnd();
            if (text.IndexOf(' ') < 0 && text.IndexOf('_') >= 0) text = text.Replace('_', ' ').Trim();
            // The default pack prefixes distant ("Ps") and repeater ("Pp") signals; a bare number is only an index.
            if (text.StartsWith("Ps ", StringComparison.Ordinal)) text = "Distant " + text.Substring(3);
            else if (text.StartsWith("Pp ", StringComparison.Ordinal)) text = "Repeater " + text.Substring(3);
            else if (text.Length > 0 && text.All(char.IsDigit)) text = "Signal " + text;
            return text.Length > 0 ? text : "Signal";
        }

        private static string Trim(string? value) => (value ?? "").Trim();
        private static string Capitalise(string value) => value.Length == 0 ? value
            : char.ToUpperInvariant(value[0]) + value.Substring(1);
    }
}
