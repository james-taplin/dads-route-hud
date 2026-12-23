using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>Passive route geometry plus an explicitly opened, complete UMM inspector.</summary>
    public static class RouteMonitor
    {
        private static RouteSnapshot<RailTrack> snapshot = RouteSnapshot<RailTrack>.Empty();
        private struct BoardLabel
        {
            public RouteMapLabel Placement;
            public string First, Second;
            public Color Background;
            public float FirstWidth, SecondWidth;
        }
        private sealed class BoardStrip
        {
            public readonly List<BoardLabel> Labels = new List<BoardLabel>();
            public string More = "";
            public float MoreWidth;
            public int Count;
            public void Clear() { Labels.Clear(); More = ""; MoreWidth = 0; Count = 0; }
        }
        /// <summary>One map's lines, drawn once per route sample and then reused every frame.</summary>
        private sealed class MapLines
        {
            public readonly LineMask Track = new LineMask(), Named = new LineMask(), Leaders = new LineMask();
            public int Version = -1;
            public Rect Profile, Strip;
            public Vector2 ProfileOffset, StripOffset;
            public bool Lost => Track.Lost || Named.Lost || Leaders.Lost;
            public void Release() { Track.Release(); Named.Release(); Leaders.Release(); Version = -1; }
        }
        private const byte TrackInk = 1, NamedInk = 2, LeaderInk = 1;
        // Room for a line's square end or half its thickness outside the plot.
        private const int LinePad = 2;
        private const int StripeSpacing = 8;
        private const int BoardLanes = 2;
        private static readonly LineRaster raster = new LineRaster();
        private static readonly MapLines nearLines = new MapLines(), overviewLines = new MapLines();
        private static readonly MapLines[] atlasLines = { new MapLines(), new MapLines(), new MapLines(), new MapLines(), new MapLines() };
        private static Texture2D? stripes;
        private static int version;
        private static readonly Dictionary<string, float> boldWidths = new Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly Dictionary<double, string> limitText = new Dictionary<double, string>(), secondLimitText = new Dictionary<double, string>();
        private static readonly float[] fullAxisWidths = new float[6], nearAxisWidths = new float[6];
        private static readonly string[] atlasTitles = new string[5];
        private static readonly string mapKey = Plain("S signal, </^/> points, % grade, T track, green YOU, orange other cars");
        private static readonly BoardStrip nearBoards = new BoardStrip(), overviewBoards = new BoardStrip();
        private static readonly BoardStrip[] atlasBoards = { new BoardStrip(), new BoardStrip(), new BoardStrip(), new BoardStrip(), new BoardStrip() };
        private static readonly List<RouteMapLabel> placements = new List<RouteMapLabel>();
        private static IReadOnlyList<RouteTrafficMarker> traffic = Array.Empty<RouteTrafficMarker>();
        private static IReadOnlyList<RouteTrafficMarker> ownCars = Array.Empty<RouteTrafficMarker>();
        private static double? speedKph;
        private static string trafficStatus = "", trafficLegend = "", ownLegend = "";
        private static int ownCount = -1;
        private static readonly Dictionary<(double, double), (double low, double high)> elevations =
            new Dictionary<(double, double), (double, double)>();
        private static readonly string[] fullAxis = new string[6], nearAxis = new string[6];
        private static string fullTitle = "", nearTitle = "";
        private static float width;
        private static float line;
        private static double nearDistance;
        private static bool expanded, showStatus, showNear, showOverview, showNext;
        private static double fullRange;
        private static float profileHeight;
        private static int previousKey = -1;
        private static int previousFont, previousNear, previousProfile;
        private static Settings.TrackInfoSettings.EventDistanceUnits previousUnits;
        private static string status = "";
        private static string nextEvent = "";
        private static Color nextEventColor = Color.white;
        private static int requestedPage;
        private static RouteSnapshot<RailTrack>? inspectorSnapshot;
        private static RoutePage<RouteEvent>? inspectorPage;
        private static Vector2 inspectorScroll;
        private static GUIStyle? inspectorText;
        private static GUIStyle? inspectorHeading;
        private static NamedTrackSpans? namedSpans;
        private static readonly List<double> segmentEdges = new List<double>();
        private static readonly Color ProfileColor = new Color(0.45f, 0.85f, 0.72f);
        public static float Height { get; private set; }
        public static float PlotBackgroundOpacity { get; set; } = 0.72f;

        public static void PrepareLayout(RouteSnapshot<RailTrack> current, float availableWidth, int fontSize, Settings.LayoutSettings settings)
        {
            traffic = NativeRouteTraffic.Markers;
            speedKph = NativeTelemetry.SpeedKph;
            if (trafficStatus != NativeRouteTraffic.Status || trafficLegend.Length == 0)
            {
                trafficStatus = NativeRouteTraffic.Status;
                trafficLegend = Plain("Boards below profile · speed km/h vs you · +N more events · your consist at 0 m · " + trafficStatus);
            }
            ownCars = NativeRouteTraffic.OwnCars;
            if (ownCount != ownCars.Count)
            {
                ownCount = ownCars.Count;
                ownLegend = "YOU · " + (ownCount > 0 ? ownCount.ToString() : "?");
            }
            var flags = (settings.expandedAtlas ? 1 : 0) | (settings.showRouteStatus ? 2 : 0)
                | (settings.showNearProfile ? 4 : 0) | (settings.showOverview ? 8 : 0) | (settings.showNextEvent ? 16 : 0)
                | (settings.showTracks ? 32 : 0) | (settings.showJunctions ? 64 : 0) | (settings.showSpeeds ? 128 : 0)
                | (settings.showGrades ? 256 : 0) | (settings.showSignals ? 512 : 0) | (settings.showOtherSigns ? 1024 : 0)
                | (settings.showOpposite ? 2048 : 0) | (settings.fitRouteToWidth ? 4096 : 0)
                | (settings.showOtherBranchLimits ? 8192 : 0) | (settings.showTrailingSwitches ? 16384 : 0);
            var units = Main.settings.trackInfoSettings.distanceUnits;
            if (ReferenceEquals(snapshot, current) && width == availableWidth && previousKey == flags
                && previousFont == fontSize && previousNear == settings.nearDistance
                && previousProfile == settings.profileHeight && previousUnits == units) return;
            version++;
            if (previousFont != fontSize) boldWidths.Clear();
            previousKey = flags; previousFont = fontSize; previousNear = settings.nearDistance;
            previousProfile = settings.profileHeight; previousUnits = units;
            if (!ReferenceEquals(snapshot, current) || namedSpans == null)
                namedSpans = new NamedTrackSpans(current.Events, current.ReachedDistance);
            elevations.Clear();
            snapshot = current;
            width = Mathf.Max(1, availableWidth);
            line = fontSize + 6;
            fullRange = RouteGraphScale.End(snapshot.RequestedDistance, snapshot.ReachedDistance, settings.fitRouteToWidth);
            nearDistance = Math.Min(fullRange, Math.Max(1, settings.nearDistance));
            profileHeight = settings.profileHeight;
            expanded = settings.expandedAtlas; showStatus = settings.showRouteStatus;
            showNear = settings.showNearProfile; showOverview = settings.showOverview; showNext = settings.showNextEvent;
            if (showNear)
            {
                ArrangeBoards(nearBoards, 0, nearDistance, width, true);
                nearTitle = PrepareAxis("Close-up", nearDistance, nearAxis, nearAxisWidths);
            }
            if (showOverview)
            {
                ArrangeBoards(overviewBoards, 0, fullRange, width, true);
                fullTitle = PrepareAxis("Track ahead", fullRange, fullAxis, fullAxisWidths);
            }
            if (expanded)
                for (var tile = 0; tile < 5; tile++)
                {
                    var start = tile * fullRange / 5; var end = (tile + 1) * fullRange / 5;
                    ArrangeBoards(atlasBoards[tile], start, end, Mathf.Max(1, (width - 16) / 5), tile == 4);
                    atlasTitles[tile] = Plain($"{Km(start)}–{Km(end)} · {atlasBoards[tile].Count}");
                }
            status = $"Mapped {Metres(snapshot.ReachedDistance)} / {Metres(snapshot.RequestedDistance)} requested  ·  {snapshot.Events.Count} items"
                + (snapshot.Termination == RouteWalkTermination.HorizonReached ? "" : "  ·  " + Friendly(snapshot.Termination.ToString()))
                + (snapshot.IsCollecting ? "  ·  refreshing" : "");
            status = Plain(status);
            nextEventColor = Color.white;
            nextEvent = "No displayed event ahead; complete retained catalogue in UMM.";
            if (showNext)
                foreach (var upcoming in snapshot.Events)
                {
                    if (upcoming.Distance <= 0 || !IsVisible(upcoming)) continue;
                    if (upcoming.Kind == RouteEventKind.Signal) nextEventColor = EventColor(upcoming);
                    nextEvent = Plain("Next " + FormatEvent(upcoming));
                    break;
                }
            Height = (showStatus ? line : 0) + (showNear ? (2 + BoardLanes) * line + profileHeight : 0)
                + (showOverview ? (4 + BoardLanes) * line + profileHeight : 0) + (showNext ? line : 0)
                + (expanded ? (2 + BoardLanes) * line + profileHeight : 0);
            if (Height == 0) Height = line;
        }

        public static void DrawPassive()
        {
            var area = HudFlow.Take(width, Height);
            // The graph is passive, with no controls requiring Layout or input processing.
            // Reserve its space every pass, then format and paint only on Repaint.
            if (Event.current.type != EventType.Repaint) return;
            var y = area.y;
            if (showStatus) { Text(new Rect(area.x, y, width, line), status, Styles.noWrap); y += line; }
            if (showOverview)
            {
                Text(new Rect(area.x, y, width, line), fullTitle, Styles.noWrap); y += line;
                DrawMap(new Rect(area.x, y, width, profileHeight + BoardLanes * line), overviewBoards, overviewLines, 0, fullRange); y += profileHeight + BoardLanes * line;
                DrawAxis(new Rect(area.x, y, width, line), fullAxis, fullAxisWidths); y += line;
                Text(new Rect(area.x, y, width, line), mapKey, Styles.noWrap); y += line;
                Text(new Rect(area.x, y, width, line), trafficLegend, Styles.noWrap); y += line;
            }
            if (showNear)
            {
                var profile = new Rect(area.x, y + line, width, profileHeight + BoardLanes * line);
                Text(new Rect(area.x, y, width, line), nearTitle, Styles.noWrap);
                DrawMap(profile, nearBoards, nearLines, 0, nearDistance); y += line + profileHeight + BoardLanes * line;
                DrawAxis(new Rect(area.x, y, width, line), nearAxis, nearAxisWidths); y += line;
            }
            if (showNext)
            {
                var saved = GUI.contentColor; GUI.contentColor = nextEventColor;
                Text(new Rect(area.x, y, width, line), nextEvent, Styles.noWrap);
                GUI.contentColor = saved; y += line;
            }
            if (expanded)
            {
                Text(new Rect(area.x, y, width, line), "Optional atlas · five sections of the same route", Styles.noWrap); y += line;
                var tileWidth = Mathf.Max(1, (width - 16) / 5);
                for (var tile = 0; tile < 5; tile++)
                {
                    var x = area.x + tile * (tileWidth + 4);
                    var start = tile * fullRange / 5; var end = (tile + 1) * fullRange / 5;
                    DrawMap(new Rect(x, y, tileWidth, profileHeight + BoardLanes * line), atlasBoards[tile], atlasLines[tile], start, end);
                    Text(new Rect(x, y + profileHeight + BoardLanes * line, tileWidth, line),
                        atlasTitles[tile], Styles.noWrap);
                }
            }
            if (!showStatus && !showNear && !showOverview && !showNext && !expanded)
                Text(area, "Graph sections hidden in UMM display options", Styles.noWrap);
        }

        public static bool IsVisible(RouteEvent item)
        {
            if (RouteListText.IsHiddenRow(item)) return false;
            var s = Main.settings.layoutSettings;
            if (!s.showOpposite && !item.AppliesToTravel) return false;
            if (item.OtherBranch && !s.showOtherBranchLimits) return false;
            if (item.TrailingSetForRoute && !s.showTrailingSwitches) return false;
            switch (item.Kind)
            {
                case RouteEventKind.Track: return s.showTracks;
                case RouteEventKind.Junction: return s.showJunctions;
                case RouteEventKind.Speed: return s.showSpeeds;
                case RouteEventKind.Grade: return s.showGrades;
                case RouteEventKind.Signal: return s.showSignals;
                default: return s.showOtherSigns;
            }
        }
        /// <summary>
        /// The row's columns: distance, what it is, a short marker such as a switch's side, what it
        /// says, and the game's code. The marker is not escaped because it is one of this mod's own
        /// fixed tokens, never native text.
        /// </summary>
        public static (string Distance, string Kind, string Marker, string Description, string Code) EventRow(RouteEvent item)
        {
            var description = Plain(item.Label);
            foreach (var extra in new[] { item.Aspect, item.Fact })
            {
                var text = Plain(extra).Trim();
                if (text.Length > 0) description += "  ·  " + text;
            }
            if (!item.AppliesToTravel) description += "  (opposite direction)";
            var marker = item.Marker == RouteTurn.LeftMarker || item.Marker == RouteTurn.RightMarker
                || item.Marker == RouteTurn.AheadMarker ? item.Marker : "";
            return (Metres(item.Distance), RouteNaming.KindWord(item.Kind), marker, description,
                Plain(item.Code).Trim());
        }

        public static string FormatEvent(RouteEvent item)
        {
            var row = EventRow(item);
            return row.Distance + "  " + row.Kind + (row.Marker.Length == 0 ? "" : "  " + row.Marker)
                + "  " + row.Description + (row.Code.Length == 0 ? "" : "  " + row.Code);
        }

        private static void ArrangeBoards(BoardStrip result, double start, double end, float plotWidth, bool includeEnd)
        {
            plotWidth -= OriginInset(plotWidth, start);
            result.Clear();
            RouteMapLabels.ArrangeBoards(placements, snapshot.Events, start, end, plotWidth,
                BoardLanes, measureBoard, showBoard, includeEnd);
            var overflow = Overflow(placements);
            result.Count = placements.Count + overflow;
            if (overflow > 0)
            {
                // Overflow belongs to one badge, not empty padding on every board.
                // One reflow reserves enough room for even the largest possible count.
                var badgeWidth = Styles.TextWidth("+" + result.Count.ToString(CultureInfo.InvariantCulture), Styles.noWrapBold) + 4;
                if (plotWidth <= badgeWidth + 4)
                {
                    result.More = "+" + result.Count.ToString(CultureInfo.InvariantCulture);
                    result.MoreWidth = Mathf.Max(1, plotWidth);
                    return;
                }
                RouteMapLabels.ArrangeBoards(placements, snapshot.Events, start, end, plotWidth - badgeWidth - 3,
                    BoardLanes, measureBoard, showBoard, includeEnd);
                var additional = Overflow(placements);
                if (additional > 0)
                {
                    result.More = "+" + additional.ToString(CultureInfo.InvariantCulture);
                    result.MoreWidth = Mathf.Min(plotWidth, Styles.TextWidth(result.More, Styles.noWrapBold) + 4);
                }
            }
            foreach (var placement in placements)
            {
                var item = placement.Event;
                var first = BoardFirst(item);
                var second = BoardSecond(item);
                // Widths come from the native token; the label shows its escaped form.
                result.Labels.Add(new BoardLabel { Placement = placement, First = Plain(first), Second = second,
                    Background = NumericBoard(item) ? Color.black : EventColor(item),
                    FirstWidth = BoldWidth(first),
                    SecondWidth = second.Length == 0 ? 0 : BoldWidth(second) });
            }
        }

        private static readonly Func<RouteEvent, float> measureBoard = BoardWidth;
        private static readonly Func<RouteEvent, bool> showBoard = IsVisible;

        private static int Overflow(List<RouteMapLabel> placements)
        {
            var total = 0;
            foreach (var placement in placements) total += placement.Additional;
            return total;
        }
        /// <summary>Boards repeat a handful of short tokens, so each is measured once per font size.</summary>
        private static float BoldWidth(string text)
        {
            if (!boldWidths.TryGetValue(text, out var measured))
                boldWidths[text] = measured = Styles.TextWidth(text, Styles.noWrapBold);
            return measured;
        }

        private static bool NumericBoard(RouteEvent item) => item.Kind == RouteEventKind.Speed
            && item.SpeedLimitKph.HasValue && item.AppliesToTravel;
        private static string BoardFirst(RouteEvent item) => NumericBoard(item)
            ? LimitText(limitText, "", item.SpeedLimitKph!.Value) : EventToken(item);
        private static string BoardSecond(RouteEvent item) => NumericBoard(item) && item.AlternateSpeedLimitKph.HasValue
            ? LimitText(secondLimitText, "/", item.AlternateSpeedLimitKph.Value) : "";
        private static string LimitText(Dictionary<double, string> cache, string prefix, double limit)
        {
            if (!cache.TryGetValue(limit, out var text)) cache[limit] = text = prefix + RouteSpeed.Number(limit);
            return text;
        }
        private static float BoardWidth(RouteEvent item)
        {
            var second = BoardSecond(item);
            return BoldWidth(BoardFirst(item)) + (second.Length == 0 ? 0 : BoldWidth(second)) + 4;
        }

        private static Color SpeedColor(double? limit)
        {
            // Match RouteSpeed.ColorHex without parsing strings for every painted board.
            switch (RouteSpeed.Compare(speedKph, limit))
            {
                case RouteSpeedState.WithinLimit: return new Color(89f / 255, 1, 115f / 255);
                case RouteSpeedState.SlightlyOver: return new Color(1, 214f / 255, 38f / 255);
                case RouteSpeedState.OverLimit: return new Color(1, 64f / 255, 64f / 255);
                default: return new Color(179f / 255, 191f / 255, 204f / 255);
            }
        }

        private static void DrawMap(Rect rect, BoardStrip boards, MapLines lines, double start, double end)
        {
            Fill(rect, new Color(0.025f, 0.04f, 0.05f, PlotBackgroundOpacity));
            var plot = PlotArea(rect, start);
            var profile = new Rect(plot.x, rect.y, plot.width, profileHeight);
            var strip = new Rect(plot.x, profile.yMax, plot.width, BoardLanes * line);
            PrepareLines(lines, boards, profile, strip, start, end);
            DrawProfile(profile, lines, start, end);
            Fill(strip, new Color(0.09f, 0.12f, 0.14f, PlotBackgroundOpacity));
            ShadeUnknown(strip, start, end);
            // Leaders keep the physical route anchor clear after collision packing.
            // Paint all leaders first so none can run over another board's face.
            lines.Leaders.Draw(strip.position + lines.StripOffset, new Color(0.35f, 0.43f, 0.47f, 0.5f));
            var saved = GUI.contentColor;
            foreach (var label in boards.Labels)
            {
                var placement = label.Placement;
                var item = placement.Event;
                GUI.BeginGroup(new Rect(plot.x + placement.X, strip.y + placement.Lane * line + 1, placement.Width, line - 2));
                try
                {
                    if (NumericBoard(item))
                    {
                        Fill(new Rect(0, 0, placement.Width, line - 2), Color.black);
                        GUI.contentColor = SpeedColor(item.SpeedLimitKph);
                        Text(new Rect(2, 0, label.FirstWidth, line - 2), label.First, Styles.noWrapBold);
                        GUI.contentColor = SpeedColor(item.AlternateSpeedLimitKph);
                        Text(new Rect(2 + label.FirstWidth, 0, label.SecondWidth, line - 2), label.Second, Styles.noWrapBold);
                    }
                    else
                    {
                        var color = label.Background;
                        if (!item.AppliesToTravel) color *= 0.55f;
                        Fill(new Rect(0, 0, placement.Width, line - 2), color);
                        GUI.contentColor = color.r * 0.2126f + color.g * 0.7152f + color.b * 0.0722f > 0.55f ? Color.black : Color.white;
                        Text(new Rect(2, 0, label.FirstWidth, line - 2), label.First, Styles.noWrapBold);
                    }
                }
                finally { GUI.EndGroup(); GUI.contentColor = saved; }
            }
            if (boards.More.Length > 0)
            {
                GUI.BeginGroup(new Rect(strip.xMax - boards.MoreWidth, strip.y + 1, boards.MoreWidth, line - 2));
                try
                {
                    Fill(new Rect(0, 0, boards.MoreWidth, line - 2), Color.black);
                    GUI.contentColor = Color.white;
                    Text(new Rect(2, 0, Mathf.Max(1, boards.MoreWidth - 4), line - 2), boards.More, Styles.noWrapBold);
                }
                finally { GUI.EndGroup(); GUI.contentColor = saved; }
            }
            GUI.contentColor = saved;
            DrawTraffic(profile, start, end);
            if (start == 0)
            {
                GetElevationRange(start, end, out var low, out var high);
                var range = Math.Max(2, high - low);
                low = (low + high) / 2 - range / 2;
                var originY = profile.yMax - 2 - (float)((ElevationAt(0) - low) / range) * (profile.height - 4);
                DrawOwnConsist(new Rect(rect.x, profile.y, plot.x - rect.x, profile.height), originY);
            }
        }

        private static float OriginInset(float plotWidth, double start) => start == 0 ? Mathf.Min(plotWidth / 4, Mathf.Max(40, line * 4)) : 0;
        private static Rect PlotArea(Rect rect, double start)
        {
            var inset = OriginInset(rect.width, start);
            return new Rect(rect.x + inset, rect.y, Mathf.Max(1, rect.width - inset), rect.height);
        }

        private static void DrawOwnConsist(Rect rect, float originY)
        {
            Text(new Rect(rect.x, rect.yMax, rect.width, line), ownLegend, Styles.noWrapBold);
            Text(new Rect(rect.x, rect.yMax + line, rect.width, line), "0 m", Styles.noWrap);
            Fill(new Rect(rect.xMax - 1, rect.y, 1, rect.height), new Color(0.3f, 0.95f, 0.4f, 0.5f));
            if (ownCars.Count == 0) return;
            var cell = Mathf.Min(8, Mathf.Max(0.1f, rect.width - 4) / ownCars.Count);
            var x = rect.xMax - 3 - cell * ownCars.Count;
            for (var index = 0; index < ownCars.Count; index++)
            {
                var height = ownCars[index].IsLoco ? 8f : 6f;
                Fill(new Rect(x, Mathf.Clamp(originY - height - 1, rect.y, rect.yMax - height),
                    cell - Mathf.Min(1, cell * 0.2f), height), new Color(0.25f, 0.95f, 0.4f));
                x += cell;
            }
        }

        private static void DrawTraffic(Rect rect, double start, double end)
        {
            GetElevationRange(start, end, out var low, out var high);
            var span = Math.Max(2, high - low);
            low = (low + high) / 2 - span / 2;
            for (var index = 0; index < traffic.Count; index++)
            {
                var car = traffic[index];
                if (car.End < start || car.Start > end) continue;
                var from = rect.x + (float)RouteGraphScale.Fraction(Math.Max(start, car.Start), start, end) * rect.width;
                var to = rect.x + (float)RouteGraphScale.Fraction(Math.Min(end, car.End), start, end) * rect.width;
                var centre = Math.Max(start, Math.Min(end, car.Centre));
                var y = rect.yMax - 2 - (float)((ElevationAt(centre) - low) / span) * (rect.height - 4);
                var height = car.IsLoco ? 7f : 5f;
                var size = Mathf.Min(rect.width, Mathf.Max(3, to - from));
                var x = Mathf.Clamp((from + to - size) / 2, rect.x, rect.xMax - size);
                var box = new Rect(x, Mathf.Clamp(y - height - 1, rect.y, rect.yMax - height), size, height);
                Fill(box, new Color(0.015f, 0.04f, 0.02f));
                Fill(new Rect(box.x + 0.5f, box.y + 1, Mathf.Max(1, box.width - 1), box.height - 2), new Color(1, 0.55f, 0.15f));
            }
        }

        private static double ElevationAt(double distance)
        {
            var points = snapshot.Profile;
            if (points.Count == 0) return 0;
            var lo = 0; var hi = points.Count - 1;
            while (lo < hi)
            {
                var mid = lo + (hi - lo + 1) / 2;
                if (points[mid].Distance <= distance) lo = mid; else hi = mid - 1;
            }
            var a = points[lo];
            if (lo + 1 == points.Count) return a.Elevation;
            var b = points[lo + 1];
            return b.Distance <= a.Distance ? a.Elevation : a.Elevation + (b.Elevation - a.Elevation)
                * Math.Max(0, Math.Min(1, (distance - a.Distance) / (b.Distance - a.Distance)));
        }

        private static string PrepareAxis(string title, double end, string[] labels, float[] widths)
        {
            for (var tick = 0; tick < labels.Length; tick++)
            {
                labels[tick] = Metres(end * tick / (labels.Length - 1));
                widths[tick] = Styles.TextWidth(labels[tick], Styles.noWrap);
            }
            var exaggeration = ProfileExaggeration(new Rect(0, 0, width, profileHeight), 0, end);
            return $"{title}  0–{Metres(end)}  ·  elevation ×{exaggeration:F0}";
        }

        private static void DrawAxis(Rect rect, string[] labels, float[] widths)
        {
            rect = PlotArea(rect, 0);
            var divisions = labels.Length - 1;
            for (var tick = 0; tick <= divisions; tick++)
            {
                var label = labels[tick];
                var textWidth = widths[tick];
                var x = rect.x + rect.width * tick / divisions;
                x = Mathf.Clamp(x - textWidth / 2, rect.x, Mathf.Max(rect.x, rect.xMax - textWidth));
                Text(new Rect(x, rect.y, Mathf.Min(textWidth, rect.width), line), label, Styles.noWrap);
            }
        }

        private static float ProfileExaggeration(Rect rect, double start, double end)
        {
            rect = PlotArea(rect, start);
            GetElevationRange(start, end, out var low, out var high);
            return (float)((rect.height - 4) / Math.Max(2, high - low) / (rect.width / Math.Max(1, end - start)));
        }

        /// <summary>
        /// Redraws a map's lines when the route sample, layout or sub-pixel position changed.
        /// Otherwise last time's textures are still exact.
        /// </summary>
        private static void PrepareLines(MapLines lines, BoardStrip boards, Rect profile, Rect strip, double start, double end)
        {
            var profileOffset = GridOffset(profile);
            var stripOffset = GridOffset(strip);
            if (lines.Version == version && lines.Profile.size == profile.size && lines.Strip.size == strip.size
                && lines.ProfileOffset == profileOffset && lines.StripOffset == stripOffset && !lines.Lost) return;
            using var timing = HudTimings.Measure(HudTimingStage.GraphLines);
            lines.Version = version;
            lines.Profile = profile; lines.Strip = strip;
            lines.ProfileOffset = profileOffset; lines.StripOffset = stripOffset;
            ResetRaster(profile, profileOffset);
            // Coordinates are relative to the texture's corner, which sits on the pixel grid.
            if (snapshot.Profile.Count >= 2)
                RasterProfile(new Rect(-profileOffset.x, -profileOffset.y, profile.width, profile.height), start, end);
            lines.Track.Paint(raster, TrackInk);
            lines.Named.Paint(raster, NamedInk);
            ResetRaster(strip, stripOffset);
            foreach (var label in boards.Labels)
            {
                var placement = label.Placement;
                raster.Line((float)RouteGraphScale.Fraction(placement.Event.Distance, start, end) * strip.width - stripOffset.x,
                    -stripOffset.y, placement.X + placement.Width / 2 - stripOffset.x,
                    placement.Lane * line + 1 - stripOffset.y, 1, LeaderInk);
            }
            lines.Leaders.Paint(raster, LeaderInk);
        }

        /// <summary>From a rect's corner to the padded pixel-grid corner of its line texture.</summary>
        private static Vector2 GridOffset(Rect rect)
        {
            var screen = GUIUtility.GUIToScreenPoint(rect.position);
            return new Vector2(Mathf.Floor(screen.x) - screen.x - LinePad, Mathf.Floor(screen.y) - screen.y - LinePad);
        }
        private static void ResetRaster(Rect rect, Vector2 offset) => raster.Reset(
            Mathf.CeilToInt(rect.width - offset.x) + LinePad, Mathf.CeilToInt(rect.height - offset.y) + LinePad);

        private static void DrawProfile(Rect rect, MapLines lines, double start, double end)
        {
            Fill(rect, new Color(0.045f, 0.07f, 0.085f, PlotBackgroundOpacity));
            ShadeUnknown(rect, start, end);
            if (snapshot.Profile.Count < 2)
            {
                Text(rect, "Grade profile unavailable", Styles.noWrap);
                return;
            }
            // Lengths on named yard tracks draw white, matching their white list rows.
            lines.Track.Draw(rect.position + lines.ProfileOffset, ProfileColor);
            lines.Named.Draw(rect.position + lines.ProfileOffset, Color.white);
        }

        private static void RasterProfile(Rect rect, double start, double end)
        {
            GetElevationRange(start, end, out var low, out var high);
            var span = Math.Max(2, high - low);
            var centre = (high + low) / 2;
            low = centre - span / 2;
            var points = snapshot.Profile;
            var b = points[0];
            for (var i = 1; i < points.Count; i++)
            {
                var a = b;
                if (a.Distance > end) break;
                b = points[i];
                if (b.Distance <= a.Distance || b.Distance < start) continue;
                var d1 = Math.Max(start, a.Distance);
                var d2 = Math.Min(end, b.Distance);
                var e1 = a.Elevation + (b.Elevation - a.Elevation) * (d1 - a.Distance) / (b.Distance - a.Distance);
                var e2 = a.Elevation + (b.Elevation - a.Elevation) * (d2 - a.Distance) / (b.Distance - a.Distance);
                if (namedSpans != null) namedSpans.EdgesBetween(d1, d2, segmentEdges); else segmentEdges.Clear();
                var from = d1;
                for (var edge = 0; edge <= segmentEdges.Count; edge++)
                {
                    var to = edge < segmentEdges.Count ? segmentEdges[edge] : d2;
                    var ea = e1 + (e2 - e1) * (from - d1) / Math.Max(1e-9, d2 - d1);
                    var eb = e1 + (e2 - e1) * (to - d1) / Math.Max(1e-9, d2 - d1);
                    var named = namedSpans != null && namedSpans.Contains((from + to) / 2);
                    raster.Line(rect.x + (float)RouteGraphScale.Fraction(from, start, end) * rect.width,
                        rect.yMax - 2 - (float)((ea - low) / span) * (rect.height - 4),
                        rect.x + (float)RouteGraphScale.Fraction(to, start, end) * rect.width,
                        rect.yMax - 2 - (float)((eb - low) / span) * (rect.height - 4), 2, named ? NamedInk : TrackInk);
                    from = to;
                }
            }
        }

        private static void GetElevationRange(double start, double end, out double low, out double high)
        {
            if (elevations.TryGetValue((start, end), out var range))
            {
                low = range.low;
                high = range.high;
                return;
            }
            low = double.PositiveInfinity;
            high = double.NegativeInfinity;
            for (var i = 1; i < snapshot.Profile.Count; i++)
            {
                var a = snapshot.Profile[i - 1];
                var b = snapshot.Profile[i];
                if (b.Distance <= a.Distance || b.Distance < start || a.Distance > end) continue;
                var d1 = Math.Max(start, a.Distance);
                var d2 = Math.Min(end, b.Distance);
                var e1 = a.Elevation + (b.Elevation - a.Elevation) * (d1 - a.Distance) / (b.Distance - a.Distance);
                var e2 = a.Elevation + (b.Elevation - a.Elevation) * (d2 - a.Distance) / (b.Distance - a.Distance);
                low = Math.Min(low, Math.Min(e1, e2));
                high = Math.Max(high, Math.Max(e1, e2));
            }
            if (double.IsInfinity(low)) { low = 0; high = 0; }
            elevations[(start, end)] = (low, high);
        }

        private static void ShadeUnknown(Rect rect, double start, double end)
        {
            var reached = Math.Max(start, Math.Min(end, snapshot.ReachedDistance));
            var x = rect.x + (float)RouteGraphScale.Fraction(reached, start, end) * rect.width;
            Fill(new Rect(x, rect.y, rect.xMax - x, rect.height), new Color(0.18f, 0.18f, 0.19f, PlotBackgroundOpacity));
            var shaded = rect.xMax - x;
            if (shaded <= 0) return;
            // A one-pixel line every eight, repeated across the area by a single draw.
            var saved = GUI.color;
            GUI.color = new Color(0.28f, 0.28f, 0.3f, PlotBackgroundOpacity * saved.a);
            GUI.DrawTextureWithTexCoords(new Rect(x, rect.y, shaded, rect.height), Stripes(),
                new Rect(0, 0, shaded / StripeSpacing, 1));
            GUI.color = saved;
        }

        private static Texture2D Stripes()
        {
            if (stripes != null) return stripes;
            stripes = new Texture2D(StripeSpacing, 1, TextureFormat.RGBA32, false, true)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat,
                hideFlags = HideFlags.HideAndDontSave,
            };
            for (var column = 0; column < StripeSpacing; column++)
                stripes.SetPixel(column, 0, new Color(1, 1, 1, column == 0 ? 1 : 0));
            stripes.Apply(false, false);
            return stripes;
        }

        /// <summary>Called when the overlay goes away; the next draw makes them again.</summary>
        internal static void ReleaseTextures()
        {
            nearLines.Release();
            overviewLines.Release();
            foreach (var lines in atlasLines) lines.Release();
            if (stripes != null) UnityEngine.Object.Destroy(stripes);
            stripes = null;
        }

        private static void Fill(Rect rect, Color color)
        {
            if (Event.current.type != EventType.Repaint || rect.width <= 0 || rect.height <= 0) return;
            var saved = GUI.color;
            GUI.color = new Color(color.r, color.g, color.b, color.a * saved.a);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = saved;
        }

        /// <summary>Text must already be plain: it is escaped once when prepared, not every frame.</summary>
        private static void Text(Rect rect, string value, GUIStyle style) => GUI.Label(rect, value, style);
        private static string Plain(string? value) => RouteListText.Escape(value ?? "");
        private static string Km(double distance) => Main.settings.trackInfoSettings.distanceUnits == Settings.TrackInfoSettings.EventDistanceUnits.mi
            ? (distance / 1609.344).ToString("0.##", CultureInfo.InvariantCulture) + " mi"
            : Main.settings.trackInfoSettings.distanceUnits == Settings.TrackInfoSettings.EventDistanceUnits.ft
                ? (distance / 0.3048).ToString("0", CultureInfo.InvariantCulture) + " ft"
                : (distance / 1000).ToString("0.#", CultureInfo.InvariantCulture) + " km";
        private static string Metres(double distance) => Main.settings.trackInfoSettings.distanceUnits == Settings.TrackInfoSettings.EventDistanceUnits.m && distance < 1000 ? distance.ToString(distance < 1 ? "0.##" : "0", CultureInfo.InvariantCulture) + " m" : Km(distance);
        public static string EventDistance(double distance) => Metres(distance);
        private static string Friendly(string value) => string.Concat(value.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + c : c.ToString()));
        private static string EventToken(RouteEvent item) => item.Kind == RouteEventKind.Signal ? "S" : item.Kind == RouteEventKind.Speed ? item.SpeedLimitKph.HasValue ? "V" : "V?"
            : item.Kind == RouteEventKind.Junction ? item.Marker == RouteTurn.LeftMarker ? "<" : item.Marker == RouteTurn.RightMarker ? ">"
                : item.Marker == RouteTurn.AheadMarker ? "^" : "J"
            : item.Kind == RouteEventKind.Grade ? "%" : item.Kind == RouteEventKind.Track ? "T" : "?";
        public static Color EventColor(RouteEvent observation)
        {
            if (observation.Kind == RouteEventKind.Junction) return new Color(0.79f, 0.63f, 1);
            if (observation.Kind == RouteEventKind.Track) return new Color(0.56f, 0.64f, 0.71f);
            if (observation.Kind == RouteEventKind.Grade) return new Color(0.85f, 0.70f, 0.55f);
            if (observation.Kind == RouteEventKind.Speed) return new Color(0.49f, 0.77f, 1);
            var hex = observation.ColorHex.StartsWith("#", StringComparison.Ordinal) ? observation.ColorHex : "#" + observation.ColorHex;
            return ColorUtility.TryParseHtmlString(hex, out var color) ? color : new Color(0.32f, 0.46f, 0.55f);
        }

        public static void DrawInspector(RouteSnapshot<RailTrack> current)
        {
            inspectorText ??= new GUIStyle(GUI.skin.label) { richText = false, wordWrap = true };
            inspectorHeading ??= new GUIStyle(inspectorText) { fontStyle = FontStyle.Bold };
            if (Event.current.type == EventType.Layout)
            {
                inspectorSnapshot = current;
                inspectorPage = RoutePaging.GetPage(current.Events, requestedPage, Main.settings.layoutSettings.inspectorPageSize);
                requestedPage = inspectorPage.PageIndex;
            }
            if (inspectorSnapshot == null || inspectorPage == null) return;
            GUILayout.BeginVertical("box");
            GUILayout.Label($"Complete retained catalogue — {inspectorPage.TotalCount} events, snapshot {inspectorSnapshot.Revision}, {inspectorSnapshot.UpdatedAtUtc:HH:mm:ss} UTC", inspectorHeading);
            GUILayout.Label($"Geometry: {Km(inspectorSnapshot.ReachedDistance)} / {Km(inspectorSnapshot.RequestedDistance)}; {Friendly(inspectorSnapshot.Termination.ToString())}. "
                + (inspectorSnapshot.IsCollecting ? "Collection still in progress." : "Geometry completion does not establish sign or signal coverage."), inspectorText);
            GUILayout.Label(inspectorSnapshot.EventCoverage, inspectorText);
            GUILayout.Label(inspectorSnapshot.SignalCoverage, inspectorText);
            foreach (var diagnostic in inspectorSnapshot.Diagnostics) GUILayout.Label(diagnostic, inspectorText);
            GUILayout.Label("Every retained event is listed, including repeated source observations and opposite-facing signs. IDs are native source IDs, not inferred player identities. Clusters never remove records.", inspectorText);
            GUILayout.BeginHorizontal();
            var savedEnabled = GUI.enabled;
            GUI.enabled = savedEnabled && inspectorPage.PageIndex > 0;
            if (GUILayout.Button("First", GUILayout.ExpandWidth(false))) requestedPage = 0;
            if (GUILayout.Button("Previous", GUILayout.ExpandWidth(false))) requestedPage = inspectorPage.PageIndex - 1;
            GUI.enabled = savedEnabled && inspectorPage.PageIndex + 1 < inspectorPage.PageCount;
            if (GUILayout.Button("Next", GUILayout.ExpandWidth(false))) requestedPage = inspectorPage.PageIndex + 1;
            if (GUILayout.Button("Last", GUILayout.ExpandWidth(false))) requestedPage = Math.Max(0, inspectorPage.PageCount - 1);
            GUI.enabled = savedEnabled;
            GUILayout.Label(inspectorPage.PageCount == 0 ? "No retained events" : $"Page {inspectorPage.PageIndex + 1} / {inspectorPage.PageCount}", inspectorText);
            GUILayout.EndHorizontal();
            inspectorScroll = GUILayout.BeginScrollView(inspectorScroll, GUILayout.Height(380));
            for (var index = 0; index < inspectorPage.Items.Count; index++)
            {
                var observation = inspectorPage.Items[index];
                GUILayout.BeginVertical("box");
                var savedContentColor = GUI.contentColor;
                if (observation.Kind == RouteEventKind.Signal) GUI.contentColor = EventColor(observation);
                GUILayout.Label($"{inspectorPage.FirstItemIndex + index + 1}. {Metres(observation.Distance)}  {observation.Kind}  {observation.Label}", inspectorHeading);
                GUI.contentColor = savedContentColor;
                GUILayout.Label($"Source ID: {observation.Id}", inspectorText);
                GUILayout.Label($"{observation.Aspect}  {observation.Fact}  {observation.Freshness}"
                    + (observation.AppliesToTravel ? "" : "  [opposite-facing observation]"), inspectorText);
                GUILayout.EndVertical();
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }
    }
}
