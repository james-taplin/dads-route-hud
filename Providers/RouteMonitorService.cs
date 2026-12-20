using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using DV.Simulation.Controllers;
using UnityEngine;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>Owns one retained native route capture; IMGUI only reads immutable snapshots.</summary>
    public static class RouteMonitorService
    {
        private const double BackwardPositionToleranceMetres = 0.5;
        private static readonly NativeRouteGraph graph = new NativeRouteGraph();
        private static readonly Stopwatch frameTimer = new Stopwatch();
        private static readonly HashSet<RailTrack> watched = new HashSet<RailTrack>();
        private static readonly List<RouteEvent> collectingEvents = new List<RouteEvent>();
        private static readonly List<RouteProfilePoint> collectingProfile = new List<RouteProfilePoint>();
        private static readonly List<string> collectingProblems = new List<string>();
        private static readonly Dictionary<string, RailTrack> eventTracks = new Dictionary<string, RailTrack>();
        private static readonly HashSet<string> loggedFailures = new HashSet<string>();
        private static RouteWalkBuilder<RailTrack>? walk;
        private static IEnumerator<int>? collection;
        private static RouteSnapshot<RailTrack>? retained;
        private static readonly RouteDisplayBuffer<RailTrack> display = new RouteDisplayBuffer<RailTrack>();
        private static RouteSnapshot<RailTrack>? mergedSource, merged;
        private static long mergedSample;
        private static readonly List<RouteEvent> mergeRows = new List<RouteEvent>();
        private static readonly List<RouteEvent> signalRows = new List<RouteEvent>();
        private static readonly HashSet<RailTrack> needed = new HashSet<RailTrack>();
        private static readonly HashSet<string> activeIds = new HashSet<string>(StringComparer.Ordinal);
        private static readonly List<string> retiredIds = new List<string>();
        private static bool signalPublicationPending;
        private static double displayOffset;
        private static object? displayedSignalSource, displayedTrafficSource;
        private static TrainCar? currentCar;
        private static bool capturedVehicleForward;
        private static bool directionDecided;
        private static string rebuildReason = "";
        private static int rebuildCount;
        private static int publishedCount = -1;
        private static long loggedHoldRevision = long.MinValue;
        private static RouteInterval<RailTrack>? startBoundary;
        private static IReadOnlyList<RouteInterval<RailTrack>> collectionIntervals = Array.Empty<RouteInterval<RailTrack>>();
        private static bool geometryChanged;
        private static long revision;
        private static long signRevision;
        private static double captureOffset;
        private static float nextRefresh;
        private static bool refreshPending;
        private static float nextPublish;
        private static int topologyCursor;
        private static double? initialElevation;

        public static RouteSnapshot<RailTrack> Current { get; private set; } = RouteSnapshot<RailTrack>.Empty();
        public static bool IsActive => currentCar != null || walk != null || retained != null || collection != null;

        public static void Reset()
        {
            collection?.Dispose();
            collection = null;
            walk = null;
            retained = null;
            display.Clear();
            mergedSource = merged = null;
            signalPublicationPending = false;
            displayOffset = 0;
            displayedSignalSource = displayedTrafficSource = null;
            startBoundary = null;
            collectionIntervals = Array.Empty<RouteInterval<RailTrack>>();
            foreach (var track in watched)
                if (track != null) track.TrackPointsUpdated -= OnGeometryChanged;
            watched.Clear();
            collectingEvents.Clear();
            collectingProfile.Clear();
            collectingProblems.Clear();
            eventTracks.Clear();
            currentCar = null;
            directionDecided = false;
            rebuildReason = "";
            rebuildCount = 0;
            publishedCount = -1;
            loggedHoldRevision = long.MinValue;
            initialElevation = null;
            captureOffset = 0;
            geometryChanged = false;
            refreshPending = false;
            nextRefresh = nextPublish = 0;
            topologyCursor = 0;
            NativeJunctionNames.Reset();
            NativeTrackNames.Reset();
            Current = RouteSnapshot<RailTrack>.Empty(Main.settings.trackInfoSettings.maxEventSpan);
        }

        private static void OnGeometryChanged(RailTrack track) => geometryChanged = true;

        public static void Update(TrainCar? car)
        {
            var timing = HudTimings.Measure(HudTimingStage.RouteUpdate);
            try
            {
                using (HudTimings.Measure(HudTimingStage.JunctionNames)) NativeJunctionNames.Update();
                car = DrivenCar(car);
                if (!TryAnchor(car, out var track, out var span, out var forward, out var vehicleForward))
                {
                    if (IsActive) Reset();
                    return;
                }
                if (!ScheduleCapture(car!, track, span, forward, vehicleForward, out var located, out var position)) return;
                // Completing a capture changes its origin. Never reuse a position projected
                // onto the previous capture when publishing the replacement (0.4.2 correction).
                if (AdvanceCapture()) located = false;
                if (retained != null)
                {
                    using (HudTimings.Measure(HudTimingStage.OptionalSignals))
                        OptionalSignalTelemetry.Update(car, retained.Intervals, retained.Revision);
                    if (Time.realtimeSinceStartup >= nextPublish)
                        using (HudTimings.Measure(HudTimingStage.RoutePublish))
                            PublishRetained(track, span, forward, located, position);
                }
                else if (walk != null && Time.realtimeSinceStartup >= nextPublish)
                    PublishCollecting(track, span, forward);
            }
            catch (Exception exception)
            {
                FailCapture(exception);
            }
            finally { timing.Dispose(); }
        }

        private static bool ScheduleCapture(TrainCar car, RailTrack track, double span, bool forward,
            bool vehicleForward, out bool located, out double position)
        {
            var requested = Main.settings.trackInfoSettings.maxEventSpan;
            var vehicleChange = car != currentCar || vehicleForward != capturedVehicleForward
                || (retained != null && requested != retained.RequestedDistance)
                || (walk != null && requested != walk.RequestedDistance);
            if (geometryChanged)
            {
                geometryChanged = false;
                NativeJunctionNames.Reset();
                refreshPending = true;
            }
            located = false;
            position = 0;
            if (!vehicleChange && !refreshPending && walk == null && retained == null
                && Time.realtimeSinceStartup < nextRefresh) return false;

            var leftRoute = false;
            if (!vehicleChange && retained != null)
            {
                located = TryOffset(retained.Intervals, track, span, forward, captureOffset, out position);
                leftRoute = !located || !CheckNextConnections(retained.Intervals, 16);
                if (!leftRoute) captureOffset = position;
            }
            if (vehicleChange || (walk == null && retained == null))
            {
                rebuildReason = vehicleChange
                    ? car != currentCar ? "vehicle changed"
                        : vehicleForward != capturedVehicleForward ? "direction of travel changed"
                        : "selected look-ahead changed"
                    : "first capture";
                Begin(car, track, span, forward, vehicleForward, requested, true);
                located = false;
            }
            else if (leftRoute)
            {
                rebuildReason = located ? "route ahead no longer matches the game's connections"
                    : "vehicle is no longer on the captured route";
                // Position alone cannot validate a previous route after a switch changes.
                Begin(car, track, span, forward, vehicleForward, requested, true);
                located = false;
            }
            else if (walk == null && (refreshPending || Time.realtimeSinceStartup >= nextRefresh)
                && !OptionalSignalTelemetry.IsReading)
            {
                rebuildReason = refreshPending ? "native geometry regenerated" : "scheduled refresh";
                Begin(car, track, span, forward, vehicleForward, requested, false);
            }
            return true;
        }

        /// <returns>Whether the capture origin may have changed.</returns>
        private static bool AdvanceCapture()
        {
            frameTimer.Restart();
            while (walk != null && !walk.IsComplete && frameTimer.Elapsed.TotalMilliseconds < 2)
                using (HudTimings.Measure(HudTimingStage.RouteWalk)) walk.Step(16);
            if (walk != null && walk.IsComplete && collection == null)
            {
                collectionIntervals = IncludeStartBoundary(walk.Intervals);
                collection = Collect(walk, collectionIntervals).GetEnumerator();
            }
            while (collection != null && frameTimer.Elapsed.TotalMilliseconds < 2)
            {
                using (HudTimings.Measure(HudTimingStage.RouteCollectStep))
                    if (collection.MoveNext()) continue;
                collection.Dispose();
                collection = null;
                using (HudTimings.Measure(HudTimingStage.RouteFinish)) FinishCapture();
                return true;
            }
            return false;
        }

        private static void PublishRetained(RailTrack track, double span, bool forward, bool located, double position)
        {
            var source = retained!;
            if (located || TryOffset(source.Intervals, track, span, forward, captureOffset, out position))
            {
                captureOffset = position;
                var previous = display.Capture;
                var oldOffset = 0d;
                var hold = signalPublicationPending && OptionalSignalTelemetry.IsReading
                    && OptionalSignalTelemetry.IsAvailable && previous != null
                    && ReferenceEquals(displayedSignalSource, OptionalSignalTelemetry.ActiveSignalSource)
                    && ReferenceEquals(displayedTrafficSource, OptionalSignalTelemetry.ActiveTrafficSource)
                    && TryOffset(previous.Intervals, track, span, forward, displayOffset, out oldOffset);
                LogDeclinedHold(source.Revision, previous, track, span, forward, hold);
                RouteSnapshot<RailTrack> selected;
                if (hold)
                {
                    // Do not merge/sort a replacement that cannot be published yet.
                    selected = previous!;
                    displayOffset = oldOffset;
                    selected = selected.WithStatus(true, selected.EventCoverage + "; replacement pending",
                        previous!.SignalCoverage + "; refreshing signals; previous same-route sample retained");
                }
                else
                {
                    using (HudTimings.Measure(HudTimingStage.RouteMerge))
                        selected = display.Select(MergeOptional(source), false);
                    signalPublicationPending = false;
                    displayOffset = position;
                    displayedSignalSource = OptionalSignalTelemetry.ActiveSignalSource;
                    displayedTrafficSource = OptionalSignalTelemetry.ActiveTrafficSource;
                }
                using (HudTimings.Measure(HudTimingStage.RouteShift))
                    Current = RouteSnapshotView.Shift(selected, displayOffset);
                LogPublication(hold);
            }
            else if (source.Intervals.Count == 0) Current = MergeOptional(source);
            nextPublish = Time.realtimeSinceStartup + 0.25f;
        }

        private static void LogDeclinedHold(long captureRevision, RouteSnapshot<RailTrack>? previous,
            RailTrack track, double span, bool forward, bool held)
        {
            if (!Main.settings.enableLogging || !signalPublicationPending || !OptionalSignalTelemetry.IsReading
                || held || loggedHoldRevision == captureRevision) return;
            loggedHoldRevision = captureRevision;
            Main.mod?.Logger.Log("Signal hold declined for capture " + captureRevision
                + "; available=" + OptionalSignalTelemetry.IsAvailable
                + "; previous=" + (previous != null)
                + "; signal source matches=" + ReferenceEquals(displayedSignalSource, OptionalSignalTelemetry.ActiveSignalSource)
                + "; traffic source matches=" + ReferenceEquals(displayedTrafficSource, OptionalSignalTelemetry.ActiveTrafficSource)
                + "; position matches=" + (previous != null && TryOffset(previous.Intervals, track, span, forward, displayOffset, out _))
                + "; rebuild=" + rebuildReason);
        }

        private static void PublishCollecting(RailTrack track, double span, bool forward)
        {
            var source = walk!;
            var partial = new RouteSnapshot<RailTrack>(revision, source.RequestedDistance, source.ReachedDistance,
                source.Termination, IncludeStartBoundary(source.Intervals), collectingEvents, collectingProfile, true,
                !NativeRouteSignIndex.DiscoveryComplete ? "Discovering native sign roots incrementally; observations partial"
                    : collection == null ? "Walking native selected route; event collection pending"
                    : "Collecting every native sign part and track item; observations partial",
                "Optional signals pending route capture", collectingProblems);
            if (TryOffset(partial.Intervals, track, span, forward, captureOffset, out var offset))
            {
                captureOffset = offset;
                Current = RouteSnapshotView.Shift(partial, offset);
            }
            else Current = new RouteSnapshot<RailTrack>(revision, source.RequestedDistance, 0, RouteWalkTermination.InProgress,
                Array.Empty<RouteInterval<RailTrack>>(), Array.Empty<RouteEvent>(), Array.Empty<RouteProfilePoint>(),
                true, "Live position is beyond the intervals collected so far; waiting for capture",
                "Optional signals pending route capture");
            nextPublish = Time.realtimeSinceStartup + 0.25f;
        }

        private static void FailCapture(Exception exception)
        {
            var message = exception.GetBaseException().Message;
            if (loggedFailures.Add(message)) Main.mod?.Logger.Warning("Route collection failed: " + message);
            var intervals = walk?.Intervals ?? retained?.Intervals ?? Array.Empty<RouteInterval<RailTrack>>();
            Current = new RouteSnapshot<RailTrack>(revision, Main.settings.trackInfoSettings.maxEventSpan,
                walk?.ReachedDistance ?? retained?.ReachedDistance ?? 0,
                RouteWalkTermination.CollectionFailed, intervals, collectingEvents, collectingProfile,
                false, "Route capture failed; retry pending", OptionalSignalTelemetry.Status, new[] { message });
            collection?.Dispose();
            collection = null;
            walk = null;
            retained = null;
            display.Clear();
            mergedSource = merged = null;
            signalPublicationPending = false;
            OptionalSignalTelemetry.Reset();
            nextRefresh = Time.realtimeSinceStartup + 2;
        }

        /// <summary>
        /// Starts a capture. Only a soft refresh can retain the previous route and its sources;
        /// a vehicle, direction, horizon or topology change discards them together.
        /// </summary>
        private static void Begin(TrainCar car, RailTrack track, double span, bool forward, bool vehicleForward,
            double requested, bool discardPrevious)
        {
            collection?.Dispose();
            collection = null;
            collectingEvents.Clear();
            collectingProfile.Clear();
            collectingProblems.Clear();
            initialElevation = null;
            if (discardPrevious)
            {
                DiscardRetained(requested);
            }
            currentCar = car;
            capturedVehicleForward = vehicleForward;
            directionDecided = true;
            rebuildCount++;
            startBoundary = graph.TryGetLength(track, out var length) && length > 0 && span == (forward ? length : 0)
                ? new RouteInterval<RailTrack>(track, forward, span, span, 0, 0) : (RouteInterval<RailTrack>?)null;
            collectionIntervals = Array.Empty<RouteInterval<RailTrack>>();
            geometryChanged = false;
            refreshPending = false;
            walk = new RouteWalkBuilder<RailTrack>(graph, track, span, forward, requested);
            revision++;
            nextPublish = 0;
        }

        private static void DiscardRetained(double requested)
        {
            retained = null;
            signalPublicationPending = false;
            displayedSignalSource = displayedTrafficSource = null;
            eventTracks.Clear();
            captureOffset = displayOffset = 0;
            display.Clear();
            mergedSource = merged = null;
            OptionalSignalTelemetry.Reset();
            Current = RouteSnapshot<RailTrack>.Empty(requested);
        }

        private static IReadOnlyList<RouteInterval<RailTrack>> IncludeStartBoundary(IReadOnlyList<RouteInterval<RailTrack>> intervals)
        {
            // The walker skips an empty first interval. Keep its 0 m observations at an exact track exit.
            if (!startBoundary.HasValue) return intervals;
            var result = new List<RouteInterval<RailTrack>>(intervals.Count + 1) { startBoundary.Value };
            result.AddRange(intervals);
            return result;
        }

        private static IEnumerable<int> Collect(RouteWalkBuilder<RailTrack> source, IReadOnlyList<RouteInterval<RailTrack>> intervals)
        {
            for (var index = 0; index < intervals.Count; index++)
            {
                var interval = intervals[index];
                if (interval.Track == null)
                {
                    collectingProblems.Add("Native track destroyed while collecting");
                    yield return 0;
                    continue;
                }
                if (watched.Add(interval.Track)) interval.Track.TrackPointsUpdated += OnGeometryChanged;
                NativeTrackNames.Describe(interval.Track, out var label, out var trackCode, out var named);
                var eventId = "track:" + interval.Track.GetInstanceID() + ":" + index;
                collectingEvents.Add(new RouteEvent(eventId, interval.StartDistance, RouteEventKind.Track,
                    label, code: trackCode, namedTrack: named));
                eventTracks[eventId] = interval.Track;
                yield return 0;

                var signs = NativeRouteSignIndex.EnsureTrack(interval.Track);
                var setBranch = FacingSelectedBranch(interval);
                foreach (var sign in signs)
                {
                    if (!interval.TryProject(sign.Span, out var distance) || AtRepeatedEndpoint(source, distance)) continue;
                    var applies = sign.Forward == interval.Forward;
                    collectingEvents.Add(new RouteEvent(sign.SourceId + ":encounter:" + index,
                        distance, sign.Kind, sign.Label, fact: sign.Fact, appliesToTravel: applies,
                        speedLimitKph: sign.SpeedLimitKph, alternateSpeedLimitKph: sign.AlternateSpeedLimitKph,
                        otherBranch: RouteBranchBoards.IsOtherBranch(sign.BranchIndex, applies, setBranch)));
                    yield return 0;
                }

                // Geometry samples are a profile, separate from the retained physical sign events.
                using (HudTimings.Measure(HudTimingStage.RouteProfile)) AddProfile(interval, interval.StartDistance);
                yield return 0;
                for (var distance = (Math.Floor(interval.StartDistance / 25) + 1) * 25;
                    distance < interval.EndDistance; distance += 25)
                {
                    using (HudTimings.Measure(HudTimingStage.RouteProfile)) AddProfile(interval, distance);
                    yield return 0;
                }
                using (HudTimings.Measure(HudTimingStage.RouteProfile)) AddProfile(interval, interval.EndDistance);
                yield return 0;

                var pointSet = interval.Track.GetKinkedPointSet();
                var nativeEnd = interval.Forward ? pointSet.span : 0;
                if (interval.EndSpan == nativeEnd && !AtRepeatedEndpoint(source, interval.EndDistance))
                {
                    var junction = interval.Forward ? interval.Track.outJunction : interval.Track.inJunction;
                    if (junction != null)
                    {
                        // Approached from the junction's own in-branch the route diverges, so the
                        // selected branch has a side; approached from a branch it converges instead.
                        var trailing = junction.inBranch?.track != interval.Track;
                        var setForRoute = trailing && junction.outBranches != null
                            && junction.selectedBranch >= 0 && junction.selectedBranch < junction.outBranches.Count
                            && junction.outBranches[junction.selectedBranch]?.track == interval.Track;
                        var junctionLabel = NativeJunctionNames.Describe(junction, interval.Track,
                            trailing, setForRoute, out var turn, out var junctionDetail, interval.Forward);
                        collectingEvents.Add(new RouteEvent("junction:" + junction.GetInstanceID() + ":encounter:" + index,
                            interval.EndDistance, RouteEventKind.Junction, junctionLabel, fact: junctionDetail,
                            code: junction.name, marker: RouteTurn.Marker(turn),
                            trailingSetForRoute: trailing && setForRoute));
                    }
                }
            }
        }

        /// <summary>
        /// The branch selected at the switch this interval runs into from the switch's own
        /// in-branch, which is the only track the game puts that switch's speed board on.
        /// Null when the interval stops short of the track end, ends trailing or without a
        /// switch, or the game reports no usable selection: both limits then stay visible.
        /// </summary>
        private static int? FacingSelectedBranch(RouteInterval<RailTrack> interval)
        {
            var pointSet = interval.Track.GetKinkedPointSet();
            if (pointSet == null || interval.EndSpan != (interval.Forward ? pointSet.span : 0)) return null;
            var junction = interval.Forward ? interval.Track.outJunction : interval.Track.inJunction;
            if (junction == null || junction.inBranch?.track != interval.Track || junction.outBranches == null
                || junction.selectedBranch < 0 || junction.selectedBranch >= junction.outBranches.Count) return null;
            return junction.selectedBranch;
        }

        private static bool AtRepeatedEndpoint(RouteWalkBuilder<RailTrack> source, double distance) =>
            source.Termination == RouteWalkTermination.LoopClosed && distance == source.ReachedDistance;

        private static void AddProfile(RouteInterval<RailTrack> interval, double distance)
        {
            var nativeSpan = interval.StartSpan + (interval.Forward ? 1 : -1) * (distance - interval.StartDistance);
            // Preserve exact native endpoints instead of recomputing their floating-point sums.
            if (distance == interval.StartDistance) nativeSpan = interval.StartSpan;
            if (distance == interval.EndDistance) nativeSpan = interval.EndSpan;
            if (!NativeRouteGeometry.TrySample(interval.Track, nativeSpan, interval.Forward, out var elevation, out var grade))
            {
                var problem = "Profile sample unavailable on " + interval.Track.name;
                if (!collectingProblems.Contains(problem)) collectingProblems.Add(problem);
                return;
            }
            if (!initialElevation.HasValue) initialElevation = elevation;
            var point = new RouteProfilePoint(distance, elevation - initialElevation.Value, grade);
            if (collectingProfile.Count > 0 && collectingProfile[collectingProfile.Count - 1].Distance == distance)
                collectingProfile[collectingProfile.Count - 1] = point;
            else collectingProfile.Add(point);
        }

        private static void FinishCapture()
        {
            if (walk == null) return;
            if (!CheckAllConnections(collectionIntervals))
            {
                // The selected path changed under an incremental capture. Neither that result
                // nor the previous route can be shown as current until the new path is captured.
                DiscardRetained(walk.RequestedDistance);
                refreshPending = true;
                walk = null;
                return;
            }
            if (geometryChanged || refreshPending)
            {
                // A native regeneration can arrive after a track was sampled in this pass.
                // Keep a usable previous capture, but never publish mixed geometry as new.
                geometryChanged = false;
                refreshPending = true;
                walk = null;
                nextRefresh = 0;
                return;
            }
            var ending = DescribeShortRoute(walk);
            // A list that keeps emptying is a rebuild loop; name the cause rather than guess it.
            var captures = "Capture " + rebuildCount.ToString(CultureInfo.InvariantCulture)
                + " since loading" + (rebuildReason.Length == 0 ? "" : "; last started by " + rebuildReason);
            var diagnostics = (ending == null ? collectingProblems.AsEnumerable()
                : new[] { ending }.Concat(collectingProblems)).Concat(new[] { captures });
            retained = new RouteSnapshot<RailTrack>(revision, walk.RequestedDistance, walk.ReachedDistance,
                walk.Termination, collectionIntervals, collectingEvents, collectingProfile, false,
                NativeRouteSignIndex.Coverage, "Optional signals pending sample",
                diagnostics.Concat(NativeRouteSignIndex.Diagnostics));
            signRevision = NativeRouteSignIndex.SnapshotRevision;
            signalPublicationPending = display.Capture != null;
            walk = null;
            captureOffset = 0;
            topologyCursor = 0;
            nextRefresh = Time.realtimeSinceStartup + 2;
            nextPublish = 0;
            // Deliberately not resetting optional telemetry here. It re-reads on its own when the
            // capture's revision changes, and tearing down its binding would make the source
            // identities and availability that the publication hold compares against disappear at
            // the one moment the hold exists for, publishing a capture with no optional signals.
            needed.Clear();
            activeIds.Clear();
            retiredIds.Clear();
            foreach (var interval in retained.Intervals) needed.Add(interval.Track);
            watched.RemoveWhere(StopWatching);
            needed.Clear();
            foreach (var item in retained.Events)
                if (item.Kind == RouteEventKind.Track) activeIds.Add(item.Id);
            foreach (var id in eventTracks.Keys)
                if (!activeIds.Contains(id)) retiredIds.Add(id);
            foreach (var id in retiredIds) eventTracks.Remove(id);
            activeIds.Clear();
            retiredIds.Clear();
        }

        private static bool StopWatching(RailTrack track)
        {
            if (track != null && needed.Contains(track)) return false;
            if (track != null) track.TrackPointsUpdated -= OnGeometryChanged;
            return true;
        }

        private static string DescribeTrack(RailTrack track)
        {
            NativeTrackNames.Describe(track, out var name, out var code);
            return code.Length == 0 ? name : name + " (" + code + ")";
        }

        /// <summary>
        /// Explains a capture that stops before the selected look-ahead, naming the exact native
        /// track it ended on and, where that end is a junction, the branch the game has selected.
        /// This distinguishes a switch set into a short stub from a buffer stop or unavailable
        /// geometry, without guessing a cause.
        /// </summary>
        private static string? DescribeShortRoute(RouteWalkBuilder<RailTrack> source)
        {
            if (source.Termination == RouteWalkTermination.HorizonReached) return null;
            var track = source.TerminalTrack;
            var text = "Route stopped at " + Metres(source.ReachedDistance) + " of "
                + Metres(source.RequestedDistance) + " selected, on " + DescribeTrack(track)
                + ": " + Reason(source.Termination);
            var junction = track == null ? null : source.TerminalForward ? track.outJunction : track.inJunction;
            if (junction != null)
                text += " That end is junction " + junction.name + ", branch "
                    + (junction.selectedBranch + 1) + " of " + (junction.outBranches?.Count ?? 0) + " selected.";
            if (Main.settings.enableLogging) Main.mod?.Logger.Log(text);
            return text;
        }

        private static string Reason(RouteWalkTermination termination)
        {
            switch (termination)
            {
                case RouteWalkTermination.LoopClosed:
                    return "the selected route returns onto track it has already covered.";
                case RouteWalkTermination.EndOfTrack:
                    return "the game reports no further connection along the selected branches.";
                case RouteWalkTermination.MissingGeometry:
                    return "the next track's native geometry was unavailable; a refresh will retry.";
                case RouteWalkTermination.InvalidGeometry:
                    return "that track's native point set is not usable.";
                case RouteWalkTermination.NoProgress:
                    return "the next native span was too small to advance the route distance.";
                case RouteWalkTermination.InvalidStart:
                    return "the starting position is outside that track's native span.";
                case RouteWalkTermination.InvalidDistance:
                    return "the selected look-ahead distance is not usable.";
                default:
                    return "capture ended as " + termination + ".";
            }
        }

        private static string Metres(double value) =>
            value.ToString("N0", CultureInfo.InvariantCulture) + " m";

        /// <summary>
        /// Reports a change in how many events reach the screen, so a list that visibly gains or
        /// loses rows can be attributed. Only with logging enabled, and only when it changes.
        /// </summary>
        private static void LogPublication(bool held)
        {
            if (!Main.settings.enableLogging) return;
            var count = Current.Events.Count;
            if (count == publishedCount) return;
            var previous = publishedCount;
            publishedCount = count;
            if (previous < 0) return;
            Main.mod?.Logger.Log("Route list " + previous.ToString(CultureInfo.InvariantCulture) + " -> "
                + count.ToString(CultureInfo.InvariantCulture) + " events"
                + (held ? "; previous capture held" : "") + "; optional signals: " + OptionalSignalTelemetry.Status
                + "; capture " + rebuildCount + "; last rebuild: " + rebuildReason);
        }

        private static RouteSnapshot<RailTrack> MergeOptional(RouteSnapshot<RailTrack> source)
        {
            var collecting = walk != null || OptionalSignalTelemetry.IsReading;
            var eventCoverage = source.EventCoverage;
            if (!NativeRouteSignIndex.DiscoveryComplete)
            {
                eventCoverage += "; native scene discovery pending; observations partial";
                collecting = true;
            }
            if (NativeRouteSignIndex.SnapshotRevision != signRevision)
            {
                nextRefresh = 0;
                eventCoverage += "; native sign index changed, refresh pending";
                collecting = true;
            }
            var status = OptionalSignalTelemetry.Status;
            var sample = OptionalSignalTelemetry.SampleVersion;
            if (ReferenceEquals(source, mergedSource) && merged != null && mergedSample == sample
                && merged.IsCollecting == collecting && merged.EventCoverage == eventCoverage
                && merged.SignalCoverage == status) return merged;

            var freshness = OptionalSignalTelemetry.IsAvailable ? "Local occupancy/reservation observation; " + status : "";
            signalRows.Clear();
            mergeRows.Clear();
            foreach (var signal in OptionalSignalTelemetry.UpcomingSignals)
            {
                if (signal.span < 0 || signal.span > source.ReachedDistance
                    || (source.Termination == RouteWalkTermination.LoopClosed && signal.span == source.ReachedDistance)) continue;
                signalRows.Add(new RouteEvent(signal.SourceId + "@" + signal.span.ToString("R", CultureInfo.InvariantCulture),
                    signal.span, RouteEventKind.Signal, signal.Name, signal.Aspect, signal.ColorHex,
                    signal.Reservation, signal.Freshness, signal.FacingTravel));
            }
            // Merge into the already sorted capture. At equal distance and ID, native rows
            // precede optional rows, preserving the original stable ordering.
            var prior = ReferenceEquals(source, mergedSource) ? merged?.Events : null;
            var unchanged = prior != null && prior.Count == source.Events.Count + signalRows.Count;
            // Signal IDs already include the projected distance and are unique per pass.
            if (signalRows.Count > 1) signalRows.Sort(ComparePosition);
            var next = 0;
            foreach (var item in source.Events)
            {
                while (next < signalRows.Count && ComparePosition(signalRows[next], item) < 0)
                    AppendSignal(signalRows[next++], prior, ref unchanged);
                var row = item;
                if (item.Kind == RouteEventKind.Track)
                {
                    if (eventTracks.TryGetValue(item.Id, out var track) && track != null)
                    {
                        var fact = OptionalSignalTelemetry.GetTrackReservation(track);
                        if (unchanged)
                        {
                            var old = prior![mergeRows.Count];
                            if (old.Kind == item.Kind && old.Id == item.Id && old.Fact == fact && old.Freshness == freshness)
                                row = old;
                            else unchanged = false;
                        }
                        if (!unchanged) row = item.With(item.Distance, fact, freshness);
                    }
                    else unchanged = false; // A retired track must not keep an old reservation.
                }
                mergeRows.Add(row);
            }
            while (next < signalRows.Count) AppendSignal(signalRows[next++], prior, ref unchanged);
            // Never expose a scratch list to a reader. Refresh the timestamp and diagnostics
            // even when every live fact matches the previous immutable event sequence.
            var frozen = unchanged ? prior! : Array.AsReadOnly(mergeRows.ToArray());
            mergeRows.Clear();
            signalRows.Clear();
            var diagnostics = OptionalSignalTelemetry.Diagnostics.Count == 0 ? source.Diagnostics
                : Array.AsReadOnly(source.Diagnostics.Concat(OptionalSignalTelemetry.Diagnostics).ToArray());
            merged = new RouteSnapshot<RailTrack>(source, source.ReachedDistance, source.Intervals, frozen,
                source.Profile, collecting, eventCoverage, status, diagnostics, DateTime.UtcNow);
            mergedSample = sample;
            mergedSource = source;
            return merged;
        }

        private static int ComparePosition(RouteEvent a, RouteEvent b)
        {
            var order = a.Distance.CompareTo(b.Distance);
            return order != 0 ? order : string.CompareOrdinal(a.Id, b.Id);
        }

        private static void AppendSignal(RouteEvent item, IReadOnlyList<RouteEvent>? prior, ref bool unchanged)
        {
            if (unchanged)
            {
                var old = prior![mergeRows.Count];
                unchanged = old.Kind == RouteEventKind.Signal && old.Id == item.Id && old.Distance == item.Distance
                    && old.Label == item.Label && old.Aspect == item.Aspect && old.ColorHex == item.ColorHex
                    && old.Fact == item.Fact && old.Freshness == item.Freshness && old.AppliesToTravel == item.AppliesToTravel;
            }
            mergeRows.Add(item);
        }

        private static bool CheckAllConnections(IReadOnlyList<RouteInterval<RailTrack>> intervals)
        {
            for (var i = 0; i + 1 < intervals.Count; i++)
                if (!ConnectionMatches(intervals[i], intervals[i + 1])) return false;
            return true;
        }

        private static bool CheckNextConnections(IReadOnlyList<RouteInterval<RailTrack>> intervals, int budget)
        {
            if (intervals.Count < 2) return true;
            for (var step = 0; step < Math.Min(budget, intervals.Count - 1); step++)
            {
                if (topologyCursor + 1 >= intervals.Count) topologyCursor = 0;
                var index = topologyCursor++;
                if (!ConnectionMatches(intervals[index], intervals[index + 1])) return false;
            }
            return true;
        }

        private static bool ConnectionMatches(RouteInterval<RailTrack> a, RouteInterval<RailTrack> b) =>
            graph.TryGetNext(a.Track, a.Forward, out var next, out var forward) && next == b.Track && forward == b.Forward;

        private static bool TryOffset(IReadOnlyList<RouteInterval<RailTrack>> intervals, RailTrack track,
            double span, bool forward, double previous, out double offset)
        {
            offset = 0;
            if (intervals.Count > 0 && previous < BackwardPositionToleranceMetres)
            {
                var first = intervals[0];
                var behind = forward ? first.StartSpan - span : span - first.StartSpan;
                // A capture starts at the bogie's exact span, so small backwards motion can
                // leave its clipped interval without leaving the native track. Hold at 0 m
                // until the bogie returns to the capture or the normal refresh rebases it.
                if (first.Track == track && first.Forward == forward && first.StartDistance == 0
                    && behind > 0 && behind + previous <= BackwardPositionToleranceMetres
                    && span >= 0 && (forward || (graph.TryGetLength(track, out var length) && span <= length)))
                    return true;
            }
            var error = double.PositiveInfinity;
            var found = false;
            foreach (var interval in intervals)
            {
                if (interval.Track != track || interval.Forward != forward || !interval.TryProject(span, out var candidate)) continue;
                var delta = Math.Abs(candidate - previous);
                if (delta >= error) continue;
                found = true;
                offset = candidate;
                error = delta;
            }
            // Crossing an old loop closure can map back to the original suffix. Re-capture there.
            return found && offset + BackwardPositionToleranceMetres >= previous;
        }

        /// <summary>
        /// The vehicle whose cab the route is taken from: the one the player occupies if it has a
        /// reverser, otherwise the locomotive they last drove. Direction, speed and the position
        /// anchor must all come from this one vehicle, because a reverser states a direction
        /// relative to its own locomotive and a car riding in the same train may be coupled facing
        /// the other way. It also means walking back through the train does not retire the capture.
        /// </summary>
        private static TrainCar? DrivenCar(TrainCar? car)
        {
            if (HasReverser(car)) return car;
            var loco = PlayerManager.LastLoco;
            return HasReverser(loco) ? loco : car;
        }

        private static bool HasReverser(TrainCar? car) =>
            car != null && car.SimController?.controlsOverrider?.Reverser != null;

        private static bool TryAnchor(TrainCar? car, out RailTrack track, out double span, out bool forward, out bool vehicleForward)
        {
            track = null!;
            span = 0;
            forward = true;
            vehicleForward = true;
            if (car == null || car.Bogies == null || car.Bogies.Length == 0) return false;
            var bogie = car.Bogies[Math.Min(1, car.Bogies.Length - 1)];
            if (bogie == null || bogie.track == null || bogie.traveller == null) return false;
            // This car's own cab only: never another locomotive's lever.
            var reverser = car.SimController?.controlsOverrider?.Reverser?.Value;
            var speed = car.GetForwardSpeed();
            vehicleForward = RouteDirection.Decide(speed,
                reverser.HasValue ? reverser.Value - ReverserControl.NEUTRAL_VALUE : (double?)null,
                directionDecided, capturedVehicleForward);
            track = bogie.track;
            span = bogie.traveller.Span;
            forward = vehicleForward == (bogie.TrackDirectionSign > 0);
            return !double.IsNaN(span) && !double.IsInfinity(span);
        }
    }
}
