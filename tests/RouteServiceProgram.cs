using System;
using System.Linq;
using DvMod.HeadsUpDisplay;
using UnityEngine;

internal static class RouteServiceProgram
{
    private static int checks;
    private static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); checks++; }

    private static void Frame(TrainCar car, float time, double span)
    {
        Time.realtimeSinceStartup = time;
        foreach (var bogie in car.Bogies) bogie.traveller.Span = span;
        RouteMonitorService.Update(car);
    }

    private static void MeasureMerge(RouteSnapshot<RailTrack> snapshot)
    {
        var events = Enumerable.Range(0, 300).Select(i => new RouteEvent("board" + i, i * 30, RouteEventKind.Speed, "80"));
        var source = new RouteSnapshot<RailTrack>(1, 10000, 10000, snapshot.Termination, snapshot.Intervals, events,
            snapshot.Profile, false, "test", "test");
        var merge = (Func<RouteSnapshot<RailTrack>, RouteSnapshot<RailTrack>>)Delegate.CreateDelegate(
            typeof(Func<RouteSnapshot<RailTrack>, RouteSnapshot<RailTrack>>),
            typeof(RouteMonitorService).GetMethod("MergeOptional", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!);
        var previous = merge(source);
        var original = previous;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            OptionalSignalTelemetry.SampleVersion++;
            previous = merge(source);
        }
        var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / 100;
        Console.WriteLine("300 boards plus one unchanged signal: " + bytes + " bytes per merge");
        Check(bytes < 2048, "Unchanged publication avoids a full event array copy");
        Check(ReferenceEquals(previous.Events, original.Events) && !ReferenceEquals(previous, original),
            "A fresh unchanged sample shares only frozen event storage");
        Check(previous.Events.Count == 301 && previous.Events[4].Kind == RouteEventKind.Signal, "Repeated merges retain ordered signal");
    }

    private static void Main()
    {
        CheckDiscoveryWait();
        var track = new RailTrack();
        var car = new TrainCar();
        foreach (var bogie in car.Bogies) bogie.track = track;
        RouteMonitorService.Reset();
        OptionalSignalTelemetry.Reset();
        NativeRouteSignIndex.Signs = new[] {
            new NativeRouteSign { SourceId = "limit-single", Span = 200, Forward = true, Kind = RouteEventKind.Speed,
                Label = "80 km/h", SpeedLimitKph = 80 },
            new NativeRouteSign { SourceId = "limit-dual", Span = 300, Forward = true, Kind = RouteEventKind.Speed,
                Label = "40/60 km/h", SpeedLimitKph = 40, AlternateSpeedLimitKph = 60 },
            new NativeRouteSign { SourceId = "limit-unknown", Span = 400, Forward = true, Kind = RouteEventKind.Speed,
                Label = "Unreadable board" } };
        // The production collector has a real 2 ms frame budget. Cold JIT can split
        // initial collection across extra frames; settle setup without advancing
        // simulated time or changing the lifecycle timestamps/assertions below.
        for (var setupFrame = 0; setupFrame < 32
            && (OptionalSignalTelemetry.UpcomingSignals.Count == 0 || OptionalSignalTelemetry.IsReading); setupFrame++)
            Frame(car, 1, 10);
        if (OptionalSignalTelemetry.UpcomingSignals.Count == 0 || OptionalSignalTelemetry.IsReading)
            throw new Exception("Initial asynchronous capture did not settle within 32 setup updates");
        for (var i = 0; i < 4; i++) Frame(car, 1 + i * 0.3f, 10);
        Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Initial signal sample is ready");
        CheckPublishedSpeedLimits("Initial merged publication");
        var steady = RouteMonitorService.Current;
        Check(steady.Events.SequenceEqual(steady.Events.OrderBy(e => e.Distance).ThenBy(e => e.Id, StringComparer.Ordinal)),
            "Merged native boards and optional signals retain distance and ID ordering");
        Frame(car, 2.2f, 10);
        Check(ReferenceEquals(steady, RouteMonitorService.Current), "Stationary unchanged sample reuses its snapshot");
        OptionalSignalTelemetry.UpcomingSignals[0].Aspect = "Red";
        OptionalSignalTelemetry.SampleVersion++;
        Frame(car, 2.5f, 10);
        Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal && e.Aspect == "Red")
            && steady.Events.Any(e => e.Kind == RouteEventKind.Signal && e.Aspect == "Green"),
            "Same-status signal refresh updates the display without mutating the previous sample");
        var previous = RouteMonitorService.Current;
        OptionalSignalTelemetry.Reservation = "Occupied";
        OptionalSignalTelemetry.SampleVersion++;
        Frame(car, 2.8f, 10);
        Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Track && e.Fact == "Occupied")
            && !previous.Events.Any(e => e.Kind == RouteEventKind.Track && e.Fact == "Occupied"),
            "An occupancy-only change replaces the event storage without altering earlier snapshots");
        OptionalSignalTelemetry.Reservation = "";
        MeasureMerge(steady);
        var resets = OptionalSignalTelemetry.ResetCount;
        // Finish a replacement after travelling 10 metres on the old capture. The new origin is 20,
        // and must not inherit the old capture's 10-metre offset on its completion frame.
        Frame(car, 3.2f, 20);
        Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Same-route reading retains signal rows");
        Check(RouteMonitorService.Current.SignalCoverage.Contains("partial"), "Same-route replacement retains the previous sample's partial coverage warning");
        CheckPublishedSpeedLimits("Same-route held publication");
        Frame(car, 3.5f, 20.1);
        Check(OptionalSignalTelemetry.ResetCount == resets, "New capture uses its own origin; motion must not reset optional telemetry");
        Frame(car, 3.8f, 20.2);
        Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Replacement publishes signals atomically");
        CheckPublishedSpeedLimits("Moving replacement publication");
        Frame(car, 4.1f, 20.3);
        Frame(car, 4.4f, 20.4);
        Check(RouteMonitorService.Current.Diagnostics.Any(d => d.StartsWith("Capture 2 since loading")), "One scheduled replacement, no spurious left-route rebuild");
        for (var i = 0; i < 25; i++)
        {
            Frame(car, 4.7f + i * 0.3f, 20.5 + i);
            Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Repeated moving refresh must not expose native-only data");
        }
        Check(OptionalSignalTelemetry.ResetCount == resets, "Repeated moving refresh does not spuriously invalidate the route");
        OptionalSignalTelemetry.ActiveSignalSource = null;
        Frame(car, 12.5f, 46);
        Check(!RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Disabled source clears previous signal facts");
        CheckPublishedSpeedLimits("Publication without optional signals");
        OptionalSignalTelemetry.ActiveSignalSource = new object();
        for (var i = 0; i < 4; i++) Frame(car, 12.8f + i * 0.3f, 46);
        Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Re-enabled source supplies a new sample");
        car.SimController.controlsOverrider.Reverser.Value = 0;
        Frame(car, 14, 46);
        Check(!RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Reversal cannot retain the old direction's signals");
        RouteMonitorService.Reset();
        OptionalSignalTelemetry.Reset();
        car.SimController.controlsOverrider.Reverser.Value = 1;
        car.Speed = 0;
        for (var i = 0; i < 4; i++) Frame(car, 15 + i * 0.3f, 46);
        for (var i = 0; i < 20; i++)
        {
            Frame(car, 16.2f + i * 0.3f, 46);
            Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Stationary refresh retains signals even with partial coverage diagnostics");
            Check(RouteMonitorService.Current.SignalCoverage.Contains("partial"), "Stationary refresh never clears the known partial signal coverage warning");
        }
        // A source replacement during a read must not borrow the old source's facts.
        CheckPublishedSpeedLimits("Repeated stationary refresh");
        OptionalSignalTelemetry.ActiveSignalSource = new object();
        Frame(car, 23, 46);
        Check(!RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Replacement source cannot inherit the old source's signals");
        RouteMonitorService.Reset();
        NativeRouteSignIndex.Signs = Array.Empty<NativeRouteSign>();
        CheckTopologyInvalidation();
        CheckAnchorJitter(true);
        CheckAnchorJitter(false);
        CheckSwitchBoardBranches();
        var lifecycleChecks = checks;
        CheckHudTimings();
        Console.WriteLine(lifecycleChecks + " route-service lifecycle checks and " + (checks - lifecycleChecks)
            + " HUD timing checks passed (native/optional test doubles; not game acceptance).");
    }

    private static void CheckDiscoveryWait()
    {
        var track = new RailTrack();
        var car = new TrainCar();
        foreach (var bogie in car.Bogies) bogie.track = track;
        RouteMonitorService.Reset(); OptionalSignalTelemetry.Reset();
        NativeRouteSignIndex.DiscoveryComplete = false;
        var calls = 0;
        NativeRouteSignIndex.OnEnsureTrack = item => calls++;
        for (var i = 0; i < 5; i++) Frame(car, 0.1f * i, 10);
        Check(calls > 0 && RouteMonitorService.Current.IsCollecting && RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Track),
            "Native collection keeps progressing during cold discovery without gating on unrelated scene hierarchies");
        Check(RouteMonitorService.Current.EventCoverage.Contains("discovery pending"),
            "Cold discovery explicitly describes partial observations alongside useful captured events");
        NativeRouteSignIndex.DiscoveryComplete = true;
        for (var i = 0; i < 8; i++) Frame(car, 0.5f + i * 0.05f, 10);
        Check(calls > 0 && RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Track),
            "Completion resumes the same native route capture");
        var revision = RouteMonitorService.Current.Revision;
        NativeRouteSignIndex.DiscoveryComplete = false;
        for (var i = 0; i < 12; i++) Frame(car, 3 + i * 0.3f, 10);
        Check(RouteMonitorService.Current.Revision > revision && RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Track),
            "An ongoing census cannot starve scheduled route refreshes");
        car.SimController.controlsOverrider.Reverser.Value = 0;
        for (var i = 0; i < 8; i++) Frame(car, 7 + i * 0.1f, 10);
        Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Track),
            "A real reversal can capture its new route while scene discovery remains pending");
        NativeRouteSignIndex.DiscoveryComplete = true;
        NativeRouteSignIndex.OnEnsureTrack = null;
        RouteMonitorService.Reset(); OptionalSignalTelemetry.Reset();
    }

    private static bool HasTimingCalls(string? report, HudTimingStage stage, int calls)
        => report != null && report.Split(';').Any(part => part.Contains(stage + " max=")
            && part.Contains(" calls=" + calls + " "));

    private static void CheckSwitchBoardBranches()
    {
        // A switch board sits on the switch's in-branch track, facing the switch. The route runs
        // into the switch from that in-branch, so the switch's selected branch decides which limit applies.
        var track = new RailTrack { Length = 450 };
        var junction = new Junction { inBranch = new Junction.Branch { track = track }, selectedBranch = 0,
            outBranches = new System.Collections.Generic.List<Junction.Branch> { new Junction.Branch(), new Junction.Branch() } };
        track.outJunction = junction;
        var car = new TrainCar();
        foreach (var bogie in car.Bogies) bogie.track = track;
        RouteMonitorService.Reset();
        OptionalSignalTelemetry.Reset();
        NativeRouteSignIndex.Signs = new[] {
            new NativeRouteSign { SourceId = "board-left", Span = 440, Forward = true, Kind = RouteEventKind.Speed,
                Label = "40 km/h", SpeedLimitKph = 40, BranchIndex = 0 },
            new NativeRouteSign { SourceId = "board-right", Span = 440, Forward = true, Kind = RouteEventKind.Speed,
                Label = "60 km/h", SpeedLimitKph = 60, BranchIndex = 1 },
            new NativeRouteSign { SourceId = "board-plain", Span = 200, Forward = true, Kind = RouteEventKind.Speed,
                Label = "80 km/h", SpeedLimitKph = 80 } };
        var time = 100f;
        for (var frame = 0; frame < 64 && !RouteMonitorService.Current.Events.Any(e => e.Id.StartsWith("board-right:")); frame++)
            Frame(car, time += 0.3f, 10);
        for (var frame = 0; frame < 4; frame++) Frame(car, time += 0.3f, 10);
        var events = RouteMonitorService.Current.Events;
        var left = events.Single(e => e.Id.StartsWith("board-left:"));
        var right = events.Single(e => e.Id.StartsWith("board-right:"));
        var plain = events.Single(e => e.Id.StartsWith("board-plain:"));
        Check(!left.OtherBranch && right.OtherBranch && !plain.OtherBranch,
            "Only the switch board limit for the branch the switch is not set to is marked, after publication");
        Check(right.SpeedLimitKph == 60, "The other-branch limit is retained for the inspector, not discarded");
        RouteMonitorService.Reset();
        NativeRouteSignIndex.Signs = Array.Empty<NativeRouteSign>();
    }

    private static void CheckPublishedSpeedLimits(string stage)
    {
        var events = RouteMonitorService.Current.Events;
        var single = events.Single(e => e.Id.StartsWith("limit-single:"));
        var dual = events.Single(e => e.Id.StartsWith("limit-dual:"));
        var unknown = events.Single(e => e.Id.StartsWith("limit-unknown:"));
        Check(single.SpeedLimitKph == 80 && single.AlternateSpeedLimitKph == null, stage + " retains the numeric single-board limit");
        Check(dual.SpeedLimitKph == 40 && dual.AlternateSpeedLimitKph == 60, stage + " retains both numeric dual-board limits");
        Check(unknown.SpeedLimitKph == null && unknown.AlternateSpeedLimitKph == null, stage + " preserves unreadable boards without invented limits");
        var labels = RouteMapLabels.Arrange(events, 0, 500, 1000, 3, _ => 40);
        Check(labels.Count == 2 && labels.Any(p => p.Event.Id == single.Id) && labels.Any(p => p.Event.Id == dual.Id),
            stage + " reaches the actual numeric map-label path rather than V? markers");
        Check(RouteSpeed.Compare(40, dual.SpeedLimitKph) == RouteSpeedState.WithinLimit
            && RouteSpeed.Compare(45, dual.SpeedLimitKph) == RouteSpeedState.SlightlyOver
            && RouteSpeed.Compare(45.01, dual.SpeedLimitKph) == RouteSpeedState.OverLimit
            && RouteSpeed.Compare(45.01, dual.AlternateSpeedLimitKph) == RouteSpeedState.WithinLimit,
            stage + " supplies green/yellow/red comparisons with independent dual readings");
    }

    private static void CheckHudTimings()
    {
        // Use the real monotonic clock without sleeping; durations are deliberately
        // unspecified, while report boundaries and call counts are deterministic.
        HudTimings.Enabled = false;
        HudTimings.Reset();
        using (HudTimings.Measure(HudTimingStage.RouteUpdate)) { }
        Check(HudTimings.TakeReport(100) == null, "Disabled logging does not record or produce a timing report");

        HudTimings.Enabled = true;
        using (HudTimings.Measure(HudTimingStage.RouteUpdate))
            using (HudTimings.Measure(HudTimingStage.RouteCollectStep)) { }
        using (HudTimings.Measure(HudTimingStage.RouteCollectStep)) { }
        var report = HudTimings.TakeReport(100);
        Check(report != null && report.Contains("inclusive; do not add"), "Nested timing reports explain their inclusive boundaries");
        Check(HasTimingCalls(report, HudTimingStage.RouteUpdate, 1), "One parent call is aggregated independently of nested scopes");
        Check(HasTimingCalls(report, HudTimingStage.RouteCollectStep, 2), "Repeated child calls are aggregated into one stage row");

        using (HudTimings.Measure(HudTimingStage.RouteUpdate)) { }
        Check(HudTimings.TakeReport(104.999) == null, "Reports are throttled throughout the five-second interval");
        report = HudTimings.TakeReport(105);
        Check(HasTimingCalls(report, HudTimingStage.RouteUpdate, 1), "The next report contains calls retained during the throttle interval");
        Check(report != null && !report.Contains(HudTimingStage.RouteCollectStep + " max="), "Already reported calls do not leak into the next aggregate");
        Check(HudTimings.TakeReport(105) == null, "Repeated report requests at the same timestamp remain throttled");
        Check(HudTimings.TakeReport(110) == null, "An empty timing interval produces no log message");

        try
        {
            using (HudTimings.Measure(HudTimingStage.SignBootstrap))
                throw new InvalidOperationException("Expected timing scope failure");
        }
        catch (InvalidOperationException) { }
        Check(HasTimingCalls(HudTimings.TakeReport(115), HudTimingStage.SignBootstrap, 1),
            "A failing native operation is still timed when its scope unwinds");

        using (HudTimings.Measure(HudTimingStage.SignMaintenance)) { }
        HudTimings.Enabled = false;
        Check(HudTimings.TakeReport(116) == null, "Disabling logging discards a pending aggregate");
        HudTimings.Enabled = true;
        using (HudTimings.Measure(HudTimingStage.RouteUpdate)) { }
        report = HudTimings.TakeReport(116);
        Check(HasTimingCalls(report, HudTimingStage.RouteUpdate, 1), "Re-enabled logging starts a fresh reporting interval");
        Check(report != null && !report.Contains(HudTimingStage.SignMaintenance + " max="), "Disabled-period cleanup retires previous samples");

        var disabledScope = HudTimings.Measure(HudTimingStage.SignProjection);
        HudTimings.Enabled = false;
        disabledScope.Dispose();
        HudTimings.Enabled = true;
        Check(HudTimings.TakeReport(122) == null, "An in-flight scope cannot record after logging was disabled");

        var interruptedScope = HudTimings.Measure(HudTimingStage.SignProjection);
        HudTimings.Enabled = false;
        HudTimings.Enabled = true;
        interruptedScope.Dispose();
        Check(HudTimings.TakeReport(128) == null, "An off/on transition cannot resurrect an earlier in-flight scope");

        var previousWorldScope = HudTimings.Measure(HudTimingStage.SignProjection);
        HudTimings.Reset();
        previousWorldScope.Dispose();
        Check(HudTimings.TakeReport(129) == null, "Reset invalidates scopes from the previous world");
        using (HudTimings.Measure(HudTimingStage.RouteUpdate)) { }
        report = HudTimings.TakeReport(134);
        Check(HasTimingCalls(report, HudTimingStage.RouteUpdate, 1)
            && report != null && !report.Contains(HudTimingStage.SignProjection + " max="),
            "The new world report contains only new measurements");

        HudTimings.Reset();
        using (HudTimings.Measure(HudTimingStage.RouteUpdate)) { }
        Check(HudTimings.TakeReport(double.NaN) == null, "NaN timestamps cannot publish timing reports");
        Check(HudTimings.TakeReport(double.PositiveInfinity) == null, "Positive infinity cannot advance the report deadline");
        Check(HudTimings.TakeReport(double.NegativeInfinity) == null, "Negative infinity cannot advance the report deadline");
        Check(HasTimingCalls(HudTimings.TakeReport(0), HudTimingStage.RouteUpdate, 1), "Invalid timestamps preserve pending measurements for the next valid boundary");
        using (HudTimings.Measure(HudTimingStage.RouteUpdate)) { }
        Check(HasTimingCalls(HudTimings.TakeReport(-1), HudTimingStage.RouteUpdate, 1), "A clock rewind starts a new interval instead of suppressing reports indefinitely");
        HudTimings.Enabled = false;
        HudTimings.Reset();
    }

    private static void CheckTopologyInvalidation()
    {
        var oldBranch = new RailTrack { name = "Old branch" };
        var newBranch = new RailTrack { name = "New branch" };
        var start = new RailTrack { name = "Approach", Length = 200, Next = oldBranch };
        var car = new TrainCar();
        foreach (var bogie in car.Bogies) bogie.track = start;
        for (var i = 0; i < 4; i++) Frame(car, 30 + i * 0.3f, 10);
        Check(RouteMonitorService.Current.Events.Any(e => e.Label == "Old branch"), "Initial native selected branch is captured");
        var resets = OptionalSignalTelemetry.ResetCount;
        start.Next = newBranch;
        Frame(car, 31.3f, 10);
        Check(!RouteMonitorService.Current.Events.Any(e => e.Label == "Old branch"), "Changed topology retires the old route even while its anchor still matches");
        Check(!RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Changed topology cannot borrow old signal facts");
        Check(OptionalSignalTelemetry.ResetCount > resets, "A genuine path change resets optional observations");
        for (var i = 0; i < 4; i++) Frame(car, 31.6f + i * 0.3f, 10);
        Check(RouteMonitorService.Current.Events.Any(e => e.Label == "New branch"), "Replacement route follows the newly selected native branch");

        // Change the native edge after the incremental walk has already read it, from
        // inside the native sign boundary. A completed stale capture must be rejected.
        NativeRouteSignIndex.OnEnsureTrack = track =>
        {
            if (track != start) return;
            start.Next = oldBranch;
            NativeRouteSignIndex.OnEnsureTrack = null;
        };
        resets = OptionalSignalTelemetry.ResetCount;
        Frame(car, 34, 10);
        Check(!RouteMonitorService.Current.Events.Any(e => e.Label == "New branch"), "Topology change during collection rejects the completed obsolete capture");
        Check(!RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Rejected capture cannot keep previous route signals visible");
        Check(OptionalSignalTelemetry.ResetCount > resets, "Topology change during collection resets optional observations");
        for (var i = 0; i < 5; i++) Frame(car, 34.3f + i * 0.3f, 10);
        Check(RouteMonitorService.Current.Events.Any(e => e.Label == "Old branch"), "Rejected capture retries the actual new path");

        var previousRevision = RouteMonitorService.Current.Revision;
        NativeRouteSignIndex.OnEnsureTrack = track =>
        {
            NativeRouteSignIndex.OnEnsureTrack = null;
            track.Regenerate();
        };
        Frame(car, 37, 10);
        Check(RouteMonitorService.Current.Revision == previousRevision, "Geometry regenerated during collection cannot publish a mixed new capture");
        Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Soft geometry refresh retains a usable previous same-route sample");
        for (var i = 0; i < 5; i++) Frame(car, 37.3f + i * 0.3f, 10);
        Check(RouteMonitorService.Current.Revision > previousRevision, "Geometry invalidation retries and publishes a fresh capture");
        RouteMonitorService.Reset();
    }

    private static void CheckAnchorJitter(bool forward)
    {
        var track = new RailTrack { Length = 220 };
        var car = new TrainCar { Speed = 0 };
        foreach (var bogie in car.Bogies) bogie.track = track;
        car.SimController.controlsOverrider.Reverser.Value = forward ? 1 : 0;
        OptionalSignalTelemetry.Reset();
        const double origin = 110;
        var direction = forward ? 1 : -1;
        for (var i = 0; i < 8; i++) Frame(car, 40 + i * 0.1f, origin);
        Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Stationary route has a signal sample");
        var resets = OptionalSignalTelemetry.ResetCount;
        Frame(car, 41, origin + 0.09 * direction);
        Frame(car, 41.3f, origin - 0.14 * direction);
        Check(OptionalSignalTelemetry.ResetCount == resets, "A small retreat on the capture's initial directed track keeps the route and signal sample");
        Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "A small retreat keeps signal rows visible");
        Check(!RouteMonitorService.Current.IsCollecting && RouteMonitorService.Current.SignalCoverage.Contains("partial"),
            "A completed partial signal sample reports the coverage gap without showing a refresh in progress");

        for (var i = 0; i < 12; i++)
        {
            var nudge = i % 2 == 0 ? 0.08 : -0.08;
            Frame(car, 41.6f + i * 0.3f, origin + nudge * direction);
            Check(RouteMonitorService.Current.Events.Any(e => e.Kind == RouteEventKind.Signal), "Repeated nudges through a scheduled refresh keep signals visible");
        }
        Check(OptionalSignalTelemetry.ResetCount == resets, "A scheduled refresh with small movements does not trigger a hard invalidation");
        Frame(car, 46, origin - 1 * direction);
        Check(OptionalSignalTelemetry.ResetCount > resets, "A larger retreat behind the capture origin forces a new route capture");
        RouteMonitorService.Reset();
    }
}
