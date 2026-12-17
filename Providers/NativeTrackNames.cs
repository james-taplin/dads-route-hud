using System.Collections.Generic;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>
    /// Resolves the name shown on the HUD and the full native track identifier for inspection.
    /// Station names are looked up once per yard and reused, so collection stays cheap.
    /// </summary>
    internal static class NativeTrackNames
    {
        private static readonly Dictionary<string, string> stationNames = new Dictionary<string, string>();

        public static void Reset() => stationNames.Clear();

        /// <summary>
        /// Names a yard track using its sign code, with the full identifier available separately.
        /// Generic tracks use the native object name.
        /// </summary>
        public static void Describe(RailTrack track, out string name, out string code)
        {
            name = "";
            code = "";
            if (track == null)
            {
                name = "Unavailable track";
                return;
            }
            var id = track.LogicTrack()?.ID;
            code = id?.FullID ?? "";
            if (id == null || id.IsGeneric())
            {
                name = RouteNaming.FallbackTrackName(track.name);
                return;
            }
            var yard = id.yardId?.Trim() ?? "";
            var station = StationName(yard);
            var trackCode = id.TrackPartOnly.Trim();
            if (yard.Length == 0 || trackCode.Length == 0 || yard.Contains("#") || trackCode.Contains("#"))
            {
                name = RouteNaming.TrackNameFromParts(yard, id.SignIDSubYardPart, id.SignIDTrackPart, station, track.name);
                return;
            }
            name = (station.Length == 0 ? yard : station) + " · " + trackCode;
        }

        /// <summary>The station's display name for a yard, or empty when the game has none.</summary>
        public static string StationName(string? yardId)
        {
            var yard = (yardId ?? "").Trim();
            if (yard.Length == 0 || yard.Contains("#")) return "";
            if (stationNames.TryGetValue(yard, out var cached)) return cached;
            var name = "";
            var station = StationController.allStations == null ? null : StationController.GetStationByYardID(yard);
            if (station != null && station.stationInfo != null) name = station.stationInfo.Name ?? "";
            // During a scene transition station instances can be temporarily unavailable.
            // Do not permanently cache that transient absence as an unknown station.
            if (!string.IsNullOrWhiteSpace(name)) stationNames[yard] = name;
            return name;
        }

        /// <summary>The station name for the yard a junction's own track belongs to, if any.</summary>
        public static string StationNameForTrack(RailTrack track)
        {
            if (track == null) return "";
            var id = track.LogicTrack()?.ID;
            return id == null ? "" : StationName(id.yardId);
        }
    }
}
