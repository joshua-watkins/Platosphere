using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PlateCarree.Model;
using PlateCarree.Model.Procedural;
using PlateCarree.Model.World;

namespace PlateCarree.Tests
{
    [TestClass]
    public class ProceduralTests
    {
        private static ProceduralWorld Make(ProceduralSettings settings, int level = 5, Geometry geometry = Geometry.Octahedron)
            => Generator.Generate(World.Create(geometry, level), settings, 6371, 8.848f, 8, 23.44f);

        [TestMethod]
        public void TheSameSettings_MakeTheSameWorld_AndAnotherSeedAnother()
        {
            ProceduralSettings settings = new ProceduralSettings { Seed = 5 };
            ProceduralWorld a = Make(settings), b = Make(settings), c = Make(settings with { Seed = 6 });

            CollectionAssert.AreEqual(a.Elevations, b.Elevations);
            CollectionAssert.AreEqual(a.Colours, b.Colours);
            CollectionAssert.AreEqual(a.Maps.Bgra, b.Maps.Bgra);
            CollectionAssert.AreNotEqual(a.Elevations, c.Elevations);
        }

        [TestMethod]
        [DataRow(0.29f, true, true)]
        [DataRow(0.6f, true, false)]
        [DataRow(0.1f, false, true)]
        public void TheLandShare_IsAboveSeaLevel_WithinTheHeights(float share, bool noise, bool plates)
        {
            ProceduralWorld world = Make(new ProceduralSettings { LandShare = share, Noise = noise, Plates = plates, Erosion = false }, level: 6);

            float land = world.Elevations.Count(h => h > 0) / (float)world.Elevations.Length;
            Assert.AreEqual(share, land, 0.04, "the share of vertices on land (they're near even in area)");
            Assert.IsLessThanOrEqualTo(8.848f + 1e-3f, world.Elevations.Max());
            Assert.IsGreaterThanOrEqualTo(-8f - 1e-3f, world.Elevations.Min());
            Assert.AreEqual(8.848f, world.Elevations.Max(), 0.01, "the highest point is the highest");
        }

        [TestMethod]
        public void WithNoReliefStage_TheWorldIsAnEvenSeaFloor()
        {
            ProceduralWorld world = Make(new ProceduralSettings { Noise = false, Plates = false, Climate = false, Erosion = false, Bake = false });
            Assert.IsTrue(world.Elevations.All(h => h == -4f));
            Assert.IsNull(world.Maps);
            Assert.AreEqual("", world.Timings);
        }

        [TestMethod]
        public void OnlyTheChosenStagesRun()
        {
            ProceduralWorld world = Make(new ProceduralSettings { Plates = false, Erosion = false });
            StringAssert.Contains(world.Timings, "a noise");
            StringAssert.Contains(world.Timings, "c climate");
            StringAssert.Contains(world.Timings, "e bake");
            Assert.IsFalse(world.Timings.Contains("plates", StringComparison.Ordinal));
            Assert.IsFalse(world.Timings.Contains("erosion", StringComparison.Ordinal));
        }

        [TestMethod]
        public void Erosion_WearsTheLandDown()
        {
            ProceduralSettings settings = new ProceduralSettings { Seed = 3, Bake = false };
            float[] before = Make(settings with { Erosion = false }, level: 6).Elevations, after = Make(settings, level: 6).Elevations;
            float Mean(float[] h) => h.Where(x => x > 0.5f).Average();
            Assert.IsLessThan(Mean(before), Mean(after));
        }

        [TestMethod]
        public void InvalidSettings_AreRefused()
        {
            Assert.IsNotNull(new ProceduralSettings { LandShare = 0.99f }.Validate());
            Assert.IsNotNull(new ProceduralSettings { PlateCount = 1 }.Validate());
            Assert.IsNotNull(new ProceduralSettings { Roughness = 2 }.Validate());
            Assert.IsNotNull(new ProceduralSettings { ErosionPasses = -1 }.Validate());
            Assert.IsNull(new ProceduralSettings().Validate());
            Assert.ThrowsExactly<ArgumentException>(() => Make(new ProceduralSettings { PlateCount = 100 }));
        }

