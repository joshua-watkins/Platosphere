using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;

namespace Platosphere.Core.Model.Procedural
{
    /// <summary>
    /// The ocean's surface currents and the warmth they carry, on a grid of one degree. The winds drive them (trade
    /// winds to the west, westerlies to the east); by Sverdrup's balance each basin's interior drifts towards the
    /// equator under the subtropical highs and towards the poles under the subpolar lows, and the water returns in
    /// narrow, fast currents along the basin's western shore (the Gulf Stream, the Kuroshio). On top of that the wind
    /// pushes the surface along with it, so a sea with no shores across it flows round the world. The water carries
    /// its temperature with it as it relaxes towards its latitude's, so western boundary currents bring warmth
    /// poleward and the currents down the eastern side bring cold to the subtropics, colder still where the wind
    /// draws water up from the deep along a coast.
    /// </summary>
    internal sealed class Ocean
    {
        public const int Width = 360, Rows = 180;

        /// <summary>How far the water's temperature differs from its latitude's mean, in °C, per cell; 0 on land.</summary>
        public float[] Anomaly { get; } = new float[Width * Rows];

        /// <summary>Each cell's current, east and north, scaled so the fastest are about 1; zero on land.</summary>
        public Vector2[] Current { get; } = new Vector2[Width * Rows];

        public bool[] Sea { get; } = new bool[Width * Rows];

        /// <summary>The cell's latitude in degrees, from row 0 at the north.</summary>
        public static float RowLatitude(int row) => 90 - (row + 0.5f) * 180f / Rows;

        /// <summary>
        /// The surface wind's push east (positive) or west, from its latitude in degrees: easterly trades to 30°,
        /// westerlies to 60°, strongest at 45°, then gentle polar easterlies.
        /// </summary>
        public static float WindStress(float latitude)
        {
            float l = MathF.Abs(latitude);
            return l < 30 ? -0.7f * MathF.Cos(MathF.PI * l / 60)
                : l < 60 ? MathF.Sin(MathF.PI * (l - 30) / 30)
                : -0.3f * MathF.Sin(MathF.PI * (l - 60) / 30);
        }

        public static Ocean Model(Planet planet, float tilt)
        {
            Ocean ocean = new Ocean();
            BakedMaps grid = BakedMaps.Bake(planet.Directions, planet.Indices, Width,
                (p, v0, v1, v2, a, b, c) => (a * planet.Height[v0] + b * planet.Height[v1] + c * planet.Height[v2], Vector3.Zero));
            for (int i = 0; i < ocean.Sea.Length; i++)
                ocean.Sea[i] = grid.Heights[i] <= 0;
            ocean.Circulate();
            ocean.CarryHeat(tilt);
            return ocean;
        }

        private int Cell(int row, int column) => row * Width + ((column % Width) + Width) % Width;

        /// <summary>
        /// The stream function of each basin's wind-driven gyres, from Sverdrup's balance: in the interior, the wind's
        /// curl times the distance to the shore to the east, falling to nothing over a few hundred km at the western
        /// shore, where the water returns. The currents follow its contours, plus the wind's own drift.
        /// </summary>
        private void Circulate()
        {
            const float Boundary = 5; // Cells: the width of the western boundary currents, about 500 km.
            float[] psi = new float[Width * Rows];
            Parallel.For(0, Rows, row =>
            {
                float latitude = RowLatitude(row), step = 180f / Rows;
                // The wind's curl: how fast its push changes northwards. The gyre's strength per cell eastwards
                // doesn't depend on latitude: β and the cell's width both go as its cosine.
                float curl = -(WindStress(latitude + step) - WindStress(latitude - step)) / (2 * step);
                for (int column = 0; column < Width; column++)
                {
                    if (!Sea[Cell(row, column)])
                        continue;
                    int east = 0, west = 0;
                    while (east < Width && Sea[Cell(row, column + east + 1)])
                        east++;
                    while (west < Width && Sea[Cell(row, column - west - 1)])
                        west++;
                    if (east >= Width)
                        continue; // Round the world with no shore: no gyre, only the wind's drift.
                    psi[Cell(row, column)] = -curl * (east + 0.5f) * (1 - MathF.Exp(-(west + 0.5f) / Boundary));
                }
            });

            List<float> speeds = new List<float>();
            for (int row = 1; row < Rows - 1; row++)
            {
                float cos = MathF.Max(MathF.Cos(RowLatitude(row) * MathF.PI / 180), 0.2f);
                for (int column = 0; column < Width; column++)
                {
                    int i = Cell(row, column);
                    if (!Sea[i])
                        continue;
                    // Distances in cells of the row's own width east to west, and of 1° north to south.
                    float east = psi[Cell(row, column + 1)] - psi[Cell(row, column - 1)];
                    float north = psi[Cell(row - 1, column)] - psi[Cell(row + 1, column)];
                    Current[i] = new Vector2(-north / 2, east / (2 * cos));
                    speeds.Add(Current[i].Length());
                }
            }
            // The fastest currents (the western boundaries') about 1: by the 97th percentile, so a few cells squeezed
            // between islands don't set the scale.
            speeds.Sort();
            float fast = speeds.Count > 0 ? speeds[(int)(0.97 * (speeds.Count - 1))] : 0;
            for (int row = 0; row < Rows; row++)
            {
                float drift = 0.15f * WindStress(RowLatitude(row));
                for (int column = 0; column < Width; column++)
                {
                    int i = Cell(row, column);
                    if (!Sea[i])
                        continue;
                    Vector2 gyre = fast > 0 ? Current[i] / fast : Vector2.Zero;
                    if (gyre.Length() > 2)
                        gyre *= 2 / gyre.Length();
                    Current[i] = gyre + new Vector2(drift, 0);
                }
            }
        }

