using System;
using System.Collections.Generic;
using System.Linq;
using QuantitiesNet;
using UnityEngine;
using static QuantitiesNet.Units;

namespace DvMod.HeadsUpDisplay
{
    public static class Styles
    {
        public static readonly GUIStyle noChrome;
        public static readonly GUIStyle noWrap;
        public static readonly GUIStyle noWrapBold;
        public static readonly GUIStyle centeredBold;
        public static readonly GUIStyle rightAlign;
        public static readonly GUIStyle richText;
        public static readonly GUIStyle wrappedText;
        public static readonly GUIStyle routeText;
        public static readonly GUIStyle routeDistance;
        public static readonly GUIStyle panel;
        /// <summary>Overlay buttons, sized from the HUD's own font rather than the default skin.</summary>
        public static readonly GUIStyle button;
        private static readonly GUIContent measurement = new GUIContent();
        private static int appliedFontSize;
        private static int appliedPadding = -1;

        /// <summary>Space between a window's frame and its content, and the unit other gaps follow.</summary>
        public static int Padding { get; private set; } = 4;

        /// <summary>
        /// Width a window loses to its own frame: padding on both sides, plus room for the
        /// scroll bar and the resize grip, which exist whatever the padding is.
        /// </summary>
        public static float ContentInset => Padding * 2 + 22;

        /// <summary>The gap between columns, following the padding rather than a fixed figure.</summary>
        public static int ColumnGap => Mathf.Max(3, Padding + 2);

        static Styles()
        {
            noChrome = new GUIStyle(GUI.skin.window);
            noChrome.normal.background = null;
            noChrome.onNormal = noChrome.normal;
            noWrap = new GUIStyle(GUI.skin.label) { wordWrap = false, richText = false, clipping = TextClipping.Clip };
            noWrapBold = new GUIStyle(noWrap) { fontStyle = FontStyle.Bold };
            centeredBold = new GUIStyle(noWrapBold) { alignment = TextAnchor.MiddleCenter };
            rightAlign = new GUIStyle(noWrap) { alignment = TextAnchor.MiddleRight };
            richText = new GUIStyle(noWrap) { richText = true };
            wrappedText = new GUIStyle(noWrap) { wordWrap = true };
            routeText = new GUIStyle(wrappedText) { richText = true };
            routeDistance = new GUIStyle(rightAlign) { fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperRight };
            panel = new GUIStyle { padding = new RectOffset(10, 10, 8, 8), margin = new RectOffset() };
            button = new GUIStyle(GUI.skin.button) { wordWrap = false, alignment = TextAnchor.MiddleCenter };
        }

        public static void SetFontSize(int fontSize, int padding)
        {
            Padding = Mathf.Clamp(padding, 0, 16);
            if (appliedFontSize == fontSize && appliedPadding == Padding) return;
            appliedFontSize = fontSize;
            appliedPadding = Padding;
            foreach (var style in new[] { noWrap, noWrapBold, centeredBold, rightAlign, richText })
            {
                style.fontSize = fontSize;
                style.fixedHeight = fontSize + 6;
                style.margin = new RectOffset();
                style.padding = new RectOffset();
                style.normal.textColor = Color.white;
            }
            foreach (var style in new[] { wrappedText, routeText, routeDistance })
            {
                style.fontSize = fontSize;
                style.fixedHeight = 0;
                style.margin = new RectOffset();
                style.padding = new RectOffset();
                style.normal.textColor = Color.white;
            }
            // Buttons keep the skin's own colours, but take the HUD's size and proportional
            // padding so they shrink with a small font instead of staying at the skin's default.
            var sides = Mathf.Max(4, Mathf.RoundToInt(fontSize * 0.6f));
            var ends = Mathf.Max(2, Mathf.RoundToInt(fontSize * 0.25f));
            button.fontSize = fontSize;
            button.fixedHeight = 0;
            button.padding = new RectOffset(sides, sides, ends, ends);
            button.margin = new RectOffset(0, 0, 0, 0);
        }

        /// <summary>A button's natural width at the current font size, including its padding.</summary>
        public static float ButtonWidth(string text) => TextWidth(text, button) + 2;