        [TestMethod]
        public void Temperature_FollowsLatitudeAndTilt()
        {
            float pole = MathF.PI / 2, siberia = 63 * MathF.PI / 180;
            Assert.AreEqual(27, ClimateStage.SeaLevelTemperature(0, 23.44f), 0.5, "Earth's equator");
            Assert.AreEqual(-15.6, ClimateStage.SeaLevelTemperature(pole, 23.44f), 0.5, "Earth's poles, at sea level");
            Assert.IsLessThan(ClimateStage.SeaLevelTemperature(pole, 23.44f), ClimateStage.SeaLevelTemperature(pole, 0), "no tilt: colder poles");
            Assert.IsGreaterThan(ClimateStage.BandRain(25 * MathF.PI / 180), ClimateStage.BandRain(0), "the tropics are wetter than the subtropics");

            Assert.AreEqual(0, ClimateStage.SeasonalSwing(siberia, 0), 1e-4, "no tilt, no seasons");
            Assert.AreEqual(0, ClimateStage.SeasonalSwing(0, 23.44f), 1e-3, "none at the equator");
            Assert.AreEqual(28, ClimateStage.SeasonalSwing(siberia, 23.44f), 3, "Yakutsk: −39 °C in January, 19 °C in July");
            Assert.IsGreaterThan(ClimateStage.SeasonalSwing(siberia, 23.44f), ClimateStage.SeasonalSwing(siberia, 40), "more tilt, stronger seasons");
            Assert.AreEqual(4 / MathF.PI, ClimateStage.DailySunlight(0, 0), 1e-4, "the equator at the equinox");
            Assert.AreEqual(0, ClimateStage.DailySunlight(pole, -0.4f), 1e-4, "polar night");
        }

        [TestMethod]
        public void Biomes_FollowKöppen()
        {
            Assert.AreEqual(Biome.IceCap, Colouring.Classify(1, false, -30, -2, -50, 200), "summer freezes");
            Assert.AreEqual(Biome.Tundra, Colouring.Classify(1, false, -12, 6, -30, 300));
            Assert.AreEqual(Biome.Taiga, Colouring.Classify(1, false, -8, 14, -30, 500), "Siberia");
            Assert.AreEqual(Biome.Rainforest, Colouring.Classify(1, false, 26, 27, 25, 3000));
            Assert.AreEqual(Biome.Savanna, Colouring.Classify(1, false, 25, 28, 22, 900));
            Assert.AreEqual(Biome.Desert, Colouring.Classify(1, false, 25, 33, 17, 100), "the Sahara");
            Assert.AreEqual(Biome.Steppe, Colouring.Classify(1, false, 8, 22, -6, 250));
            Assert.AreEqual(Biome.TemperateForest, Colouring.Classify(1, false, 10, 17, 3, 900), "western Europe");
            Assert.AreEqual(Biome.SeaIce, Colouring.Classify(-3, false, -20, -5, -35, 200));
            Assert.AreEqual(Biome.Ocean, Colouring.Classify(-3, false, 5, 9, 1, 900));
            Assert.AreEqual(Biome.Lake, Colouring.Classify(0.3f, true, 5, 15, -5, 900));
            Assert.IsGreaterThan(Colouring.Colour(Biome.Rainforest, 1).X, Colouring.Colour(Biome.Desert, 1).X, "the desert is redder");
        }