        /// <summary>
        /// The water's temperature where it flows and relaxes towards its latitude's (and is cooled where it wells up
        /// along an eastern shore): stepped until it settles, upwind, so it stays stable.
        /// </summary>
        private void CarryHeat(float tilt)
        {
            const int Steps = 500;
            const float Speed = 0.5f, Relax = 1f / 40; // Cells per step at the fastest; share of the difference lost per step.
            float[] target = new float[Width * Rows], t = new float[Width * Rows], next = new float[Width * Rows];
            for (int row = 0; row < Rows; row++)
            {
                float latitude = RowLatitude(row), l = MathF.Abs(latitude);
                float equilibrium = ClimateStage.SeaLevelTemperature(latitude * MathF.PI / 180, tilt);
                // Coastal upwelling: where the trades blow along a shore to the east of the sea, towards the equator.
                float upwelling = l > 8 && l < 40 ? 5 * MathF.Sin(MathF.PI * (l - 8) / 32) : 0;
                for (int column = 0; column < Width; column++)
                {
                    int i = Cell(row, column);
                    int shore = 0;
                    while (shore < 6 && Sea[Cell(row, column + shore + 1)])
                        shore++;
                    target[i] = equilibrium - (shore < 6 && Sea[i] ? upwelling * MathF.Exp(-shore / 2f) : 0);
                    t[i] = target[i];
                }
            }
            for (int step = 0; step < Steps; step++)
            {
                Parallel.For(1, Rows - 1, row =>
                {
                    float cos = MathF.Max(MathF.Cos(RowLatitude(row) * MathF.PI / 180), 0.2f);
                    for (int column = 0; column < Width; column++)
                    {
                        int i = Cell(row, column);
                        if (!Sea[i])
                        {
                            next[i] = t[i];
                            continue;
                        }
                        Vector2 v = Current[i] * Speed;
                        float u = v.X / cos, w = v.Y; // In cells per step: cells are narrower towards the poles.
                        float total = MathF.Abs(u) + MathF.Abs(w);
                        if (total > 0.9f) // Stable only if no more than a cell's worth arrives in a step.
                            (u, w) = (u * 0.9f / total, w * 0.9f / total);
                        int upX = Cell(row, column + (u > 0 ? -1 : 1)), upY = Cell(row + (w > 0 ? 1 : -1), column);
                        float dx = Sea[upX] ? t[i] - t[upX] : 0, dy = Sea[upY] ? t[i] - t[upY] : 0;
                        next[i] = t[i] - MathF.Abs(u) * dx - MathF.Abs(w) * dy - Relax * (t[i] - target[i]);
                    }
                });
                (t, next) = (next, t);
            }
            for (int row = 0; row < Rows; row++)
            {
                float equilibrium = ClimateStage.SeaLevelTemperature(RowLatitude(row) * MathF.PI / 180, tilt);
                for (int column = 0; column < Width; column++)
                {
                    int i = Cell(row, column);
                    Anomaly[i] = Sea[i] && row > 0 && row < Rows - 1 ? t[i] - equilibrium : 0;
                }
            }
        }

        /// <summary>The grid cell a direction falls in.</summary>
        public static int CellOf(Vector3 p)
        {
            float longitude = MathF.Atan2(p.Y, p.X) * 180 / MathF.PI, latitude = MathF.Asin(Math.Clamp(p.Z, -1f, 1f)) * 180 / MathF.PI;
            int row = Math.Clamp((int)((90 - latitude) / 180 * Rows), 0, Rows - 1), column = (int)((longitude + 180) / 360 * Width);
            return row * Width + ((column % Width) + Width) % Width;
        }

        /// <summary>The water's anomaly near a direction: the mean of the sea cells around it (0 if there are none).</summary>
        public float AnomalyNear(Vector3 p)
        {
            int cell = CellOf(p), row = cell / Width, column = cell % Width;
            float sum = 0;
            int count = 0;
            for (int dr = -1; dr <= 1; dr++)
                for (int dc = -1; dc <= 1; dc++)
                {
                    int r = row + dr;
                    if (r < 0 || r >= Rows)
                        continue;
                    int i = Cell(r, column + dc);
                    if (Sea[i])
                    {
                        sum += Anomaly[i];
                        count++;
                    }
                }
            return count > 0 ? sum / count : 0;
        }
    }
}
