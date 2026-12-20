using System;
using System.Collections.Generic;
using System.Linq;

namespace DvMod.HeadsUpDisplay
{
    public enum RouteEventKind { Track, Junction, Speed, Grade, Signal, OtherSign }

    /// <summary>A retained source observation. Display grouping never removes its identity.</summary>
    public readonly struct RouteEvent
    {
        // A moving view changes only the distance. All descriptive data stays immutable.
        private readonly Details details;
        public double Distance { get; }
        public string Id => details.Id;
        public RouteEventKind Kind => details.Kind;
        public string Label => details.Label;
        public string Aspect => details.Aspect;
        public string ColorHex => details.ColorHex;
        public string Fact => details.Fact;
        public string Freshness => details.Freshness;
        public bool AppliesToTravel => details.AppliesToTravel;
        /// <summary>The game's own short identifier, kept so a row still matches job overviews.</summary>
        public string Code => details.Code;
        /// <summary>A short fixed marker drawn ahead of the description, such as a switch's side.</summary>
        public string Marker => details.Marker;
        public double? SpeedLimitKph => details.SpeedLimitKph;
        public double? AlternateSpeedLimitKph => details.AlternateSpeedLimitKph;
        /// <summary>
        /// A switch speed board's limit for a branch the switch is not set to. The game places
        /// both branch limits on one approach board, tagged by arrow with the branch index.
        /// Kept for the inspector; the list and map hide it unless asked to show it.
        /// </summary>
        public bool OtherBranch => details.OtherBranch;
        /// <summary>
        /// A trailing switch already set for the track the route is on: nothing to act on, so the
        /// list and map hide it unless asked. A trailing switch set against you is never flagged.
        /// </summary>
        public bool TrailingSetForRoute => details.TrailingSetForRoute;
        /// <summary>A track the game identifies with a station yard and sign code, such as GF · C3LP.</summary>
        public bool NamedTrack => details.NamedTrack;


        public RouteEvent(string id, double distance, RouteEventKind kind, string label,
            string aspect = "", string colorHex = "", string fact = "", string freshness = "",
            bool appliesToTravel = true, string code = "", string marker = "",
            double? speedLimitKph = null, double? alternateSpeedLimitKph = null, bool otherBranch = false,
            bool trailingSetForRoute = false, bool namedTrack = false)
        {
            if (double.IsNaN(distance) || double.IsInfinity(distance) || distance < 0)
                throw new ArgumentOutOfRangeException(nameof(distance));
            Distance = distance;
            details = new Details(id, kind, label, aspect, colorHex, fact, freshness, appliesToTravel,
                code, marker, speedLimitKph, alternateSpeedLimitKph, otherBranch, trailingSetForRoute, namedTrack);
        }

        private RouteEvent(Details source, double distance)
        {
            if (double.IsNaN(distance) || double.IsInfinity(distance) || distance < 0)
                throw new ArgumentOutOfRangeException(nameof(distance));
            details = source;
            Distance = distance;
        }

        private sealed class Details
        {
            public string Id { get; }
            public RouteEventKind Kind { get; }
            public string Label { get; }
            public string Aspect { get; }
            public string ColorHex { get; }
            public string Fact { get; }
            public string Freshness { get; }
            public bool AppliesToTravel { get; }
            public string Code { get; }
            public string Marker { get; }
            public double? SpeedLimitKph { get; }
            public double? AlternateSpeedLimitKph { get; }
            public bool OtherBranch { get; }
            public bool TrailingSetForRoute { get; }
            public bool NamedTrack { get; }

            public Details(string id, RouteEventKind kind, string label, string aspect, string colorHex,
                string fact, string freshness, bool appliesToTravel, string code, string marker,
                double? speedLimitKph, double? alternateSpeedLimitKph, bool otherBranch, bool trailingSetForRoute, bool namedTrack)
            {
                Id = id ?? "";
                Kind = kind;
                Label = label ?? "";
                Aspect = aspect ?? "";
                ColorHex = colorHex ?? "";
                Fact = fact ?? "";
                Freshness = freshness ?? "";
                AppliesToTravel = appliesToTravel;
                Code = code ?? "";
                Marker = marker ?? "";
                SpeedLimitKph = speedLimitKph;
                AlternateSpeedLimitKph = alternateSpeedLimitKph;
                OtherBranch = otherBranch;
                TrailingSetForRoute = trailingSetForRoute;
                NamedTrack = namedTrack;
            }
        }

        /// <summary>
        /// Copies every field, changing only position and the live facts. Copy sites use this so
        /// a field added later cannot be dropped on the way to the screen.
        /// </summary>
        public RouteEvent With(double distance, string fact, string freshness) =>
            fact == Fact && freshness == Freshness ? At(distance) : new RouteEvent(Id, distance, Kind, Label, Aspect, ColorHex, fact, freshness, AppliesToTravel,
                Code, Marker, SpeedLimitKph, AlternateSpeedLimitKph, OtherBranch, TrailingSetForRoute, NamedTrack);

        public RouteEvent At(double distance) => new RouteEvent(details, distance);
    }