        [TestMethod]
        public void IceFollowsSummer_NotLatitudeAlone()
        {
            // Earth-like, from one seed: the land's ice is where summer freezes, which the interiors' hot summers
            // keep it out of, so it isn't a circle: at some latitudes there's both ice and ice-free land.
            ProceduralWorld world = Make(new ProceduralSettings { Seed = 11, Erosion = false, Bake = false }, level: 6);
            World mesh = World.Create(Geometry.Octahedron, 6);
            float[] directions = mesh.GetDirections();
            float[] colours = world.Colours;
            int mixedBands = 0;
            for (int band = 60; band < 85; band += 5)
            {
                bool ice = false, free = false;
                for (int v = 0; v < world.Elevations.Length; v++)
                {
                    float latitude = MathF.Abs(MathF.Asin(directions[3 * v + 2])) * 180 / MathF.PI;
                    if (world.Elevations[v] <= 0 || latitude < band || latitude >= band + 5)
                        continue;
                    bool white = colours[3 * v] > 0.85f && colours[3 * v + 2] > 0.85f;
                    ice |= white;
                    free |= !white;
                }
                mixedBands += ice && free ? 1 : 0;
            }
            Assert.IsGreaterThan(0, mixedBands);
        }

        [TestMethod]
        public void Erosion_LeavesNoBasinWithoutAWayOut_ExceptLakes()
        {
            ProceduralWorld world = Make(new ProceduralSettings { Seed = 5, Bake = false }, level: 5);
            Planet planet = new Planet(World.Create(Geometry.Octahedron, 5).GetDirections(), World.Create(Geometry.Octahedron, 5).GetIndexBuffer(), 6371);
            float[] h = world.Elevations;
            int pits = 0;
            for (int i = 0; i < planet.Count; i++)
            {
                if (h[i] <= 0)
                    continue;
                bool lower = false;
                for (int n = planet.NeighbourStart[i]; n < planet.NeighbourStart[i + 1]; n++)
                    lower |= h[planet.Neighbours[n]] < h[i] + 1e-4f;
                pits += lower ? 0 : 1;
            }
            Assert.IsLessThan(planet.Count / 200, pits, "slumping can leave a few small hollows");
        }

        [TestMethod]
        public void Planet_KnowsEachVertexsNeighbours()
        {
            World world = World.Create(Geometry.Octahedron, 1); // Vertices of degree 4 (the corners) and 6.
            Planet planet = new Planet(world.GetDirections(), world.GetIndexBuffer(), 1);
            int[] degrees = Enumerable.Range(0, planet.Count).Select(i => planet.NeighbourStart[i + 1] - planet.NeighbourStart[i]).ToArray();
            Assert.AreEqual(6, degrees.Count(d => d == 4));
            Assert.AreEqual(planet.Count - 6, degrees.Count(d => d == 6));
            Assert.AreEqual(1, planet.Areas().Sum(), 1e-4);
        }

        [TestMethod]
        public void Baking_FillsEveryPixel_AndAgreesWithTheVertices()
        {
            World mesh = World.Create(Geometry.Icosahedron, 4);
            ProceduralWorld world = Generator.Generate(mesh, new ProceduralSettings { Seed = 9, Erosion = false }, 6371, 8.848f, 8, 23.44f);
            BakedMaps maps = world.Maps;

            Assert.AreEqual(4096, maps.Width);
            Assert.AreEqual(2048, maps.Height);
            int unfilled = 0;
            for (int i = 3; i < maps.Bgra.Length; i += 4)
                unfilled += maps.Bgra[i] == 255 ? 0 : 1;
            Assert.AreEqual(0, unfilled);
            // At each vertex, the map gives about the vertex's own height.
            float[] directions = mesh.GetDirections();
            int close = 0;
            for (int v = 0; v < world.Elevations.Length; v++)
            {
                float lon = MathF.Atan2(directions[3 * v + 1], directions[3 * v]) * 180 / MathF.PI, lat = MathF.Asin(directions[3 * v + 2]) * 180 / MathF.PI;
                if (MathF.Abs(lat) < 80 && MathF.Abs(maps.Elevation(lon, lat) - world.Elevations[v]) < 0.5f)
                    close++;
            }
            Assert.IsGreaterThan(0.9 * world.Elevations.Length * 0.9, (double)close);
        }

