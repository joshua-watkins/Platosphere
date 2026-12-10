using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;

namespace Platosphere.Core.Model.Export
{
    /// <summary>What an SVG map shows, and how.</summary>
    public sealed record SvgMapOptions
    {
        /// <summary>One of <see cref="SvgMap.ProjectionNames"/>.</summary>
        public string Projection { get; init; } = "Plate carrée";

        /// <summary>The longitude at the map's centre, in degrees.</summary>
        public float CentreLongitude { get; init; }

        /// <summary>The latitude at the map's centre, for orthographic, in degrees.</summary>
        public float CentreLatitude { get; init; }

        /// <summary>The map's width in pixels; its height follows from the projection.</summary>
        public int Width { get; init; } = 2048;

        /// <summary>Kilometres between contour lines; every fifth, from sea level, is heavier.</summary>
        public float ContourInterval { get; init; } = 0.5f;

        /// <summary>Degrees between the graticule's lines, or 0 for none.</summary>
        public float GraticuleSpacing { get; init; } = 15;

        /// <summary>The narrowest and widest <see cref="Width"/>, in pixels.</summary>
        public const int MinWidth = 64, MaxWidth = 32768;
    }

    /// <summary>
    /// A generated world as an SVG map: the coastline, contour lines above and below sea level, a graticule and the
    /// map's outline, each a group an editor can restyle or hide. The lines are traced from the world's mesh (see
    /// <see cref="Contours"/>), so the map shows exactly the world generated, then projected and simplified to a
    /// tenth of a pixel.
    /// </summary>
    public static class SvgMap
    {
        /// <summary>How far, in pixels, a simplified line may stray from the traced one.</summary>
        public const float Tolerance = 0.1f;

        /// <summary>The projections a map can be drawn in, by name: each map projection, then orthographic.</summary>
        public static IReadOnlyList<string> ProjectionNames => MapView.ProjectionNames;

        /// <summary>The orthographic view's name: the globe as seen from far away, centred on the map's centre.</summary>
        public const string OrthographicName = MapView.OrthographicName;

        /// <param name="directions">Each vertex's direction from the centre (see <see cref="World.World.GetDirections"/>).</param>
        /// <param name="elevations">Each vertex's height, in km.</param>
        /// <param name="indices">Three vertex indices a triangle.</param>
        public static void Write(Stream stream, string name, SvgMapOptions options, float[] directions, float[] elevations, int[] indices)
        {
            ArgumentNullException.ThrowIfNull(stream);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(elevations);
            if (options.Width < SvgMapOptions.MinWidth || options.Width > SvgMapOptions.MaxWidth)
                throw new ArgumentOutOfRangeException(nameof(options), options.Width, $"The width must be from {SvgMapOptions.MinWidth} to {SvgMapOptions.MaxWidth} pixels.");

            MapView view = MapView.Create(options.Projection, options.CentreLongitude, options.CentreLatitude);
            float width = options.Width, height = MathF.Round(width / view.AspectRatio);
            Vector2 ToPixels(Vector2 p) => new Vector2((p.X + 1) / 2 * width, (1 - p.Y) / 2 * height);

            float lowest = elevations.Length == 0 ? 0 : elevations.Min(), highest = elevations.Length == 0 ? 0 : elevations.Max();
            List<(float Level, bool IsIndex)> levels = Contours.Levels(lowest, highest, options.ContourInterval);
            // Each level's lines, traced in parallel: each is a pass over every triangle.
            string[] contourPaths = new string[levels.Count];
            Parallel.For(0, levels.Count, i =>
                contourPaths[i] = PathData(Contours.Trace(directions, elevations, indices, levels[i].Level), view, ToPixels));
            string coast = PathData(Contours.Trace(directions, elevations, indices, 0), view, ToPixels);

            CultureInfo c = CultureInfo.InvariantCulture;
            using StreamWriter w = new StreamWriter(stream, new UTF8Encoding(false), 1 << 16, leaveOpen: true) { NewLine = "\n" };
            w.WriteLine(string.Create(c, $"""<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" viewBox="0 0 {width} {height}">"""));
            w.WriteLine($"  <title>{Escape(name)}</title>");
            w.WriteLine(string.Create(c, $"  <desc>{Escape(options.Projection)} map centred on {options.CentreLatitude:0.##}°, {options.CentreLongitude:0.##}°, from Platosphere: contours every {options.ContourInterval * 1000:0.##} m, every fifth heavier.</desc>"));
            w.WriteLine("""
                  <style>
                    .ocean { fill: #d6eaf8; stroke: none; }
                    .outline { fill: none; stroke: #333; stroke-width: 1; }
                    .graticule { fill: none; stroke: #999; stroke-width: 0.5; stroke-opacity: 0.6; }
                    .depth { fill: none; stroke: #2e86c1; stroke-width: 0.4; }
                    .height { fill: none; stroke: #a0522d; stroke-width: 0.4; }
                    .index { stroke-width: 0.9; }
                    .coast { fill: none; stroke: #111; stroke-width: 1.2; stroke-linejoin: round; }
                  </style>
                """.TrimEnd('\n'));
            string outline = PathData(view.Outline().Select(ToPixels).ToList(), closed: true);
            w.WriteLine($"""  <path id="ocean" class="ocean" d="{outline}"/>""");
            if (options.GraticuleSpacing > 0)
                w.WriteLine($"""  <path id="graticule" class="graticule" d="{PathData(Graticule(options.GraticuleSpacing), view, ToPixels)}"/>""");

            void Group(string id, string cssClass, bool below)
            {
                w.WriteLine($"""  <g id="{id}" class="{cssClass}">""");
                for (int i = 0; i < levels.Count; i++)
                    if (levels[i].Level < 0 == below && contourPaths[i].Length > 0)
                        w.WriteLine(string.Create(c, $"""    <path class="{(levels[i].IsIndex ? "index" : "")}" data-level="{levels[i].Level * 1000:0.##}" d="{contourPaths[i]}"/>""").Replace(" class=\"\"", ""));
                w.WriteLine("  </g>");
            }
            Group("depth-contours", "depth", below: true);
            Group("height-contours", "height", below: false);
            w.WriteLine($"""  <path id="coastline" class="coast" d="{coast}"/>""");
            w.WriteLine($"""  <path id="outline" class="outline" d="{outline}"/>""");
            w.WriteLine("</svg>");
        }

