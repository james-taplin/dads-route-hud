using System;
using System.Collections.Generic;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>Projects a retained capture from a later position without mutating it.</summary>
    public static class RouteSnapshotView
    {
        private const string TailPending = "tail refresh pending";
        private const string LoopPending = "captured loop boundary; refresh from current position pending";

        public static RouteSnapshot<TTrack> Shift<TTrack>(RouteSnapshot<TTrack> snapshot, double offset)
            where TTrack : notnull
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            if (double.IsNaN(offset) || double.IsInfinity(offset) || offset < 0)
                throw new ArgumentOutOfRangeException(nameof(offset));
            if (offset == 0) return snapshot;

            var firstEvent = FirstEventAtOrAfter(snapshot.Events, offset);
            RouteEvent? origin = null;
            // Keep the track under the train at the origin, as a fresh capture has it, so the map
            // still knows which track the first length is on. The list never shows a track at 0.
            if (offset < snapshot.ReachedDistance && (firstEvent >= snapshot.Events.Count
                || snapshot.Events[firstEvent].Distance > offset || snapshot.Events[firstEvent].Kind != RouteEventKind.Track))
                for (var index = firstEvent - 1; index >= 0; index--)
                    if (snapshot.Events[index].Kind == RouteEventKind.Track)
                    {
                        origin = snapshot.Events[index].At(0);
                        break;
                    }
            var events = new Window<RouteEvent>(snapshot.Events, firstEvent, offset, ShiftEvent, origin);
            var firstInterval = 0;
            while (firstInterval < snapshot.Intervals.Count && snapshot.Intervals[firstInterval].EndDistance <= offset)
                firstInterval++;
            var intervals = new Window<RouteInterval<TTrack>>(snapshot.Intervals, firstInterval, offset, ShiftInterval);

            var points = snapshot.Profile;
            var firstPoint = 0;
            while (firstPoint < points.Count && points[firstPoint].Distance < offset) firstPoint++;
            RouteProfilePoint? start = null;
            if (firstPoint > 0 && firstPoint < points.Count && points[firstPoint].Distance > offset)
            {
                var previous = points[firstPoint - 1];
                var point = points[firstPoint];
                var fraction = (offset - previous.Distance) / (point.Distance - previous.Distance);
                start = new RouteProfilePoint(0,
                    previous.Elevation + fraction * (point.Elevation - previous.Elevation),
                    previous.GradePercent + fraction * (point.GradePercent - previous.GradePercent));
            }
            var profile = new Window<RouteProfilePoint>(points, firstPoint, offset, ShiftPoint, start);

            var tailPending = snapshot.Termination == RouteWalkTermination.HorizonReached
                || snapshot.Termination == RouteWalkTermination.LoopClosed;
            var pendingMessage = snapshot.Termination == RouteWalkTermination.LoopClosed ? LoopPending : TailPending;
            var eventCoverage = snapshot.EventCoverage;
            if (tailPending && eventCoverage.IndexOf(pendingMessage, StringComparison.OrdinalIgnoreCase) < 0)
                eventCoverage = eventCoverage.Length == 0 ? pendingMessage : eventCoverage + "; " + pendingMessage;
            return new RouteSnapshot<TTrack>(snapshot, Math.Max(0, snapshot.ReachedDistance - offset), intervals,
                events, profile, snapshot.IsCollecting || tailPending, eventCoverage,
                snapshot.SignalCoverage, snapshot.Diagnostics, snapshot.UpdatedAtUtc);
        }

        private static RouteEvent ShiftEvent(RouteEvent item, double offset) => item.At(item.Distance - offset);
        private static RouteProfilePoint ShiftPoint(RouteProfilePoint point, double offset) =>
            new RouteProfilePoint(point.Distance - offset, point.Elevation, point.GradePercent);

        private static RouteInterval<T> ShiftInterval<T>(RouteInterval<T> interval, double offset) where T : notnull
        {
            var clipped = Math.Max(interval.StartDistance, offset);
            var progress = clipped - interval.StartDistance;
            var nativeStart = interval.StartSpan + (interval.Forward ? progress : -progress);
            return new RouteInterval<T>(interval.Track, interval.Forward, nativeStart,
                interval.EndSpan, clipped - offset, interval.EndDistance - offset);
        }

        // Keep the original immutable collection alive, never a mutable scratch buffer.
        private sealed class Window<T> : IReadOnlyList<T> where T : struct
        {
            private readonly IReadOnlyList<T> source;
            private readonly int first;
            private readonly double offset;
            private readonly Func<T, double, T> project;
            private readonly T? origin;
            public Window(IReadOnlyList<T> source, int first, double offset, Func<T, double, T> project, T? origin = null)
            {
                this.source = source;
                this.first = first;
                this.offset = offset;
                this.project = project;
                this.origin = origin;
            }
            public int Count => source.Count - first + (origin.HasValue ? 1 : 0);
            public T this[int index]
            {
                get
                {
                    if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
                    if (origin.HasValue)
                    {
                        if (index == 0) return origin.Value;
                        index--;
                    }
                    return project(source[first + index], offset);
                }
            }
            public IEnumerator<T> GetEnumerator()
            {
                for (var i = 0; i < Count; i++) yield return this[i];
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private static int FirstEventAtOrAfter(IReadOnlyList<RouteEvent> events, double distance)
        {
            var low = 0;
            var high = events.Count;
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (events[middle].Distance < distance) low = middle + 1;
                else high = middle;
            }
            return low;
        }
    }
}