        public static float TextWidth(string text, GUIStyle style)
        {
            measurement.text = text;
            return Mathf.Ceil(style.CalcSize(measurement).x) + 1;
        }

        public static float TextHeight(string text, GUIStyle style, float width)
        {
            measurement.text = text;
            return Mathf.Ceil(style.CalcHeight(measurement, width));
        }

        /// <summary>The unrounded height GUILayout would give a wrapped label.</summary>
        public static float WrappedHeight(string text, GUIStyle style, float width)
        {
            measurement.text = text;
            return style.CalcHeight(measurement, width);
        }
    }

    public class Overlay : MonoBehaviour
    {
        public static int ColumnSpacing => Styles.ColumnGap;
        public static Overlay? instance;
        private readonly HudWindow mainWindow = new HudWindow(320);
        private readonly HudWindow graphWindow = new HudWindow(400);
        private readonly HudWindow metricsWindow = new HudWindow(320, 80);
        private bool showMetrics, dockMetrics, metricsDetached;
        private float metricsWidth, metricsBackground, metricsContent;
        private IReadOnlyList<List<int>> metricColumns = Array.Empty<List<int>>();
        private bool layoutReady, showMain, showGraph, dockGraph, showEvents, compact, drawMetrics, drawCarList;
        private float innerWidth;
        private int fontSize, columns;
        private string identity = "", summary = "";
        private (int count, double length, double tonnes, bool feet) lastSummary;
        private string lastSummaryText = "";
        private string guidance = "";
        private float guidanceHeight, graphGuidanceHeight;
        private TrainCar? identityCar;
        private DV.ThingTypes.TrainCarType identityType;
        private string identityId = "", identityRole = "";
        private TrainCar? sampledCar;
        private Rect mainRect, graphRect, metricsRect;
        private float background, content, graphBackground, graphContent;
        private bool locked;
        private string routeActionLabel = "", metricsActionLabel = "";
        private Action drawMain = null!, drawGraph = null!, toggleRoute = null!, drawMetricContent = null!, toggleMetrics = null!;
        private readonly List<(string label, string value, float labelWidth, float valueWidth)> metrics =
            new List<(string, string, float, float)>();
        private IDataProvider[] ordered = Array.Empty<IDataProvider>();
        private int registryRevision = -1, metricFont, metricColumnCount, metricLines;
        private bool metricCompact;
        private readonly List<Rect> metricCells = new List<Rect>();
        private readonly List<RouteEvent> visible = new List<RouteEvent>();
        private readonly List<float> heights = new List<float>();
        private readonly List<string> expired = new List<string>();
        private Dictionary<string, (RouteEvent source, string description, float height)> nextRowCache =
            new Dictionary<string, (RouteEvent, string, float)>(StringComparer.Ordinal);
        private readonly List<(string distance, string description, float height, RouteEvent source)> eventRows =
            new List<(string, string, float, RouteEvent)>();
        private readonly Dictionary<string, (RouteEvent source, int state, string text)> eventSpeedText =
            new Dictionary<string, (RouteEvent, int, string)>(StringComparer.Ordinal);
        private Dictionary<string, (RouteEvent source, string description, float height)> eventRowCache =
            new Dictionary<string, (RouteEvent, string, float)>(StringComparer.Ordinal);
        private RouteListLayout eventListLayout = new RouteListLayout(Array.Empty<float>());
        private RouteSnapshot<RailTrack>? eventSnapshot;
        private float eventDistanceWidth, eventDescriptionWidth, eventCapturedWidth;
        private int eventFontSize, eventPadding, eventFilterKey;
        private Settings.TrackInfoSettings.EventDistanceUnits eventDistanceUnits;
        private string eventHeading = "";
        private readonly string[] eventFooter = { "", "", "", "" };
        private float EventFooterHeight => eventFooter.Length * (fontSize + 6) + Styles.Padding * 2;
        private readonly Settings.TrainInfoSettings trainSettings = new Settings.TrainInfoSettings();

