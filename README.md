# Platosphere

**Platosphere World Generator** makes 3D worlds. From a seed, it grows one: tectonic
plates, climate, erosion, rivers and biomes. From flat maps of a world's
topography, and optionally its ocean depths and vegetation, it builds one: every
point raised or lowered by the maps and coloured by them. Either way it's a mesh
of the whole sphere, shaped to a real ellipsoid. You can look around the result in
the app and export it for use elsewhere, or make worlds from your own program
with its library, `Platosphere.Core`.

(Platosphere: a sphere made from a Platonic solid, which is how the app builds
every world. It was called Plate Carrée, after the map projection, until it
did more than read maps, and briefly Tellurion.)

It's the start of a terrain generation engine, and a thought project: a place
to work out how a world described in two dimensions becomes one you can stand
on in three.

## Why

Most world maps, real or invented, are drawn in the **plate carrée**
(equirectangular) projection: longitude across, latitude down, every pixel the
same number of degrees. It's the easiest projection to draw and to store, which
is why satellite data sets such as NASA's Blue Marble use it. But it isn't the
shape of a world. Its top and bottom rows are each a single point, the poles,
stretched across the whole width, and a straight line on it is rarely the
shortest path on the globe.

Wrapping such a map onto a sphere sounds simple, and the obvious way, a grid
of latitude and longitude lines, has the map's problem built in: its vertices
crowd together at the poles and spread out at the equator. This project
instead starts from the **Platonic solids** (tetrahedron, cube, octahedron,
dodecahedron and icosahedron), whose vertices are spread evenly around a
sphere, and subdivides their faces until the mesh is as fine as you ask.
Every vertex then looks up the map at its own latitude and longitude. The
result covers the globe evenly, poles included, and the detail goes where the
world is rather than where the map's pixels are.

The latitude-longitude grid is available too, as a base,
for comparison and for maps that suit it. So is the **stacked tetrahedron**
(a triangular bipyramid): two tetrahedra joined at a face, with a vertex at
each pole and three on the equator, like the octahedron with three equator
points instead of four.

## How a world is built

