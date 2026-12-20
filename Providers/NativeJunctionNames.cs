using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>
    /// Resolves branch destinations through native directed connections. The game supplies no
    /// station-destination field on Junction; a nearby station is therefore not evidence of a
    /// branch's destination. Work is cached and advanced only from the shared Update collector.
    /// </summary>
    internal static class NativeJunctionNames
    {
        private const int TracksPerUpdate = 24;
        private const int MaximumDirectedTracks = 4096;
        private const double MaximumDistance = 50000;
        private const int MaximumAlignedTracks = 128;
        private static readonly Dictionary<(Junction junction, string originYard), BranchMap> maps =
            new Dictionary<(Junction, string), BranchMap>();
        private static readonly Queue<Search> pending = new Queue<Search>();
        private static readonly Stopwatch timer = new Stopwatch();
        private static readonly HashSet<RailTrack> watched = new HashSet<RailTrack>();
        private static bool geometryChanged;

        public static void Reset()
        {
            foreach (var track in watched)
                if (track != null) track.TrackPointsUpdated -= OnGeometryChanged;
            watched.Clear();
            maps.Clear();
            pending.Clear();
            geometryChanged = false;
        }

        private static void OnGeometryChanged(RailTrack track) => geometryChanged = true;

        private static void Watch(RailTrack track)
        {
            if (watched.Add(track)) track.TrackPointsUpdated += OnGeometryChanged;
        }

        public static void Update()
        {
            if (geometryChanged) Reset();
            timer.Restart();
            for (var count = 0; count < TracksPerUpdate && pending.Count > 0; count++)
            {
                // Always permit one item, even on a frame where the host pauses this callback.
                if (count > 0 && timer.Elapsed.TotalMilliseconds >= 0.5) break;
                var search = pending.Dequeue();
                if (!search.Complete)
                {
                    try { search.Step(); }
                    catch (Exception) { search.Fail(); }
                }
                if (!search.Complete) pending.Enqueue(search);
            }
        }

        public static string Describe(Junction junction, RailTrack approachTrack, bool trailing,
            bool setForRoute, out RouteTurnDirection turn, bool approachForward = true)
            => Describe(junction, approachTrack, trailing, setForRoute, out turn, out _, approachForward);

        public static string Describe(Junction junction, RailTrack approachTrack, bool trailing,
            bool setForRoute, out RouteTurnDirection turn, out string detail, bool approachForward = true)
        {
            turn = RouteTurnDirection.Unknown;
            if (geometryChanged) Reset();
            var stationName = NativeTrackNames.StationNameForTrack(approachTrack);
            var originYard = stationName.Length > 0 ? approachTrack.LogicTrack()?.ID.yardId ?? "" : "";
            var key = (junction, originYard);
            if (!maps.TryGetValue(key, out var map) || !map.Matches(junction))
            {
                if (map != null) map.Cancel();
                map = new BranchMap(junction, originYard);
                maps[key] = map;
            }
            var branches = new string[map.Out.Length];
            var turns = new RouteTurnDirection[branches.Length];
            for (var index = 0; index < branches.Length; index++)
            {
                branches[index] = Text(map.Out[index]);
                turns[index] = BranchTurn(approachTrack, approachForward, junction.outBranches![index]);
            }
            if (!trailing) NameAlignedTracks(junction, originYard, branches);
            if (trailing) turn = BranchTurn(approachTrack, approachForward, junction.inBranch);
            else if (junction.selectedBranch >= 0 && junction.selectedBranch < turns.Length)
                turn = turns[junction.selectedBranch];
            return RouteNaming.JunctionDestinations(stationName,
                junction.selectedBranch, branches, trailing, setForRoute, Text(map.In), turn, turns, out detail);
        }

        /// <summary>
        /// Station codes cannot tell yard roads apart ("GF / GF"). Where the switch is inside the
        /// yard, or two branches lead to the same station, name the signed track each branch
        /// currently leads to instead. Read on every description, so later points are followed
        /// as they are set now.
        /// </summary>
        private static void NameAlignedTracks(Junction junction, string originYard, string[] branches)
        {
            var codes = new string[branches.Length];
            for (var index = 0; index < codes.Length; index++) codes[index] = branches[index].TrimEnd('?');
            for (var index = 0; index < branches.Length; index++)
            {
                var shared = codes[index].Length > 0 && codes[index] != "..."
                    && Array.FindAll(codes, code => code == codes[index]).Length > 1;
                if (originYard.Length == 0 && !shared) continue;
                string yard, label;
                try
                {
                    if (!TryAlignedTrack(junction, junction.outBranches![index], out yard, out label)) continue;
                }
                catch (Exception) { continue; }
                if (shared || yard == originYard) branches[index] = label;
            }
        }

        /// <summary>The first signed yard track reached from a branch with the points as set.</summary>
        private static bool TryAlignedTrack(Junction origin, Junction.Branch? branch,
            out string yard, out string label)
        {
            yard = label = "";
            var track = branch?.track;
            var forward = branch != null && branch.first;
            var seen = new HashSet<DirectedTrack>();
            while (track != null && seen.Count < MaximumAlignedTracks && seen.Add(new DirectedTrack(track, forward)))
            {
                var id = track.LogicTrack()?.ID;
                if (id != null && !id.IsGeneric())
                {
                    var code = id.yardId?.Trim() ?? "";
                    var sub = id.SignIDSubYardPart?.Trim() ?? "";
                    var part = id.SignIDTrackPart?.Trim() ?? "";
                    if (code.Length > 0 && part.Length > 0 && !(code + sub + part).Contains("#"))
                    {
                        yard = code;
                        label = code + "-" + (sub.Length > 0 ? sub + "-" : "") + part;
                        return true;
                    }
                }
                var junction = forward ? track.outJunction : track.inJunction;
                if (junction == origin) return false;
                Junction.Branch? next = null;
                if (junction == null)
                {
                    var connected = forward ? track.GetAllOutBranches() : track.GetAllInBranches();
                    if (connected != null && connected.Count == 1) next = connected[0];
                }
                else if (junction.inBranch?.track != track) next = junction.inBranch;
                else if (junction.outBranches != null && junction.selectedBranch >= 0
                    && junction.selectedBranch < junction.outBranches.Count)
                    next = junction.outBranches[junction.selectedBranch];
                track = next?.track;
                forward = next != null && next.first;
            }
            return false;
        }

        private static string Text(Search? search) => search?.Text ?? "?";

        private static RouteTurnDirection BranchTurn(RailTrack approach, bool forward, Junction.Branch? branch)
        {
            if (branch?.track == null
                || !NativeRouteGeometry.TryHeading(approach, forward, true, out var ax, out var az)
                || !NativeRouteGeometry.TryJunctionHeading(branch.track, branch.first, out var bx, out var bz))
                return RouteTurnDirection.Unknown;
            return RouteTurn.Classify(ax, az, bx, bz);
        }

        private sealed class BranchMap
        {
            public readonly Search? In;
            public readonly Search?[] Out;

            public BranchMap(Junction junction, string originYard)
            {
                In = Start(junction, junction.inBranch, originYard);
                Out = new Search?[junction.outBranches?.Count ?? 0];
                for (var index = 0; index < Out.Length; index++) Out[index] = Start(junction, junction.outBranches![index], originYard);
            }

            public bool Matches(Junction junction)
            {
                if (!Same(In, junction.inBranch) || Out.Length != (junction.outBranches?.Count ?? 0)) return false;
                for (var index = 0; index < Out.Length; index++)
                    if (!Same(Out[index], junction.outBranches![index])) return false;
                return true;
            }

            public void Cancel()
            {
                In?.Cancel();
                foreach (var search in Out) search?.Cancel();
            }

            private static Search? Start(Junction junction, Junction.Branch? branch, string originYard)
            {
                if (branch?.track == null) return null;
                var search = new Search(junction, branch.track, branch.first, originYard);
                pending.Enqueue(search);
                return search;
            }

            private static bool Same(Search? search, Junction.Branch? branch) => search == null
                ? branch?.track == null : search.StartTrack == branch?.track && search.StartForward == branch.first;
        }

        private readonly struct DirectedTrack : IEquatable<DirectedTrack>
        {
            public readonly RailTrack Track;
            public readonly bool Forward;
            public DirectedTrack(RailTrack track, bool forward) { Track = track; Forward = forward; }
            public bool Equals(DirectedTrack other) => Track == other.Track && Forward == other.Forward;
            public override bool Equals(object? other) => other is DirectedTrack track && Equals(track);
            public override int GetHashCode() => (Track.GetHashCode() * 397) ^ Forward.GetHashCode();
        }

        private readonly struct Visit
        {
            public readonly DirectedTrack Track;
            public readonly double Distance;
            public readonly long Order;
            public Visit(DirectedTrack track, double distance, long order) { Track = track; Distance = distance; Order = order; }
        }

        private sealed class Search
        {
            private readonly Junction origin;
            private readonly string originYard;
            private readonly SortedSet<Visit> remaining = new SortedSet<Visit>(Comparer<Visit>.Create((a, b) =>
            {
                var distance = a.Distance.CompareTo(b.Distance);
                return distance != 0 ? distance : a.Order.CompareTo(b.Order);
            }));
            private readonly Dictionary<DirectedTrack, double> shortest = new Dictionary<DirectedTrack, double>();
            private string destination = "";
            private long order;
            private bool partial;
            public readonly RailTrack StartTrack;
            public readonly bool StartForward;
            public bool Complete { get; private set; }

            public Search(Junction origin, RailTrack track, bool forward, string originYard)
            {
                this.origin = origin;
                this.originYard = originYard;
                StartTrack = track;
                StartForward = forward;
                Enqueue(track, forward, 0);
            }

            public string Text
            {
                get
                {
                    // Short forms for the driving list: "..." while mapping, "?" when no station
                    // is reachable, and a trailing "?" when a nearer one may be unmapped.
                    if (!Complete) return "...";
                    if (destination.Length == 0) return "?";
                    return partial ? destination + "?" : destination;
                }
            }

            public void Step()
            {
                if (remaining.Count == 0) { Complete = true; return; }
                var visit = remaining.Min;
                remaining.Remove(visit);
                if (shortest[visit.Track] < visit.Distance) { FinishIfEmpty(); return; }
                var track = visit.Track.Track;
                if (track == null) { partial = true; FinishIfEmpty(); return; }
                Watch(track);
                var station = NativeTrackNames.StationNameForTrack(track);
                var yard = track.LogicTrack()?.ID.yardId;
                if (station.Length > 0 && (originYard.Length == 0 || yard != originYard))
                {
                    // Dijkstra order gives the nearest station by distance along rails,
                    // rather than an alphabetic list or the path with the fewest tracks.
                    // The station code (GF, MF, HB…) is what the game prints on its own signs.
                    destination = string.IsNullOrWhiteSpace(yard) ? station : yard!.Trim();
                    remaining.Clear();
                    Complete = true;
                    return;
                }
                var length = track.GetKinkedPointSet()?.span ?? double.NaN;
                if (double.IsNaN(length) || double.IsInfinity(length) || length < 0)
                { partial = true; FinishIfEmpty(); return; }
                var distance = visit.Distance + length;
                if (distance > MaximumDistance) { partial = true; FinishIfEmpty(); return; }
                var junction = visit.Track.Forward ? track.outJunction : track.inJunction;
                // A loop back to the junction being described does not establish a destination
                // for this branch via the other original branches.
                if (junction != origin)
                {
                    var next = visit.Track.Forward ? track.GetAllOutBranches() : track.GetAllInBranches();
                    if (next != null)
                        foreach (var branch in next)
                            if (branch?.track != null) Enqueue(branch.track, branch.first, distance);
                }
                FinishIfEmpty();
            }

            public void Fail() { partial = true; remaining.Clear(); Complete = true; }
            public void Cancel() { remaining.Clear(); Complete = true; }
            private void FinishIfEmpty() { if (remaining.Count == 0) Complete = true; }
            private void Enqueue(RailTrack track, bool forward, double distance)
            {
                var directed = new DirectedTrack(track, forward);
                var known = shortest.TryGetValue(directed, out var previous);
                if (known && previous <= distance) return;
                if (!known && shortest.Count >= MaximumDirectedTracks) { partial = true; return; }
                shortest[directed] = distance;
                remaining.Add(new Visit(directed, distance, order++));
            }
        }
    }
}