        public void Start()
        {
            instance = this;
            drawMain = DrawMainContent;
            drawGraph = DrawDetachedGraph;
            toggleRoute = ToggleRouteWindow;
            drawMetricContent = DrawMetrics;
            toggleMetrics = () => SetMetricsWindow(!Main.settings.layoutSettings.popOutMetrics);
        }
        public void OnGUI()
        {
            if (!Main.enabled || drawMain == null) { Release(); layoutReady = false; return; }
            if (!layoutReady && Event.current.type != EventType.Layout) return;
            if (Event.current.type == EventType.Layout)
                using (HudTimings.Measure(HudTimingStage.DrawLayout)) CaptureLayout();
            if (showMain)
            {
                using var timing = HudTimings.Measure(HudTimingStage.DrawMain);
                var allowStart = mainWindow.OwnsInput || ((!showGraph || !graphRect.Contains(Event.current.mousePosition))
                    && (!showMetrics || !metricsRect.Contains(Event.current.mousePosition)));
                mainWindow.Draw(ref mainRect, identity, background, content, locked, allowStart, drawMain,
                    routeActionLabel, toggleRoute, metricsActionLabel, toggleMetrics,
                    showEvents ? EventFooterHeight + (fontSize + 6) * 2 : 0);
                if (showEvents) mainWindow.DrawFooter(eventFooter, fontSize + 6, content);
                Main.settings.hudPosition = mainRect.position;
                if (metricsDetached) Main.settings.detailsSize = mainRect.size;
                else if (compact) Main.settings.compactSize = mainRect.size;
                else Main.settings.hudSize = mainRect.size;
            }
            else mainWindow.Release();
            if (showGraph)
            {
                using var timing = HudTimings.Measure(HudTimingStage.DrawGraph);
                graphWindow.Draw(ref graphRect, "Track ahead", graphBackground, graphContent, locked,
                    !showMetrics || !metricsRect.Contains(Event.current.mousePosition) || graphWindow.OwnsInput,
                    drawGraph, trimHeaderBottom: 2);
                Main.settings.graphPosition = graphRect.position;
                Main.settings.graphSize = graphRect.size;
            }
            else graphWindow.Release();
            if (showMetrics)
            {
                using var timing = HudTimings.Measure(HudTimingStage.DrawMetrics);
                metricsWindow.Draw(ref metricsRect, compact ? "Metrics · columns" : "Metrics · tape", metricsBackground,
                    metricsContent, locked, true, drawMetricContent);
                Main.settings.metricsPosition = metricsRect.position;
                Main.settings.metricsSize = metricsRect.size;
            }
            else metricsWindow.Release();
        }
        private static void SetMetricsWindow(bool detached)
        {
            Main.settings.layoutSettings.popOutMetrics = detached;
            Main.settings.layoutSettings.showMetricsWindow = true;
            if (!detached) Main.settings.layoutSettings.showHud = true;
            Main.RequestSettingsSave();
        }
        private static void ToggleRouteWindow() => SetRouteWindow(!Main.settings.layoutSettings.popOutGraph);
        private static void SetRouteWindow(bool detached)
        {
            var layout = Main.settings.layoutSettings;
            layout.popOutGraph = detached;
            layout.showGraphWindow = true;
            // An explicit graph action makes the graph visible even after selecting event-list-only mode.
            if (layout.routeDisplay == Settings.LayoutSettings.RouteDisplay.EventList)
                layout.routeDisplay = Settings.LayoutSettings.RouteDisplay.GraphAndEvents;
            if (!detached) layout.showHud = true;
            Main.RequestSettingsSave();
            // Visibility/content changes are applied at the next Layout, never mid-event.
        }
        private void CaptureLayout()
        {
            var settings = Main.settings;
            settings.ClampLayout();
            var layout = settings.layoutSettings;
            compact = layout.displayMode == Settings.LayoutSettings.DisplayMode.Compact;
            columns = layout.columns;
            metricsDetached = layout.popOutMetrics;
            mainRect = mainWindow.Clamp(new Rect(settings.hudPosition, metricsDetached ? settings.detailsSize : compact ? settings.compactSize : settings.hudSize));
            graphRect = graphWindow.Clamp(new Rect(settings.graphPosition, settings.graphSize));
            metricsRect = metricsWindow.Clamp(new Rect(settings.metricsPosition, settings.metricsSize));
            if (settings.placeHudTopRight)
            {
                mainRect = mainWindow.TopRight(mainRect);
                settings.hudPosition = mainRect.position;
                settings.placeHudTopRight = false;
                Main.RequestSettingsSave();
            }
            if (settings.placeGraphTopRight)
            {
                graphRect.position = new Vector2(Mathf.Max(0, Screen.width - graphRect.width - 10),
                    Mathf.Max(10, Mathf.Min(mainRect.yMax + 10, Screen.height - graphRect.height - 10)));
                graphRect = graphWindow.Clamp(graphRect);
                settings.graphPosition = graphRect.position;
                settings.placeGraphTopRight = false;
                Main.RequestSettingsSave();
            }
            if (settings.placeMetricsTopRight && layout.popOutMetrics)
            {
                metricsRect = metricsWindow.TopRight(metricsRect);
                // Keep existing window headers reachable when opening the third section.
                metricsRect.y = Mathf.Max(10, Mathf.Min((layout.popOutGraph ? graphRect.yMax : mainRect.yMax) + 10,
                    Screen.height - metricsRect.height - 10));
                metricsRect = metricsWindow.Clamp(metricsRect);
                settings.metricsPosition = metricsRect.position;
                settings.placeMetricsTopRight = false;
                Main.RequestSettingsSave();
            }
            fontSize = layout.fontSize;
            Styles.SetFontSize(fontSize, layout.windowPadding);
            innerWidth = Math.Max(1, mainRect.width - Styles.ContentInset);
            metricsWidth = Math.Max(1, (layout.popOutMetrics ? metricsRect.width : mainRect.width) - Styles.ContentInset);
            background = layout.backgroundOpacity; content = layout.contentOpacity;
            graphBackground = layout.graphBackgroundOpacity; graphContent = layout.graphContentOpacity;
            metricsBackground = layout.metricsBackgroundOpacity; metricsContent = layout.metricsContentOpacity;
            locked = settings.lockPosition;
            RouteMonitor.PlotBackgroundOpacity = layout.popOutGraph ? graphBackground : background;
            showMain = layout.showHud;
            routeActionLabel = !settings.trackInfoSettings.enabled ? "" : layout.popOutGraph ? "Attach route" : "Detach route";
            showGraph = settings.trackInfoSettings.enabled && layout.popOutGraph && layout.showGraphWindow;
            dockGraph = settings.trackInfoSettings.enabled && !layout.popOutGraph
                && layout.routeDisplay != Settings.LayoutSettings.RouteDisplay.EventList;
            showEvents = settings.trackInfoSettings.enabled && layout.routeDisplay != Settings.LayoutSettings.RouteDisplay.Graph;
            drawMetrics = settings.drivingInfoSettings.enabled;
            showMetrics = drawMetrics && layout.popOutMetrics && layout.showMetricsWindow;
            dockMetrics = drawMetrics && !layout.popOutMetrics;
            metricsActionLabel = drawMetrics ? (layout.popOutMetrics ? "Attach metrics" : "Detach metrics") : "";
            sampledCar = PlayerManager.Car ? PlayerManager.Car : PlayerManager.LastLoco;
            CaptureIdentity(metricsDetached && layout.popOutGraph ? "DETAILS" : compact ? "HUD" : "DRIVING");
            CopyTrainSettings();
            summary = showMain ? BuildTrainSummary() : "";
            guidance = ManagerGuidance.Text;
            guidanceHeight = graphGuidanceHeight = 0;
            if (guidance.Length > 0)
            {
                if (showMain) guidanceHeight = Styles.WrappedHeight(guidance, Styles.wrappedText, innerWidth);
                if (showGraph) graphGuidanceHeight = Styles.WrappedHeight(guidance, Styles.wrappedText, graphRect.width - Styles.ContentInset);
            }
            if (showMain && drawCarList) CarList.PrepareLayout(trainSettings, innerWidth);
            var route = RouteMonitorService.Current;
            if ((showMain && dockGraph) || showGraph)
                RouteMonitor.PrepareLayout(route,
                    showGraph ? graphRect.width - Styles.ContentInset : innerWidth, fontSize, layout);
            if (showMain && showEvents) CaptureEventRows(route);
            CaptureMetrics(settings.drivingInfoSettings);
            layoutReady = true;
        }
        private void CaptureIdentity(string role)
        {
            var id = sampledCar != null ? sampledCar.ID : "";
            var type = sampledCar != null ? sampledCar.carType : default;
            if (identity.Length > 0 && identityCar == sampledCar && identityId == id
                && identityType == type && identityRole == role) return;
            identityCar = sampledCar; identityId = id; identityType = type; identityRole = role;
            identity = role + (sampledCar != null ? $"  {id}  {type}" : "  No locomotive selected");
        }
        private void CaptureEventRows(RouteSnapshot<RailTrack> route)
        {
            var layout = Main.settings.layoutSettings;
            var filterKey = (layout.showTracks ? 1 : 0) | (layout.showJunctions ? 2 : 0)
                | (layout.showSpeeds ? 4 : 0) | (layout.showGrades ? 8 : 0) | (layout.showSignals ? 16 : 0)
                | (layout.showOtherSigns ? 32 : 0) | (layout.showOpposite ? 64 : 0)
                | (layout.showOtherBranchLimits ? 128 : 0) | (layout.showTrailingSwitches ? 256 : 0);
            var units = Main.settings.trackInfoSettings.distanceUnits;
            if (ReferenceEquals(eventSnapshot, route) && eventCapturedWidth == innerWidth
                && eventFontSize == fontSize && eventPadding == Styles.Padding
                && eventFilterKey == filterKey && eventDistanceUnits == units) return;
            using var timing = HudTimings.Measure(HudTimingStage.ListLayout);
            visible.Clear();
            var opposingHidden = 0;
            var filtered = 0;
            foreach (var item in route.Events)
            {
                if (!RouteListText.IsUpcoming(item) || RouteListText.IsHiddenRow(item)) continue;
                if (RouteMonitor.IsVisible(item)) visible.Add(item);
                else if (!item.AppliesToTravel && !layout.showOpposite) opposingHidden++;
                else filtered++;
            }
            eventHeading = $"Track events - {visible.Count}";
            eventFooter[0] = $"Mapped {RouteMonitor.EventDistance(route.ReachedDistance)} / {RouteMonitor.EventDistance(route.RequestedDistance)}"
                + " - " + RouteListText.Termination(route.Termination)
                + (route.IsCollecting && route.Termination != RouteWalkTermination.InProgress ? " - refreshing" : "");
            eventFooter[1] = visible.Count + " events - scroll for all"
                + (opposingHidden > 0 ? " - " + opposingHidden + " opposing hidden" : "")
                + (filtered > 0 ? " - " + filtered + " filtered" : "");
            var warning = RouteListText.CoverageWarning(route.EventCoverage);
            var signalWarning = RouteListText.SignalCoverageWarning(route.SignalCoverage);
            // All collection messages paint over a fixed footer; none participate in list layout.
            eventFooter[2] = warning.Length > 0 ? "<color=#FFBD59><b>Track signs: incomplete (see UMM)</b></color>" : "Track sign coverage: see UMM";
            eventFooter[3] = signalWarning.Length > 0 ? "<color=#FFBD59><b>" + signalWarning + "</b></color>" : "Signals: sample available";
            eventRows.Clear();
            var sameFont = eventFontSize == fontSize;
            // Keep this column independent of the current rows and countdown. Otherwise losing
            // the widest distance can rewrap every description and make a stationary list jump.
            if (!sameFont || eventSnapshot == null || eventDistanceUnits != units
                || eventSnapshot.RequestedDistance != route.RequestedDistance || eventCapturedWidth != innerWidth
                || eventPadding != Styles.Padding)
            {
                var distanceSample = RouteMonitor.EventDistance(route.RequestedDistance);
                distanceSample = new string(distanceSample.Select(c => char.IsDigit(c) ? '8' : c).ToArray());
                var shortSample = units == Settings.TrackInfoSettings.EventDistanceUnits.m ? "888.88 m"
                    : units == Settings.TrackInfoSettings.EventDistanceUnits.mi ? "88.88 mi" : "88.8 km";
                eventDistanceWidth = Mathf.Max(Styles.TextWidth(distanceSample, Styles.routeDistance),
                    Styles.TextWidth(shortSample, Styles.routeDistance));
            }
            foreach (var item in visible)
            {
                var distance = ""; // Format only when the row actually enters the viewport.
                var unchanged = eventRowCache.TryGetValue(item.Id, out var cached) && RouteListText.SameDescription(cached.source, item);
                eventRows.Add((distance, unchanged ? cached.description : RouteListText.Description(item), 0, item));
            }
            eventDistanceWidth = Mathf.Min(eventDistanceWidth, Mathf.Max(1, innerWidth - ColumnSpacing - 1));
            var descriptionWidth = Mathf.Max(1, innerWidth - eventDistanceWidth - ColumnSpacing);
            var sameWrapping = sameFont && eventDescriptionWidth == descriptionWidth;
            eventDescriptionWidth = descriptionWidth;
            heights.Clear();
            nextRowCache.Clear();
            for (var index = 0; index < eventRows.Count; index++)
            {
                var row = eventRows[index];
                var item = visible[index];
                var height = sameWrapping && eventRowCache.TryGetValue(item.Id, out var cached)
                    && cached.description == row.description ? cached.height
                    : Mathf.Max(fontSize + 6, Styles.TextHeight(row.description, Styles.routeText, eventDescriptionWidth));
                eventRows[index] = (row.distance, row.description, height, item);
                heights.Add(height + Mathf.Max(3, Styles.Padding));
                nextRowCache[item.Id] = (item, row.description, height);
            }
            // Only this generation survives: passed or filtered events cannot accumulate in a history cache.
            var previous = eventRowCache;
            eventRowCache = nextRowCache;
            nextRowCache = previous;
            nextRowCache.Clear();
            expired.Clear();
            foreach (var id in eventSpeedText.Keys)
                if (!eventRowCache.ContainsKey(id)) expired.Add(id);
            foreach (var id in expired) eventSpeedText.Remove(id);
            eventListLayout.Reset(heights);
            eventSnapshot = route;
            eventCapturedWidth = innerWidth;
            eventFontSize = fontSize;
            eventPadding = Styles.Padding;
            eventFilterKey = filterKey;
            eventDistanceUnits = units;
        }
        internal void InvalidateMetrics() => registryRevision = -1;