1. **Choose a geometry and a resolution.** The geometry is one of the five
   Platonic solids, the stacked tetrahedron or the latitude-longitude grid; the octahedron to start with. Each resolution step splits every
   triangle into four, so it multiplies the mesh by four (see
   [Resolution](#resolution)).
2. **Subdivide.** The solid's faces (squares and pentagons are first split
   into triangles around their centre) are divided and pushed out onto the
   unit sphere. Shared vertices are kept once, so the mesh is closed and every
   triangle faces outward.
3. **Apply the maps.** Each vertex's direction from the centre gives its
   latitude and longitude. The maps are sampled there, with bilinear
   interpolation between pixel centres, wrapping across the date line. Then the
   vertex is:
   - placed on the world's **ellipsoid**, in kilometres. By default that's
     **WGS84**, the shape of the Earth used by GPS; other Earth ellipsoids, the
     Moon, Mars or axes of your own can be chosen;
   - raised along the surface normal by the **topography** map: black is sea
     level and white the highest ground (8.848 km on Earth, the height of
     Mount Everest);
   - lowered by the **bathymetry** map, if there is one: white is sea level
     and black the deepest point (8 km on Earth).

   Either map can be read the other way round, since data sets differ.
   - coloured by the **vegetation** map, if there is one, or else white.
4. **View and export.** The mesh is drawn with Direct3D 11. File > Export...
   writes it for other programs: glTF for game engines, OBJ, an SVG map or an
   Unreal heightmap (see [Files](#files)).

A **procedural** world skips the maps in step 3: the heights and colours come
from stages run on the mesh, all of which always run:

- **a. Noise:** fractal noise, for rough ground everywhere.
- **b. Plates:** tectonic plates, for continents, and for mountain ranges,
  rifts, trenches, chains of islands and undersea ridges where the plates meet.
- **c. Climate:** ocean currents, turned into gyres by the winds, carry
  warmth poleward along the west of each ocean and cold towards the equator
  along its east. Each place gets a yearly mean temperature from latitude,
  tilt, height and the sea upwind; summers and winters from the tilt, strong
  inland and mild by the sea; rain from the winds, the warmth of the sea they
  cross and the summer monsoon; and a typical year's cloud. The ground is
  coloured by Köppen climate: ice cap, tundra, taiga, temperate and tropical
  forests, savanna, steppe and desert.
- **d. Erosion:** water is routed to the sea, cutting valleys that branch
  into the hills; deep basins become lakes.
- **Rivers** (with a or b): the rain that doesn't evaporate runs off and
  gathers into rivers, which lose water crossing dry land; the bigger ones
  are drawn, curving and meandering rather than following the mesh.
- **e. Bake:** the world is drawn into plate carrée maps at least 4096 pixels
  wide, with detail finer than the mesh: rough ground, ridged mountains,
  ragged coasts, and snow and tree lines that follow the ridges. They give
  shaded relief, the texture, heightmaps and the Maps export.

Sea level is set so the chosen share of the surface is land, and the land and
sea floor are scaled to the highest and deepest points. The same seed and
settings always make the same world.

Generating runs in the background, so the window stays responsive, and each
world is built from the settings at the moment you pressed Generate. **Cancel** on the progress box (or World > Cancel
generating, Esc) stops it; the view keeps showing what it showed before.

## Using the app

The app opens to the start panel. Start a world **From maps** or
**Procedural** (from a random seed), open a saved one, or pick one from the **Recent** row of worlds you've
opened or saved: each card shows a picture of the world as last generated, fully zoomed out over 0° 0°, or its
file name if it hasn't been generated since. The pictures are kept in `%LOCALAPPDATA%\Platosphere\Previews`. Each world is a tab; **+** opens a new tab with the same
panel, and each tab's **×** closes it (File > Close tab, Ctrl+W, does the
same). With every tab closed, the start panel comes back.

The installed app comes with five worlds, which start the **Recent** list: Earth (a packaged world, built from
maps) and four grown from seeds, Beauty, Northern, Balanced and Southern. The worlds you open and save
push them off the list. They can be changed and saved elsewhere, but not saved over: Save asks where to save.
They're installed in the app's `Worlds` folder, from `pub\Worlds`, with their pictures in `Worlds\Previews`
(drawn by `tools\Make-WorldPreviews.ps1`, which runs `Platosphere.exe --preview <world> <picture.png>`).

A world you open is generated as soon as its tab is shown, as it was saved: its settings, camera and view
options. One whose topography map can't be found waits for you to choose one.

A dot after a tab's name means it has unsaved changes. Closing it, or the
window, asks whether to save them first.

**World > Rename** (F2) puts the cursor in the world's **Name** box, with the name selected: the name is what
the tab shows and what's saved in the world. The file keeps its own name (Save as gives it another).
**World > Duplicate** (Ctrl+Shift+D) opens a copy of the world in a new tab beside it, named "… copy", with
the same settings, maps and view, and generates it if the original was generated. The copy hasn't been saved.

**Right-click a tab** for Close, Close others, Rename, Duplicate, Copy path and Open containing folder (the
last two once the world has been saved). **Right-click a map** for Choose or Replace, Remove (the image, or
every tile when split; Edit > Undo brings it back) and Open containing folder.

**Edit > Copy view** (Ctrl+Shift+C) puts a picture of the view on the clipboard, as it's shown and at its size
on screen, to paste into a document or an image editor. For a picture of a chosen size, or with a transparent
background, use File > Export... and choose Image of the view.

**View > Settings panel** (Ctrl+B) hides the settings at the right of every world tab, so the view has the
whole window, and shows them again. **View > Theme** is System (light or dark as Windows is set), Light or
Dark. Both are remembered for next time.

Shortcuts: Ctrl+N new tab, Ctrl+O open, Ctrl+S save, Ctrl+Shift+S save as,
Ctrl+W close tab, F5 generate, F2 rename, Ctrl+Shift+D duplicate, Ctrl+Shift+C copy view, Ctrl+B settings
panel. **Help > Keyboard shortcuts** lists them all, menu by menu.

In a world tab:

- **Maps:** click each box to choose an image. Topography is required;
  bathymetry and vegetation are optional. Any format Windows can decode
  works: PNG, JPEG, TIFF, BMP, GIF, DDS and any other codecs installed. Once a
  map is loaded it shows in its box, which you can click again to choose
  another.
- **Projection:** the projection each map is drawn in: plate carrée (the
  default), sinusoidal, Hammer or Mollweide. Each fills an image twice as wide
  as it is tall; around the curved ones' outline, the background isn't read as
  map. Changing it rereads a loaded map straight away.
- **Split:** for a map that comes as eight plate carrée tiles, A1 to D2, as
  NASA's Blue Marble and GEBCO's maps do (columns A to D from 180° W, row 1 the
  north). Click any tile and the others are found by name in the same folder;
  click a tile again to choose another file for it. Every tile must be the same
  size, up to 21600 pixels a side. The world is built from the full detail;
  only the texture shown is shrunk to fit.
- **Bright is high** and **Bright is deep:** checked, white is the highest
  ground or the deepest water and black is sea level; unchecked, the reverse.
  Bright is high starts checked and Bright is deep unchecked: white is high
  ground and black deep water, as in most elevation maps.
- **Base:** the shape the mesh is built on: a Platonic solid or the stacked
  tetrahedron, subdivided, or the latitude-longitude grid. A new world starts on
  the octahedron.
- **Ellipsoid:** the world's shape at sea level. The presets are WGS84,
  GRS80, International 1924, Clarke 1866, a sphere of the Earth's mean radius,
  the Moon and Mars. Choosing one sets its three semi-axes (**a** and **b** in
  the equator, **c** to the pole) and its **Highest** and **Deepest** heights,
  which are what the ends of the topography and bathymetry maps stand for.
  The axes can be typed with **Custom**; the heights can always be changed.
  The Moon's and Mars's heights are approximate, as they're measured from a
  mean surface rather than the ellipsoid.
- **Resolution:** how fine the mesh is. Check **auto** to have it follow your
  maps instead.
- **Shade relief:** shades the ground by its slope, as on a shaded relief map,
  lit from the north-west. The slopes come from the topography and bathymetry
  maps at their own detail, so mountains and coastlines show between the
  vertices. The slider below it exaggerates the slopes (10 times by default,
  1 to 50), as true-scale slopes are too gentle to see on a whole world; the
  world's shape stays true.
- **Show as texture:** draws the vegetation map over the world at the map's
  own detail (up to 16384 pixels wide), instead of one colour per vertex. A
  coarse mesh then still shows sharp coastlines. It switches straight away,
  without generating again.
- **Tilt:** the world's axial tilt in the view, in degrees.
- **Generate World:** builds the mesh and shows it.
- **Latitude, Longitude** and **r** (the sliders around the view) move the
  camera around the world and closer to it. The camera can't go below the
  world's highest point, nor further than about 4.7 world radii (30,000 km for
  an Earth-sized world), which is where a new world is first shown from.
  Dragging the view turns the world, and the mouse wheel zooms; the sliders
  follow.
- Every slider has a box beside it (r's is above it) showing its value, where
  you can type an exact one.
- Before a world is generated, the view shows the chosen geometry as it is
  before subdivision.

**File** has New, Open, Save, Save as and Export... (Ctrl+E). Export asks for
a format and its options, then where to write it:

- **glTF** (`.glb`, or `.gltf` with its `.bin` and texture beside it), for Godot,
  Unity, Unreal and Blender.
- **Wavefront OBJ.**
- **SVG map:** the coastline, contour lines every 500 m (every fifth heavier),
  a graticule and the outline, traced from the generated mesh. It can be drawn in
  plate carrée, sinusoidal, Hammer, Mollweide or orthographic, centred on any
  longitude (and, for orthographic, latitude).
- **Image of the view:** a PNG of the world as the view shows it, through its camera, at a size you choose
  (16 to 8192 pixels a side; 1920 × 1080 to start), on the view's background or a transparent one.
- **Unreal heightmap:** a 16-bit PNG or raw `.r16`, with a note of the scale.
- **Maps** (procedural worlds only): the baked topography, bathymetry and
  vegetation maps as PNGs, with an `.pxw` that opens them as a world from maps.
  The other map layers (biomes, temperature, rainfall, ocean currents and
  clouds) are written beside them as PNGs too.

A procedural world's panel has its seed (with a button for a random one), a
share of land, the number of plates, the noise's
roughness and the number of erosion passes. Its Base list leaves out the
latitude-longitude grid, and it starts at Earth's tilt and resolution 8.
While a world is generated or redrawn, a progress bar over the view shows how
far along it is, with the stage running written under it, and Cancel to stop generating.

Shown as a texture, a procedural world's **Map** list picks what the map
shows: the terrain, the biomes, the yearly mean temperature, rainfall, the
ocean's currents (warm or cold for their latitude, with arrows) or a typical
year's clouds. A legend in the view's bottom right corner explains the colours. For the terrain and
biomes it names each biome with its share of the land.

### Resolution

Levels go from 1 to 15. The usual range is **5 to 11**; outside it the app
warns that the world will look coarse, or that it may be slow to generate and
need a lot of memory. Sizes that can't be built at all (a mesh can't have more
triangles than one .NET array can index) are refused, and Generate is disabled
until you lower the level.

The same level is a different size on each solid, because they start from
different numbers of triangles (tetrahedron 4, stacked tetrahedron 6,
octahedron 8, icosahedron 20, cube 24, dodecahedron 60). For the icosahedron:

| Level | Triangles | Vertices |
| ---: | ---: | ---: |
| 5 | 20,480 | 10,242 |
| 6 | 81,920 | 40,962 |
| 7 | 327,680 | 163,842 |
| 8 | 1,310,720 | 655,362 |
| 9 | 5,242,880 | 2,621,442 |
| 10 | 20,971,520 | 10,485,762 |
| 11 | 83,886,080 | 41,943,042 |

**Automatic resolution** picks the level that shows the detail your most
detailed map holds, without steps that only add memory. A map *W* pixels wide
describes about *W*² / π distinct points on the globe. Each step is taken when
at least half the vertices it adds bring new detail from the map, and not when
most of them would only sample between its pixels. A 1024-pixel-wide map gives
level 7 on an icosahedron, and a 5400-pixel map gives level 10. Auto stays
within the usual range.

### Files

| Extension | What it is |
| --- | --- |
| `.pxw` | **Extensible World.** The world's settings as XML: name, geometry, resolution, tilt, the ellipsoid and heights, the bright-is-high and bright-is-deep settings and the paths of its maps, or a procedural world's seed and settings. Map paths are stored relative to the file when they're on the same drive, so a folder holding a world and its maps can be moved together. |
| `.ppw` | **Packaged World.** One file holding the settings and copies of the maps: a zip with `world.pxw` and a `maps` folder. Use it to share or archive a world. A package may hold at most 1 GB once extracted; for larger maps, save an `.pxw`. |
| `.glb`, `.gltf` | **Export.** The generated mesh as glTF 2.0, as game engines expect it: metres, +Y to the north pole, normals, and the vegetation map as its texture (or, without one, vertex colours). A `.gltf` refers to a `.bin` and a `.png` of the same name beside it; a `.glb` holds everything. |
| `.obj` | **Export.** The generated mesh as Wavefront OBJ: vertices in kilometres with +Z pointing to the north pole, each vertex's colour as three extra values after its position, and triangles wound counter-clockwise seen from outside. |
| `.svg` | **Export.** A vector map traced from the generated mesh. Each layer (ocean, graticule, depth contours, height contours, coastline, outline) is its own group or path, styled by a `<style>` block an editor can change. |
| `.png` | **Export.** An image of the view: 8-bit RGB, or RGBA with a transparent background. |
| `.png`, `.r16` | **Export.** An Unreal Engine landscape heightmap: plate carrée, 16-bit, sea level at 32768, sized in whole 127-quad components (1017 × 509 up to 8129 × 4065). A `.txt` beside it gives the X, Y and Z scale for true proportions. |

The generated mesh isn't saved with the world: it's rebuilt from the maps, and
Export is how to keep it. Every setting in the panel is saved, and so is the
view: the latitude and longitude it looks at, and how far away it is. The
distance takes effect when the world is next generated, since until then
there's only the preview. Turning the view doesn't count as an unsaved change
on its own.

A world file can be opened from the command line,
`Platosphere.exe path\to\world.pxw`, which is also what double-clicking one
does once the app is installed.

## Requirements

- **Windows 11** (version 21H2, build 22000, or later), x64 or ARM64.
- A Direct3D 11 graphics card. Without one, the app falls back to Windows'
  software renderer, which works but is slower.

The installer includes everything else, the .NET runtime and the Windows App
SDK among it.

## Building

You need the **.NET 10 SDK**. Visual Studio 2026 with the WinUI workload is the
easiest way to work on the app, and the **HeatWave** extension opens the
installer project; neither is needed to build from the command line.

```powershell
dotnet build Platosphere.slnx -p:Platform=x64      # or -p:Platform=ARM64
```

The app runs straight from its build folder, with nothing to install:
`src\Application\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\Platosphere.exe`.

The solution build also makes the **installer**,
`pub\bin\x64\Debug\en-US\Platosphere-x64.msi` (or
`Platosphere-arm64.msi`). It installs the app for all users, by default in
`Program Files\Platosphere`, adds it to the Start menu, and associates `.pxw`
and `.ppw` files with it. Its pages are WiX's standard ones: a welcome, a
choice of folder, and a last page that can start the app. It's built with **WiX Toolset 7**; building it means
accepting WiX's Open Source Maintenance Fee EULA, which the project does with
`AcceptEula`. See [wixtoolset.org/osmf](https://wixtoolset.org/osmf/).

## The library

`src\Core` is also a NuGet package, **Platosphere.Core**, for making worlds from
your own program on .NET 8 or 10, on any platform:

```csharp
GeneratedWorld world = WorldGenerator.FromSeed(new ProceduralSettings { Seed = 42 });
```

Its own README, [src\Core\README.md](src/Core/README.md), shows more: from
maps, from a saved world, and the exports. To make the package:

```powershell
dotnet pack src\Core\Core.csproj -c Release -o pub\packages
```

## Testing

```powershell
dotnet test Platosphere.slnx -p:Platform=x64
```

There are four test projects:

- **tests\Core:** the model, on each framework Core targets (.NET 10 and
  .NET 8). Nothing Windows-only.
- **tests\Rendering:** the renderer and its camera, on each framework
  Rendering targets. They draw off-screen with Windows' software renderer, so
  they give the same pixels on every machine.
- **tests\Application:** the app's view models (opening, saving, generating,
  automatic resolution and closing tabs, without a window).
- **tests\Gui:** the app itself, local only. Each test starts the built app,
  drives it through UI Automation and checks what it shows. They open real
  windows, so they need a signed-in, unlocked desktop. On a build server
  (where `CI` or `TF_BUILD` is set) the project isn't a test project and
  `dotnet test` passes it by; to skip them locally, add
  `--filter "TestCategory!=UI"`. Set `PLATOSPHERE_UITEST_CAPTURES` to a folder
  to keep screenshots from the tests that take them.

The tests keep their own recent worlds list, so they never change yours. The
app keeps its list in `%LOCALAPPDATA%\Platosphere`, or in the folder the
`PLATOSPHERE_DATA_FOLDER` environment variable names.

## Project layout

| Project | What's in it |
| --- | --- |
| `src\Application` | The WinUI 3 app: views, view models, file dialogs. |
| `src\Core` | The library, Platosphere.Core (a NuGet package), with no UI: map projections and sampling, the Platonic solids and their subdivision, world generation (`WorldGenerator`: from a seed or from maps, in one call), reading PNG maps (`PngReader`), the `.pxw` and `.ppw` formats, and the exports (glTF, OBJ, SVG and heightmaps). |
| `src\Rendering` | The Direct3D 11 renderer, with no UI: it draws to a swap chain the app attaches to its window, or to an image. It calls Direct3D through declarations [CsWin32](https://github.com/microsoft/CsWin32) generates as it builds, from the names in `NativeMethods.txt`. |
| `pub` | The WiX installer, `Setup.wixproj`. |
| `tests\Core`, `tests\Rendering`, `tests\Application`, `tests\Gui` | The tests above. |
| `Directory.Build.props` | The product's name, `SolutionName`, which every assembly and the installer are named after. |
| `tools` | Scripts that generate files kept in the repository; run them again after changing what they read. |

The app's look is generated by the scripts in `tools`:

- **The logo:** `src\Application\Assets\Latitudes.svg` is the logo, Latitudes, a
  line drawing of the Earth, as vectors.
  `tools\Make-AppIcon.ps1` draws the app's icon (`Platosphere.ico`), its XAML
  logo (`View\Logo.xaml`) and the library package's icon (`src\Core\icon.png`)
  from it, and `tools\Make-SetupImages.ps1` the
  installer's banner and side image (`pub\Assets`).
- **The alternative icons:** `src\Application\Assets\Globes` holds six views of the
  Earth that View > App icon offers instead of the logo, as SVGs;
  `tools\Make-GlobeIcons.ps1` makes their icons.
- **The colours:** the app uses [Solarized](https://ethanschoonover.com/solarized/),
  light or dark as Windows is set, or as chosen in View > Theme.
  `tools\Make-SolarizedThemes.ps1` gives every WinUI control its Solarized colours, in `SolarizedDark.xaml`,
  `SolarizedLight.xaml` and `App.xaml`. It works from one table, which sets
  each of WinUI's base colours by its role. Run it again after updating the
  Windows App SDK.

`docs/worklog.md` records the decisions behind the current version, change by
change.

## Status

The generator works end to end: maps in, or a procedural world from a seed, and
a world out, viewed and exported. The procedural stages are a first tuning.
The menu plan in the work log (section 44) is done.

## Licence

MIT: see [LICENSE.md](LICENSE.md).