    /// <summary>Which limits on a switch speed board describe a branch the route does not take.</summary>
    public static class RouteBranchBoards
    {
        /// <summary>
        /// True only when the board part names a branch, faces the direction of travel and the
        /// switch's selected branch is known and different. Anything uncertain stays visible.
        /// </summary>
        public static bool IsOtherBranch(int? boardBranch, bool appliesToTravel, int? selectedBranch) =>
            boardBranch.HasValue && appliesToTravel && selectedBranch.HasValue && boardBranch.Value != selectedBranch.Value;
    }

    public readonly struct RouteProfilePoint
    {
        public double Distance { get; }
        public double Elevation { get; }
        public double GradePercent { get; }
        public RouteProfilePoint(double distance, double elevation, double gradePercent)
        {
            Distance = distance;
            Elevation = elevation;
            GradePercent = gradePercent;
        }
    }

    /// <summary>Immutable display data. Geometry completion and observation coverage stay separate.</summary>
    public sealed class RouteSnapshot<TTrack> where TTrack : notnull
    {
        public long Revision { get; }
        public double RequestedDistance { get; }
        public double ReachedDistance { get; }
        public RouteWalkTermination Termination { get; }
        public IReadOnlyList<RouteInterval<TTrack>> Intervals { get; }
        public IReadOnlyList<RouteEvent> Events { get; }
        public IReadOnlyList<RouteProfilePoint> Profile { get; }
        public bool IsCollecting { get; }
        public string EventCoverage { get; }
        public string SignalCoverage { get; }
        public IReadOnlyList<string> Diagnostics { get; }
        public DateTime UpdatedAtUtc { get; }

        public RouteSnapshot(long revision, double requestedDistance, double reachedDistance,
            RouteWalkTermination termination, IEnumerable<RouteInterval<TTrack>> intervals,
            IEnumerable<RouteEvent> events, IEnumerable<RouteProfilePoint> profile, bool isCollecting,
            string eventCoverage, string signalCoverage, IEnumerable<string>? diagnostics = null,
            DateTime? updatedAtUtc = null, bool alreadySorted = false)
        {
            Revision = revision;
            RequestedDistance = requestedDistance;
            ReachedDistance = reachedDistance;
            Termination = termination;
            Intervals = Array.AsReadOnly(intervals.ToArray());
            Events = Array.AsReadOnly(alreadySorted ? events.ToArray()
                : events.OrderBy(e => e.Distance).ThenBy(e => e.Id, StringComparer.Ordinal).ToArray());
            Profile = Array.AsReadOnly(alreadySorted ? profile.ToArray() : profile.OrderBy(p => p.Distance).ToArray());
            IsCollecting = isCollecting;
            EventCoverage = eventCoverage ?? "";
            SignalCoverage = signalCoverage ?? "";
            Diagnostics = Array.AsReadOnly((diagnostics ?? Enumerable.Empty<string>()).ToArray());
            UpdatedAtUtc = updatedAtUtc ?? DateTime.UtcNow;
        }

        // Only immutable views or privately owned, frozen arrays may cross this boundary.
        internal RouteSnapshot(RouteSnapshot<TTrack> source, double reached,
            IReadOnlyList<RouteInterval<TTrack>> intervals, IReadOnlyList<RouteEvent> events,
            IReadOnlyList<RouteProfilePoint> profile, bool collecting, string coverage, string signals,
            IReadOnlyList<string> diagnostics, DateTime updated)
            : this(source, collecting, coverage, signals)
        {
            ReachedDistance = reached;
            Intervals = intervals;
            Events = events;
            Profile = profile;
            Diagnostics = diagnostics;
            UpdatedAtUtc = updated;
        }

        public static RouteSnapshot<TTrack> Empty(double requestedDistance = 50000) =>
            new RouteSnapshot<TTrack>(0, requestedDistance, 0, RouteWalkTermination.InProgress,
                Array.Empty<RouteInterval<TTrack>>(), Array.Empty<RouteEvent>(), Array.Empty<RouteProfilePoint>(),
                false, "No locomotive selected", "Optional signal data not sampled");

        /// <summary>Changes presentation status while sharing already-frozen capture collections.</summary>
        public RouteSnapshot<TTrack> WithStatus(bool isCollecting, string eventCoverage, string signalCoverage) =>
            new RouteSnapshot<TTrack>(this, isCollecting, eventCoverage, signalCoverage);

        private RouteSnapshot(RouteSnapshot<TTrack> source, bool isCollecting, string eventCoverage, string signalCoverage)
        {
            Revision = source.Revision;
            RequestedDistance = source.RequestedDistance;
            ReachedDistance = source.ReachedDistance;
            Termination = source.Termination;
            Intervals = source.Intervals;
            Events = source.Events;
            Profile = source.Profile;
            Diagnostics = source.Diagnostics;
            IsCollecting = isCollecting;
            EventCoverage = eventCoverage ?? "";
            SignalCoverage = signalCoverage ?? "";
            UpdatedAtUtc = source.UpdatedAtUtc;
        }
    }
}
