using System;
using System.Collections.Generic;
using System.Numerics;

namespace Platosphere.Core.Model.Export
{
    /// <summary>
    /// How an SVG map shows the globe: which projection, centred where. It cuts lines where they leave the map (at
    /// the meridian behind the centre, or an orthographic view's horizon) and projects the pieces into image
    /// coordinates, −1 to 1 on both axes with +y north, as <see cref="Projection.Projection"/> does.
    /// </summary>
    internal abstract class MapView
    {
        /// <summary>Every projection an SVG map can use: the app's map projections, then orthographic.</summary>
        public static IReadOnlyList<string> ProjectionNames { get; } = MakeProjectionNames();

        public const string OrthographicName = "Orthographic";

        private static string[] MakeProjectionNames()
        {
            List<string> names = new List<string>();
            foreach (Projection.Projection projection in Projection.Projections.All)
                names.Add(projection.DisplayName);
            names.Add(OrthographicName);
            return names.ToArray();
        }

        /// <summary>
        /// The view for a projection by its shown name (one of <see cref="ProjectionNames"/>), centred on a longitude
        /// and, for orthographic, a latitude too, in degrees.
        /// </summary>
        public static MapView Create(string projectionName, float centreLongitude, float centreLatitude)
        {
            if (projectionName == OrthographicName)
                return new OrthographicView(centreLatitude, centreLongitude);
            foreach (Projection.Projection projection in Projection.Projections.All)
                if (projection.DisplayName == projectionName)
                    return new WorldView(projection, centreLongitude);
            throw new ArgumentOutOfRangeException(nameof(projectionName), projectionName, "Not a projection an SVG map can use.");
        }

        /// <summary>The map's width over its height: 2 for the world maps, 1 for orthographic.</summary>
        public abstract float AspectRatio { get; }

        /// <summary>The map's outline, closed, in image coordinates.</summary>
        public abstract IReadOnlyList<Vector2> Outline();

        /// <summary>
        /// A line's visible pieces, projected. A closed line that's never cut stays one closed piece; a cut one
        /// becomes open pieces, its start joined to its end where they meet.
        /// </summary>
        public List<(List<Vector2> Points, bool IsClosed)> Project(GlobeLine line)
        {
            ArgumentNullException.ThrowIfNull(line);
            List<List<Vector2>> pieces = new List<List<Vector2>>();
            List<Vector2> piece = null;
            int count = line.Points.Count, segments = line.IsClosed ? count : count - 1;
            bool everCut = false;
            Vector3 previous = Rotate(line.Points[0]);
            if (IsVisible(previous))
            {
                piece = new List<Vector2> { ToImage(previous) };
                pieces.Add(piece);
            }
            for (int i = 1; i <= segments; i++)
            {
                Vector3 next = Rotate(line.Points[i % count]);
                bool wasVisible = piece != null, isVisible = IsVisible(next);
                if (Cut(previous, next) is (Vector2 leaving, Vector2 entering))
                {
                    everCut = true;
                    if (wasVisible)
                        piece.Add(leaving);
                    piece = null;
                    if (isVisible)
                    {
                        piece = new List<Vector2> { entering };
                        pieces.Add(piece);
                    }
                }
                if (isVisible)
                {
                    if (piece == null) // Coming into view without a cut point (only at a grazing touch).
                    {
                        piece = new List<Vector2>();
                        pieces.Add(piece);
                    }
                    piece.Add(ToImage(next));
                }
                else
                    piece = null;
                previous = next;
            }

            if (line.IsClosed && !everCut && pieces.Count == 1)
            {
                pieces[0].RemoveAt(pieces[0].Count - 1); // The start, repeated at the end.
                return new List<(List<Vector2>, bool)> { (pieces[0], true) };
            }
            // A closed line cut somewhere: its last piece runs on into its first, so join them.
            if (line.IsClosed && pieces.Count > 1 && IsVisible(Rotate(line.Points[0])))
            {
                List<Vector2> last = pieces[^1];
                if (last.Count > 0 && last[^1] == pieces[0][0])
                {
                    last.RemoveAt(last.Count - 1);
                    last.AddRange(pieces[0]);
                    pieces.RemoveAt(0);
                }
            }
            List<(List<Vector2>, bool)> result = new List<(List<Vector2>, bool)>();
            foreach (List<Vector2> p in pieces)
                if (p.Count >= 2)
                    result.Add((p, false));
            return result;
        }

        /// <summary>A point turned so the map's centre is where the projection centres it.</summary>
        protected abstract Vector3 Rotate(Vector3 point);

        protected abstract bool IsVisible(Vector3 rotated);

        protected abstract Vector2 ToImage(Vector3 rotated);

        /// <summary>Where the segment leaves the map and comes back (on its other side), or null if it doesn't.</summary>
        protected abstract (Vector2 Leaving, Vector2 Entering)? Cut(Vector3 from, Vector3 to);

