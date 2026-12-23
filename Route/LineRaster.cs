using System;
using System.Collections.Generic;

namespace DvMod.HeadsUpDisplay
{
    /// <summary>
    /// Marks the pixels a rotated line quad covers, using the GPU's own rule: a pixel is lit when
    /// its centre is inside, with top and left edges included. The map can then draw hundreds of
    /// lines once per route sample rather than once per frame, with the same result on screen.
    /// </summary>
    public sealed class LineRaster
    {
        // Direct3D snaps corners to 1/256 pixel before it tests pixel centres.
        private const double SubPixels = 256;
        private readonly List<int> lit = new List<int>();
        private readonly double[] xs = new double[4], ys = new double[4];
        private byte[] inks = Array.Empty<byte>();
        public int Width { get; private set; }
        public int Height { get; private set; }

        /// <summary>Lit cells as row * Width + column, each listed once.</summary>
        public IReadOnlyList<int> Lit => lit;
        public byte Ink(int cell) => inks[cell];
        public byte Ink(int column, int row) => inks[row * Width + column];

        public void Reset(int width, int height)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            foreach (var cell in lit) inks[cell] = 0;
            lit.Clear();
            Width = width;
            Height = height;
            if (inks.Length < width * height) inks = new byte[width * height];
        }

        /// <summary>Later lines replace the ink of earlier ones, as later draws do.</summary>
        public void Line(double x1, double y1, double x2, double y2, double thickness, byte ink)
        {
            if (ink == 0) throw new ArgumentOutOfRangeException(nameof(ink));
            var dx = x2 - x1;
            var dy = y2 - y1;
            var length = Math.Sqrt(dx * dx + dy * dy);
            if (!(length > 0) || double.IsInfinity(length) || !(thickness > 0)) return;
            var sideX = -dy / length * thickness / 2;
            var sideY = dx / length * thickness / 2;
            Corner(0, x1 - sideX, y1 - sideY);
            Corner(1, x2 - sideX, y2 - sideY);
            Corner(2, x2 + sideX, y2 + sideY);
            Corner(3, x1 + sideX, y1 + sideY);
            var left = Math.Min(Math.Min(xs[0], xs[1]), Math.Min(xs[2], xs[3]));
            var right = Math.Max(Math.Max(xs[0], xs[1]), Math.Max(xs[2], xs[3]));
            var last = Math.Min(Width, FirstCentre(right));
            for (var column = Math.Max(0, FirstCentre(left)); column < last; column++)
            {
                var centre = column + 0.5;
                var top = double.PositiveInfinity;
                var bottom = double.NegativeInfinity;
                for (var from = 0; from < 4; from++)
                {
                    var to = (from + 1) & 3;
                    if (xs[from] == xs[to] || centre < Math.Min(xs[from], xs[to]) || centre > Math.Max(xs[from], xs[to])) continue;
                    var y = ys[from] + (ys[to] - ys[from]) * (centre - xs[from]) / (xs[to] - xs[from]);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
                if (!(bottom > top)) continue;
                var end = Math.Min(Height, FirstCentre(bottom));
                for (var row = Math.Max(0, FirstCentre(top)); row < end; row++)
                {
                    var cell = row * Width + column;
                    if (inks[cell] == 0) lit.Add(cell);
                    inks[cell] = ink;
                }
            }
        }

        private void Corner(int index, double x, double y)
        {
            xs[index] = Math.Round(x * SubPixels) / SubPixels;
            ys[index] = Math.Round(y * SubPixels) / SubPixels;
        }

        /// <summary>The first pixel whose centre is at or after this edge.</summary>
        private static int FirstCentre(double edge) =>
            (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, Math.Ceiling(edge - 0.5)));
    }
}
