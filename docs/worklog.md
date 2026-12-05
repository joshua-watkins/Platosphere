# Work log — unsupervised session, 2026-12-05

This log records the decisions made while working through the issue list
without supervision, so they can be reviewed afterwards. Each section maps to
one or more commits. Item numbers refer to the 27-item list from the review.

## Order of work

Items were not done in list order. The WinUI 3 migration (item 27) was done
**first**, because:

- **The UWP app can't run on this machine.** Deploying it fails the developer
  licence check (`Err_DevLicense_Failed`), so nothing in the UI could be
  verified. An unpackaged WinUI 3 app can be launched and screenshotted
  directly.
- **Unit tests (item 24) need a plain .NET library.** UWP projects can only
  reference .NET Standard 2.0, and the model code uses `MathF`, which needs
  .NET Standard 2.1. Testing UWP code directly needs a deployed test app,
  which has the same licence problem.
- **The renderer would otherwise be fixed twice.** WinUI 3 can't use C++/CX,
  so the renderer has to be rewritten regardless. Fixing items 6 and 10 in
  C++/CX first would mean doing that work twice.

After the migration, the remaining items were done roughly in dependency
order. Each has its own commit.

## 1. Migrate to WinUI 3 (item 27; also items 6 and 23)

**Target stack:**
- **.NET 10** (current LTS), Windows App SDK **2.7.0**, Windows SDK 10.0.26100.
- **Unpackaged and self-contained** (`WindowsPackageType=None`,
  `WindowsAppSDKSelfContained=true`). The app runs straight from `bin\` with
  no install, no certificate and no Developer Mode. MSIX packaging can be
  added back later. `Package.appxmanifest` was removed, but the tile and logo
  assets are kept.
- **Platforms:** x64 and ARM64, as before.

**Project layout:**

| Project | Was | Now |
|---|---|---|
| `PlateCarree` | UWP app (.NET Native) | WinUI 3 app, SDK-style project |
| `PlateCarree.Core` | — | New `net10.0` library holding `Model/`, moved unchanged from the app. Has no UI dependencies, so it is unit-testable. |
| `Wavefront Formats` | UWP class library | SDK-style `net10.0` library, code unchanged |
| `MeshRenderer` | C++/CX Windows Runtime component | **Removed**; rewritten in C# under `PlateCarree/Rendering/` |

**Why the renderer moved to C#:** WinUI 3 doesn't support C++/CX. The
alternative was a C++/WinRT component plus a C#/WinRT projection project to
call it, which means two toolchains and a fragile build. Instead, the renderer
uses [Vortice](https://github.com/amerkoleci/Vortice.Windows) 3.8.3, a thin
.NET binding for Direct3D 11 and DXGI. The structure is a line-by-line port:
same shaders, same constant buffer layout, same camera maths, using
`System.Numerics` matrices. Those have the same row-vector and right-handed
conventions as the DirectXMath `...RH` functions.

**Rendering target:** the old code drew into a `SurfaceImageSource`. The new
code draws into a **`SwapChainPanel`**, the recommended surface for continuous
3D rendering in WinUI 3. A swap chain keeps its back buffers, so the render
target and depth buffer are created **only when the panel is resized**.

- **Item 6 (resources recreated every frame) is fixed by this.** Your memory
  leak suspicion was correct. The C++ code called `ComPtr::GetAddressOf()` on
  the render target, depth stencil and depth texture every frame.
  `GetAddressOf()` does **not** release the previous object
  (`ReleaseAndGetAddressOf()` does), so one render target view, one depth
  texture and one depth view leaked every frame. The same pattern leaked the
  vertex and index buffers each time a world was generated.
- The swap chain is sized in physical pixels and scaled back down to the
  panel's DIPs with `IDXGISwapChain2.MatrixTransform`. The old code ignored
  the display's DPI scaling.

**Shaders** are compiled when the app starts, with D3DCompiler (`vs_5_0` /
`ps_5_0`). The `.hlsl` files are copied next to the exe. `d3dcompiler_47.dll`
ships with Windows 10 and later.

**Faithfully ported bugs:** the textured render path keeps its known bugs (the
mesh's vertex data is never assigned, the stride is wrong, the semantic and
offset don't match, the index count is never set). This keeps the migration
diff a straight port; they are fixed separately under item 10. The one
unavoidable change is that the texture is now given as decoded BGRA pixels
rather than encoded image bytes. The old code decoded the image with
DirectXTK's WIC (Windows Imaging Component) loader. No .NET equivalent is
available (Vortice.WIC 3.8.3 has no build for this framework), and decoding is
better done asynchronously by the caller anyway.

**Other changes forced by the platform:**
- **No `Window.Current` in WinUI 3.** `App` exposes `MainWindow`, `RootFrame`
  and `MainWindowHandle`. `MainWindow` is a new window that hosts the frame.
  Pages still provide their own title bar element.
- **File pickers must be parented** to the window handle
  (`InitializeWithWindow`) in desktop apps.
- **Image loading:** `ProjectionPicker` now reads pixels with
  `BitmapDecoder.GetPixelDataAsync` (a plain `byte[]`) instead of the
  `IMemoryBufferByteAccess` COM cast, which doesn't work under modern .NET.
- **Removed: the renderer's `Suspending` handler** (`IDXGIDevice3.Trim`).
  Desktop apps aren't suspended.
- **Removed: `Light.h`**, which was an empty struct.
- **Removed: `AssemblyInfo.cs` and `Default.rd.xml`.** SDK-style projects
  generate the former, and the latter was .NET Native only.
- **Projection field of view is now capped at 171°.** For panels narrower than
  1:4, the old formula exceeded 180°, which throws in `System.Numerics`
  (DirectXMath only asserts).
- **`OrbitalCamera.Rotate(pitch, roll, yaw)`** passed its arguments to
  DirectXMath in the wrong order. The port passes them correctly. Nothing
  calls it.

**Item 23 (unused packages):** `Microsoft.Toolkit.Uwp.UI.Controls` was not
carried over. It was never used, and there's no UWP toolkit for WinUI 3. The
DirectXTK package went with the C++ project.

**Verified:** builds for x64 and ARM64. On x64, the app launches, the Start
page renders, and "Platonic Solid" opens a world tab showing the
tetrahedron drawn by the new renderer. Checked with screenshots driven
through UI Automation.

**How to build and run:** open `PlateCarree.sln` in Visual Studio and press
F5, or run `dotnet build -p:Platform=x64` and launch
`PlateCarree\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\PlateCarree.exe`.

## 2. Unit test project (item 24)

`PlateCarree.Tests` is a `net10.0` **MSTest** project that references
`PlateCarree.Core` and `Wavefront Formats`. I picked MSTest because it's the
Visual Studio default with no extra setup, and the packages were already in
the local cache. `PlateCarree.Core` grants `InternalsVisibleTo` to the test
project so the internal projection classes can be tested directly.

The project starts with baseline tests for behaviour that is already correct:
`Vertex` maths, and tetrahedron subdivision (face and vertex counts follow
Euler's formula, vertices lie on the unit sphere, indices are in range). Each
later fix adds tests for the behaviour it changes.

Run with `dotnet test`, or from Test Explorer in Visual Studio.

## 3. Projections: implement missing directions (item 13)

**Convention, now documented on `Projection`:** image coordinates are in
[-1, 1] on both axes, +y is north, and the whole map just fits in that square.
`PlateCarree` already did this. For Hammer and Mollweide, which are 2:1
ellipses, the map becomes the unit circle x² + y² ≤ 1.

**Bug fixed in Hammer's existing forward projection:** it dropped the factor 2
in the x formula and never normalized, so it returned values in roughly ±1.41.
Every `ImageToCoord` rejects anything outside [-1, 1].

**Implemented:**
- **Sinusoidal:** inverse.
- **Hammer:** inverse.
- **Mollweide:** forward and inverse. The forward direction solves
  2θ + sin 2θ = π sin φ with Newton's method. Because the function is concave,
  this converges monotonically and never divides by zero (checked to 1e-9 over
  the full latitude range).

**API additions:**
- `Contains(x, y)` reports whether an image point is on the map.
- `ImageToCoord` throws `ArgumentOutOfRangeException` for points inside the
  square but outside a curved map's outline, matching the existing
  range-check behaviour.
- At the poles, where every longitude meets, the inverses return longitude 0.
- Argument validation now also rejects NaN.

**Bug found by the tests:** Hammer's inverse returned longitude 180 at the
poles. `2z² − 1` rounds to −ε there, and `atan2(0, −ε)` is π. Fixed.

**Tests:**
- Origin and edge points map correctly.
- Forward then inverse round-trips over a grid, for all four projections.
- Out-of-range input (including NaN) throws.
- Corners are outside the curved maps.
- The Mollweide equation is solved.
- **Equal-area check:** the three equal-area projections are tested to keep the
  area ratio of 10°×10° cells at the equator and at 60°N. This catches formula
  errors independently of the implementation.

I deliberately did **not** add a test against a "published" reference value.
The one I recalled from memory didn't match a hand calculation, so I couldn't
trust it.

## 4. Other Platonic solids (item 1; also item 20)

`PlatonicSolidWorld` used to build a tetrahedron whatever `Geometry` it was
given. It now builds all five solids, from a new `PlatonicSolids` class.

**How the base solids are built:**

- **Vertices** use the standard coordinates, normalized onto the unit sphere.
  The tetrahedron keeps its original hand-placed vertices (one at the north
  pole), so existing tetrahedron worlds look the same.
- **Faces are derived from the geometry, not typed in by hand.** For the
  triangle-faced solids (tetrahedron, octahedron, icosahedron), every three
  vertices that are mutually one edge apart form a face. For the cube and
  dodecahedron, each face is the 4 or 5 vertices furthest along that face's
  normal (the vertices of the dual solid), sorted into order around the
  normal. Typing in 60 index triples by hand would be error-prone and hard to
  review.
- **Square and pentagonal faces are split into a fan around a new centre
  vertex**, rather than along diagonals. This gives triangles that are closer
  to equilateral, so the subdivided mesh is more even. The cost is extra base
  triangles: 24 for the cube and 60 for the dodecahedron.
- **Winding:** each triangle is oriented to match the original tetrahedron,
  which the renderer draws as front-facing: (B − A) × (C − A) points into the
  sphere. Subdivision keeps the winding.

**Bug found by the tests:** my first dodecahedron used the wrong dual
icosahedron for its face normals. (0, ±1, ±φ) is the dual of the *other*
dodecahedron orientation; this one needs (0, ±φ, ±1). The face and vertex
counts still came out right, but the "faces" were the wrong vertices and
pentagon diagonals became edges. The closed-mesh test caught it after one
subdivision (12 extra vertices, one per face). A new test checks each face
directly: every side must be one edge long.

**Platonic Base picker (item 20 done here):** the combo box was empty, so
there was no way to choose a solid. WinUI 3 can't display boxed .NET enum
values as items, so the combo box now binds to the solid's name (`GeometryName`)
instead. `Geometry` now raises `PropertyChanged`, along with `GeometryName`
and `IsPlatonicGeometry`.

Projection tabs still generate a subdivided tetrahedron until `ProjectionWorld`
is fixed (item 9).

**Tests:**

- Each solid has the right vertex, face and side counts, and every face is a
  regular polygon in cyclic order.
- Triangle counts after the fan split are correct.
- For every solid, at resolutions 0 to 3, the counts follow Euler's formula
  (V = F/2 + 2) and faces ×4 per level.
- Vertices lie on the unit sphere, and indices are in range.
- Every triangle is wound the same way.
- The mesh is closed: each directed edge appears once and its reverse
  appears once.

**Verified in the app:** the Platonic Base combo box lists the five solids and
selecting one updates the view model. I did *not* see a generated cube or
icosahedron on screen. Generating needs a topography image, and the file
picker can't be driven from automation. Save/Open (item 14) will make that
possible by opening a setup file from the command line.

## 5. ProjectionWorld (item 9)

`ProjectionWorld` builds a latitude/longitude grid: one vertex at each pole and
rings in between. Its face indexing had several independent bugs:

- Longitudes were spaced by 2π / (n + 0.5) instead of 2π / n, leaving a gap at
  the date line.
- The south cap's loop stopped one triangle early and then closed the ring
  from the wrong index.
- The band between rings built its last quad from the *next* ring
  (`i + numLongitudes`), so every band had a stray triangle.
- The north cap's loop condition was always false, so the north cap was never
  closed except for one triangle.
- Winding wasn't consistent.

The construction is short, so I **rewrote it** rather than patching each
index. The new version has a small `At(ring, longitude)` index function that
wraps around the date line. It also rejects grids smaller than 3×3.

**Shared helpers:** `AddVertex` (dedupe) and `AddTriangle` (orient to the
front-facing winding) moved from `PlatonicSolidWorld` up to `World`, and both
world types use them.

**Resolution for projections (decision):** the Resolution slider now applies
to projection worlds too, and is no longer hidden on projection tabs. Level R
gives 2^(R+1) longitudes by 2^R + 1 latitudes. That is about 2·4^R vertices,
the same as a Platonic solid subdivided to level R, so the slider means the
same thing for every geometry. The default (6) gives a 128 × 65 grid.

The alternative was one vertex per map pixel, which is what the unused
`World.FromMaps` did. I rejected it because a typical 21600 × 10800 Blue
Marble image would mean 233 million vertices.

**Removed:** `World.FromMaps` and the array-based `ApplyMaps` overload it
called. Nothing used them. The app samples maps through the callback overload
instead, and the array version had its own bugs (radians fed to the degree
maths, and a subtracted bathymetry). They are replaced by
`World.Create(geometry, resolution)`, which the Generate command now uses.

**Tests:** vertex and face counts, vertices at the expected latitude and
longitude, consistent winding, closed mesh, rejection of degenerate sizes,
vertex count matching the Platonic solids per level, and `World.Create`
dispatch.

## 6. Serialization (item 11)

**Bugs in the old `PlatonicSolidWorld` serializer:**

- **Writing:** vertex 0 was written at byte 0, over the vertex count. The
  vertex offset left out the 4-byte header.
- **Reading:** it set `List.Capacity` and then assigned `list[i]`. Capacity
  doesn't add elements, so the first read threw
  `ArgumentOutOfRangeException`. Loading never worked.
- **Reading:** it loaded into a new tetrahedron, so the result would have
  started with that tetrahedron's 4 vertices and 4 faces.
- Geometry, geoid and vertex colours weren't stored (there was a TODO for the
  first two).
- The sync wrappers blocked on `Task.Run(...).Result`. The "async" versions
  wrote to one array from two tasks, which bought nothing: the work is
  memory-bound and takes milliseconds.

**Rewritten** as `World.Serialize(Stream)` and `World.Deserialize(Stream)`,
with `ToSerializedData()` and `FromSerializedData(byte[])` wrappers. It now
lives on the base class, so projection worlds serialize too. The format uses
`BinaryWriter`, which is always little-endian, so x64 and ARM64 files are
interchangeable:

| Field | Type |
| --- | --- |
| Magic `PCWD` | 4 bytes |
| Format version (1) | int |
| Geometry | int |
| Geoid A, B, C | 3 × float |
| Vertex count, then vertices | int, n × 3 floats |
| Colour count (0 or vertex count), then colours | int, n × 3 floats |
| Face count, then faces | int, n × 3 ints |

**Loading validates everything:** the magic and version, the geometry value,
counts against the bytes left (so a corrupt count can't trigger a huge
allocation), the colour count against the vertex count, and every face index.
Any failure, including truncation, throws `InvalidDataException`, so callers
catch one exception type.

`Geometry` and `Geoid` on `World` are now publicly readable (setters are still
protected or private). Saving and loading needs them, and so do the tests.

**Where it's used:** nothing calls it yet. The Save file (item 14) stores the
setup, not the generated mesh, as you asked. Keeping a working mesh format
costs little, and is useful if generated worlds are cached later.

**Tests:** round trips for unmapped worlds of three geometries and for a
mapped world (with colours and geoid); the header bytes; rejection of other
data, an unknown version, truncation at five points and a bad face index; and
reading from the middle of a stream.

## 7. OBJ writer (item 12)

You asked me to use my judgement here. Nothing called the writer yet, so I
changed its API freely.

**Fixed:**

- **Culture:** numbers were formatted with the current culture, so on a
  German, French or Russian system it wrote `v 1,5 …`, which no OBJ reader
  accepts. All output now uses the invariant culture. There's a test that runs
  under `de-DE`.
- **Face, line and index types** were `float`, so index 16777217 would
  silently round. They are `int` now.
- **Ambiguous overloads:** `WriteGeometricVertex(x, y, z)` sat alongside
  `(x, y, z, w = 1)`, and `WriteTextureCoordinates` had three overloads with
  optional parameters. These are now plain overloads.
- The coloured-vertex overload is renamed `WriteColoredVertex` and documented
  as a non-standard extension. Blender and MeshLab read it.
- The "Paramter" typo is fixed.

**Other decisions:**

- **Namespace:** `System.IO` became `Wavefront`. Libraries shouldn't add types
  to BCL namespaces, because it causes collisions and confuses IntelliSense.
  The three empty stub classes (OBJ reader, MTL reader and writer) moved too
  and are otherwise unchanged.
- **Async methods removed.** Each one awaited a `string.Format` per line,
  which for a million-vertex mesh means a million awaits. Export runs off the
  UI thread instead (item 2), which avoids blocking without per-line awaits.
- **Encoding:** UTF-8 without BOM (was ASCII, which turns non-ASCII comment
  text into `?`). Line endings are `\n`. The buffer is 64 KB (was 1 KB).

**New `World.ExportObj(Stream)`:** `PlateCarree.Core` now references
`Wavefront Formats`.

- Writes every vertex, with its colour when the maps have been applied.
- **Flips the winding.** OBJ viewers treat counter-clockwise faces as
  front-facing, which is the opposite of this renderer's convention. Without
  the flip, the exported planet renders inside-out in Blender. Tested by
  checking every exported face normal points outward.
- Coordinates are left as generated, with +Z north and units in km for
  WGS84. A header comment says so. Most tools assume +Y is up, so the planet
  imports on its side. Blender's importer has an axis option for this. I chose
  not to silently rotate the data.

**Tests:** output under the `de-DE` culture, the exact text of every
statement type, float round trips, and for `ExportObj`: counts, colours, and
1-based outward-facing faces.

## 8. Bilinear map sampling (item 5)

**The commented-out bilinear code was not correct.** It took neighbours with
`floor` and `ceil`, so whenever the sample point fell exactly on a pixel,
`floor == ceil` and both weights `(ceil − x)` and `(x − floor)` were 0. Those
samples came out as 0, i.e. black or sea level. It also indexed the cache as
2-D after the cache became `[x, y, channel]`, and didn't handle the image
edges. So I wrote a new version rather than enabling it.

**New `Model.MapImage` in Core** (unit-testable; the view model now
delegates to it):

- **Pixel-centre convention (decision):** pixel *i* covers [i, i+1) of the
  image, so its centre is at i + 0.5. Equirectangular data sets such as NASA's
  Blue Marble and ETOPO define pixels as areas this way. The old
  nearest-pixel code instead stretched the first and last pixel *centres* to
  exactly ±180°, which shifted the map by up to half a pixel.
- **Date line:** plate carrée maps wrap horizontally, so a sample at 180° is
  blended from the last and first columns. Before, it took only one of them,
  which made a visible seam on the globe. A new `Projection.WrapsHorizontally`
  property is true only for plate carrée.
- **Poles and non-wrapping edges** clamp to the edge pixel.
- **Brightness** (used for elevation) is interpolated from the summed RGB, so
  it's exactly the mean of three interpolated channels.

**Item 8 (wasted work), done here too:** `MapImage` keeps the decoder's BGRA
buffer as it is. Before, every load copied it pixel by pixel into a
`byte[w, h, 3]`. For a 21600 × 10800 image that copy was 233 million
iterations and 700 MB more memory.

**Known limitation:** for the curved projections (Sinusoidal, Hammer,
Mollweide), samples within half a pixel of the outline blend in background
pixels from outside the map. The image picker only produces plate carrée maps
today (`ProjectionPicker` hard-codes it), so this doesn't affect anything yet.

**Tests (hand-computed values on a 4 × 2 image):** exact values at pixel
centres; interpolation at ½ and ¼ steps and at a four-pixel centre; wrapping
at ±180°; clamping at the poles and at a non-wrapping edge; BGR channel order
with alpha ignored; argument validation.

## 9. Wasted work in the model (item 8)

(The per-pixel image copy was removed in section 8.)

- **`Vertex` equality was reflection-based.** A struct without its own
  `Equals` and `GetHashCode` uses `ValueType.Equals`. That compares fields
  bitwise when it can, but structs containing floats can't use the bitwise
  path, so it falls back to reflection. Every `VertexMap` lookup during
  subdivision went through that. `Vertex` now implements `IEquatable<Vertex>`,
  `GetHashCode` (`HashCode.Combine`) and `==`/`!=`. A test checks that 0 and
  −0 compare and hash the same, so dedupe can't miss a vertex on the sign of
  zero.
- **Subdivision** looked each midpoint up three times (`ContainsKey`, `Add`,
  then indexer reads when building faces). It now does one lookup through
  `AddVertex`, and is 15 lines instead of 60.
- **`ApplyMaps` removed and re-added every vertex in `VertexMap`.** The map
  is only needed to find shared vertices while the mesh is built, so
  `ApplyMaps` now clears it. Deserialization doesn't fill it either.
- **`ApplyMaps` was `async Task` with no `await`.** It ran synchronously on
  the caller's thread, so it only looked asynchronous. It's now a plain
  `void`, documented as CPU-bound. The app runs it on a background thread
  (item 2), which is where the asynchrony belongs.
- **`GetVertexBuffer`/`GetColorBuffer`/`GetIndexBuffer`** returned lazy
  `IEnumerable`s that every caller immediately `ToArray`'d. That costs an
  iterator step per float and repeated array growth. They now return
  arrays sized exactly.

**Measured** (Release, tetrahedron at level 8, 131 074 vertices): building the
mesh went from **201 ms to 34 ms**, and the three buffers from 10 ms to 2 ms.
Each level is ×4, so at level 11 that's roughly 13 s → 2 s.

## 10. Responsiveness and error handling (items 2, 3, 4)

**Item 3: `async void` crashes.** Every async command was written as
`new RelayCommand(async () => …)`. An async lambda passed as an `Action`
compiles to `async void`, so any exception (a locked file, an unreadable
image, a cancelled picker that returns something unexpected) went straight to
the dispatcher and killed the process. This affected Open, Save, Save As,
Export, Generate and the image pickers.

**New `AsyncRelayCommand` / `AsyncRelayCommand<T>`:**

- Takes a `Func<Task>`, awaits it, and catches any exception. It shows the
  exception in a dialog titled with the failed action ("Couldn't generate the
  world", and so on).
- **Disabled while running**, so a double-click can't start two generations
  at once.
- Has a public `ExecuteAsync` so commands can await each other. Save calls
  Save As this way.
- The one remaining `async void` is its `ICommand.Execute`, which `ICommand`
  requires. It can't throw, because `ExecuteAsync` catches everything.

`App.ShowErrorAsync` shows the dialog. WinUI allows only one `ContentDialog`
at a time, so errors raised while one is open are written to the debug output
and not shown. **Safety net:** `Application.UnhandledException` is now marked
handled and reported the same way, so anything that still escapes doesn't
close the app and lose the user's work.

**Item 2: UI freeze.** Generation now runs on a background thread
(`Task.Run`). Before it runs, Generate copies everything the worker reads:
the geometry, the resolution, the three `MapImage`s and the "bright is deep"
setting. Changes in the UI mid-run therefore can't race with it. `MapImage`
is immutable, so sampling it from the worker is safe. The finished mesh is
handed to the renderer back on the UI thread. An indeterminate progress bar
shows under the button while it works (`IsGenerating`). Image decoding was
already asynchronous through WinRT, and section 8 removed the synchronous
pixel copy that followed it.

**Item 4: Generate disabled until ready.** Generate's `CanExecute` is "a
topography map is loaded and not already generating". `ProjectionPicker` now
raises `PropertyChanged` for `IsComplete`. `WorldTab` listens and raises
`CanExecuteChanged` for Generate and the auto-resolution check. The pickers
are now get-only (nothing replaced them), so the subscription is made once.

**Verified:** in the running app, Generate World is disabled on a new tab.
I couldn't click through the file picker to check that it then enables.
Section 11's command-line open made that possible, and it's verified there.

## 11. Slider naming and Tilt (items 19, 21)

**Item 19: the names didn't just mismatch, the camera was wrong.** The slider
labelled "Latitude" was bound to `Camera.Azimuth`, and "Longitude" to
`Camera.Inclination`. In spherical coordinates, azimuth is normally the
longitude-like angle, so the names were backwards. Looking into it turned up
real camera bugs:

- `GetViewMatrix` applied the longitude rotation (about Z) *before* the
  latitude rotation (about the fixed X axis). At longitude ±90° the camera
  sits on the X axis, so the **Latitude slider did nothing**. At other
  longitudes it moved the camera along a skewed path.
- Up was a fixed +Z, which is parallel to the view direction at ±90°
  latitude. `LookAt` degenerates there, and the slider's range reaches
  exactly ±90.
- The starting position was (0, −r, 0), so slider value 0 showed longitude
  −90°.

**Fixed:** the properties are renamed `Latitude` and `Longitude` to match the
labels. The camera position is now computed directly as
r·(cos φ cos λ, cos φ sin λ, sin φ), so the slider values are the latitude
and longitude at the centre of the view (0/0 looks at the prime meridian on
the equator). Up is the local north tangent, which is well defined
everywhere. Latitude is clamped to ±90. All sliders also get tooltips and
automation IDs for UI tests (`ViewLatitude`, `ViewLongitude`, `ViewDistance`,
`Resolution`, `Tilt`). "r" stays as the label because the column is 40 px
wide; its tooltip explains it.

**Item 21: Tilt moved into the view model.** `WorldTab.Tilt` (degrees) is now
the source of truth and is saved with the setup (section 12). The renderer no
longer knows about "tilt". It has a general `ModelTransform` matrix instead,
and the view sets it from `VM.Tilt` when that changes. The model matrix is now
also transposed for HLSL like the view matrix, which it wasn't before. The
only visible effect is that positive tilt now leans the other way, which is
now the mathematically correct direction.

**Verified:** screenshots show the latitude and tilt sliders changing the
view.

## Skipped (as requested)

Items 16 (split maps), 17 (auto resolution), 18 (Edit/Help menus), 22 (Start
page / New tab duplication), 25 (README) and 26 (signing certificate).