        /// <summary>Meridians and parallels every <paramref name="spacing"/> degrees, as lines a degree at a time.</summary>
        internal static List<GlobeLine> Graticule(float spacing)
        {
            static Vector3 Point(float longitude, float latitude)
            {
                float lon = longitude * MathF.PI / 180f, lat = latitude * MathF.PI / 180f;
                return new Vector3(MathF.Cos(lat) * MathF.Cos(lon), MathF.Cos(lat) * MathF.Sin(lon), MathF.Sin(lat));
            }
            List<GlobeLine> lines = new List<GlobeLine>();
            for (float longitude = -180; longitude < 180 - 1e-3f; longitude += spacing)
            {
                List<Vector3> meridian = new List<Vector3>();
                for (float latitude = -90; latitude <= 90; latitude += 1)
                    meridian.Add(Point(longitude, latitude));
                lines.Add(new GlobeLine(meridian, IsClosed: false));
            }
            for (float latitude = spacing; latitude < 90 - 1e-3f; latitude += spacing)
                foreach (float sign in new[] { 1f, -1f })
                {
                    List<Vector3> parallel = new List<Vector3>();
                    for (int longitude = -180; longitude < 180; longitude++)
                        parallel.Add(Point(longitude, sign * latitude));
                    lines.Add(new GlobeLine(parallel, IsClosed: true));
                }
            List<Vector3> equator = new List<Vector3>();
            for (int longitude = -180; longitude < 180; longitude++)
                equator.Add(Point(longitude, 0));
            lines.Add(new GlobeLine(equator, IsClosed: true));
            return lines;
        }

        /// <summary>Lines projected, cut, simplified and written as one path's data.</summary>
        private static string PathData(List<GlobeLine> lines, MapView view, Func<Vector2, Vector2> toPixels)
        {
            StringBuilder d = new StringBuilder();
            foreach (GlobeLine line in lines)
                foreach ((List<Vector2> points, bool closed) in view.Project(line))
                {
                    List<Vector2> pixels = Simplify(points.Select(toPixels).ToList(), Tolerance, closed);
                    if (pixels.Count >= 2)
                        Append(d, pixels, closed);
                }
            return d.ToString();
        }

        private static string PathData(List<Vector2> pixels, bool closed)
        {
            StringBuilder d = new StringBuilder();
            Append(d, pixels, closed);
            return d.ToString();
        }

        private static void Append(StringBuilder d, List<Vector2> pixels, bool closed)
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            if (d.Length > 0)
                d.Append(' ');
            d.Append('M').Append(Format(pixels[0].X)).Append(' ').Append(Format(pixels[0].Y));
            for (int i = 1; i < pixels.Count; i++)
                d.Append(i == 1 ? "L" : " ").Append(Format(pixels[i].X)).Append(' ').Append(Format(pixels[i].Y));
            if (closed)
                d.Append('Z');

            string Format(float value) => MathF.Round(value, 2).ToString("0.##", c);
        }

        /// <summary>
        /// Douglas–Peucker: keeps the points needed for the line to stay within <paramref name="tolerance"/> of the
        /// original. A closed line keeps its start and the point furthest from it, so it isn't flattened to nothing.
        /// </summary>
        internal static List<Vector2> Simplify(List<Vector2> points, float tolerance, bool closed)
        {
            if (points.Count <= 2)
                return points;
            bool[] keep = new bool[points.Count];
            keep[0] = keep[^1] = true;
            Stack<(int From, int To)> spans = new Stack<(int, int)>();
            if (closed)
            {
                int far = 0;
                float farthest = -1;
                for (int i = 1; i < points.Count; i++)
                    if (Vector2.DistanceSquared(points[0], points[i]) is float distance && distance > farthest)
                        (far, farthest) = (i, distance);
                keep[far] = true;
                spans.Push((0, far));
                spans.Push((far, points.Count - 1));
            }
            else
                spans.Push((0, points.Count - 1));
            while (spans.Count > 0)
            {
                (int from, int to) = spans.Pop();
                float worst = tolerance;
                int worstAt = -1;
                for (int i = from + 1; i < to; i++)
                {
                    float distance = DistanceToSegment(points[i], points[from], points[to]);
                    if (distance > worst)
                        (worst, worstAt) = (distance, i);
                }
                if (worstAt >= 0)
                {
                    keep[worstAt] = true;
                    spans.Push((from, worstAt));
                    spans.Push((worstAt, to));
                }
            }
            List<Vector2> kept = new List<Vector2>();
            for (int i = 0; i < points.Count; i++)
                if (keep[i])
                    kept.Add(points[i]);
            return kept;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lengthSquared = ab.LengthSquared();
            if (lengthSquared == 0)
                return Vector2.Distance(p, a);
            float t = Math.Clamp(Vector2.Dot(p - a, ab) / lengthSquared, 0, 1);
            return Vector2.Distance(p, a + t * ab);
        }

        private static string Escape(string text) => System.Security.SecurityElement.Escape(text ?? "");
    }
}
