# Platosphere.Core

Generates 3D worlds, from a seed or from maps: the library behind the
Platosphere World Generator app. It has no UI and no platform code, so it runs
wherever .NET 8 or .NET 10 does.

- **From a seed:** tectonic plates, climate, erosion, rivers and biomes,
  grown on a subdivided solid. The same seed and settings always make the same
  world.
- **From maps:** a topography map, and optionally bathymetry and vegetation
  maps, in plate carrée, sinusoidal, Hammer or Mollweide projection, whole or
  as eight tiles. PNGs are read without any codec.
- **Out:** the mesh (vertex, colour, normal and index buffers, or a Wavefront
  OBJ), the heights between the vertices on any grid, and the world's maps as
  textures: terrain, biomes, temperature, rainfall, ocean currents and clouds.

## A world from a seed

```csharp
using Platosphere.Core.Model;
using Platosphere.Core.Model.Export;
using Platosphere.Core.Model.Procedural;
using Platosphere.Core.Model.World;

GeneratedWorld world = WorldGenerator.FromSeed(
    new ProceduralSettings { Seed = 42, PlateCount = 10, LandShare = 0.35f },
    new WorldOptions { Geometry = Geometry.Icosahedron, Resolution = 7 });

// The mesh, in kilometres, +Z towards the north pole.
using (FileStream obj = File.Create("world.obj"))
    world.Mesh.ExportObj(obj);

// The terrain as a plate carrée texture.
var (pixels, width, height) = world.Texture(MapLayer.Terrain)!.Value;
using (FileStream png = File.Create("terrain.png"))
    PngWriter.WriteRgbFromBgra(png, pixels, width, height);

// The heights, as a 16-bit heightmap from the deepest to the highest.
ushort[] heights = world.SampleHeights(4096, 2048);
using (FileStream png = File.Create("heights.png"))
    PngWriter.WriteGrey16(png, heights, 4096, 2048);
```

`WorldOptions` sets the solid, how finely it's subdivided (each step has four
times the triangles), the ellipsoid, how high and deep the world reaches and
its axial tilt. Its defaults are Earth's.

## A world from maps

```csharp
using Platosphere.Core.Model.Import;

var maps = new WorldMaps(
    PngReader.Read("topography.png", greyscale: true),
    PngReader.Read("bathymetry.png", greyscale: true),
    PngReader.Read("vegetation.png", greyscale: false))
{
    IsBathymetryBrightDeep = true,
};
GeneratedWorld earth = WorldGenerator.FromMaps(maps, new WorldOptions { Resolution = 9 });
```

Maps in other formats can be decoded with any library and passed in as a
`MapImage` (BGRA, 8-bit grey or 16-bit grey pixels).

## A saved world

Worlds saved by the app (`.pxw`, or `.ppw` with their maps packed in) open the
same way:

```csharp
string path = Path.GetFullPath("world.pxw");
WorldSetup setup;
using (FileStream file = File.OpenRead(path))
    setup = WorldSetup.Load(file, Path.GetDirectoryName(path));
GeneratedWorld saved = WorldGenerator.Generate(setup);
```

## Progress

Generating a large world takes a while. Each call takes an
`IProgress<GenerationProgress>`, told each stage's name and how far along the
whole is:

```csharp
var progress = new Progress<GenerationProgress>(p => Console.WriteLine($"{p.Fraction:P0} {p.Stage}"));
WorldGenerator.FromSeed(new ProceduralSettings { Seed = 7 }, progress: progress);
```

## Licence

MIT.
