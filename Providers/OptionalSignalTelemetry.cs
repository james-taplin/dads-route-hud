using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityModManagerNet;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>
    /// Optional facts projected onto the collector's exact intervals, outside OnGUI.
    /// AI Traffic enriches observations; its short-range discovery is never used.
    /// </summary>
    public static class OptionalSignalTelemetry
    {
        private const int CorruptEnumerationWatchdog = 1000000;
        private static readonly Dictionary<Type, Dictionary<string, MemberInfo?>> members = new Dictionary<Type, Dictionary<string, MemberInfo?>>();
        private static IReadOnlyList<SignalTrackEvent> readings = Array.Empty<SignalTrackEvent>();
        private static Dictionary<RailTrack, string> reservations = new Dictionary<RailTrack, string>();
        private static IReadOnlyList<string> diagnostics = Array.Empty<string>();
        private static Assembly? signalsAssembly, trafficAssembly;
        private static Type? managerType;
        private static MethodInfo? isTrackReserved, isTrackOccupied, aiAspectName, aiAspectColor, aiSignalName, aiSignalReservation, graphHolder;
        private static PropertyInfo? multiplayerRunning;
        private static object? occupancyMode;
        private static FieldInfo? trafficInstance, graphInstance, signalManagerInstance;
        private static TrainCar? snapshotCar;
        private static long snapshotRevision = long.MinValue;
        private static float nextRead;
        private static IEnumerator<int>? work;
        private static readonly ReadPass scratch = new ReadPass();
        private static ReadPass? pass;
        private static bool reportedFailure;
        private static readonly HashSet<string> loggedProblems = new HashSet<string>();
        private static readonly Stopwatch frameTimer = new Stopwatch();
        private static UnityEngine.Object? signalSource, trafficManagerSource;
        private static object? trafficGraphSource, trafficSourceIdentity;

        public static IReadOnlyList<SignalTrackEvent> UpcomingSignals => readings;
        public static IReadOnlyList<string> Diagnostics => diagnostics;
        public static bool IsComplete { get; private set; }
        public static bool IsReading => work != null;
        // Assemblies survive scene reloads. Holds must identify the actual existing sources,
        // otherwise a new scene's manager could borrow the previous scene's observations.
        internal static object? ActiveSignalSource => signalSource;
        internal static object? ActiveTrafficSource => trafficSourceIdentity;
        public static bool IsAvailable => managerType != null;
        internal static long SampleVersion { get; private set; }
        public static float SampledAt { get; private set; }
        public static string Status { get; private set; } = "Signals unavailable";
        public static string GetTrackReservation(RailTrack track)
            => track != null && reservations.TryGetValue(track, out var value) ? value : string.Empty;

        public static void Reset()
        {
            Cancel();
            SampleVersion++;
            readings = Array.Empty<SignalTrackEvent>();
            reservations.Clear();
            diagnostics = Array.Empty<string>();
            ClearBindings();
            signalsAssembly = trafficAssembly = null;
            nextRead = SampledAt = 0;
            snapshotCar = null;
            snapshotRevision = long.MinValue;
            reportedFailure = IsComplete = false;
            loggedProblems.Clear();
            Status = "Signals unavailable";
        }

        // Revision changes whenever the route intervals, direction or selected path change.
        public static void Update(TrainCar? car, IReadOnlyList<RouteInterval<RailTrack>> intervals, long routeRevision)
        {
            if (!Main.enabled || !Main.settings.trackInfoSettings.enabled || car == null) { Reset(); return; }
            if (work == null && Time.realtimeSinceStartup < nextRead
                && Status.StartsWith("Optional contract unavailable:", StringComparison.Ordinal)) return;
            bool changed;
            try { changed = Bind(); }
            catch (Exception exception)
            {
                Cancel();
                SampleVersion++;
                readings = Array.Empty<SignalTrackEvent>();
                reservations.Clear();
                SampledAt = 0;
                IsComplete = false;
                diagnostics = new[] { "Optional contract unavailable: " + exception.GetBaseException().Message };
                Status = diagnostics[0];
                ClearBindings();
                signalsAssembly = trafficAssembly = null;
                nextRead = Time.realtimeSinceStartup + 0.5f;
                return;
            }
            if (changed || car != snapshotCar || routeRevision != snapshotRevision)
            {
                Cancel();
                SampleVersion++;
                readings = Array.Empty<SignalTrackEvent>();
                reservations.Clear();
                diagnostics = Array.Empty<string>();
                IsComplete = false;
                SampledAt = 0;
                nextRead = 0;
                snapshotCar = car;
                snapshotRevision = routeRevision;
            }
            if (work == null)
            {
                if (Time.realtimeSinceStartup < nextRead) return;
                pass = scratch;
                work = Collect(intervals, pass).GetEnumerator();
                Status = managerType == null ? "DVSignals not active; optional facts unavailable"
                    : SampledAt > 0 ? "Refreshing optional signals; previous sample retained"
                        + (diagnostics.Count > 0 ? "; coverage partial" : "")
                    : "Reading optional signals; observations partial";
            }
            frameTimer.Restart();
            try
            {
                do
                {
                    if (!work.MoveNext())
                    {
                        Publish(pass!);
                        Cancel();
                        nextRead = Time.realtimeSinceStartup + 0.5f;
                        return;
                    }
                    if (++pass!.Steps >= CorruptEnumerationWatchdog)
                        throw new InvalidOperationException("Optional enumeration watchdog reached");
                } while (frameTimer.Elapsed.TotalMilliseconds < 2);
            }
            catch (Exception exception)
            {
                pass!.Problems.Add("Optional data partial: " + exception.GetBaseException().Message);
                Publish(pass);
                Cancel();
                nextRead = Time.realtimeSinceStartup + 0.5f;
                if (!reportedFailure)
                {
                    Main.mod?.Logger.Warning("Optional route telemetry partial: " + exception.GetBaseException().Message);
                    reportedFailure = true;
                }
            }
        }

        private static void Cancel()
        {
            work?.Dispose();
            work = null;
            pass?.Clear();
            pass = null;
        }
        private static void Publish(ReadPass result)
        {
            result.Signals.Sort((a, b) => a.span.CompareTo(b.span));
            SampleVersion++;
            readings = result.Signals.ToArray();
            // Only the retired dictionary can be cleared. Readers see the last complete pass.
            var retired = reservations;
            reservations = result.Reservations;
            result.Reservations = retired;
            diagnostics = result.Problems.ToArray();
            if (Main.settings.enableLogging)
                foreach (var problem in diagnostics)
                    if (loggedProblems.Add(problem)) Main.mod?.Logger.Log("Optional signal diagnostic: " + problem);
            IsComplete = result.Problems.Count == 0;
            SampledAt = Time.realtimeSinceStartup;
            Status = managerType == null ? "DVSignals not active; optional facts unavailable"
                : result.Problems.Count > 0 ? "Optional signals partial (" + result.Problems.Count + " diagnostics)"
                : "Signal placements read; aspect update age unverified; occupancy/reservations sampled locally";
        }

        private static IEnumerable<int> Collect(IReadOnlyList<RouteInterval<RailTrack>> intervals, ReadPass result)
        {
            if (managerType == null && graphHolder == null) yield break;
            var byTrack = result.ByTrack;
            foreach (var interval in intervals)
            {
                if (interval.Track == null) continue;
                byTrack.Add(interval);
                if (!result.Reservations.ContainsKey(interval.Track))
                    result.Reservations[interval.Track] = ReadTrackReservation(interval.Track, result);
                yield return 0;
            }
            if (managerType == null) yield break;
            // Read the native existing-instance slot. The public Instance getter can
            // create a manager, and a repeated scene-wide Find is synchronous work.
            var manager = signalSource;
            if (manager == null) { result.Problems.Add("DVSignals manager unavailable"); yield break; }
            if (!managerType.IsInstanceOfType(manager))
            { result.Problems.Add("DVSignals singleton instance type is incompatible"); yield break; }
            var controllers = Read(manager, "AllControllers") as IEnumerable;
            if (controllers == null) { result.Problems.Add("DVSignals controller catalogue unavailable"); yield break; }
            var seen = result.Controllers;
            foreach (var controller in controllers)
            {
                yield return 0;
                if (controller == null || !seen.Add(controller)) continue;
                var controllerType = controller.GetType();
                if (!placementReaders.TryGetValue(controllerType, out var read))
                    placementReaders[controllerType] = read = BindPlacement(controllerType);
                object? placement = null;
                RailTrack? track;
                double nativeSpan = 0, direction = 0;
                if (read != null)
                {
                    var live = read(controller);
                    if (!live.Exists) continue;
                    track = live.Track;
                    nativeSpan = live.Span;
                    direction = live.Direction;
                }
                else
                {
                    if (Read(controller, "Exists") is bool exists && !exists) continue;
                    placement = Read(controller, "PlacementInfo");
                    track = Read(placement, "Track") as RailTrack;
                }
                if (track == null)
                {
                    result.UnassociatedControllers++;
                    var type = controller.GetType().FullName ?? controller.GetType().Name;
                    result.UnassociatedKinds.TryGetValue(type, out var count);
                    result.UnassociatedKinds[type] = count + 1;
                    continue;
                }
                var first = byTrack.First(track);
                if (first < 0) continue;
                if ((read == null && (!TryDouble(Read(placement, "Span"), out nativeSpan)
                    || !TryDouble(Read(placement, "Direction"), out direction)))
                    || double.IsNaN(nativeSpan) || double.IsInfinity(nativeSpan) || (direction != 0 && direction != 1))
                {
                    result.Problems.Add("Invalid placement: " + SourceId(controller, "controller"));
                    continue;
                }
                var heads = Read(controller, "AllSignals") as IEnumerable;
                if (heads == null) { result.Problems.Add("Signal heads unavailable: " + SourceId(controller, "controller")); continue; }
                var headSeen = result.Heads;
                headSeen.Clear();
                foreach (var firstHead in heads)
                {
                    object? signal = firstHead;
                    // Native embedded distant heads are registered separately and are
                    // not yielded by BasicSignalController.AllSignals.
                    while (signal != null && headSeen.Add(signal))
                    {
                        yield return 0;
                        for (var i = first; i >= 0; i = byTrack.Next(i))
                        {
                            var interval = byTrack[i];
                            if (!interval.TryProject(nativeSpan, out var distance)) continue;
                            // Keep opposing signals too; facing is metadata, not a collection filter.
                            var facingTravel = interval.Forward ? direction == 1 : direction == 0;
                            var id = SourceId(signal, "signal");
                            if (!result.SeenPlacements.Add((id, distance))) continue;
                            foreach (var step in ReadSignal(controller, signal, distance, id, facingTravel, result)) yield return step;
                        }
                        signal = Read(signal, "DistantSignal");
                    }
                }
            }
            if (result.UnassociatedControllers > 0)
            {
                var kinds = new List<string>();
                foreach (var kind in result.UnassociatedKinds)
                {
                    // Installed DVSignals deliberately gives buffer-stop lamps no placement.
                    // Identify that exact supported type; neither names nor counts establish
                    // route membership, so these remain part of the coverage limitation.
                    var description = kind.Key == "Signals.Game.Controllers.BufferStopSignalController"
                        ? "terminal buffer lamps [" + kind.Key + "]" : kind.Key;
                    kinds.Add(description + ": " + kind.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                result.Problems.Add(result.UnassociatedControllers
                    + " observed signal controllers lack an exact native track placement; "
                    + string.Join("; ", kinds) + "; not assigned to route (coverage uncertain)");
            }
        }

        private static IEnumerable<int> ReadSignal(object controller, object signal, double distance, string sourceId, bool facingTravel, ReadPass result)
        {
            var aspect = Read(signal, "CurrentAspect");
            var name = SignalText.SignalName(Enrich(aiSignalName, signal) ?? Read(signal, "Name") as string);
            var aspectId = Read(aspect, "Id") as string ?? "Off";
            var stop = Read(aspect, "DisallowPassing") is true;
            Color? firstLamp = null;
            var yellow = !stop && HasYellowAspectLamp(aspect, ref firstLamp);
            var label = yellow ? YellowAspectLabel(aspectId) : SignalText.AspectText(Enrich(aiAspectName, signal) ?? aspectId);
            var nativeColor = stop ? "#FF4444" : yellow ? "#FFD700" : null;
            var color = nativeColor ?? Enrich(aiAspectColor, signal)
                ?? (firstLamp.HasValue ? "#" + ColorUtility.ToHtmlStringRGB(firstLamp.Value) : aspect == null ? "#AAAAAA" : "#FFFFFF");
            var occupied = false;
            var owners = result.Owners;
            owners.Clear();
            var blockTracks = Read(Read(signal, "Block"), "AllTracks") as IEnumerable;
            if (blockTracks != null)
                foreach (var item in blockTracks)
                {
                    if (item is RailTrack track)
                    {
                        if (!result.Reservations.TryGetValue(track, out var next))
                            result.Reservations[track] = next = ReadTrackReservation(track, result);
                        occupied |= next.Contains(OccupiedText);
                        var owner = ReservationOwnerOf(next);
                        if (owner != null && !owners.Contains(owner)) owners.Add(owner);
                    }
                    yield return 0;
                }
            var state = ReservationText(occupied, owners);
            const string suffix = "; controller anchor; occupancy/reservations sampled locally";
            var freshness = "Aspect observed; update age unverified" + suffix;
            if (TryDouble(Invoke(controller, "GetCameraDistanceSqr"), out var cameraSqr) && cameraSqr >= 2250000)
                freshness = "Distant aspect may be stale; update age unverified" + suffix;
            if (Read(signal, "IsShunting") is bool shunting && shunting) label += " (shunting)";
            result.Signals.Add(new SignalTrackEvent(distance, name, color, label, state, sourceId,
                freshness, facingTravel));
        }

        private static string ReadTrackReservation(RailTrack track, ReadPass result)
        {
            try
            {
                var occupied = isTrackOccupied != null && occupancyMode != null
                    && isTrackOccupied.Invoke(null, new[] { (object)track, occupancyMode }) is bool stock && stock;
                var owner = ReadReservationOwner(track);
                return SingleReservation(occupied, owner);
            }
            catch (Exception exception)
            {
                result.Problems.Add("Track state unavailable: " + track.name + " (" + exception.GetBaseException().Message + ")");
                return "State unavailable";
            }
        }
        internal const string OccupiedText = "Occupied";
        internal const string OwnerYou = "you", OwnerAI = "AI", OwnerPlayer = "player", OwnerUnknown = "";

        private static string SingleReservation(bool occupied, string? owner)
        {
            if (owner == null) return occupied ? OccupiedText : "";
            return occupied ? OccupiedText + ", " + Phrase(owner) : Phrase(owner);
        }

        private static string Phrase(string owner)
        {
            switch (owner)
            {
                case OwnerAI: return "AI reserved";
                case OwnerYou: return "Reserved by you";
                case OwnerPlayer: return "Reserved by player";
                default: return "Reserved";
            }
        }

        /// <summary>Short list text: "Occupied", "Reserved by you", "AI reserved", "Occupied, AI reserved".</summary>
        internal static string ReservationText(bool occupied, IReadOnlyList<string> owners)
        {
            if (owners.Count <= 1) return SingleReservation(occupied, owners.Count == 0 ? null : owners[0]);
            var parts = new List<string>();
            if (occupied) parts.Add(OccupiedText);
            var named = owners.Where(owner => owner.Length > 0).Distinct().ToList();
            if (named.Count > 0) parts.AddRange(named.Select(Phrase));
            else if (owners.Count > 0) parts.Add(Phrase(OwnerUnknown));
            return string.Join(", ", parts);
        }

        private static readonly string[] knownOwners = { OwnerAI, OwnerYou, OwnerPlayer };
        private static string? ReservationOwnerOf(string state)
        {
            foreach (var owner in knownOwners)
                if (state.Contains(Phrase(owner))) return owner;
            return state.Contains(Phrase(OwnerUnknown)) ? OwnerUnknown : null;
        }

        /// <summary>
        /// Who holds a track, or null when nobody does. Installed DVSignals reservations are made
        /// only by its own comms-radio mode, signal buttons and console (the local player), by
        /// Signals.MP for other players, and by AI Traffic. A DVSignals reservation that AI Traffic
        /// does not hold is therefore the player's own outside a multiplayer session, and some
        /// player's during one. Anything that cannot be established stays unnamed.
        /// </summary>
        private static string? ReadReservationOwner(RailTrack track)
        {
            var graph = trafficGraphSource;
            if (graph != null && graphHolder != null)
            {
                var args = new object?[] { track, null, null };
                if (graphHolder.Invoke(graph, args) is bool held && held)
                    return args[2]?.GetType().FullName == "AITraffic.Driver.AIEngineer" ? OwnerAI : OwnerUnknown;
            }
            if (isTrackReserved == null) return null;
            var signalArgs = new object?[] { track, null };
            if (!(isTrackReserved.Invoke(null, signalArgs) is bool reserved) || !reserved) return null;
            return ClassifySignalReservation(trafficAssembly != null, aiSignalReservation != null,
                trafficManagerSource != null, () => aiSignalReservation!.Invoke(null, new[] { signalArgs[1] }) is bool ai && ai,
                multiplayerRunning == null ? (bool?)null : multiplayerRunning.GetValue(null, null) is bool running && running);
        }

        /// <summary>
        /// Pure ownership rule for a DVSignals reservation. AI Traffic's check is only called with
        /// an existing traffic manager, because its helper reaches the auto-creating singleton;
        /// with no manager there are no active AI engineers to hold one.
        /// </summary>
        internal static string ClassifySignalReservation(bool trafficLoaded, bool aiCheckBound,
            bool trafficManagerExists, Func<bool> heldByAI, bool? multiplayerSession)
        {
            if (trafficLoaded)
            {
                if (!aiCheckBound) return OwnerUnknown;
                if (trafficManagerExists && heldByAI()) return OwnerAI;
            }
            if (!multiplayerSession.HasValue) return OwnerUnknown;
            return multiplayerSession.Value ? OwnerPlayer : OwnerYou;
        }

        private static bool Bind()
        {
            var signals = UnityModManager.FindMod("DVSignals");
            var traffic = UnityModManager.FindMod("AITraffic");
            var loadedSignals = signals != null && signals.Active ? signals.Assembly : null;
            var loadedTraffic = traffic != null && traffic.Active ? traffic.Assembly : null;
            var bindingsChanged = !ReferenceEquals(signalsAssembly, loadedSignals)
                || !ReferenceEquals(trafficAssembly, loadedTraffic);
            if (bindingsChanged) BindAssemblies(loadedSignals, loadedTraffic);

            var manager = ExistingObject(signalManagerInstance);
            var trafficManager = ExistingObject(trafficInstance);
            var trafficGraph = graphInstance?.GetValue(null);
            var sourceChanged = !ReferenceEquals(signalSource, manager)
                || !ReferenceEquals(trafficManagerSource, trafficManager)
                || !ReferenceEquals(trafficGraphSource, trafficGraph);
            if (sourceChanged)
            {
                signalSource = manager;
                trafficManagerSource = trafficManager;
                trafficGraphSource = trafficGraph;
                trafficSourceIdentity = trafficManager == null && trafficGraph == null ? null : new object();
            }
            return bindingsChanged || sourceChanged;
        }

        private static UnityEngine.Object? ExistingObject(FieldInfo? field)
        {
            var source = field?.GetValue(null) as UnityEngine.Object;
            return source != null ? source : null; // Unity's destroyed-object semantics.
        }

        private static void BindAssemblies(Assembly? loadedSignals, Assembly? loadedTraffic)
        {
            ClearBindings();
            signalsAssembly = loadedSignals;
            trafficAssembly = loadedTraffic;
            managerType = loadedSignals?.GetType("Signals.Game.SignalManager", false);
            if (loadedSignals != null)
            {
                if (managerType == null) throw new MissingMemberException("DVSignals SignalManager type unavailable");
                var singletonBase = managerType.BaseType;
                if (singletonBase == null || !singletonBase.IsGenericType
                    || singletonBase.GetGenericTypeDefinition() != typeof(DV.Utils.SingletonBehaviour<>)
                    || singletonBase.GetGenericArguments().Length != 1 || singletonBase.GetGenericArguments()[0] != managerType)
                    throw new MissingMemberException("DVSignals SignalManager native singleton ancestry changed");
                signalManagerInstance = singletonBase.GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly);
                if (signalManagerInstance == null || !signalManagerInstance.IsStatic || signalManagerInstance.FieldType != managerType)
                    throw new MissingMemberException("DVSignals native existing-instance slot unavailable");
            }
            isTrackReserved = loadedSignals?.GetType("Signals.Game.Railway.TrackReserver", false)?.GetMethod("IsTrackReserved", BindingFlags.Public | BindingFlags.Static);
            isTrackOccupied = loadedSignals?.GetType("Signals.Game.Railway.TrackChecker", false)?.GetMethod("IsOccupied", BindingFlags.Public | BindingFlags.Static);
            if (isTrackOccupied != null) occupancyMode = Enum.ToObject(isTrackOccupied.GetParameters()[1].ParameterType, 0);
            var registry = loadedTraffic?.GetType("AITraffic.Navigation.SignalRegistry", false);
            aiAspectName = registry?.GetMethod("GetAspectDisplayName", BindingFlags.Public | BindingFlags.Static);
            aiAspectColor = registry?.GetMethod("GetAspectColorHex", BindingFlags.Public | BindingFlags.Static);
            aiSignalName = registry?.GetMethod("GetSignalName", BindingFlags.Public | BindingFlags.Static);
            aiSignalReservation = registry?.GetMethod("IsSignalReservedByAI", BindingFlags.Public | BindingFlags.Static);
            trafficInstance = loadedTraffic?.GetType("AITraffic.Core.TrafficManager", false)?.GetField("s_instance", BindingFlags.NonPublic | BindingFlags.Static);
            var graphType = loadedTraffic?.GetType("AITraffic.Navigation.RailGraph", false);
            graphInstance = graphType?.GetField("s_instance", BindingFlags.NonPublic | BindingFlags.Static);
            graphHolder = graphType?.GetMethod("TryGetTrackReservationHolder", BindingFlags.Public | BindingFlags.Instance);
            // DVSignals' own flag: true only while a multiplayer session is running.
            multiplayerRunning = loadedSignals?.GetType("Signals.Game.MultiplayerIntegration", false)
                ?.GetProperty("IsMpRunning", BindingFlags.Public | BindingFlags.Static);
            if (multiplayerRunning != null && (multiplayerRunning.PropertyType != typeof(bool) || multiplayerRunning.GetGetMethod() == null))
                multiplayerRunning = null;
        }
        private static void ClearBindings()
        {
            members.Clear();
            managerType = null;
            isTrackReserved = isTrackOccupied = aiAspectName = aiAspectColor = aiSignalName = aiSignalReservation = graphHolder = null;
            multiplayerRunning = null;
            occupancyMode = null;
            trafficInstance = graphInstance = signalManagerInstance = null;
            signalSource = trafficManagerSource = null;
            trafficGraphSource = trafficSourceIdentity = null;
        }
        private static string SourceId(object source, string prefix)
            => "dvsignals:" + prefix + ":" + (Read(source, "Id")?.ToString() ?? RuntimeHelpers.GetHashCode(source).ToString(System.Globalization.CultureInfo.InvariantCulture));
        private static bool TryDouble(object? value, out double result)
        {
            try { result = value == null ? double.NaN : Convert.ToDouble(value); }
            catch (Exception) { result = double.NaN; }
            return !double.IsNaN(result) && !double.IsInfinity(result);
        }
        private static string? Enrich(MethodInfo? method, object signal)
        {
            try { return method?.Invoke(null, new[] { signal }) as string; }
            catch (Exception) { return null; } // An enrichment failure cannot remove a discovered head.
        }
        private static bool HasYellowAspectLamp(object? aspect, ref Color? firstLamp)
        {
            var definition = Invoke(aspect, "GetDefinition");
            return HasYellowLamp(Read(definition, "OnLights") as IEnumerable, ref firstLamp)
                || HasYellowLamp(Read(definition, "BlinkingLights") as IEnumerable, ref firstLamp);
        }

        private static bool HasYellowLamp(IEnumerable? lamps, ref Color? firstLamp)
        {
            if (lamps == null) return false;
            foreach (var lamp in lamps)
            {
                if (!(Read(lamp, "Colour") is Color color)) continue;
                if (!firstLamp.HasValue) firstLamp = color;
                // Yellow and amber carry both red and green with little blue. This also
                // catches the caution lamp in mixed green/yellow native aspects.
                if (color.g >= color.r * 0.6f && color.r >= color.g * 0.8f
                    && color.b < Math.Min(color.r, color.g) * 0.6f) return true;
            }
            return false;
        }

        private static string YellowAspectLabel(string aspectId) => aspectId switch
        {
            "NEXT_STOP" => "Expect stop",
            "NEXT_RESTRICTED" => "Expect restricted",
            "RESTRICTED" => "Restricted",
            "RESTRICTED_ENTRY" => "Restricted entry",
            "RESTRICTED_NEXT_STOP" => "Restricted, expect stop",
            "RESTRICTED_NEXT_RESTRICTED" => "Restricted, expect restricted",
            _ => SignalText.AspectText(aspectId)
        };
        private static object? Read(object? target, string name)
        {
            if (target == null) return null;
            var type = target.GetType();
            if (!members.TryGetValue(type, out var named)) members[type] = named = new Dictionary<string, MemberInfo?>();
            if (!named.TryGetValue(name, out var member))
            {
                member = (MemberInfo?)type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance)
                    ?? type.GetField(name, BindingFlags.Public | BindingFlags.Instance);
                named[name] = member;
            }
            return member is PropertyInfo property ? property.GetValue(target) : (member as FieldInfo)?.GetValue(target);
        }
        private static object? Invoke(object? target, string name)
        {
            if (target == null) return null;
            var type = target.GetType();
            if (!members.TryGetValue(type, out var named)) members[type] = named = new Dictionary<string, MemberInfo?>();
            if (!named.TryGetValue(name, out var member)) named[name] = member = type.GetMethod(name, BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
            return (member as MethodInfo)?.Invoke(target, null);
        }
        // DVSignals 1.1.3 exposes PlacementInfo as a nullable struct. Reading it
        // via PropertyInfo boxes a copy for every controller, even off-route ones.
        // Bind the public getters once per type, never cache live controller state.
        private readonly struct LivePlacement
        {
            public readonly bool Exists;
            public readonly RailTrack? Track;
            public readonly double Span, Direction;
            public LivePlacement(RailTrack? track, double span, double direction)
            { Exists = true; Track = track; Span = span; Direction = direction; }
        }
        private static readonly Dictionary<Type, Func<object, LivePlacement>?> placementReaders =
            new Dictionary<Type, Func<object, LivePlacement>?>();

        private static Func<object, LivePlacement>? BindPlacement(Type type)
        {
            try
            {
                var input = Expression.Parameter(typeof(object));
                var controller = Expression.Convert(input, type);
                var exists = Expression.Property(controller, "Exists");
                var placement = Expression.Property(controller, "PlacementInfo");
                if (Nullable.GetUnderlyingType(placement.Type) == null || exists.Type != typeof(bool)) return null;
                // Native subclasses share both getters. Compile their base reader once.
                var declaring = placement.Member.DeclaringType;
                if (declaring != null && declaring != type && declaring == exists.Member.DeclaringType)
                {
                    if (!placementReaders.TryGetValue(declaring, out var shared))
                        placementReaders[declaring] = shared = BindPlacement(declaring);
                    return shared;
                }
                var local = Expression.Variable(placement.Type);
                var value = Expression.Property(local, "Value");
                var track = Expression.Field(value, "Track");
                var span = Expression.Field(value, "Span");
                var direction = Expression.Field(value, "Direction");
                if (track.Type != typeof(RailTrack) || span.Type != typeof(double)
                    || !(direction.Type.IsEnum || direction.Type == typeof(double))) return null;
                var constructor = typeof(LivePlacement).GetConstructor(new[] { typeof(RailTrack), typeof(double), typeof(double) })!;
                var present = Expression.New(constructor, track, span, direction.Type.IsEnum
                    ? Expression.Convert(Expression.Convert(direction, Enum.GetUnderlyingType(direction.Type)), typeof(double))
                    : (Expression)direction);
                var missing = Expression.New(constructor, Expression.Constant(null, typeof(RailTrack)),
                    Expression.Constant(0d), Expression.Constant(0d));
                var body = Expression.Condition(exists,
                    Expression.Block(new[] { local }, Expression.Assign(local, placement),
                        Expression.Condition(Expression.Property(local, "HasValue"), present, missing)),
                    Expression.Default(typeof(LivePlacement)));
                return Expression.Lambda<Func<object, LivePlacement>>(body, input).Compile();
            }
            catch (Exception) { return null; } // Other API shapes or runtimes keep the reflection reader.
        }

        private sealed class ReadPass
        {
            public readonly List<SignalTrackEvent> Signals = new List<SignalTrackEvent>();
            public Dictionary<RailTrack, string> Reservations = new Dictionary<RailTrack, string>();
            public readonly HashSet<(string, double)> SeenPlacements = new HashSet<(string, double)>();
            public readonly RouteIntervalIndex<RailTrack> ByTrack = new RouteIntervalIndex<RailTrack>();
            public readonly HashSet<object> Controllers = new HashSet<object>(ReferenceComparer.Instance);
            public readonly HashSet<object> Heads = new HashSet<object>(ReferenceComparer.Instance);
            public readonly List<string> Owners = new List<string>();
            public void Clear()
            {
                ByTrack.Clear();
                Controllers.Clear();
                Heads.Clear();
                Owners.Clear();
                Reservations.Clear();
                SeenPlacements.Clear();
                Signals.Clear();
                Problems.Clear();
                UnassociatedKinds.Clear();
                Steps = UnassociatedControllers = 0;
            }
            public readonly List<string> Problems = new List<string>();
            public int Steps;
            public int UnassociatedControllers;
            public readonly SortedDictionary<string, int> UnassociatedKinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        }
        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();
            public new bool Equals(object? x, object? y) => ReferenceEquals(x, y);
            public int GetHashCode(object value) => RuntimeHelpers.GetHashCode(value);
        }
    }
}
