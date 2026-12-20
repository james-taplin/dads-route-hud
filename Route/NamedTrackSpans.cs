using System;
using System.Collections.Generic;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>
    /// The route lengths that run on named yard tracks (GF · C3LP), for colouring the map line.
    /// Each track entry runs from its own distance to the next track entry, or to the end of the
    /// mapped route. Pure, so it is computed once per snapshot rather than per frame.
    /// </summary>
    public sealed class NamedTrackSpans
    {
        private readonly List<double> starts = new List<double>();
        private readonly List<double> ends = new List<double>();

        public int Count => starts.Count;
        public double Start(int index) => starts[index];
        public double End(int index) => ends[index];

        /// <param name="events">Snapshot events, sorted by distance.</param>
        public NamedTrackSpans(IReadOnlyList<RouteEvent> events, double reachedDistance)
        {
            RouteEvent? open = null;
            foreach (var item in events)
            {
                if (item.Kind != RouteEventKind.Track) continue;
                if (open != null) Add(open.Value.Distance, item.Distance);
                open = item.NamedTrack ? item : (RouteEvent?)null;
            }
            if (open != null) Add(open.Value.Distance, reachedDistance);
        }

        private void Add(double start, double end)
        {
            if (!(end > start)) return;
            // Consecutive named tracks join into one span.
            if (starts.Count > 0 && ends[ends.Count - 1] >= start) { ends[ends.Count - 1] = Math.Max(ends[ends.Count - 1], end); return; }
            starts.Add(start);
            ends.Add(end);
        }

        public bool Contains(double distance)
        {
            var lo = 0;
            var hi = starts.Count - 1;
            while (lo <= hi)
            {
                var middle = lo + (hi - lo) / 2;
                if (distance < starts[middle]) hi = middle - 1;
                else if (distance >= ends[middle]) lo = middle + 1;
                else return true;
            }
            return false;
        }

        /// <summary>Span edges strictly inside (from, to), in order, for splitting a line segment.</summary>
        public void EdgesBetween(double from, double to, List<double> into)
        {
            into.Clear();
            for (var index = 0; index < starts.Count; index++)
            {
                if (starts[index] >= to) break;
                if (starts[index] > from) into.Add(starts[index]);
                if (ends[index] > from && ends[index] < to) into.Add(ends[index]);
            }
        }
    }
}