        protected static float Longitude(Vector3 p) => MathF.Atan2(p.Y, p.X) * 180f / MathF.PI;

        protected static float Latitude(Vector3 p) => MathF.Asin(Math.Clamp(p.Z / p.Length(), -1f, 1f)) * 180f / MathF.PI;
    }

    /// <summary>A whole-world projection, centred on a longitude: the meridian opposite is its left and right edges.</summary>
    internal sealed class WorldView(Projection.Projection projection, float centreLongitude) : MapView
    {
        private readonly float cos = MathF.Cos(-centreLongitude * MathF.PI / 180f), sin = MathF.Sin(-centreLongitude * MathF.PI / 180f);

        public override float AspectRatio => 2;

        public override IReadOnlyList<Vector2> Outline()
        {
            // Up the left edge, along the top, down the right edge, along the bottom, a degree at a time.
            List<Vector2> outline = new List<Vector2>();
            for (int lat = -90; lat < 90; lat++) outline.Add(Image(-180, lat));
            for (int lon = -180; lon < 180; lon++) outline.Add(Image(lon, 90));
            for (int lat = 90; lat > -90; lat--) outline.Add(Image(180, lat));
            for (int lon = 180; lon > -180; lon--) outline.Add(Image(lon, -90));
            return outline;
        }

        private Vector2 Image(float longitude, float latitude)
        {
            projection.CoordToImage(Math.Clamp(longitude, -180f, 180f), Math.Clamp(latitude, -90f, 90f), out float x, out float y);
            return new Vector2(x, y);
        }

        protected override Vector3 Rotate(Vector3 p) => new Vector3(p.X * cos - p.Y * sin, p.X * sin + p.Y * cos, p.Z);

        protected override bool IsVisible(Vector3 rotated) => true;

        protected override Vector2 ToImage(Vector3 rotated) => Image(Longitude(rotated), Latitude(rotated));

        protected override (Vector2 Leaving, Vector2 Entering)? Cut(Vector3 from, Vector3 to)
        {
            // Crossing the plane y = 0 behind the centre (x < 0) is crossing the edge meridian.
            if (from.Y < 0 == to.Y < 0 || from.Y == to.Y)
                return null;
            float t = from.Y / (from.Y - to.Y);
            Vector3 crossing = Vector3.Lerp(from, to, t);
            if (crossing.X >= 0)
                return null;
            float latitude = Latitude(crossing), side = from.Y < 0 ? -180f : 180f;
            return (Image(side, latitude), Image(-side, latitude));
        }
    }

    /// <summary>The globe seen from far away, centred on a point: the hemisphere facing it, to the horizon.</summary>
    internal sealed class OrthographicView : MapView
    {
        private readonly float cosLon, sinLon, cosLat, sinLat;

        public OrthographicView(float centreLatitude, float centreLongitude)
        {
            float lon = -centreLongitude * MathF.PI / 180f, lat = centreLatitude * MathF.PI / 180f;
            (cosLon, sinLon, cosLat, sinLat) = (MathF.Cos(lon), MathF.Sin(lon), MathF.Cos(lat), MathF.Sin(lat));
        }

        public override float AspectRatio => 1;

        public override IReadOnlyList<Vector2> Outline()
        {
            List<Vector2> circle = new List<Vector2>();
            for (int degree = 0; degree < 360; degree++)
                circle.Add(new Vector2(MathF.Cos(degree * MathF.PI / 180f), MathF.Sin(degree * MathF.PI / 180f)));
            return circle;
        }

        // About z, to bring the centre's longitude to 0; then about y, to bring its latitude to the equator. The
        // centre is then +x, facing the viewer; +y is east and +z north.
        protected override Vector3 Rotate(Vector3 p)
        {
            float x = p.X * cosLon - p.Y * sinLon, y = p.X * sinLon + p.Y * cosLon;
            return new Vector3(x * cosLat + p.Z * sinLat, y, -x * sinLat + p.Z * cosLat);
        }

        protected override bool IsVisible(Vector3 rotated) => rotated.X > 0;

        protected override Vector2 ToImage(Vector3 rotated)
        {
            Vector3 unit = Vector3.Normalize(rotated);
            return new Vector2(unit.Y, unit.Z);
        }

        protected override (Vector2 Leaving, Vector2 Entering)? Cut(Vector3 from, Vector3 to)
        {
            if (from.X > 0 == to.X > 0)
                return null;
            float t = from.X / (from.X - to.X);
            Vector3 horizon = Vector3.Lerp(from, to, t);
            horizon.X = 0;
            Vector2 point = horizon == Vector3.Zero ? Vector2.Zero : Vector2.Normalize(new Vector2(horizon.Y, horizon.Z));
            return (point, point);
        }
    }
}