        private void CaptureMetrics(Settings.DrivingInfoSettings settings)
        {
            if (!showMetrics && !(showMain && dockMetrics)) return;
            var rebuild = registryRevision != Registry.Revision || metricFont != fontSize
                || metricColumnCount != columns || metricCompact != compact;
            if (rebuild)
            {
                ordered = settings.OrderedProviders().ToArray();
                metrics.Clear();
                metricCells.Clear();
                foreach (var provider in ordered)
                {
                    metrics.Add((provider.Label, "", Styles.TextWidth(provider.Label, Styles.noWrap), 0));
                    metricCells.Add(default);
                }
                if (compact)
                    metricColumns = MetricColumns.Arrange(ordered.Select(p => settings.GetProviderSettings(p).column).ToArray(),
                        ordered.Select(p => MetricGroups.Of(p.Label)).ToArray(), columns);
                registryRevision = Registry.Revision;
                metricFont = fontSize;
                metricColumnCount = columns;
                metricCompact = compact;
            }
            var line = fontSize + 6;
            metricLines = 0;
            var x = 0f;
            for (var i = 0; i < ordered.Length; i++)
            {
                var value = "--";
                if (sampledCar != null && ordered[i].TryGetFormatted(sampledCar, out var text) && !string.IsNullOrEmpty(text)) value = text;
                var m = metrics[i];
                if (m.value != value)
                {
                    m.value = value;
                    m.valueWidth = Styles.TextWidth(value, Styles.noWrapBold);
                    metrics[i] = m;
                }
                if (compact) continue;
                var width = Mathf.Min(metricsWidth, m.labelWidth + 5 + m.valueWidth);
                if (i == 0 || x + width > metricsWidth) { metricLines++; x = 0; }
                metricCells[i] = new Rect(x, (metricLines - 1) * line, width, line);
                x += width + ColumnSpacing;
            }
            if (!compact) return;
            var columnWidth = Mathf.Max(1, (metricsWidth - (columns - 1) * ColumnSpacing) / columns);
            for (var c = 0; c < metricColumns.Count; c++)
            {
                var column = metricColumns[c];
                metricLines = Math.Max(metricLines, column.Count);
                for (var row = 0; row < column.Count; row++)
                    metricCells[column[row]] = new Rect(c * (columnWidth + ColumnSpacing), row * line, columnWidth, line);
            }
        }
        private void DrawDetachedGraph()
        {
            if (guidance.Length > 0)
                FlowLabel(guidance, Styles.wrappedText, graphRect.width - Styles.ContentInset, graphGuidanceHeight);
            RouteMonitor.DrawPassive();
        }

