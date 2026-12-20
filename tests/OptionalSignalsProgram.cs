using System;
using System.Collections.Generic;
using System.Linq;
using DV.Utils;
using DvMod.HeadsUpDisplay;
using Signals.Game;
using UnityEngine;
using UnityModManagerNet;
using HudMain = DvMod.HeadsUpDisplay.Main;

internal static class OptionalSignalsProgram
{
    private static int checks;
    private static float time = 1;
    private static readonly TrainCar car = new TrainCar();
    private static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); checks++; }
    private static RouteInterval<RailTrack>[] Route(RailTrack track) => new[] { new RouteInterval<RailTrack>(track, true, 0, 1000, 0, 1000) };
    private static void Frame(IReadOnlyList<RouteInterval<RailTrack>> route, long revision, TrainCar? selected = null)
    { Time.realtimeSinceStartup = time += 0.1f; OptionalSignalTelemetry.Update(selected ?? car, route, revision); }
    private static void Complete(IReadOnlyList<RouteInterval<RailTrack>> route, long revision)
    {
        for (var i = 0; i < 100; i++)
        {
            Frame(route, revision);
            if (!OptionalSignalTelemetry.IsReading) return;
        }
        throw new Exception("Optional read did not complete within 100 test frames");
    }
    private static Signal Signal(string id) => new Signal { Id = id, Name = id };
    private static Controller Controller(RailTrack? track, string id, double span = 250, double direction = 1)
        => new Controller { Id = id, PlacementInfo = new Placement { Track = track, Span = span, Direction = (TrackDirection)direction }, AllSignals = new[] { Signal(id) } };
    private static void Prepare()
    {
        OptionalSignalTelemetry.Reset();
        UnityModManager.Mods.Clear();
        SingletonBehaviour<SignalManager>.SetExisting(null);
        AITraffic.Core.TrafficManager.SetExisting(null);
        AITraffic.Navigation.RailGraph.SetExisting(null);
        AITraffic.Navigation.SignalRegistry.FailEnrichment = false;
        Signals.Game.MultiplayerIntegration.Running = false;
        HudMain.enabled = HudMain.settings.trackInfoSettings.enabled = true;
    }
    private static void Activate(SignalManager? manager, bool traffic = false)
    {
        UnityModManager.Mods["DVSignals"] = new UnityModManager.ModEntry();
        if (traffic) UnityModManager.Mods["AITraffic"] = new UnityModManager.ModEntry();
        SingletonBehaviour<SignalManager>.SetExisting(manager);
    }
    private static void Main()
    {
        AbsentSources();
        RetentionAndCoverage();
        NativeYellowAspects();
        UnplacedControllerKinds();
        SourceLifetimeAndCancellation();
        TrafficEnrichment();
        PlayerReservations();
        MeasureRefresh();
        Prepare();
        var track = new RailTrack();
        var fallback = new { Exists = true, PlacementInfo = new { Track = track, Span = 100d, Direction = 1 },
            AllSignals = new[] { Signal("fallback") } };
        Activate(new SignalManager { AllControllers = new[] { fallback } });
        Complete(Route(track), 101);
        Check(OptionalSignalTelemetry.UpcomingSignals.Single().Name == "fallback",
            "Non-struct placements use the reflection fallback");
        OptionalSignalTelemetry.Reset();
        Check(SingletonBehaviour<SignalManager>.InstanceGetterCalls == 0, "Adapter never invokes auto-creating signal singleton getter");
        Console.WriteLine(checks + " actual optional-signal adapter checks passed (reflection/native boundary doubles; not game acceptance).");
    }

    private static void MeasureRefresh()
    {
        Prepare();
        var tracks = Enumerable.Range(0, 64).Select(_ => new RailTrack()).ToArray();
        var intervals = tracks.Select((track, i) => new RouteInterval<RailTrack>(track, true, 0, 150, i * 150, (i + 1) * 150)).ToArray();
        var outside = new RailTrack();
        var controllers = Enumerable.Range(0, 2048).Select(i => Controller(i < 64 ? tracks[i] : outside, "test" + i, 50)).ToList();
        Activate(new SignalManager { AllControllers = controllers });
        for (var i = 0; i < 4; i++) { time += 1; Complete(intervals, 100); }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 8; i++) { time += 1; Complete(intervals, 100); }
        var bytes = (GC.GetAllocatedBytesForCurrentThread() - before) / 8;
        Console.WriteLine($"Warm signal pass, 2048 controllers, 64 on route: {bytes} bytes per refresh");
        Check(bytes < 100000, "Warm controller scans must avoid per-controller placement boxing and recreated collections");
        var retained = OptionalSignalTelemetry.UpcomingSignals;
        Check(retained.Count == 64 && OptionalSignalTelemetry.IsComplete, "Full pass includes all on-route controllers");
        controllers[0].Exists = false;
        controllers[64].PlacementInfo = new Placement { Track = tracks[0], Span = 80, Direction = 0 };
        tracks[0].Occupied = true;
        time += 1;
        Complete(intervals, 100);
        Check(retained[0].Name == "test0" && OptionalSignalTelemetry.UpcomingSignals[0].Name == "test64"
            && !OptionalSignalTelemetry.UpcomingSignals[0].FacingTravel && OptionalSignalTelemetry.UpcomingSignals[0].span == 80
            && OptionalSignalTelemetry.GetTrackReservation(tracks[0]) == "Occupied", "Live placement, existence and occupancy change without a route revision");
    }

    private static void AbsentSources()
    {
        Prepare();
        var route = Route(new RailTrack());
        var constructed = SignalManager.Constructions;
        Complete(route, 1);
        Check(!OptionalSignalTelemetry.IsAvailable, "Absent DVSignals stays optional");
        Check(OptionalSignalTelemetry.UpcomingSignals.Count == 0, "Absent source emits no invented signal facts");
        Check(SignalManager.Constructions == constructed, "Absent source creates no manager");
        Activate(null);
        Complete(route, 1);
        Check(OptionalSignalTelemetry.ActiveSignalSource == null, "Active assembly without existing instance has no source identity");
        Check(OptionalSignalTelemetry.Diagnostics.Any(p => p.Contains("manager unavailable")), "Missing existing manager is explicit partial coverage");
        Check(!OptionalSignalTelemetry.IsComplete && !OptionalSignalTelemetry.IsReading, "Unavailable manager finishes with partial status");
        Check(SignalManager.Constructions == constructed, "Existing-instance lookup never creates missing manager");
    }

    private static void NativeYellowAspects()
    {
        Prepare();
        var track = new RailTrack();
        var yellow = new Lamp { Colour = new Color { r = 1, g = 0.8f } };
        var expectStop = Signal("distant");
        expectStop.CurrentAspect.Id = "NEXT_STOP";
        expectStop.CurrentAspect.Definition.OnLights = new[] { yellow };
        var restricted = Signal("restricted");
        restricted.CurrentAspect.Id = "RESTRICTED";
        restricted.CurrentAspect.Definition.OnLights = new[] { new Lamp(), yellow };
        var flashing = Signal("flashing");
        flashing.CurrentAspect.Id = "Custom steady and flashing";
        flashing.CurrentAspect.Definition.BlinkingLights = new[] { yellow };
        var stop = Signal("stop");
        stop.CurrentAspect.Id = "STOP_DETECTED";
        stop.CurrentAspect.DisallowPassing = true;
        stop.CurrentAspect.Definition.OnLights = new[] { yellow };
        var clear = Signal("clear");
        clear.CurrentAspect.Id = "CLEAR";
        var controller = Controller(track, "aspects");
        controller.AllSignals = new[] { expectStop, restricted, flashing, stop, clear };
        Activate(new SignalManager { AllControllers = new[] { controller } }, true);
        var route = Route(track);
        Complete(route, 35);
        var facts = OptionalSignalTelemetry.UpcomingSignals.ToDictionary(signal => signal.SourceId);
        Check(facts["dvsignals:signal:distant"].ColorHex == "#FFD700"
            && facts["dvsignals:signal:distant"].Aspect == "Expect stop",
            "The native yellow distant aspect overrides AI Traffic's red stop text and colour");
        Check(facts["dvsignals:signal:restricted"].ColorHex == "#FFD700", "A yellow lamp after a green lamp still shows a yellow aspect");
        Check(facts["dvsignals:signal:flashing"].ColorHex == "#FFD700", "A configured blinking yellow lamp shows consistently as yellow");
        Check(facts["dvsignals:signal:stop"].ColorHex == "#FF4444", "A native stop with an auxiliary yellow lamp remains red");
        Check(facts["dvsignals:signal:clear"].ColorHex == "#123456", "A clear aspect keeps the existing optional colour path");

        UnityModManager.Mods["AITraffic"].Active = false;
        Complete(route, 36);
        facts = OptionalSignalTelemetry.UpcomingSignals.ToDictionary(signal => signal.SourceId);
        Check(facts["dvsignals:signal:distant"].ColorHex == "#FFD700" && facts["dvsignals:signal:clear"].ColorHex == "#00FF00",
            "Yellow and green native lamp colours also work without AI Traffic");
    }

    private static void RetentionAndCoverage()
    {
        Prepare();
        var track = new RailTrack { name = "Route", Occupied = true };
        var outside = new RailTrack { name = "Other track" };
        var main = Signal("main");
        var distant = Signal("distant");
        main.DistantSignal = distant;
        distant.DistantSignal = main; // A corrupt cycle must terminate without losing either head.
        main.Block = new Block { AllTracks = new[] { track } };
        var controller = Controller(track, "main", 250);
        controller.AllSignals = new[] { main, main };
        controller.CameraDistanceSqr = 3000000;
        var opposing = Controller(track, "opposing", 500, 0);
        var horizon = Controller(track, "horizon", 1000);
        var manager = new SignalManager { AllControllers = new[] { controller, controller, opposing, horizon, Controller(outside, "outside"), Controller(track, "beyond", 1001) } };
        Activate(manager);
        var route = Route(track);
        Complete(route, 10);
        var facts = OptionalSignalTelemetry.UpcomingSignals;
        Check(facts.Count == 4, "Every distinct main/distant/opposing/horizon head retained without duplicate controller entries");
        Check(facts.Any(s => s.SourceId == "dvsignals:signal:distant"), "Embedded distant head is discovered outside AllSignals list");
        Check(facts.Any(s => s.Name == "opposing" && !s.FacingTravel), "Opposing head remains an observation with facing metadata");
        Check(facts.Any(s => s.Name == "horizon" && s.span == 1000), "Exact configured horizon is inclusive");
        Check(!facts.Any(s => s.Name == "outside" || s.Name == "beyond"), "Exact native association excludes other tracks and beyond horizon");
        Check(facts.First().Freshness.Contains("Distant aspect may be stale"), "Distant observed aspects state unverified freshness");
        Check(facts.Single(s => s.Name == "main").Reservation == "Occupied", "Signal block occupancy comes from native track observation");
        Check(OptionalSignalTelemetry.GetTrackReservation(track) == "Occupied", "Per-track reservation facts publish with pass");
        Check(OptionalSignalTelemetry.IsComplete && !OptionalSignalTelemetry.IsReading, "Complete native catalogue publishes atomically");
        Check(ReferenceEquals(OptionalSignalTelemetry.ActiveSignalSource, manager), "Source identity is actual existing native manager");
        Check(facts.All(s => s.ColorHex == "#00FF00"), "No AI Traffic still supports observed native lamp colour");
        var reverseRoute = new[] { new RouteInterval<RailTrack>(track, false, 1000, 0, 0, 1000) };
        Complete(reverseRoute, 11);
        facts = OptionalSignalTelemetry.UpcomingSignals;
        Check(facts.Single(s => s.Name == "opposing").FacingTravel, "Native opposing direction becomes facing for reverse route");
        Check(facts.Single(s => s.Name == "main").span == 750 && !facts.Single(s => s.Name == "main").FacingTravel,
            "Reverse route projects exact span and flips facing metadata");
        manager.AllControllers = new[] { controller, Controller(null, "unassociated"), Controller(track, "invalid direction", 50, 3) };
        Complete(route, 12);
        Check(OptionalSignalTelemetry.UpcomingSignals.Count == 2, "Partial catalogue preserves all successfully observed heads");
        Check(!OptionalSignalTelemetry.IsComplete && !OptionalSignalTelemetry.IsReading, "Completed partial pass is not confused with active continuation");
        Check(OptionalSignalTelemetry.Diagnostics.Any(p => p.Contains("lack an exact native track placement")), "Unassociated controllers state uncertain coverage");
        Check(OptionalSignalTelemetry.Diagnostics.Any(p => p.Contains("Invalid placement")), "Invalid native direction is diagnosed instead of guessed");
        manager.AllControllers = Enumerable.Range(0, 80).Select(i => Controller(track, "head:" + i, i * 10)).ToArray();
        Complete(route, 13);
        Check(OptionalSignalTelemetry.UpcomingSignals.Count == 80 && OptionalSignalTelemetry.IsComplete,
            "More than 64 associated signals are retained through the actual adapter");
        OptionalSignalTelemetry.Reset();
        Check(OptionalSignalTelemetry.UpcomingSignals.Count == 0 && OptionalSignalTelemetry.GetTrackReservation(track) == "", "Reset retires signal and transferred reservation collections");
    }

    private static void UnplacedControllerKinds()
    {
        Prepare();
        var track = new RailTrack();
        var manager = new SignalManager
        {
            AllControllers = new object[]
            {
                Controller(track, "retained mainline"),
                new Signals.Game.Controllers.BufferStopSignalController { Id = "buffer 1" },
                new Signals.Game.Controllers.BufferStopSignalController { Id = "buffer 2" },
                Controller(null, "unknown placement"),
                new OtherOptionalMod.BufferStopSignalController { Id = "same short name" }
            }
        };
        Activate(manager);
        Complete(Route(track), 14);
        var diagnostic = OptionalSignalTelemetry.Diagnostics.Single();
        Check(diagnostic.StartsWith("4 observed signal controllers lack an exact native track placement"),
            "All unplaced kinds remain counted in the coverage limitation");
        Check(diagnostic.Contains("terminal buffer lamps [Signals.Game.Controllers.BufferStopSignalController]: 2"),
            "Exact installed controller type identifies terminal buffer lamps without calling them mainline signals");
        Check(diagnostic.Contains("Signals.Game.Controller: 1") && diagnostic.Contains("OtherOptionalMod.BufferStopSignalController: 1"),
            "Unknown types report actual full names and counts; matching short names cannot claim buffer-lamp semantics");
        Check(!OptionalSignalTelemetry.IsComplete && diagnostic.Contains("not assigned to route (coverage uncertain)"),
            "Classifying terminal lamps does not hide uncertain route membership or claim complete coverage");
        Check(OptionalSignalTelemetry.UpcomingSignals.Count == 1 && OptionalSignalTelemetry.UpcomingSignals[0].Name == "retained mainline",
            "Unplaced controller classification preserves every correctly placed mainline observation");
        manager.AllControllers = new SlowControllers(Controller(track, "updated sample"));
        time += 1;
        Frame(Route(track), 14);
        Check(OptionalSignalTelemetry.IsReading && OptionalSignalTelemetry.Status.Contains("coverage partial")
            && OptionalSignalTelemetry.Diagnostics.Count > 0,
            "An ongoing same-source refresh retains the last completed sample's partial coverage status");
        Complete(Route(track), 14);
        Check(OptionalSignalTelemetry.Diagnostics.Count == 0 && !OptionalSignalTelemetry.Status.Contains("partial"),
            "A newly completed complete sample clears the previous partial coverage status");
    }

    private static void SourceLifetimeAndCancellation()
    {
        Prepare();
        var track = new RailTrack();
        var route = Route(track);
        var slow = new SlowControllers(Controller(track, "old manager"));
        var oldManager = new SignalManager { AllControllers = slow };
        Activate(oldManager);
        Frame(route, 20);
        Check(OptionalSignalTelemetry.IsReading, "Native-boundary delay creates a real multi-Update adapter continuation");
        var replacement = new SignalManager { AllControllers = new[] { Controller(track, "new manager") } };
        SingletonBehaviour<SignalManager>.SetExisting(replacement);
        Complete(route, 20);
        Check(slow.Disposed, "Manager replacement disposes old active native enumeration");
        Check(ReferenceEquals(OptionalSignalTelemetry.ActiveSignalSource, replacement), "Same assembly manager replacement changes actual source identity");
        Check(OptionalSignalTelemetry.UpcomingSignals.Count == 1 && OptionalSignalTelemetry.UpcomingSignals[0].Name == "new manager",
            "Replacement source cannot publish old manager observations");
        track.Occupied = true;
        var refreshSlow = new SlowControllers(Controller(track, "updated same source"));
        replacement.AllControllers = refreshSlow;
        time += 1; // Make the normal half-second sample interval due.
        Frame(route, 20);
        Check(OptionalSignalTelemetry.GetTrackReservation(track) == "", "Pending pass does not publish occupancy early");
        Check(OptionalSignalTelemetry.IsReading && OptionalSignalTelemetry.UpcomingSignals.Count == 1
            && OptionalSignalTelemetry.UpcomingSignals[0].Name == "new manager",
            "Same-source periodic continuation retains its last completed sample until publication");
        Complete(route, 20);
        Check(OptionalSignalTelemetry.GetTrackReservation(track) == "Occupied", "New occupancy is visible on pass completion");
        Check(refreshSlow.Disposed && OptionalSignalTelemetry.UpcomingSignals.Count == 1
            && OptionalSignalTelemetry.UpcomingSignals[0].Name == "updated same source",
            "Same-source periodic replacement publishes and disposes completed enumeration atomically");
        replacement.Destroyed = true;
        Complete(route, 20);
        Check(OptionalSignalTelemetry.ActiveSignalSource == null && OptionalSignalTelemetry.UpcomingSignals.Count == 0,
            "Unity destroyed existing manager retires source and facts");
        Check(OptionalSignalTelemetry.Diagnostics.Any(p => p.Contains("manager unavailable")), "Destroyed manager reports missing native source");

        var otherTrack = new RailTrack();
        var revisionSlow = new SlowControllers(Controller(track, "old route"));
        replacement = new SignalManager { AllControllers = revisionSlow };
        SingletonBehaviour<SignalManager>.SetExisting(replacement);
        Frame(route, 21);
        Check(OptionalSignalTelemetry.IsReading, "Revision test starts a real active pass");
        replacement.AllControllers = new[] { Controller(otherTrack, "new route") };
        Complete(Route(otherTrack), 22);
        Check(revisionSlow.Disposed, "Route revision change disposes old active enumeration");
        Check(OptionalSignalTelemetry.UpcomingSignals.Count == 1 && OptionalSignalTelemetry.UpcomingSignals[0].Name == "new route",
            "Changed interval revision publishes only newly associated facts");
        UnityModManager.Mods["DVSignals"].Active = false;
        Complete(Route(otherTrack), 22);
        Check(!OptionalSignalTelemetry.IsAvailable && OptionalSignalTelemetry.UpcomingSignals.Count == 0,
            "Disabled optional mod retires bound source and observations");
    }

    private static void PlayerReservations()
    {
        Prepare();
        var track = new RailTrack { Reserved = true, ReservationToken = false };
        var head = Signal("player signal");
        head.Block = new Block { AllTracks = new[] { track } };
        var controller = Controller(track, "player controller");
        controller.AllSignals = new[] { head };
        Activate(new SignalManager { AllControllers = new[] { controller } });
        var route = Route(track);
        Complete(route, 40);
        Check(OptionalSignalTelemetry.GetTrackReservation(track) == "Reserved by you",
            "Without AI Traffic, a single-player DVSignals reservation is the player's own");
        Check(OptionalSignalTelemetry.UpcomingSignals[0].Reservation == "Reserved by you",
            "The signal row states the player's own block reservation as you");
        track.Occupied = true;
        Complete(route, 41);
        Check(OptionalSignalTelemetry.UpcomingSignals[0].Reservation == "Occupied · Reserved by you",
            "Occupancy and ownership read as one short line");
        track.Occupied = false;
        Signals.Game.MultiplayerIntegration.Running = true;
        Complete(route, 42);
        Check(OptionalSignalTelemetry.GetTrackReservation(track) == "Reserved by player",
            "During a multiplayer session a non-AI reservation is some player's, not asserted as yours");
        Signals.Game.MultiplayerIntegration.Running = false;
        Activate(new SignalManager { AllControllers = new[] { controller } }, traffic: true);
        AITraffic.Core.TrafficManager.SetExisting(new AITraffic.Core.TrafficManager());
        Complete(route, 43);
        Check(OptionalSignalTelemetry.GetTrackReservation(track) == "Reserved by you",
            "A reservation AI Traffic does not hold stays the player's with AI Traffic active");
        Check(OptionalSignalTelemetry.ClassifySignalReservation(true, false, true, () => true, false) == "",
            "Active AI Traffic without its ownership check leaves the owner unnamed");
        Check(OptionalSignalTelemetry.ClassifySignalReservation(false, false, false, () => true, null) == "",
            "Without DVSignals' multiplayer flag the owner stays unnamed");
        var aiCalls = 0;
        Check(OptionalSignalTelemetry.ClassifySignalReservation(true, true, false, () => { aiCalls++; return true; }, false) == "you" && aiCalls == 0,
            "The AI check that reaches an auto-creating singleton is not called without an existing manager");
        Check(OptionalSignalTelemetry.ReservationText(false, new[] { "you", "AI", "you" }) == "Reserved by you · AI reserved"
            && OptionalSignalTelemetry.ReservationText(true, Array.Empty<string>()) == "Occupied"
            && OptionalSignalTelemetry.ReservationText(false, new[] { "" }) == "Reserved",
            "Reservation text is short, de-duplicated and never invents an owner");
    }

    private static void TrafficEnrichment()
    {
        Prepare();
        var track = new RailTrack { Reserved = true, ReservationToken = true };
        var head = Signal("native name");
        head.Block = new Block { AllTracks = new[] { track } };
        var controller = Controller(track, "controller");
        controller.AllSignals = new[] { head };
        var manager = new SignalManager { AllControllers = new[] { controller } };
        Activate(manager, true);
        var getters = AITraffic.Core.TrafficManager.InstanceGetterCalls;
        var helpers = AITraffic.Navigation.SignalRegistry.ReservationHelperCalls;
        var route = Route(track);
        Complete(route, 30);
        Check(OptionalSignalTelemetry.UpcomingSignals[0].Name == "Enriched native name", "Active AI Traffic enriches names without owning discovery");
        Check(OptionalSignalTelemetry.UpcomingSignals[0].Aspect == "Enriched aspect", "Active AI Traffic enriches observed aspect labels");
        Check(OptionalSignalTelemetry.GetTrackReservation(track) == "Reserved by you",
            "With no existing traffic manager there is no AI holder, so a single-player DVSignals reservation is the player's");
        Check(AITraffic.Core.TrafficManager.InstanceGetterCalls == getters && AITraffic.Navigation.SignalRegistry.ReservationHelperCalls == helpers,
            "Reservation helper that auto-creates TrafficManager is skipped when no existing instance exists");
        AITraffic.Core.TrafficManager.SetExisting(new AITraffic.Core.TrafficManager());
        Complete(route, 30);
        Check(OptionalSignalTelemetry.GetTrackReservation(track) == "AI reserved", "Existing traffic manager permits positively identified AI reservation");
        var sourceIdentity = OptionalSignalTelemetry.ActiveTrafficSource;
        var graph = new AITraffic.Navigation.RailGraph();
        graph.Owners[track] = new object();
        AITraffic.Navigation.RailGraph.SetExisting(graph);
        Complete(route, 30);
        Check(!ReferenceEquals(sourceIdentity, OptionalSignalTelemetry.ActiveTrafficSource), "Replacing graph reservation source changes traffic source identity");
        Check(OptionalSignalTelemetry.GetTrackReservation(track) == "Reserved", "Unknown graph owner stays unnamed");
        graph.Owners[track] = new AITraffic.Driver.AIEngineer();
        Complete(route, 31);
        Check(OptionalSignalTelemetry.GetTrackReservation(track) == "AI reserved", "Native graph AIEngineer holder is positive AI ownership");
        AITraffic.Navigation.SignalRegistry.FailEnrichment = true;
        Complete(route, 32);
        Check(OptionalSignalTelemetry.UpcomingSignals.Count == 1 && OptionalSignalTelemetry.UpcomingSignals[0].Name == "native name",
            "Optional enrichment failure retains discovered native head and native name");
        Check(OptionalSignalTelemetry.UpcomingSignals[0].Aspect == "Green", "Optional aspect-label failure falls back to observed native aspect");
        UnityModManager.Mods["AITraffic"].Active = false;
        Complete(route, 32);
        Check(OptionalSignalTelemetry.UpcomingSignals.Count == 1 && OptionalSignalTelemetry.UpcomingSignals[0].Name == "native name",
            "Disabling AI Traffic keeps native DVSignals discovery working");
        Check(OptionalSignalTelemetry.ActiveTrafficSource == null, "Disabled traffic source loses traffic identity");
    }
}
