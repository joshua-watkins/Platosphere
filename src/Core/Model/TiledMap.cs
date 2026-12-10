using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Platosphere.Core.Model
{
    /// <summary>
    /// A plate carrée map that comes as a grid of equal tiles, read as one image: NASA's Blue Marble and GEBCO's
    /// maps come as eight 90° × 90° tiles. Sampling works in the whole map's pixels, so a sample near a tile's edge
    /// blends with the next tile's pixels (and across the date line) as if it were one image.
    /// </summary>
    public sealed class TiledMap : Map
    {
        private readonly MapImage[] tiles;
        private readonly int tileWidth, tileHeight;

        /// <param name="tiles">Row by row from the north-west: for <see cref="MapTiles.Names"/>, A1, B1, C1, D1, A2, ….</param>
        public TiledMap(int columns, int rows, IReadOnlyList<MapImage> tiles)
            : base(Checked(columns, rows, tiles).Width * columns, tiles[0].Height * rows, Model.Projection.Projections.PlateCarree)
        {
            this.tiles = tiles.ToArray();
            Columns = columns;
            Rows = rows;
            (tileWidth, tileHeight) = (tiles[0].Width, tiles[0].Height);
        }

        /// <summary>How many tiles across the map is.</summary>
        public int Columns { get; }

        /// <summary>How many tiles down the map is.</summary>
        public int Rows { get; }

        /// <summary>The first tile, once every tile is known to be there and the same size.</summary>
        private static MapImage Checked(int columns, int rows, IReadOnlyList<MapImage> tiles)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
            ArgumentNullException.ThrowIfNull(tiles);
            if (tiles.Count != columns * rows || tiles.Any(tile => tile == null))
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Expected {columns * rows} tiles."), nameof(tiles));
            if (tiles.Any(tile => tile.Width != tiles[0].Width || tile.Height != tiles[0].Height))
                throw new ArgumentException("The tiles must all be the same size.", nameof(tiles));
            if ((long)tiles[0].Width * columns > int.MaxValue || (long)tiles[0].Height * rows > int.MaxValue)
                throw new ArgumentException("The tiles together are too large.", nameof(tiles));
            return tiles[0];
        }

        /// <summary>Tiles are drawn in plate carrée, which is the only projection they can be read in.</summary>
        public override Map WithProjection(Projection.Projection projection)
            => projection == Projection ? this : throw new NotSupportedException("Tiled maps are plate carrée.");

        /// <inheritdoc/>
        protected internal override float Pixel(int x, int y, int channel)
        {
            int column = x / tileWidth, row = y / tileHeight;
            return tiles[row * Columns + column].Pixel(x - column * tileWidth, y - row * tileHeight, channel);
        }
    }

    /// <summary>The tiles a split map is made of, and how they're found from one another's file names.</summary>
    public static class MapTiles
    {
        /// <summary>Four columns of 90° from 180° W (A to D) by two rows from the north (1 and 2).</summary>
        public const int Columns = 4, Rows = 2;

        /// <summary>The tiles' names, row by row from the north-west, the order <see cref="TiledMap"/> takes them in.</summary>
        public static IReadOnlyList<string> Names { get; } = new[] { "A1", "B1", "C1", "D1", "A2", "B2", "C2", "D2" };

        /// <summary>
        /// A tile's name in a file name: a letter A to D and a digit 1 or 2, standing on its own, as in
        /// "world.topo.200412.3x21600x21600.A1.png" or "gebco_08_rev_elev_A1_grey_geo.tif".
        /// </summary>
        private static readonly Regex TileToken = new Regex("(?<![A-Za-z0-9])[A-Da-d][12](?![A-Za-z0-9])", RegexOptions.CultureInvariant);

        /// <summary>
        /// Where <paramref name="tile"/> would be, if <paramref name="path"/> is one of a set: the same folder, with
        /// the last tile name in the file name swapped for <paramref name="tile"/>, in the same case. Null if the
        /// file name has no tile name.
        /// </summary>
        public static string SiblingPath(string path, string tile)
        {
            ArgumentNullException.ThrowIfNull(path);
            if (!Names.Contains(tile, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException($"\"{tile}\" isn't a tile.", nameof(tile));
            string name = Path.GetFileName(path);
            MatchCollection matches = TileToken.Matches(name);
            if (matches.Count == 0)
                return null;
            Match last = matches[^1];
            string replacement = char.IsLower(last.Value[0]) ? tile.ToLowerInvariant() : tile.ToUpperInvariant();
            return Path.Combine(Path.GetDirectoryName(path) ?? "", name[..last.Index] + replacement + name[(last.Index + last.Length)..]);
        }
    }
}