        private void DrawMainContent()
        {
            if (dockMetrics) DrawMetrics();
            if (guidance.Length > 0 && (dockGraph || showEvents || !showGraph))
                FlowLabel(guidance, Styles.wrappedText, innerWidth, guidanceHeight);
            if (dockGraph) { HudFlow.Space(2); RouteMonitor.DrawPassive(); }
            if (summary.Length > 0) { HudFlow.Space(4); FlowLabel(summary, Styles.noWrap, innerWidth, fontSize + 6); }
            if (drawCarList) CarList.DrawCarList(mainWindow.VisibleContentTop, mainWindow.VisibleContentBottom);
            if (showEvents)
            {
                DrawEvents();
                // A constant tail lets the final event scroll clear of the overlay in every state.
                HudFlow.Space(EventFooterHeight);
            }
        }
        private static void FlowLabel(string text, GUIStyle style, float width, float height)
        {
            var area = HudFlow.Take(width, height);
            if (Event.current.type == EventType.Repaint) GUI.Label(area, text, style);
        }
        private void DrawMetrics()
        {
            if (metricLines == 0) return;
            var height = metricLines * (fontSize + 6);
            var area = HudFlow.Take(metricsWidth, height);
            if (Event.current.type != EventType.Repaint) return;
            var window = metricsDetached ? metricsWindow : mainWindow;
            for (var i = 0; i < metrics.Count; i++)
            {
                var cell = metricCells[i];
                cell.x += area.x;
                cell.y += area.y;
                if (cell.yMax < window.VisibleContentTop || cell.y > window.VisibleContentBottom) continue;
                var metric = metrics[i];
                var valueWidth = Mathf.Min(metric.valueWidth, Mathf.Max(1, cell.width - 6));
                var labelWidth = Mathf.Min(metric.labelWidth, Mathf.Max(1, cell.width - valueWidth - 5));
                GUI.Label(new Rect(cell.x, cell.y, labelWidth, cell.height), metric.label, Styles.noWrap);
                var x = compact ? cell.xMax - valueWidth : cell.x + labelWidth + 5;
                GUI.Label(new Rect(x, cell.y, valueWidth, cell.height), metric.value, Styles.noWrapBold);
            }
            if (!compact || columns < 2) return;
            var columnWidth = Mathf.Max(1, (metricsWidth - (columns - 1) * ColumnSpacing) / columns);
            var saved = GUI.color;
            GUI.color = new Color(0.8f, 0.86f, 0.9f, saved.a * 0.36f);
            for (var c = 1; c < columns; c++)
            {
                var x = Mathf.Floor(area.x + c * (columnWidth + ColumnSpacing) - ColumnSpacing / 2f);
                GUI.DrawTexture(new Rect(x, area.y + 1, 1, area.height - 2), Texture2D.whiteTexture);
            }
            GUI.color = saved;
        }
        private void DrawEvents()
        {
            HudFlow.Space(4);
            FlowLabel(eventHeading, Styles.noWrapBold, innerWidth, fontSize + 6);
            HudFlow.Space(4);
            // One passive area represents the complete list. Wrapped rows are frozen at Layout;
            // only rows inside the existing window's scroll viewport need repainting.
            var area = HudFlow.Take(innerWidth, eventListLayout.Height);
            if (Event.current.type != EventType.Repaint) return;
            // Both the reserved area and HudWindow's scroll offsets use content coordinates.
            // Subtracting the area's origin also handles metrics/graph/header content above it.
            var visible = eventListLayout.VisibleRows(mainWindow.VisibleContentTop - area.y,
                mainWindow.VisibleContentBottom - area.y);
            for (var index = visible.first; index < visible.first + visible.count; index++)
            {
                var row = eventRows[index];
                if (row.distance.Length == 0)
                {
                    row.distance = RouteMonitor.EventDistance(row.source.Distance);
                    eventRows[index] = row;
                }
                var y = area.y + eventListLayout.Top(index);
                var description = row.description;
                var item = row.source;
                if (item.Kind == RouteEventKind.Speed && item.AppliesToTravel && item.SpeedLimitKph.HasValue)
                {
                    var speed = NativeTelemetry.SpeedKph;
                    var state = (int)RouteSpeed.Compare(speed, item.SpeedLimitKph)
                        | ((int)RouteSpeed.Compare(speed, item.AlternateSpeedLimitKph) << 3);
                    if (!eventSpeedText.TryGetValue(item.Id, out var cached) || cached.state != state
                        || !RouteListText.SameDescription(cached.source, item))
                    {
                        cached = (item, state, RouteListText.Description(item, speed));
                        eventSpeedText[item.Id] = cached;
                    }
                    description = cached.text;
                }
                GUI.Label(new Rect(area.x, y, eventDistanceWidth, row.height), row.distance, Styles.routeDistance);
                GUI.Label(new Rect(area.x + eventDistanceWidth + ColumnSpacing, y, eventDescriptionWidth, row.height),
                    description, Styles.routeText);
            }
        }
        private void CopyTrainSettings()
        {
            var live = Main.settings.trainInfoSettings;
            trainSettings.enabled = live.enabled; trainSettings.showTrainInfo = live.showTrainInfo;
            trainSettings.lengthUnits = live.lengthUnits; trainSettings.showCarList = live.showCarList;
            trainSettings.updatePeriod = live.updatePeriod; trainSettings.groupCarsByJob = live.groupCarsByJob;
            trainSettings.showCarStress = live.showCarStress; trainSettings.showCarJobs = live.showCarJobs;
            trainSettings.showCarDestinations = live.showCarDestinations; trainSettings.showCarBrakeStatus = live.showCarBrakeStatus;
            drawCarList = live.enabled && live.showCarList;
        }
        private string BuildTrainSummary()
        {
            var train = sampledCar?.trainset;
            if (!trainSettings.enabled || !trainSettings.showTrainInfo || train == null) return "";
            var feet = trainSettings.lengthUnits == Settings.TrainInfoSettings.LengthUnits.ft;
            var sample = (count: train.cars.Count, length: (double)train.OverallLength(), tonnes: (double)(train.TotalMass() / 1000), feet);
            if (sample != lastSummary || lastSummaryText.Length == 0)
            {
                var length = feet ? $"{new Quantities.Length(sample.length).In(Foot):F0} ft" : $"{sample.length:F0} m";
                lastSummaryText = $"Train · {sample.count} cars · {length} · {sample.tonnes:F0} t total";
                lastSummary = sample;
            }
            return lastSummaryText;
        }
        public void ResetPosition() { Release(); layoutReady = false; }
        private void Release() { mainWindow.Release(); graphWindow.Release(); metricsWindow.Release(); }
        public void OnDisable()
        {
            Release();
            RouteMonitor.ReleaseTextures();
            layoutReady = false;
            if (instance == this) instance = null;
        }
        public void OnApplicationQuit() => Main.SavePendingSettings(force: true);
    }
}