        [TestMethod]
        public void BakedMaps_ReadAsTopographyAndBathymetry()
        {
            BakedMaps maps = Make(new ProceduralSettings { Erosion = false }).Maps;
            ushort[] topography = maps.Topography(8.848f), bathymetry = maps.Bathymetry(8);
            for (int i = 0; i < maps.Heights.Length; i++)
            {
                Assert.IsTrue(maps.Heights[i] > 0 ? bathymetry[i] == 0 : topography[i] == 0, "land has no depth and sea no height");
                Assert.AreEqual(Math.Clamp(maps.Heights[i] / 8.848f, 0, 1) * 65535, topography[i], 1);
            }
        }

        [TestMethod]
        public void BakedMaps_WriteAWorldFromMaps()
        {
            string folder = Path.Combine(Path.GetTempPath(), "PlateCarree.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                BakedMaps maps = Make(new ProceduralSettings { Erosion = false }, level: 3).Maps;
                WorldSetup setup = new WorldSetup { Name = "Baked", Geometry = Geometry.Icosahedron, Procedural = new ProceduralSettings() };

                string[] files = maps.WriteWorld(Path.Combine(folder, "Baked.xtw"), setup);

                Assert.HasCount(4, files);
                Assert.IsTrue(files.All(File.Exists));
                using FileStream stream = File.OpenRead(files[0]);
                WorldSetup read = WorldSetup.Load(stream, folder);
                Assert.IsNull(read.Procedural, "a world from maps");
                Assert.AreEqual(Path.Combine(folder, "Baked topography.png"), read.TopographyPath);
                Assert.AreEqual(Path.Combine(folder, "Baked bathymetry.png"), read.BathymetryPath);
                Assert.IsTrue(read.IsBathymetryBrightDeep);
                Assert.AreEqual(Geometry.Icosahedron, read.Geometry);
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        [TestMethod]
        public void ProceduralSettings_AreSavedWithTheWorld()
        {
            WorldSetup setup = new WorldSetup
            {
                Geometry = Geometry.Octahedron,
                Procedural = new ProceduralSettings { Seed = -12, LandShare = 0.4f, PlateCount = 9, Roughness = 0.8f, ErosionPasses = 12, Climate = false, Bake = false },
            };
            MemoryStream stream = new MemoryStream();
            setup.Save(stream, null);
            stream.Position = 0;

            Assert.AreEqual(setup.Procedural, WorldSetup.Load(stream, null).Procedural);
        }

        [TestMethod]
        public void AProceduralWorldOnTheGrid_IsRefused()
        {
            MemoryStream stream = new MemoryStream();
            new WorldSetup { Geometry = Geometry.Projection, Procedural = new ProceduralSettings() }.Save(stream, null);
            stream.Position = 0;
            Assert.ThrowsExactly<InvalidDataException>(() => WorldSetup.Load(stream, null));
        }

        [TestMethod]
        public void ApplyHeights_PlacesEachVertexAtItsHeight()
        {
            World world = new PlatonicSolidWorld(0, Geometry.Octahedron);
            float[] heights = { 1, 2, 3, 4, 5, 6 }, colours = Enumerable.Repeat(0.5f, 18).ToArray();

            world.ApplyHeights(Geoids.UnitSphere, heights, colours);

            float[] positions = world.GetVertexBuffer();
            for (int i = 0; i < 6; i++)
                Assert.AreEqual(1 + heights[i], MathF.Sqrt(positions[3 * i] * positions[3 * i] + positions[3 * i + 1] * positions[3 * i + 1] + positions[3 * i + 2] * positions[3 * i + 2]), 1e-5);
            CollectionAssert.AreEqual(heights, world.GetElevations());
            CollectionAssert.AreEqual(colours, world.GetColorBuffer());
            Assert.ThrowsExactly<InvalidOperationException>(() => world.ApplyHeights(Geoids.UnitSphere, heights, colours), "only once");
        }
    }
}
