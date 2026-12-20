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

        private static string BuildAspect(string? aspect)
        {
            var text = Trim(aspect);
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
            var text = Trim(name);
            while (text.EndsWith("(Clone)", StringComparison.OrdinalIgnoreCase)) text = text.Substring(0, text.Length - 7).TrimEnd();
            if (text.IndexOf(' ') < 0 && text.IndexOf('_') >= 0) text = text.Replace('_', ' ').Trim();
            return text.Length > 0 ? text : "Signal";
        }

        private static string Trim(string? value) => (value ?? "").Trim();
        private static string Capitalise(string value) => value.Length == 0 ? value
            : char.ToUpperInvariant(value[0]) + value.Substring(1);
    }
}
