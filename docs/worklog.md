# Work log — unsupervised session, 2026-12-05

This log records the decisions made while working through the issue list
without supervision, so they can be reviewed afterwards. Each section maps to
one or more commits. Item numbers refer to the 27-item list from the review.

## At a glance

All 21 items that weren't skipped are done, each in its own commit. 122 unit
tests pass, and the main flows were checked in the running app (see each
section's **Verified** paragraph).

| Section | Items | Commit |
| --- | --- | --- |
| 1. Migrate to WinUI 3 | 27, 6, 23 | `9e78a5a` |
| 2. Unit test project | 24 | `769dda3` |
| 3. Projections | 13 | `41dec5d` |
| 4. Other Platonic solids | 1, 20 | `9ad0968` |
| 5. ProjectionWorld | 9 | `66ca69b` |
| 6. Serialization | 11 | `f54746e` |
| 7. OBJ writer | 12 | `aa28eea` |
| 8. Bilinear map sampling | 5 | `a7071a9` |
| 9. Wasted work in the model | 8 | `0c39fa6` |
| 10. Responsiveness and error handling | 2, 3, 4 | `7360df2` |
| 11. Slider naming and Tilt | 19, 21 | `2798e9c` |
| 12. Save, Open and Export | 14, 15 | `b1deec3` |
| 13. Render only the active tab | 7 | `17af3ad` |
| 14. Textured render path | 10 | `6d2168c` |
| 15. Renderer in its own library | review 1 | `1c32082` |
| 16. Resolution limits | review 2 | `f66cd79` |
| 17. Culture always explicit | review 4 | `ac9dce0` |
| 18. Packaged worlds (.ptw) | review 3 | `ec7c09f` |
| 19. Solution file is now .slnx | | `026c611` |
| 20. Test coverage review | | `28a6b86` |
| 21. Serializer removed; packages limited to 1 GB | | `4736b31` |
| 22. UI automation tests | | `1008c6a` |
| 23. The code's own TODOs | | `9c61ba1`, `f6c74d7`, `261276c` |
| 24. Automatic resolution | 17 | `71a7eab` |
| 25. Close button on each tab | | `7d66896`, `6237890`, `77089cc` |
| 26. Curved projections leave out the background | | `13c8a01`, `9c1c64a` |
| 27. MSI installer | 26 | `88e001a` |
| 28. README | 25 | `2b6f5d4` |
| 29. Textured worlds: seams, poles and Show as texture | | `aca4eaa`, `30e457a` |
| 30. Unsaved changes and the save prompt | | `a215e06` |
| 31. Start page merged into the New tab, with recent worlds | 22 | `33b2287` |
| 32. Title bar and tab colours | | `eddd5c0`, `0fd4188`, `08e8f4f` |
| 33. Panel padding, geometry preview, original logo | | `a1cf3da` |
| 34. Logo on the start panel | | `bee2365` |
| 35. Dragging the view turns the world | | `e21dc96` |
| 36. Shaded relief between the vertices | | `7fa2aa5` |
| 37. Mouse wheel zoom, further zoom out, starting zoomed out | | `f555398` |
| 38. The app's icon | | `bd6fb1c` |

Sections 23 to 28 have their own list of **considerations for your review**
at the end of the log, followed by answers to your questions and proposals
for items 16 and 22.

**Decisions most worth your review:**

- The renderer was rewritten in C# with Vortice instead of C++/WinRT
  (section 1).
- The Resolution slider now applies to projection worlds, and they are no
  longer one vertex per pixel (section 5).
- The setup file format is `.xtw` XML with relative map paths. The generated
  mesh isn't saved (section 12).
- Exported OBJ files are left +Z-up rather than rotated to +Y-up (section 7).
- Positive tilt now leans the opposite way to before, which is the
  mathematically correct direction (section 11).
- I added a command-line argument for opening a `.xtw` (section 12).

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
| --- | --- | --- |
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

**How to build and run:** open `PlateCarree.slnx` (section 19) in Visual Studio and press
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
the same as a tetrahedron subdivided to level R. (I originally wrote "the
same as every Platonic solid", which is wrong; see section 16.) The default
(6) gives a 128 × 65 grid.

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

> **Removed later (section 21).** Once `.stw` was dropped, nothing used
> this format, so you asked for it to go. The record below is kept for
> history.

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
Section 12's command-line open made that possible, and it's verified there.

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

## 12. Save, Open and Export (items 14, 15)

As you specified: **Save stores the setup, Open opens it, and Export writes
OBJ.** The `.stw` choice stays in the Export dialog but isn't written yet.

**Setup file (`.xtw`):** a new `Model.WorldSetup` class in Core reads and
writes it, so it's unit-tested. It's XML, because `LoadFromSaveFile` had
already started on an `XmlDocument`, and XML is readable and diffable. It
stores:

- name
- geometry
- resolution and whether it's automatic
- tilt
- "bright is deep"
- the paths of the three map images

The file has a `version` attribute. Files from a newer version are refused
with a clear message rather than misread.

- **Map paths are stored relative to the `.xtw`** when they're on the same
  drive. A folder holding a setup and its maps can then be moved, zipped or
  shared and still open. On load they resolve against the file's own folder.
- **The generated mesh is not stored.** It's quick to regenerate (section 9),
  and a level-11 mesh would be hundreds of MB.
- **Validation:** malformed XML, a wrong root element, unknown or `Unknown`
  geometry, an out-of-range resolution, NaN tilt and bad booleans all raise
  `InvalidDataException`, which the Open command shows to the user.
- Numbers are written with the invariant culture.

**Open:**

- `WorldTab.OpenAsync` loads the setup, then each map.
- **A missing or unreadable map doesn't stop the tab opening.** The tab opens
  with everything else loaded, and one dialog lists the maps that failed, so
  you can pick replacements instead of losing the whole setup.
- The tab title is the world's name, or the file name if there's no name, or
  "World n" for a new tab. Editing the Name box updates the title live.

**Item 15:** the Start page's "Open file" uses the same picker
(`Main.PickWorldFileAsync`) and passes the path to the Main page. The Main page
opens it with the same `OpenFile` command as File > Open, so there's one code
path. If opening fails from the Start page, a New tab is shown rather than an
empty window.

**Command line (addition):** `PlateCarree.exe path\to\world.xtw` opens the
file directly. It goes through the same Main-page path. Unpackaged apps don't
receive the arguments in `LaunchActivatedEventArgs`, so they're read from
`Environment.GetCommandLineArgs()`. I added this so I could test the app end
to end without driving file dialogs. It's also the hook a file association
will need.

**Save / Save As:** Save writes to the tab's file, or falls through to Save
As if the tab has never been saved. Files are written to `<name>.tmp` and then
moved over the target. A failure part-way (disk full, file locked) therefore
leaves the previous file intact rather than truncated. The old code opened
the file `ReadWrite` without truncating, so a shorter save would have left
stale bytes at the end.

**Export:**

- Writes the most recently generated world with `World.ExportObj` (section 7),
  on a background thread and with the same safe write.
- Disabled until the active tab has generated a world. `Main` listens to the
  active tab for `GeneratedWorld` changes.
- Choosing `.stw` shows "isn't supported yet" and deletes the empty file the
  save dialog had already created. Enabling it is now a two-line change
  (`World.Serialize`, section 6), if you want it.

**Removed:** `WorldTab(StorageFile)`, `LoadFromSaveFile`, `StoreToSaveFile`,
`ExportToObjFile` and the unused `SaveFile` property. Plain paths replace
`StorageFile`, since an unpackaged app has normal file access.

**Verified end to end** with synthetic maps (a red continent at 0°/0°, a
yellow one at 90°E 45°N, and a polar cap north of 75°N):

- Launching with an `.xtw` opens the tab with its name, maps and settings,
  and enables Generate.
- Generate builds and renders the icosahedron world.
- With the camera at 0/0, the red continent is centred. At 90°E 45°N, the
  yellow one is centred, with the cap above it and red to the west (left).
  Looking down from the pole is clean. This also confirms section 11's camera
  fix and the map orientation.
- File > Save after changing tilt writes tilt 23, keeps the relative map
  paths, and leaves no temporary file.
- A setup pointing at a missing bathymetry map opens with the other maps
  loaded, and a dialog names the missing file.

Not verified: the Save As, Export and Open file dialogs themselves, because
automation can't drive them. The code behind them is the same as the tested
paths.

**Tests (Core):** a round trip of every setting (including XML-special
characters in the name), relative paths surviving a folder move, invariant
culture, defaults for missing elements, and rejection of 11 kinds of invalid
file.

## 13. Render only the active tab (item 7)

Every world view subscribed to `CompositionTarget.Rendering` in its
constructor and never unsubscribed. Every tab ever opened therefore redrew its
scene every frame (about 60 times a second), visible or not. The static event
also kept each view, and its GPU device and buffers, alive for the life of the
process.

- `Tab` has a new `IsActive` property, kept up to date by `Main.ActiveTab`.
- A world view subscribes to `Rendering` only while it is **loaded and its
  tab is active**, and unsubscribes otherwise. Hidden tabs cost nothing, and
  unloaded views can be garbage-collected.
- The background colour is read from resources once, not looked up in the
  resource dictionary every frame.

I kept each tab's renderer (device, mesh and swap chain) alive while it's
hidden, so switching back is instant and the generated mesh isn't lost. The
cost is GPU memory per open tab. There is no Close Tab command yet, so tabs
can't be released individually anyway.

**Accessibility fix found while testing:** the Pivot used `ToString()` as each
tab's accessible name, so screen readers announced every tab as
"PlateCarree.ViewModel.WorldTab". `Tab.ToString()` now returns the title.

**Verified:** with two world tabs open (one generated), switching away and back
shows the first world unchanged, and the second tab renders while selected.
UI Automation now reports the tabs as "Test world" and "World2".

## 14. Textured render path (item 10)

These four bugs were carried over from the C++ renderer on purpose (see
section 1). Each one alone stopped the textured path from drawing anything:

- **Vertex data never assigned:** `FromCoordinates` built `vertexData` and
  then dropped it, so the vertex buffer was created from null.
- **Wrong stride:** 6 floats for a 5-float vertex (position plus UV).
- **Wrong input element:** the semantic was `COORDINATES` (the shader
  declares `TEXCOORD0`) at offset 8 (it follows the 12-byte position).
  Creating the input layout failed, and the C++ code ignored the failure. The
  try/catch I'd ported to mirror that is gone, so a mismatch now fails loudly
  at start-up.
- **Index count never set** for textured meshes, so it would have drawn
  0 indices.

**Also fixed:**

- The sampler wrapped vertically. For a world map, the bottom row (south
  pole) would bleed into the top row (north pole). It now wraps horizontally
  (across the date line) and clamps vertically. Anisotropy was set to 16,
  which only applies to anisotropic filtering, so it's now 1.
- `FromCoordinates` now checks that the texture size matches its pixel
  buffer, and that the arrays are whole vertices.

**Verified:** nothing in the app builds textured meshes yet, so I tested with
a temporary change to Generate, then reverted it. The change gave each vertex
UVs from its longitude and latitude, and used the vegetation image as the
texture. The globe rendered with pixel-sharp continent edges, rather than the
per-vertex colour blur, in the right places and orientation.

**For later:** a real textured mode needs the UV seam at the date line
handled. Triangles that cross it interpolate u from about 1 back to 0 and
smear the whole map across one thin strip. The usual fix is to duplicate the
vertices on the seam with u = 1. It would give full map resolution
independent of mesh resolution, so it's probably worth doing.

## Follow-up review

The changes below come from your review of the sections above.

### 15. Renderer back in its own library

You were right that the renderer didn't belong in the app. I had put it
there because that was the quickest place during the migration. It's now
`PlateCarree.Rendering`, a plain `net10.0` library that depends only on
Vortice (Direct3D 11, DXGI and the shader compiler). It has no UI framework
dependency, which makes it cleaner than the old C++/CX component, which took
a XAML `SurfaceImageSource`.

- **Swap chain handover:** the renderer creates a composition swap chain on
  the first non-empty `Resize`. It then raises `SwapChainCreated`, and again
  if the device is lost and rebuilt. The WinUI view attaches it to its
  `SwapChainPanel` (`ISwapChainPanelNative`). That is the only line that
  knows about XAML, and `Vortice.WinUI` is now the app's only Vortice
  package. `AttachTo(SwapChainPanel)` is gone.
- **Colours:** `UpdateFrame` takes a `Color4` instead of `Windows.UI.Color`.
- **Shaders are embedded resources**, so the library is self-contained. Before,
  the `.hlsl` files were loose files copied next to the exe.
- **Off-screen rendering:** `RenderToImage(width, height, background)`
  returns BGRA pixels. Drawing is now one `Draw(target, depth, …)` path that
  both the swap chain and the off-screen target use. The projection matrix is
  computed per draw rather than cached on resize.
- **`MeshRenderer(useSoftwareDevice: true)`** uses the WARP software
  rasterizer, which gives the same result on any machine.

**Tests (12 new), rendered off-screen with WARP:**

- The default tetrahedron is drawn.
- A patch under the camera is at the centre of the image.
- **North is up and east is right.** These lock in the camera fix from
  section 11.
- The camera's latitude and longitude are the view centre, including at
  the pole.
- **Faces are culled from behind.** This checks that `World`'s winding
  agrees with the renderer's.
- `ModelTransform` moves the mesh.
- The textured path shows its texture (section 14).
- The swap chain is created once and resized after that.

**Verified in the app:** the test setup opens, generates and renders as
before.

### 16. Resolution limits

As you decided: levels **1–15 are valid** and **5–11 are expected**. Levels
outside 5–11 are allowed, with a warning.

**Correction to sections 5 and 12.** I had said that every geometry has
about 2·4^level vertices at a given level. That's only true for the
tetrahedron and projection worlds. A solid's triangle count is its base
triangle count × 4^level, and the base counts are 4 (tetrahedron), 8
(octahedron), 20 (icosahedron), 24 (cube, 6 squares as fans of 4) and 60
(dodecahedron, 12 pentagons as fans of 5). At level 11 a dodecahedron has
251 million triangles, 15 times the tetrahedron's. The old slider maximum
of 11 therefore already allowed meshes far larger than I'd said.

**What can be built at all.** A mesh's index buffer is one array of
3 ints per triangle, and a .NET array holds at most `Array.MaxLength`
(about 2.1 billion) elements. That caps a mesh at **715,827,863
triangles**. The largest buildable level for each geometry:

| Geometry | Largest level |
| --- | --- |
| Tetrahedron, octahedron, projection | 13 |
| Icosahedron, cube | 12 |
| Dodecahedron | 11 |

**So levels 14 and 15 can't be built for any geometry.** I kept them valid
because you asked for 1–15, and a setup file asking for them still opens.
Building them would need the mesh split across several buffers. Even
level 13 would take tens of GB of memory while building. If you'd prefer
the valid range to end at 13, it's a one-constant change.

**Changes:**

- **Core (`World`):** `MinResolution`/`MaxResolution` (1, 15),
  `MinExpectedResolution`/`MaxExpectedResolution` (5, 11) and
  `IsExpectedResolution` are the single source of truth.
  - `MeshSize(geometry, level)` gives the exact vertex and triangle counts
    without building anything.
  - `GetResolutionError` explains why a level can't be built, or returns
    null.
  - `Create` checks it **before allocating**, so an impossible size fails
    at once with a clear message instead of an out-of-memory crash partway
    through.
- **Setup files:** levels outside 1–15 are rejected; the duplicate
  1–12 constants in `WorldSetup` are gone. Open no longer clamps to the
  slider range.
- **UI:**
  - The slider covers 1–15, bound to Core's constants.
  - A warning in the caution colour appears under it below 5 ("the world
    will look coarse"), above 11 (with the triangle count, "may be slow to
    generate and need a lot of memory"), and for sizes that can't be built
    (with the reason).
  - **Generate is disabled** while the size can't be built.

**Tests:**

- `MeshSize` matches the built mesh for every geometry at levels 1–4.
- The base triangle counts are right.
- Levels 0, −1 and 16 are rejected.
- Each geometry's largest buildable level passes the size check, and the
  next level up is refused.
- Levels 14 and 15 are refused for every geometry.
- `MaxTriangles` equals `Array.MaxLength / 3`.
- Setup files accept 1, 4, 12 and 15, and reject 0 and 16.
- The serialization tests that built level 0 now use level 1.

**Verified in the app** (icosahedron setup):

- Level 13 shows the "can't be built" message and disables Generate.
- Level 12 shows the large-mesh warning.
- Level 3 shows the coarse warning.
- Level 8 shows no warning.
- Back at level 6, Generate is enabled again.

### 17. Culture is always explicit

A new root `.editorconfig` makes the .NET culture analyzers **build errors
in every project**. Every culture-sensitive call must then name its
culture: `InvariantCulture` for anything in a file, `CurrentCulture` for
text shown to the user.

- CA1304 and CA1311: `ToLower`, `ToUpper` and similar.
- CA1305: `Parse`, `ToString`, `string.Format` and similar.
- CA1310: `StartsWith`, `Compare` and similar.

**What it found:** nothing in Core or Wavefront, since their file I/O was
already explicit. It found 7 `StartsWith`/`EndsWith` calls in the tests
(now `Ordinal`) and one `string.Format` in the image picker (now an
interpolation of a string).

**What it can't find:** interpolated strings (`$"…{n}…"`) format numbers
with the current culture, and no built-in analyzer flags them. I went
through all of them by hand:

- **One went into a file:** the comment at the top of every exported OBJ
  (`World.ExportObj`) has the vertex and face counts. It's now formatted
  with the invariant culture.
- Core's exception messages that contain numbers are now invariant too, so
  error text is the same everywhere.
- The two resolution warnings in the UI name `CurrentCulture`, so the user
  sees their own number formatting ("1.342.177.280" in German).

New code that interpolates numbers into a file needs
`string.Create(CultureInfo.InvariantCulture, $"…")`, and review has to
catch it.

### 18. Packaged worlds (.ptw)

As agreed: a **Packaged Terminus World** is one file holding the setup and
its maps, with no generated mesh. Export covers saving a mesh, so
**`.stw` is gone** from the Export dialog. Export now offers only OBJ.

**Format:** a zip, written by the new `Model.WorldPackage` in Core.

```text
world.xtw              the setup, unchanged format, map paths like maps/topography.png
maps/topography.png    each map that's set, byte for byte, original extension kept
maps/bathymetry.jpg
maps/vegetation.tif
```

- The setup entry comes first, and it is the same `.xtw` XML, so the format
  has a single version number.
- **Maps are stored without compression.** PNG, JPEG and most TIFFs are
  already compressed, so deflating them again costs time for no gain.
- No path from the saving machine ends up in the package. A test checks this.

**Where it lives in the UI:**

- **Save As** offers both `.xtw` and `.ptw`, listing the tab's current
  format first. A package saves the setup, so it belongs with Save rather
  than Export.
- **Save** keeps writing the tab's format.
- **Open**, the Start page and the command line all accept `.ptw`.

**Opening a package:** the maps load from file paths (the image decoder and
the preview both need a file). So each package's maps are extracted to its
own folder under `%TEMP%\PlateCarree\Packages\`, managed by
`Model.PackageWorkspace`:

- The app deletes its folders when its window closes.
- **Crash leftovers are removed at start-up**, but never another running
  copy's folders. Each folder holds an `.in-use` file that its process keeps
  open, and Windows releases it even when a process crashes. Start-up
  cleanup skips any folder whose lock can't be deleted.
- **Saving a package-opened tab as `.xtw`:** an `.xtw` refers to its maps,
  and the extracted copies disappear when the app closes. So the maps are
  copied next to the `.xtw` first, as "World topography.png" and so on. They
  never overwrite an existing file (" (2)" is added instead), and the tab
  uses the copies from then on.

**Packages are untrusted input.** A map is only extracted if its path is
under `maps/` with no `..`, `\` or `:`. It's written under a fixed name
(its kind plus a letters-and-digits extension). A crafted package therefore
can't write outside its folder (the "zip slip" attack). A missing map entry
or a damaged zip raises `InvalidDataException`, which Open reports.

**Size limit:** at first there was none; it's now 1 GB (section 21).

**Tests (23 new):**

- **Round trip:** every setting is kept, and each map comes back with
  identical bytes.
- Extracted maps get fixed names.
- The entry order is as above, maps are stored uncompressed, and no local
  paths leak into the package.
- Save leaves the setup unchanged, and maps are optional.
- Save fails if a map is missing.
- **Rejected on load:** non-zip data, a zip with no setup, an invalid setup,
  a missing map, and five zip-slip paths. An odd extension is written under
  a safe name.
- **Workspace:** each folder is new; `Contains` excludes a sibling folder
  with the same prefix; Dispose deletes the folders; start-up cleanup
  removes an abandoned folder but leaves one in use; `CopyBeside` never
  overwrites.

**Verified in the app** (with a package written by `WorldPackage.Save`):

- Opening it from the command line shows the package's name and maps, and
  Generate renders the world.
- The extracted folder exists while the app runs and is gone after a
  normal close.
- After a killed run, the next start-up removed the abandoned folder.
- **File > Save** wrote back into the `.ptw`: the new tilt was stored, both
  maps were carried over, and no temporary file was left.

Not verified in the app: the Save As dialog's format choice, and saving a
package-opened tab as `.xtw`. Automation can't drive the dialog; the copy
step is covered by the `CopyBeside` tests.

**Follow-ups (section 21):** at your request, the unused binary serializer
is removed, and extraction is now limited to 1 GB.

### 19. Solution file is now .slnx

`PlateCarree.sln` is replaced by `PlateCarree.slnx`, the XML solution
format, generated with `dotnet sln migrate`. It keeps the x64 and ARM64
solution platforms: the app maps to the matching platform, and the
libraries and tests build as Any CPU, as before. The solution items
(README and this log) are kept too. It needs Visual Studio 2022 17.13 or
later, or the .NET 9.0.200 SDK or later. Both are well below what's
installed here.

**Verified:** `dotnet build PlateCarree.slnx` succeeds for x64 and ARM64
with no warnings, and all tests pass through it.

### 20. Test coverage review

I measured coverage with the test SDK's collector
(`dotnet test --collect "Code Coverage;Format=cobertura"`) and went through
every uncovered line.

**Before this section:** 183 tests, all in `PlateCarree.Tests`. Line
coverage was Core 98%, Rendering 87% (61% of branches) and Wavefront 68%.
**The app's view models had no tests at all**, including the logic from
this session: resolution warnings, Generate's enablement, titles, and the
Save/Open format routing.

**Gaps filled in the existing project (17 tests):**

- **Core and Wavefront:** `Vertex.Equals(object)`, the image-y range check
  in every projection, `Sinusoidal.Contains` above and below the map,
  rejection of a mismatched colour count and an unknown geometry when
  deserializing, the remaining `vp`/`vt` overloads, the writer's
  stream-closing constructor, and the line-element check.
- **Rendering:**
  - the default (hardware) constructor;
  - a null mesh;
  - **portrait targets**: a square patch stays square and centred, which
    tests the field-of-view adjustment;
  - `UpdateFrame` presenting to a real swap chain;
  - a same-size resize keeping the swap chain;
  - mesh validation;
  - the camera's minimum radius, change notifications, focus offset, and
    free-look `Rotate`.

**New project: `PlateCarree.App.Tests` (44 tests).** It targets Windows and
references the app, but never creates a window. Anything that needs XAML
stays out: decoding a map creates a `BitmapImage`, which needs the UI
thread, so its tests use in-memory maps instead.

- **`WorldTab`:** titles; resolution warnings and their notifications;
  geometry names; settings in `ToSetup`.
  - Save and Open for `.xtw` and `.ptw` round trips.
  - A level of 14 opens unclamped, with a warning.
  - Missing maps are listed, and invalid files are rejected.
  - **Package maps are copied out when saving as `.xtw`**, without
    overwriting an existing file.
  - A failed save leaves the previous file intact.
- **Generate end to end** with the software renderer:
  - the mesh size matches `MeshSize`;
  - `IsGenerating` turns on and then off;
  - colours come from the maps;
  - **changes made in the UI while it runs don't affect it**;
  - Generate is disabled for sizes that can't be built;
  - Export writes the generated world, and Main's Export enables once the
    active tab has generated.
- **Commands:**
  - `AsyncRelayCommand` is disabled while running and ignores re-entry;
  - **a failure doesn't escape**, including through `ICommand.Execute`,
    which is `async void`;
  - `RelayCommand` with and without a parameter.
- **`Main` and `NewTab`:** New Tab, then choose a world; only the active tab
  is active; Open adds an active tab, or nothing if it fails; Save writes to
  the tab's file.

**One app change to make Generate testable:** a map picker now counts as
loaded when it has a decoded map (`Map`), not a preview image (`Single`).
The map is what Generate actually reads; the preview is only for display.
The split-map parts (`A1`–`D2`, item 16) no longer count, because they
were never implemented and Generate couldn't use them. A new public
`ProjectionPicker.UseMap(map, path)` takes an already-decoded map; the tests
use it. I re-checked in the app: opening the test setup still enables
Generate, and it renders.

**Coverage now:**

| Code | Lines |
| --- | --- |
| Core | 99% (96% of branches) |
| Rendering | 97% (80% of branches) |
| Wavefront | 77%: the rest is the three empty stub classes (OBJ reader, MTL reader and writer) |
| `WorldTab` | 96% |
| `AsyncRelayCommand`, `Tab`, `NewTab` | 100% |
| `RelayCommand` | 91% |
| `Main` | 61% |
| `ProjectionPicker` | 29% |
| `Start` | 0% |

**What's still not covered, and why:**

- **File dialogs** (Open, Save As, Export, image pickers) and **page
  navigation** (`Start`) need a window. They're thin wrappers around the
  tested code.
- **Image decoding** in `ProjectionPicker.LoadFromPathAsync` needs the UI
  thread for the preview. It was verified in the app (sections 12 and 18).
- The split-map properties `A1`–`D2` (item 16, skipped).
- `catch` blocks in best-effort temp cleanup, the unreachable `default` arm
  in `World.Create`, and the error when no Direct3D device at all exists.
- The views' code-behind and XAML.

Covering the dialogs and decoding would need UI automation tests (like the
`Drive-App.ps1` checks used throughout this log) committed to the repo. I'd
treat that as a separate decision. *Since done for image decoding, the Start
page and opening files: see section 22. The file dialogs still aren't
covered.*

### 21. Serializer removed; packages limited to 1 GB

**Serializer removed**, as you asked:

- `World.Serialize`, `Deserialize`, `ToSerializedData` and
  `FromSerializedData`, along with the internal empty constructors of both
  world types that only deserialization used.
- `SerializationTests`, and the two deserialization tests from
  `CoverageGapTests`.

What those tests also covered (building worlds and applying maps) is still
tested elsewhere, in `ResolutionTests`, the OBJ export tests and the
Generate tests.

**Packages are limited to 1 GB once extracted.** That's
`WorldPackage.MaxExtractedSize` = 2^30 bytes. Messages count a GB as 2^30
bytes, as Windows Explorer does, so the limit reads "1 GB" rather than
"1.07 GB".

- **On open:** the setup and every map count together against the limit.
  - **Bytes are counted as they're actually read**, not taken from the sizes
    the zip records, which a crafted file can forge.
  - Opening fails as soon as the total passes the limit. The map being
    written at that moment is deleted, so no partial file is left.
  - The setup entry is read within the same limit before it's parsed, so a
    huge setup is refused too.
- **On save:** the same total is checked before anything is written, and
  it counts exactly what opening will count (setup plus maps). **The app
  can't write a package it would then refuse to open.**
  - Over the limit, Save says how large the maps are and suggests saving as
    an `.xtw`, which refers to the maps where they are.
  - Because Save writes to a temporary file first, an existing package is
    left as it was.

**Tests (5):**

- Save refuses before writing a byte, and its message suggests `.xtw`.
- **Save and Load agree exactly at the limit:** both accept a package whose
  size equals the limit, and both refuse it one byte over.
- Load stops partway, keeping the map that finished and removing the
  partial one.
- The setup counts towards the limit.
- **The real limit, with a 1.5 GB map:** the test creates the file instantly
  with `SetLength`, without writing data. Save refuses it with "1.5 GB" and
  "at most 1 GB".

The other tests pass a small limit through an internal overload, so none of
them needs gigabytes of data.

**Verified in the app:** the test package still opens and generates.

### 22. UI automation tests

The `Drive-App.ps1` checks used throughout this log were throwaway scripts in
a temporary folder, and they printed what they saw instead of asserting
anything. They're now a test project in the repo, `PlateCarree.UITests`.
Each test starts the built app, drives it through UI Automation
(`System.Windows.Automation`) and asserts on what it finds.

**How it finds the app:** the project references the app without loading it
(`ReferenceOutputAssembly="false"`), so building the tests builds the app
first. A small build target records the app's `.exe` path in the test
assembly's metadata, and `AppSession.Launch` reads it from there. Nothing
depends on a hard-coded path, and x64 and ARM64 each test their own build.

**The tests (7):**

- **Start page:** with no file, the title and its three buttons show.
- **Platonic Solid** opens a world tab, with Generate disabled until a
  topography map is chosen.
- **Opening an `.xtw`** shows its name, geometry, resolution and tilt. Its
  maps are decoded (Generate becomes enabled), which covers the image
  decoding the view-model tests can't reach.
- **Generate draws the world.** The test captures the window, including the
  Direct3D view, before and after, and needs over 1% of the view's pixels to
  change. The "before" capture waits for the view to stop changing. Without
  that wait, the first frames arriving late could pass the test even when
  Generate did nothing.
- **Resolution warnings:** 13 shows the error and disables Generate; 12 and 3
  show the "above" and "below" warnings; 8 shows none.
- **A missing map** shows the "Some maps couldn't be loaded" dialog naming
  the file. Dismissing it leaves the tab open with its other maps.
- **A `.ptw`** opens from its own folder in the package workspace, holding
  exactly the two maps. **Closing the window removes that folder.** The test
  closes the window the way the user would, not by killing the process.

**Not covered:** the file dialogs (Open, Save As, Export and the image
pickers). They're system dialogs, outside the app's UI Automation tree.
Files are opened by passing them on the command line instead, which is the
same code path as double-clicking a file.

**Running them:** they're part of the solution, so `dotnet test
PlateCarree.slnx -p:Platform=x64` runs them with everything else. They open
real windows, so they need a signed-in, unlocked desktop. They're in the `UI`
test category, so `--filter "TestCategory!=UI"` skips them, for example on a
build server without a desktop. All 7 take about 5 seconds.

**Checked that they can fail:** with the tilt assertion changed to a wrong
value, that test failed. With the Generate click removed, the Generate test
timed out, in two runs out of two after the settling fix. The suite passed in
three runs in a row, and no app processes were left behind.

## Second round

The sections below answer your reply to the TODO list.

### 23. The code's own TODOs

My earlier list mentioned the `TODO` comments in the code, and you took it to
mean they were already done. **They weren't.** Each one described work still to
do. All four are now implemented, and their comments are gone:

- **`World.ApplyMaps` runs only once** (`9c61ba1`). The TODO asked what should
  happen if maps are applied twice. The method reads each vertex's direction
  from its current position, and a second call would read the already raised
  positions, so the heights would compound. The mesh is never transformed back,
  so a second call now throws `InvalidOperationException`, with a message to
  create a new world instead. The app always builds a new world per Generate,
  so nothing in it is affected.
- **The camera stays outside the mesh** (`f6c74d7`). The TODO was to compute
  the closest the camera may come. `Mesh` now has a `BoundingRadius`, the
  furthest vertex from the centre, and setting a mesh sets
  `Camera.MinRadius` to that radius plus 0.2% (`SurfaceClearance`). That's
  about 13 km above Everest on an Earth-sized world. Generate's fixed
  `MinRadius = 6400` is gone; it suited the Earth but not a mesh of any other
  size, and it ignored the actual mountains.
- **The map picker offers every format Windows can decode** (`261276c`). The
  list was a fixed PNG/JPEG set. It now comes from WIC's decoder list
  (`BitmapDecoder.GetDecoderInformationEnumerator()`): lower-cased,
  without duplicates and sorted. That includes TIFF, BMP, GIF, DDS, HEIF and
  WebP if their codecs are installed, and camera RAW formats.
- **Automatic resolution** (section 24).

### 24. Automatic resolution (item 17)

You asked that auto add vertices that increase detail but avoid steps that
only add memory. The rule:

- **How much detail a map holds:** a map *W* pixels wide has its pixels spread
  over the sphere's 4π steradians, and at the equator each pixel is 2π / *W*
  radians across, so the globe holds about *W*² / π distinct samples
  (`World.MapDetail`). Pixels near the poles repeat each other, so they don't
  count twice.
- **When to take a step:** going from level *L* to *L* + 1 adds about three
  times *L*'s vertices. The step is taken if at least half of the added
  vertices bring new detail, that is if
  `detail − V(L) ≥ (V(L + 1) − V(L)) / 2`. Below that, most of the new
  vertices would sample between pixels the mesh already reaches, which costs
  memory without showing anything new (`World.AutoResolution`).
- **Which map:** the **widest** of the three loaded maps, so the most detailed
  one decides. The old TODO said the minimum. With the minimum, a coarse
  vegetation map would throw away the detail of a fine topography map, and
  topography is the one that shapes the mesh.
- **Limits:** auto stays between 1 and 11, the top of the usual range. It never
  chooses a level that the app would warn about as slow.

A 1024-pixel map gives level 7 on an icosahedron (163,842 vertices for
333,772 map samples), 5400 gives 10, and 21600 is capped at 11.

**In the app:** the check box tracks every map change, the geometry and its own
toggle, and while it's on the Resolution box follows it. Unchecking it keeps
the level it last chose. The old `CalculateResolution` stub is gone.

**For the Projection geometry** the vertex count is a rough guide: its grid
crowds vertices at the poles, so the same count shows less of the map than on
a Platonic solid. I used the same rule for all geometries rather than a
separate one for it.

**Tests:** the rule in `WorldTests` (1024 → 7, 5400 → 10, 21600 → 11, 16 → 1,
and that every chosen level satisfies the half-the-vertices rule and the next
one doesn't), two view-model tests, and a UI test that opens a world with a
1024-pixel map and checks the box shows 7.

### 25. Close button on each tab

The `Pivot` is now a **`TabView`**: each tab has an ×, and **+** adds a new tab.
**File > Close tab** (Ctrl+W) closes the active one.

**Choices:**

- **Which tab becomes active** when you close the active one: the one that
  slides into its place (the next one), or the one before if it was last. This
  is what browsers and Visual Studio do.
- **Closing the last tab** goes back to the Start page and clears its back
  stack, rather than leaving an empty window or closing the app.
- **No "save changes?" prompt.** The app doesn't track unsaved changes, so it
  can't tell when to ask. I recommend adding it; it's listed below.
- **Reordering and dragging tabs out are turned off.** Neither is wired to
  anything, and dragging out would need a second window.
- **Closing releases the tab's resources:** its renderer (the Direct3D device
  and swap chain), its generated world (the mesh can be hundreds of MB) and,
  for a `.ptw`, its extracted folder in the package workspace. Before, those
  lived until the app exited.

**Two problems found on the way:**

- **The view was cut short.** A `TabView` sizes to its content by default,
  so the 3D view lost the bottom of its area. `VerticalAlignment="Stretch"` on
  the TabView fixed it.
- **XAML makes each tab's view twice.** The TabView's item templates build the
  view once for measuring and again for display. Each one created a Direct3D
  device in its constructor. The renderer now creates its device on first use,
  when it's given a size or asked for an image (`7d66896`), so the spare view
  costs nothing.

`77089cc` only restores `Main.xaml`'s byte order mark, which my edit had
dropped.

**Tests:** 7 view-model tests (`CloseTabTests`) and 4 UI tests: add and close
tabs, back to Start after the last, the remaining tab still works after
another is closed, and a `.ptw`'s folder is removed when its tab closes.

**The UI tests are slower now.** Every UI Automation action that changes
something (setting a value, a toggle, a click) takes about 2 seconds on this
machine. I checked out the build from before the TabView in a separate folder
and it does the same, so it's the environment, not this change. The 11 UI
tests take about 40 seconds.

### 26. Curved projections leave out the background

You asked whether the sampler ignores the background colour around a curved
map's outline. **It didn't.** A Sinusoidal, Hammer or Mollweide map fills an
oval or lens inside its rectangular image, and the corners are background,
usually black or white. Bilinear sampling blends the four pixels around a
point, and along the outline some of those four are background. Points just
inside the edge of the world blended in up to half the background colour: a
dark (or light) rim, and on topography a trench (or cliff) along the map's
edge.

**The fix** (`13c8a01`): for projections that don't wrap horizontally,
`MapImage` checks whether each of the four pixel centres is inside the
projection's outline (`Projection.Contains`). Pixels outside are left out,
and the others' weights are scaled up to add to 1. If all four are outside,
which can happen just inside the outline where it cuts across a pixel, it
falls back to the plain blend, since nothing better is known.
Plate carrée fills its whole image and skips the check, so it costs nothing
there.

`9c1c64a` followed: the scaled weights add up to 255 × 0.99999994 for an
all-white map, which broke a test that relies on full white being exactly 1.
The ordinary blend is back to two steps of linear interpolation, which gives
equal pixels exactly their value, and the explicit weights are only used near
an outline.

**Tests:** a map of each curved projection with grey 200 inside and black
outside samples as exactly 200 everywhere on the globe, including over 100
points near the outline. Without the fix, all three fail.

### 27. MSI installer (item 26)

`PlateCarree.Installer` is a **WiX 7** project (`WixToolset.Sdk` 7.0.1), which
HeatWave opens in Visual Studio. It's part of the solution, so every solution
build makes `PlateCarree-x64.msi` or `PlateCarree-arm64.msi`.

**What it installs:** the app, published self-contained, in
`Program Files\PlateCarree` for all users; a Start menu shortcut; and `.xtw`
and `.ptw` file associations whose open verb passes the file to the app.
Upgrades replace older versions, including the same version (so test builds
reinstall cleanly).

**Choices:**

- **WiX 7 and its EULA.** WiX 6 and later need the Open Source Maintenance Fee
  EULA accepted to build. I followed your NuDepot project and set
  `<AcceptEula>wix7</AcceptEula>`. That's an agreement on your behalf, so
  please check you're happy with it.
- **Self-contained.** The MSI holds the .NET runtime and the Windows App SDK,
  so it needs nothing else installed. It's 75 MB (x64) or 72 MB (ARM64). A
  framework-dependent build would be a few MB but would need the .NET 10
  Desktop Runtime and the Windows App SDK runtime installed first, which an
  MSI can't do itself (a WiX bundle could).
- **No dialogs.** It installs with the standard progress window only: no
  licence page, no folder choice. The project has no licence file to show.
- **Manufacturer is "PlateCarree"** in `Package.en-us.wxl`, a placeholder. Put
  your name or organisation there.
- **Version 1.0.0.0** comes from the exe's file version. The app project
  doesn't set `<Version>`, so it'll stay 1.0.0.0 until it does. Upgrades work
  anyway, because same-version upgrades are allowed.
- **No icon.** The app has no `.ico`, so the shortcut and file types show the
  default exe icon. Adding an icon to the app would fix both.
- **ICE03 is suppressed** with ICE60 and ICE61. The Windows App SDK's XAML
  resource DLLs list about 90 languages, some with language IDs that MSI's
  validation table doesn't know. The other two are about versioned resource
  files and same-version upgrades, which are intended here.
- **Debug symbols (`.pdb`) are left out.**
- **The installer builds with every solution build**, which adds a
  self-contained publish of the app to each build. If that gets in the way,
  it can be built only in Release.

**Verified:** I didn't install it on this machine. I extracted it with an
administrative install (`msiexec /a`), which writes the files without
registering anything: 529 files, no `.pdb`s, and the runtime present. The
extracted app ran and generated a world. The ARM64 MSI's exe and runtime are
ARM64 binaries. Decompiling the MSI showed the shortcut, the two ProgIds and
verbs, and the upgrade rule.

### 28. README (item 25)

`README.md` is rewritten to explain the point of the project: why maps are
drawn in plate carrée, why wrapping them on a latitude/longitude grid isn't
even, and why subdividing Platonic solids is. It then covers how a world is
built, using the app, the resolution table and auto resolution, the three file
types, requirements, building (including the installer), testing, project
layout and what isn't done yet.

It says the app needs **Windows 11** (build 22000). That's the project's
`TargetPlatformMinVersion`; correct it if you mean to support Windows 10.

## Considerations for your review

Choices I made in sections 23 to 28 that you may want to change:

1. **Auto resolution follows the widest map**, not the narrowest as the old
   TODO said (section 24).
2. **The auto rule:** a step is taken when at least half its new vertices
   bring detail, and the rule ignores the Projection grid's crowding at the
   poles (section 24).
3. **Auto is capped at 11.** A 21600-pixel map would earn 12 on an
   icosahedron, which the app warns about as slow (section 24).
4. **Unchecking auto keeps the last level** rather than restoring the one you
   set before checking it (section 24).
5. **`ApplyMaps` throws on a second call** rather than restoring the mesh and
   reapplying (section 23).
6. **0.2% clearance** above the highest vertex for the camera (section 23).
7. **The picker lists every WIC decoder's extensions**, which includes RAW
   camera formats and others nobody would use for a map. I didn't filter the
   list (section 23).
8. **Closing a tab doesn't ask to save.** I recommend adding change tracking
   and a prompt (section 25).
9. **Closing the last tab returns to the Start page** (section 25).
10. **Tab reordering is off** (section 25).
11. **WiX's EULA is accepted in the project file**, as in NuDepot
    (section 27).
12. **Self-contained MSI, 75 MB**, with no dialogs, a placeholder
    Manufacturer, version 1.0.0.0 and no icon (section 27).
13. **The installer builds with every solution build** (section 27).
14. **The README says Windows 11** (section 28).
15. **`Present(1)` is unchanged.** While chasing the 2-second UI Automation
    delay I tried presenting without waiting for vsync; it made no
    difference, so I put it back (section 25).

## Your questions

### The file name over the map preview

You said the file name drawn over the preview is intentional, and asked why I
listed it as a problem. My only concern was **legibility**: the text is drawn
straight on the image, and a map is often light in one part and dark in
another, so some of the name can vanish into it. Bathymetry and vegetation
maps are especially busy. It's not a bug, and since it's intentional I've
taken it off the list. If you ever want it easier to read, a translucent
backplate behind the text (or a text shadow) would keep the design and fix
that.

### Curved projections

Yes: the background around a curved map's outline was blended into samples
near the edge. It's fixed; see section 26.

### The textured render path

The renderer has a second drawing mode, fixed in section 14: instead of one
colour per vertex, it drapes a map over the mesh as a texture, so the GPU
reads the map at every screen pixel. Its advantage is that the colours show
the map's full resolution whatever the mesh resolution. A level 7 globe would
show every coastline of a 21600-pixel map; with vertex colours it shows a blur
of 163,842 colours. Nothing in the app uses it yet, because of three issues:

- **The seam at the date line.** Each vertex gets a texture coordinate *u*
  from its longitude, 0 at −180° and 1 at +180°. A triangle that straddles the
  date line has vertices with *u* near 1 and near 0, and the GPU interpolates
  across the whole map between them: a thin strip of the globe shows the
  entire map squashed. The usual fix is to duplicate each vertex on the seam,
  one copy with *u* = 0 and one with *u* = 1, and give each triangle the copy
  on its side. It's a few dozen lines in mesh generation.
- **The poles.** A pole is a single vertex, but on the map it's the whole top
  row. Whatever *u* the pole vertex gets, its triangles fan towards it and
  pinch the texture into a twist. The fix is similar: one pole vertex per
  triangle that touches it, each with the *u* of the triangle's middle.
- **Texture size.** Direct3D 11 textures can be at most 16384 pixels wide. A
  21600-pixel map needs to be shrunk to fit, or split across two textures
  that the shader chooses between. The bigger maps also cost GPU memory, about
  0.9 GB for one 21600 × 10800 BGRA texture.

Heights would still come from the mesh: the texture carries colour only (or a
normal map, for lighting detail between vertices). I'd suggest it as a
"texture" view option once the seam and poles are done, with the texture
shrunk to the GPU's limit.

### 16. Split maps: what I'd suggest

The **split** check box is for maps that come as tiles, like NASA's Blue
Marble at 500 m: eight tiles named A1 to D2, each 90° × 90° and 21600 ×
21600 pixels, which together make an 86400 × 43200 plate carrée map. To finish
it:

1. **A tiled map source.** `MapImage` would become one of two kinds of map
   behind one interface: a single image, or a grid of tiles. The tiled kind
   finds a point's tile from its longitude and latitude, and blends across
   tile edges by reading the neighbouring tile's pixels, so there are no seams.
2. **Picking the tiles.** With split checked, you pick any one tile, and the
   app finds its siblings from the file name (`…A1…` to `…D2…` in the same
   folder) and says which are missing. A tile name pattern covers Blue Marble;
   other tile sets could follow later.
3. **Memory.** This is the hard part. Eight tiles as BGRA is 8 × 21600² × 4
   bytes, about **15 GB** per map. Two things help: storing greyscale maps
   (topography, bathymetry) at one byte per pixel, which makes them 3.7 GB, and
   reading each vertex's samples tile by tile so only one tile needs to be
   decoded at a time. I'd do the one-byte storage first, since it helps
   ordinary maps too.
4. **Files.** A `.xtw` would store each map as a list of tile paths. A `.ptw`
   of a full Blue Marble set would be well over the 1 GB limit, so it would
   have to say so and suggest an `.xtw`.
5. **Auto resolution** would follow the combined width (86400 pixels), which
   the cap of 11 limits anyway.

I'd do it in that order: one-byte greyscale storage, the tiled source with its
tests, then the picker and file formats.

### 22. Merging the Start page and the New tab: what I'd suggest

Both show the same three choices (Projection, Platonic Solid, Open). I'd
suggest **one "new world" panel**, a single user control with those three
buttons and, later, a list of recent files. Then either:

- **Keep both, sharing the panel.** The Start page shows it full-window when
  the app opens, and the New tab shows the same control inside a tab. This is
  the smaller change.
- **Or drop the Start page.** The window always has the tab strip; with no
  tabs open, it shows the panel in the empty space, and **+** opens a New tab
  with the panel. Closing the last tab then just shows the panel, with no
  page navigation. This is what Visual Studio's start window and most
  browsers do, and it's what I'd choose: one page, one way in.

Either way the panel is the shared piece, so I'd build that first.

## Third round

The sections below cover your four requests after the second round.

### 29. Textured worlds: seams, poles and Show as texture

**In the model** (`aca4eaa`): `World.GetTexturedBuffers()` gives the mesh with
plate carrée texture coordinates (u from longitude, v from latitude) and the
two fixes from "The textured render path" above:

- **Seam:** a triangle whose corners' u values are more than half the map
  apart crosses the date line. Its corners on the near-0 side use a copy of
  their vertex with u + 1. The sampler wraps horizontally, so u = 1.02 reads
  the same pixel as 0.02, and the triangle interpolates across the line
  instead of back across the whole map.
- **Poles:** a vertex at a pole gets a copy for each triangle around it, with
  the u halfway between that triangle's other two corners. The texture fans
  into the pole.

The world's own vertices come first, in their usual order, and the copies
follow; only the corners that need a copy point at one. Maps record each
vertex's longitude and latitude when they're applied, because afterwards the
vertex sits on the ellipsoid at its height and its direction no longer gives
them exactly.

**Textures** are at most `Mesh.MaxTextureSize`, 16384 pixels on a side, which
every Direct3D 11 graphics card supports. `MapImage.ToPlateCarreeTexture`
hands over a plate carrée map that fits as it is, without copying it. A larger
one is shrunk to fit, keeping its shape. A map in another projection is
redrawn as plate carrée, leaving out its background as section 26 does.

**In the renderer:** the texture now has **mipmaps**. A 16384-pixel map
drawn on a globe a thousand pixels across would otherwise shimmer as the
camera moves. The mesh also keeps the texture's pixel array rather than
copying it, as a full-size one is 1 GB.

**In the app** (`30e457a`): a **Show as texture** check box under the
vegetation map draws that map over the world instead of one colour per
vertex. It's enabled once a vegetation map is loaded. Changing it redraws the
generated world straight away, without generating it again. If you change it
while a world is generating, the new world is drawn the new way when it
finishes.

**Tests:**

- For every geometry, no triangle spans more than half the map.
- Every texture coordinate is its own vertex's longitude and latitude.
- Each pole corner sits at the middle of its triangle's edge.
- Coordinates survive applying the maps.
- A whole textured world seen from above the date line, rendered with WARP,
  shows no streak from the other side of the map.
- Textures over the limit are refused.
- Maps are shrunk or redrawn to the limit.
- In the app: texture on, then off, then on again, without generating again.
- A UI test toggles it in the running app and checks the view changes.

With the seam fix switched off, 8 of these tests fail.

**Verified:** in the app at resolution 3, vertex colours show the test map's
red ellipse as a jagged, blurred blob. With Show as texture it's a crisp
ellipse.

**Limitation:** a pole that lies inside a triangle, rather than at a vertex,
can't be fixed this way, because that triangle surrounds every longitude.
That happens only for the tetrahedron's south pole: it's the middle of a face
at every level. It shows a small twist there. Every other solid, and the
Projection grid, has a vertex at each pole.

### 30. Unsaved changes and the save prompt

**What counts as a change:** anything a saved world records: name, geometry,
resolution, auto, tilt, bright-is-deep and the three map files.

- The tab compares those with how they were when it was last saved, opened
  or created. Changing something back clears the mark again.
- The generated mesh isn't saved, so generating doesn't count.
- View settings that aren't saved don't count either: Show as texture, and
  the split check box.
- A new, untouched world has nothing to lose, so closing it doesn't ask.
- A map that couldn't be loaded when the world was opened isn't a change.
  Saving would drop it, but that was already so.

**What you see:**

- **The dot:** a ● after the tab's name. The tab's accessible name stays the
  name alone.
- **Closing a tab:** a changed tab asks "Save changes to "World"?" with
  **Save**, **Don't save** and **Cancel**. The tab is selected first, so you
  can see which world you're being asked about.
  - **Save** saves to its file, or shows Save As if it has none. Cancelling
    Save As keeps the tab open, and so does a save that fails.
- **Closing the window:** the window asks for each changed tab in turn, and
  any Cancel keeps the window open. Tabs aren't closed one by one on the way:
  if you cancel at the third, the first two are still there.
- **Shortcuts:** I added Ctrl+S, Ctrl+Shift+S, Ctrl+O and Ctrl+N alongside
  Ctrl+W, since a save prompt makes saving more frequent.

**Tests:**

- 13 view-model tests (`UnsavedChangesTests`): what counts, what doesn't,
  each answer, Save As cancelled, and the window asking tab by tab.
- 2 UI tests that go through the real dialog, for a tab and for the window.

One UI test needed care: UI Automation delivered a second close request
before the first prompt's Cancel had finished, while that close was still
running, so the second request was ignored. A person can't click behind an
open dialog, so the test retries the close until the prompt shows.

### 31. Start page merged into the New tab, with recent worlds (item 22)

They're now **one start panel**:

- **Contents:** the title, the three buttons (Projection, Platonic Solid,
  Open file...) and a **Recent** list.
- **With no tabs open,** it fills the window below the title bar. That's
  when the app starts without a file, and after the last tab closes.
- **The + button** opens a New tab showing the same panel.
- **What replaces what:** whatever you start, open or pick from the list
  takes the New tab's place, or becomes the first tab when no tabs are open.

The Start page and its view model are gone, and the window no longer
navigates between pages, so the **menus are always there**. The window hosts
its one page directly.

**Recent worlds:**

- **What goes on it:** every world you open or save, newest first, up to 10.
  Each shows its name and folder.
- **Opening one:** click it. If the file has been moved or deleted, the app
  says so and takes it off the list.
- **Removing one:** the × beside it takes it off the list and leaves the file
  alone.
- **Where it's kept:** `%LOCALAPPDATA%\PlateCarree\recent.txt`, one path per
  line. The app is unpackaged, so the packaged-app settings store isn't
  available.
- **Two copies of the app:** each change reads the file again first, so they
  add to one list.
- **A damaged or unreadable file** gives a shorter list, never an error.
- **The tests' own list:** the tests set `PLATECARREE_DATA_FOLDER` to a
  temporary folder, so they never change yours. The UI tests give each run of
  the app its own folder.

**Tests:**

- 7 tests of the list itself.
- 7 view-model tests: starting from the panel and from a New tab, the list's
  order, opening and removing entries, and a file that's gone.
- A UI test opens a world, restarts the app and reopens it from the list.

### 32. Title bar and tab colours

**Height:** 35 pixels, from 32. That's VS Code's custom title bar with its
Command Center on (its default); without the Command Center it's 30.

**Icon:** the old one was the project template's bitmap, dark green on dark
blue. It's now a globe drawn in XAML in Solarized blue (#268bd2), which reads
on both the dark and the light background and stays sharp at any scale.

**Title:** "Plate Carrée", centred over the whole window as VS Code does. It
dims while the window isn't active.

**Caption buttons** (minimize, maximize, close) take the theme's text colours,
with a faint highlight on hover. Windows draws them, so they're set in code
from the theme's brushes.

**Tabs** now use the Solarized colours, laid out like VS Code's:

- **The strip** is the title bar's colour.
- **The selected tab** is the page's colour, so it joins what it shows.
- **Other tabs** sit on the strip, with a slightly lighter strip colour on
  hover.
- **Text:** the theme's body colour, brighter on the selected and hovered
  tab.

**Why the tab colours didn't apply at first:** the app's own theme
dictionaries are looked up after the controls' resources, so the TabView kept
WinUI's colours. The Solarized dictionaries are now a merged dictionary listed
after `XamlControlsResources`, which puts them first. Any WinUI resource key
can now be overridden in `SolarizedDark.xaml` and `SolarizedLight.xaml`.

**Menus in the title bar:**

- The whole title bar drags the window, and the menu bar's area is marked as
  pass-through so clicks reach the menus.
- Two new UI tests use the real mouse, not UI Automation: one checks that a
  click on File opens the menu, the other that dragging the empty part of the
  title bar moves the window.
- The menu test also passes with the pass-through switched off, so WinUI
  appears to handle it already. I kept it because it's the documented way to
  put controls in a custom title bar.

**Focus:** at start-up the first focusable control, the File menu, used to
get focus with a focus rectangle (it shows in earlier screenshots). Focus now
goes to the first start-panel button, as if clicked, so nothing is outlined
until you use the keyboard.

**Two small fixes:**

- `0fd4188` restores `AppTests.cs`'s byte order mark, which a scripted edit
  had dropped.
- `08e8f4f` removes an `InternalsVisibleTo` I'd added for a test. It made
  the test project see the app's generated internal types, which clashed
  with its own copies (2 warnings). The member it was for is public now.

### 33. Fixes after launching: panel padding, the geometry preview, the logo

- **Panel padding:** the settings panel had nothing between it and the window's right edge. It now has a
  12-pixel margin, and its column is 12 pixels wider so the controls keep their width.
- **The preview showed a tetrahedron whatever the Platonic Base:** that was the renderer's built-in
  placeholder mesh. Until a world is generated, the view now shows the chosen geometry before subdivision
  (`World.CreatePreview`): the solid itself, with squares and pentagons fanned around their centre as in a
  real world, or a coarse Projection grid. Its corners are coloured in turn, starting with the old
  tetrahedron's white, red, green and blue, so the tetrahedron looks as before. A generated world stays in the
  view if the geometry changes afterwards, like every other setting, until the next Generate.
- **The title bar logo** is the original bitmap again; you preferred it to the drawn globe.

Tests: the preview's triangle and vertex counts for each solid and the Projection grid, the view model's
preview following the chosen solid, and a UI test that chooses Cube in the running app and checks the view
changes.

### 34. Logo on the start panel

The globe logo is now left of "Plate Carrée World Generator", 56 pixels square. It uses the logo's
256-pixel version so it stays sharp at any display scaling.

### 35. Dragging the view turns the world

**How it feels:** pressing the left mouse button (or a finger or pen) on the view and dragging turns the
world, and the Latitude and Longitude sliders follow, because the drag moves the same camera they're bound
to.

- **Direction:** dragging right brings the west into view, and dragging down the north. The surface moves
  with the pointer, as when grabbing a globe.
- **Speed:** `MeshRenderer.Drag` scales the turn so the ground under the pointer roughly follows it near
  the middle of the view. Close to the surface, the same drag turns the world much less.
- **At the poles:** latitude stops at ±90°, and longitude wraps to stay from −180° to 180°, the slider's
  range.
- **Sideways drags:** these turn the world about its axis by the same angle at any latitude, like a desk
  globe. The alternative, keeping the point under the pointer exactly underneath it, spins the world
  quickly near the poles.

**Two things that took finding:**

- **A transparent grid takes the pointer.** A SwapChainPanel can't have a background, and setting one
  stops the tab opening at all. An element without a background doesn't receive the pointer, so the grid
  sits over the view, under the sliders.
- **The UI tests' mouse helper now sends real mouse moves.** It used to only set the cursor position:
  Windows' own window dragging follows that, but XAML gets no pointer events from it. The window-drag test
  still passes with the change.

**Tests:**

- Rendering tests check that a patch under the view's centre follows the drag to within 1.5 pixels, in
  three directions.
- They also check the pole limit, the longitude wrap, the scaling with distance, and that nothing happens
  before the view has a size.
- A UI test drags with the real mouse and reads the sliders.

### 36. Shaded relief between the vertices

**What it shows:** a **Shade relief** check box, on by default, shades the ground by its slope as on a
shaded relief map. The slopes come from the topography and bathymetry at the maps' own detail, so a
coastline or a mountain range shows crisply even where the mesh has a vertex only every few hundred
kilometres.

**How it works:**

- **The heights:** after Generate, the two maps are sampled together onto a plate carrée grid of 16-bit
  heights (`HeightGrid`). The grid is as wide as the wider of the two maps, within the 16384 texture limit,
  and runs from 8 km deep to 8.848 km high. Each step is 0.26 m.
- **No float copy:** the grid is scaled to those fixed limits in one pass, so a full-size grid needs no float
  copy, which would be 512 MB. It goes to the graphics card as a texture with mipmaps, 256 MB at the
  largest.
- **Each pixel's place on the map:** each pixel works out its own longitude and latitude from its position on
  the ellipsoid, inverting how World places vertices. So relief needs no texture coordinates, works the same
  with vertex colours and with Show as texture, and has no seam or pole vertices to manage.
- **The slope:** each pixel compares the heights a texel east, west, north and south, at the mip level that
  matches its size on screen. Distant ground is shaded by its overall slope instead of shimmering.
  - Where a group of pixels straddles the date line, the map position jumps from one edge of the map to the
    other, which would pick a very blurry level. That jump is taken out.
- **The light:** it comes from the north-west, 45° up, relative to the ground at each point. That's the
  convention for relief maps: light from the top left makes hills read as raised. Level ground keeps its
  exact colour, slopes facing the light are up to 1.4 times as bright, and those facing away darker.
- **Night side:** there isn't one. The light isn't a sun, so every region looks the same wherever the
  camera is.

**Exaggeration:** a slider under the check box exaggerates the slopes, 1 to 50 times, starting at 10.

- At true scale, relief is almost invisible on a whole world. A map pixel spans 10 to 40 km, and over that
  distance real slopes are a few percent.
- I rendered a rough synthetic landscape at 1, 5 and 20 times: true scale was hard to tell from no shading,
  5 times clear, and 20 times strong.
- Only the shading is exaggerated; the mesh keeps its true heights.
- Changing it applies on the next frame, with nothing rebuilt.

**Settings:** Shade relief and the exaggeration are view settings like Show as texture. They aren't saved
and don't count as unsaved changes.

**Redrawing:** turning Shade relief on or off redraws the generated world without generating it again. The
height grid is sampled once per world: when it's first shown, during Generate if shading is on, or at the
first redraw.

**Tests:**

- Rendering:
  - Level ground keeps its colour.
  - A slope of 1 in 2 facing west is 1.21 times as bright and facing south 0.58 times, as the geometry
    predicts.
  - Exaggeration is equivalent to a steeper slope.
  - Textures are shaded too.
  - Bad heights are refused.
  - There's no line at the date line. Without the date-line correction, this test fails; it only did once
    it looked from longitudes that put the date line inside a 2 × 2 group.
- Height grid: its size, the cell centres north first, and clamping.
- View model:
  - Relief is on by default, at the maps' detail, with the right range and radii.
  - Toggling redraws without generating and samples the heights once.
  - The exaggeration's range.
  - Neither setting counts as a change.
- UI: turning relief off changes the view.

**Limits:**

- Near the poles, the ground east and west of a point is very close on the map's grid, so heavily
  exaggerated relief looks noisy there.
- The light ignores the mesh's own coarse facets. Slopes come only from the maps, so shading doesn't change
  where the triangles meet.

### 37. Mouse wheel zoom, further zoom out, starting zoomed out

**The wheel:** turning it away from you brings the camera closer, and towards you takes it further.

- Each notch takes a fifth off the camera's height above the world's highest point, so zooming slows as the
  ground gets near and is quick from far out.
- Notches in and out cancel exactly.
- Touchpads' fractions of a notch zoom smoothly.
- The r slider follows.

**Zooming out further:** the furthest the camera goes is now 4.7 times the world's radius, which is 30,000 km
for an Earth-sized world: 1.5 times the old 20,000 km.

- **A multiple, not a fixed distance:** the old limit was a fixed number on the r slider. Being a multiple, it
  also gives the preview solids, which are 1 unit across, a usable r slider, where before it ran to 20,000
  units.
- **The slider's range follows the camera:** its maximum is now bound to the camera's, like its minimum.
- **Changing both ends of the range:** going from a preview to a world moves both ends a long way. The camera
  sets them together (`SetRadiusRange`), in an order that never has the minimum above the maximum.

**Starting zoomed out:** a newly generated world and each geometry preview start fully zoomed out. Before,
a world started at 15,000 km.

**Tests:**

- The camera's maximum, and the range moving wholly above and wholly below where it was.
- A notch in and out, and the limits.
- 30,000 km for an Earth-sized world.
- A UI test with the real mouse wheel.

### 38. The app's icon

**The icon:** `PlateCarree\Assets\PlateCarree.ico` is the logo at 16, 20, 24, 32, 40, 48, 64 and 256 pixels.

- **Where the sizes come from:** the 16, 24, 32, 48 and 256 pixel images are the logo's own drawings (the
  project's "unplated" PNGs, with transparent backgrounds). 20, 40 and 64, for 125%, 250% and 400% scaling,
  are shrunk from the 256-pixel one.
- **Rebuilding it:** `tools\Make-AppIcon.ps1` builds the icon and can be run again if the logo changes.

**Where it shows:**

- **The exe** (`ApplicationIcon`), and so Explorer.
- **The window** (`AppWindow.SetIcon`), so the taskbar and Alt+Tab.
- **The installer:** the Start menu shortcut, `.xtw` and `.ptw` files, and the Installed apps entry.
  - These are advertised, so Windows Installer takes their icon from its own Icon table, not from the exe.
    Before, they had none, hence the default icon.
- **Checked:** the MSI's tables reference the icon, and the built exe shows it. I didn't install it.

**A bug this uncovered:** publishing didn't copy the app's `Assets` folder, so the installed app had none of
its images, including the title bar logo. The assets are now marked to be copied on publish too.

**The title bar logo:** there's no vector version of the logo in the project, only the PNGs. The globe I
drew in section 32 was a new design, not a tracing of the logo, so the title bar still shows the original
24-pixel PNG. (Section 39 replaces it.)

### 39. The vector logo

**Source:** the vector artwork you supplied. I converted its PDF drawing and deleted
the folder; it was never committed.

- **What the drawing is:** two layers. The globe's front lines are the page itself; its back lines are a form
  drawn underneath. Each line is a closed outline (a clip path filled with a gradient).
- **What I kept:** the outlines, as nonzero-filled paths. I dropped the gradients so the app can colour the
  lines from its theme.
- **The result:** `PlateCarree\Assets\Logo.svg`, two `<path>`s with ids `back` and `front`.
  - Front: Solarized blue (#268bd2).
  - Back: base1 (#93a1a1) at 45% opacity, which reads on both base03 and base3.

**Generated from it:** `tools\Make-AppIcon.ps1` now draws everything from the SVG, so the logo has one
source.

- **`PlateCarree.ico`:** every size is drawn from the vectors. Before, sizes came from the old PNGs.
- **`View\Logo.xaml`:** a UserControl written from `tools\Logo.xaml.template` with the same path data.
  - In the app, the back lines use `SecondaryContentBrush` and the front lines `AccentBlueBrush`, so the logo
    follows the theme.
- **Where it shows:** the title bar (20 × 20) and the start panel (56 × 56). Both replace the PNG `Image`s.

**Small sizes:** the lines are a fraction of a pixel wide at 32 pixels, so on their own they fade away.

- **The fix:** up to 64 pixels, each line gets an outline 0.4 of a pixel wide.
  - Thicker outlines (0.8) filled the grid in to a disc.
  - With none, the lines nearly vanished.
- **The XAML control:** sets the same width in its `SizeChanged` handler, in physical pixels, so 150%
  scaling is accounted for.
- **The icon:** drawn at 4× and scaled down, because GDI+ draws any line under one device pixel a whole
  pixel wide.

**Removed:** the template's 50 tile, splash, badge and store PNGs (`Square44x44Logo.*` and the rest).

- **Why they were unused:** they're for a packaged (MSIX) app's manifest. This app is unpackaged and has
  none, and nothing else referred to them.

**A trap when checking by eye:** `bin\x64\Debug\self-contained` holds an older copy of the app (it isn't
rebuilt by `dotnet build`). The current build is under `bin\x64\Debug\net10.0-windows…\win-x64`. My first
screenshots came from the old one.

### 40. Solarized for every control

**Before:** only the app's own brushes and the tabs were Solarized. Buttons, sliders, check boxes, the combo
box, text boxes, menus and dialogs kept Windows' grey and white, and Windows' accent colour.

**Why overriding a few brushes isn't enough:** WinUI's controls take their colours from about a hundred base
brushes, such as `TextFillColorPrimaryBrush` and `ControlFillColorDefaultBrush`. But each control has its own
keys, such as `ButtonBackground` and `SliderTrackFill`, and these are `StaticResource` aliases of the base
brushes, fixed when WinUI's dictionary loads. Overriding a base brush in the app changes only the few
templates that look it up directly.

**What I did:** `tools\Make-SolarizedThemes.ps1` generates the overrides.

- **One table** gives each base brush, and each legacy system colour, a Solarized colour by role:
  - background (base03 or base3);
  - highlighted background, used for a control's surface (base02 or base2);
  - secondary content (base01 or base1);
  - body text (base0 or base00);
  - emphasis (base1 or base01);
  - text on the accent.
- **The accent** is Solarized blue in both themes.
- **The two themes are mirror images,** as in Solarized's own definition. The roles swap ends and the accents
  stay the same, so the table is written once.
- **Hover and pressed fills** are translucent secondary-content colour, as Fluent's are. A hover then shows
  on the page and inside a menu alike.

**What the script writes:**

- **The theme files:** it reads WinUI's own `generic.xaml` from the NuGet cache, for the app's Windows App
  SDK version. It follows every control key's aliases back to the table and writes a literal brush for each,
  about 1,340 per theme. They go between "generated" markers in `SolarizedDark.xaml` and
  `SolarizedLight.xaml`; the hand-written brushes and the tab colours are kept.
- **App.xaml:** a second gap. Colours that a control's default style sets with a `Setter` (MenuFlyoutItem's
  `Foreground`, for one) look up `{ThemeResource}` in WinUI's dictionaries, not the app's. So menu text
  stayed white.
  - **The fix:** an implicit style per such control, based on its default style, that sets those properties
    again from the same keys. There are 35.
  - **They must be `BasedOn` the default style.** Without it they replace WinUI's style, which is itself
    implicit. I tried that: sliders and check boxes fell back to their old UWP templates.
  - **They must be in App.xaml,** because that `StaticResource` doesn't resolve from a separate file.
  - **The `controls:` types are left out** (TabView, MenuBar, InfoBar and the like). Their setters already
    see the app's keys (the tabs show it), and basing a style on TabView's crashed the app at startup. I
    found that by bisecting the styles.

**Checked:** screenshots of the start panel, the world tab and an open menu, in both themes. The light
theme was forced temporarily with `RequestedTheme`. Text, buttons, cards, sliders, check boxes, the combo
box, the text box, the tabs and menus all take the palette.

**Not checked by eye:** controls the app doesn't show yet, such as dialogs, tooltips and the list's selected
state. They get the same generated colours.

**Text colour:** following Solarized, body text, headings included, is base0 in dark (base00 in light).
That is softer than Windows' white or black, as Solarized intends. Emphasized content (base1 or base01) is
used for focus outlines.

## 41. Map boxes, value boxes and bright-is-high

**Map boxes:** the Solarized buttons are opaque, so the button over each map box hid the loaded map. Before,
Windows' button fill was nearly transparent.
- **With no map,** the box is still an ordinary button.
- **Once a map is loaded,** a second button takes its place. It has no background, only a light tint while
  pointed at or pressed, so the map shows.
- **Its text is outlined** in the background colour so it stays readable on any map. XAML text has no
  stroke, so the outline is the text drawn eight more times, a pixel out each way (`View\OutlinedText`). The
  copies are hidden from screen readers; the button names itself.
- **The split-map buttons** (A1 to D2) are unchanged, as split maps don't work yet.

**Value boxes:** every slider has a NumberBox for typing an exact value: latitude, longitude, r, relief,
resolution and tilt. Each is to the left of its slider, except r's, which is above its vertical slider.
- **Both bind to the same property,** so either one moves the other.
- **The boxes round what they show,** to 0.01° for angles, 0.1 for relief and 4 significant figures for r.
  r is kilometres for a world but a few units for the preview. A typed value is kept as typed: typing 12.34
  gives the slider 12.34, checked through UI Automation.

**Bright is high:** a topography check box like bathymetry's. It's checked by default: white is the highest
ground and black is sea level, as before. Unchecked, black is the highest. It's saved in the .xtw as
`brightIsHigh` on the `Topography` element. Files without it read as checked, so the format version stays 1.

**Bright is deep** was already checked by default (white deepest, black sea level). Only its tooltip and
automation name are new.
## 42. Choosing the ellipsoid, and bright-is-deep off by default

**Bright is deep now starts unchecked,** as you asked: in a bathymetry map, black is the deepest and white is
sea level. Files that don't say read as unchecked too. Every saved file has always said, so no saved world
changes.

**The ellipsoid:** every world was built on WGS84, and the code already took three semi-axes. A dropdown
now picks the shape:
- **Earth:** WGS84, GRS80, International 1924, Clarke 1866, and a sphere of the Earth's mean radius
  (6,371.0088 km).
- **Elsewhere:** the Moon (1,737.4 km sphere) and Mars (3,396.19 × 3,376.20 km), from the IAU.
- **Custom:** the three axes can be typed. a and b are in the equator, along longitude 0° and 90°, and c is
  to the pole, so three-axis bodies work too.
- **The heights:** each preset also sets the Highest and Deepest heights that the maps' ends stand for. These
  were Earth's 8.848 and 8 km, fixed. On the Moon (10.786 and 9.178 km) or Mars (21.9 and 8.2 km), Earth's
  would be wrong.
  - The Moon's and Mars's heights are measured from a mean surface, not the ellipsoid, so they're
    approximate.
  - The heights stay editable for any preset. Choosing a preset resets them to its own.
- **How it's saved:** in the .xtw, an `Ellipsoid` element (name and axes) and a `Heights` element.
  - A preset's name wins over the saved axes.
  - A name this version doesn't know is read as Custom, with its saved axes.
  - Files without these elements are Earth's, as every world was until now, so the format version stays 1.
- **Limits:** axes from just above 0 to 1,000,000 km. Highest above 0, so a height map has a range, and
  deepest from 0, both at most 1,000 km. Invalid values are refused when typed and rejected when loading.
- **Where it's used:** generating builds on the chosen axes and heights, and the relief shading uses them
  too. The camera's limits already followed the mesh: a Moon world zooms out to about 8,200 km.

**The settings panel scrolls** now, as the five new boxes make it taller than a small window.

**Checked:** UI Automation confirmed the following.
- Choosing the Moon set its axes and heights.
- The axis boxes are enabled only for Custom.
- Generating gives the Moon's size.

The screen locked before the screenshots. A later screenshot showed the boxes' own headers flush left, unlike
the panel's other labels; the panel now sets their header margin (12 pixels in, 4 above the box) to match.

### For later: lighting by time of year

You'd like lighting to follow the time of year eventually. Today's light is a relief-map convention, the same
from the north-west everywhere (section 36), not a sun. Notes for when it's done:

- **A real sun:** its direction comes from the time of year and the world's axial tilt (the Tilt setting).
  The sun's declination swings between −tilt and +tilt over the year; on Earth, 23.44° on the June solstice.
  A time of day would turn it about the axis.
- **Shading:** each pixel would be lit by the angle between the sun and its relief-shaded normal. That gives
  a day side, a night side and a terminator, with relief showing most strongly near the terminator, where the
  sun is low.
- **Keeping it readable:** the night side probably wants a dim ambient light, or the option to keep today's
  north-west relief light, so a dark hemisphere isn't the default.
- **Where it goes:** the shader already works in each point's east, north and up directions. The sun would be
  one more direction in the relief constant buffer, turned into each point's frame.

## Fourth round

Your list, in order: plans for split maps and the menus, then other map projections, a stacked
tetrahedron, saving the settings with the world, the installer's UI, a look at your other icons, and the
broader vision (SVG export and more).

### 43. Split maps: the plan (item 16)

**What it's for:** maps that come as tiles. NASA's Blue Marble and GEBCO's topography and bathymetry come as
eight 21600 × 21600 tiles, named A1 to D2:
- columns A to D run west to east, 90° each from 180° W;
- row 1 is the north, row 2 the south.

Together they make one 86400 × 43200 plate carrée map.

**What the app does today:**
- The **split** check box only shows eight buttons (A1 to D2). Nothing is behind them.
- Every map is decoded to 4 bytes a pixel. A single 21600 × 10800 map takes 0.9 GB, and the tiles would take
  15 GB.
- Topography and bathymetry use only brightness, so three of those four bytes are wasted on them.
- Heights are 8-bit even when the file is 16-bit. That makes steps of about 35 m on Earth's scale, which
  the relief shading shows as terraces.

**The memory problem, and why detail beyond a point is wasted:**
- The mesh can't use the full detail.
  - The automatic resolution stops at level 11: about 42 million vertices for an icosahedron.
  - A map about 11,500 pixels wide already gives each of those vertices its own pixel.
  - The texture is limited to 16384 pixels by Direct3D, and so is the relief grid.
- So **only resolutions 12 to 15, which the app already warns about, could use more than a 21600-pixel-wide
  map.**
- WIC can shrink an image while decoding it, a band of rows at a time, so a shrunk tile never needs its
  full size in memory.

**The plan, in commits:**

1. **Greyscale maps in one or two bytes.**
   - Topography and bathymetry decode as Gray16 when the file is 16-bit, and as Gray8 otherwise.
   - Vegetation stays BGRA.
   - `MapImage` gains a pixel format, and sampling reads 1, 2 or 4 bytes.
   - This helps single maps too: a 21600-wide height map drops from 0.9 GB to 0.23 GB (0.47 GB from a
     16-bit file), and 16-bit files keep their precision.
   - Tests: the same samples from each format, and 16-bit precision kept.
2. **A tiled map.**
   - A `TiledMap` holds a grid of tiles, each a `MapImage` covering an equal share of longitude and latitude,
     behind the same sampling interface as `MapImage`.
   - Sampling works in the whole map's pixel coordinates and finds each of the four pixels in its own tile.
     So blending across a tile edge (and across the date line) is seamless, with no special case.
   - Each tile is its own array, so no one array hits .NET's 2 GB limit.
   - Tests: a map split into tiles samples exactly like the same map whole, at tile edges and across the
     date line.
3. **Decoding at the detail the world can use.**
   - A map wider than a limit is shrunk while it's decoded.
   - The limit defaults to 21600 pixels for the whole map (5400 per Blue Marble tile): the size of NASA's
     largest single-image maps, and already more than a level 11 mesh can use. Blue Marble's vegetation then
     takes 0.9 GB, and each 16-bit height map 0.47 GB: under 2 GB for a whole world.
   - A **Map detail** setting (Reduced / Full) can lift the limit, with the memory it will take shown before
     loading.
   - The automatic resolution still follows the source width.
4. **Picking the tiles.**
   - With split checked, the picker shows the eight tiles.
   - Picking any tile finds its siblings from the file name: the last A1 to D2 in the name, swapped for each of
     the others, in the same folder.
   - Missing tiles are marked, and Generate waits until all eight are there.
   - Every tile must be the same size. One that isn't is refused, with a message naming it.
   - Each button can also pick or replace its own tile.
   - Previews decode small (`DecodePixelWidth`), so eight previews don't cost 15 GB. Today's single preview
     decodes at full size too, and will get the same fix.
5. **Saving.**
   - A `.xtw` records a split map as its eight tile paths.
   - A `.ptw` copies the tiles in. A full Blue Marble set is about 2 GB of PNGs, over the 1 GB package
     limit. Saving one says so and suggests a `.xtw`.

**Decisions for you:**
- **Split per map, or for the whole world?** Today one check box splits all three maps. I'd make it per map.
  You may well have tiled colour and a single height map, or the other way round.
- **The default detail limit:** I'd use 21600, which keeps a full Blue Marble world under 2 GB.
- **Other tile layouts:** only 4 × 2 (A1 to D2) at first. Other layouts can follow if you have maps that use
  them.

### 44. The menus: the plan (item 18)

**Today:**
- **File** is complete: New, Open, Close tab, Save, Save as and Export (OBJ).
- **Edit** has Cut, Copy and Paste, and **Help** has About, but none of these does anything yet.

**What I'd put in each menu**, with the shortcuts I'd use. A ✓ marks an item that exists.

**File**
- New ✓ (Ctrl+N), Open… ✓ (Ctrl+O)
- **Open recent ▸**: the start panel's ten recent worlds, then *Clear recent list*.
- Close tab ✓ (Ctrl+W)
- Save ✓ (Ctrl+S), Save as… ✓ (Ctrl+Shift+S), **Save all** (Ctrl+Alt+S)
- **Export ▸**
  - *Wavefront OBJ…*: today's Export.
  - *View as image…*: a PNG of the view as shown.
  - *SVG projection…*: later, from the broader vision (item 8 of your list).
- **Exit** (Alt+F4): it asks to save, as closing the window does.

**Edit**
- **Undo / Redo** (Ctrl+Z / Ctrl+Y) for a world's settings: name, geometry, ellipsoid, maps, check boxes and
  sliders.
  - Each tab keeps its own history. A slider drag counts as one step.
  - This builds on what the unsaved-changes tracking already compares (section 30).
  - In a text box, Ctrl+Z stays the box's own undo.
- **Cut, Copy, Paste, Select all** (Ctrl+X / C / V / A): these act on the focused text or number box, and are
  greyed out otherwise. Today they're in the menu but do nothing.
- **Copy view** (Ctrl+Shift+C): the rendered globe as a picture on the clipboard.
- **Rename world** (F2): focuses the Name box.
- **Duplicate world**: a new tab with the same settings and maps, unsaved.

**View** (new)
- **Reset view** (Home): back to the starting latitude, longitude, zoom and tilt.
- **Zoom in / Zoom out** (Ctrl+= / Ctrl+−)
- **Look at ▸**: north pole, south pole, 0° 0°.
- **Shade relief** and **Show as texture**: ticks that mirror the panel's check boxes.
- **Settings panel** (Ctrl+B): hide it to give the globe the whole window.
- **Full screen** (F11)
- **Theme ▸**: System, Light or Dark. Solarized light and dark are both built already (section 40); this
  would also be saved as a preference.

**World** (new)
- **Generate** (F5): the same as the button.
- **Cancel generating** (Esc): a slow, high-resolution Generate can't be stopped today. This needs a
  cancellation token through `ApplyMaps`.

**Help**
- **Documentation** (F1): the README on GitHub.
- **Keyboard shortcuts**: a dialog listing the above.
- **Report a problem**: GitHub's new-issue page.
- **Open data folder**: `%LOCALAPPDATA%\PlateCarree`, where the recent list lives.
- **About Plate Carrée**: the logo, version, licence and third-party notices (Windows App SDK, Vortice), and
  credit for the logo's artwork.

**Right-click menus** (not in the menu bar, but the same commands):
- **A tab:** Close, Close others, Duplicate, Copy path, Open containing folder.
- **A map preview:** Replace…, Remove, Open containing folder. Today a map can't be removed once picked.

**The order I'd do them in:**
1. Remove the dead items and add the simple commands (Exit, Open recent, Save all, the View menu, Generate,
   Help).
2. The Edit menu's text commands, Rename and Duplicate.
3. Undo and redo.
4. Cancel generating.
5. Export view as image, and Copy view.

**Decisions for you:**
- **Undo/redo:** do you want it? It's the biggest piece.
- **Help:** is the GitHub repository the right place for documentation and problem reports? If it's private,
  a help page shipped with the app would be better.
- **New menus:** do you want View and World as their own menus, or folded into Edit?

### 45. Maps in other projections (item 3 of your list)

**What changed:** each map now has a **Projection** list under its box: Plate carrée (the default),
Sinusoidal, Hammer or Mollweide.
- The model already read these maps, including leaving out the background around a curved outline
  (section 26). What was missing was a way to choose.
- Changing the list rereads a loaded map in the new projection straight away. The pixels are shared, not
  decoded again.
- A map picked later is read in the chosen projection.

**Saving:** each map element in a `.xtw` gets a `projection` attribute.
- It's saved by a fixed name (`PlateCarree`, `Sinusoidal`, `Hammer`, `Mollweide`), not the shown name.
  That way, renaming the shown one never breaks files.
- A map's projection is kept even when the map isn't set.
- Files without the attribute are plate carrée, as every map was until now, so the format version stays 1.
- An unknown name is refused when opening, as an unknown geometry is. Guessing would put the land in the
  wrong place.
- Changing a projection counts as an unsaved change.

**Checked:**
- Tests: the names round-trip, unknown and miscased names are refused, a reread map samples exactly like one
  built in that projection, and opening applies the saved projections before the maps load.
- In the app: switching the test world's vegetation map to Mollweide moved its colours against the
  topography, as expected, since the same image now stands for other places.

### 46. The stacked tetrahedron (item 4)

**The shape:** two tetrahedra joined at a face, a triangular bipyramid. It has a vertex at each pole and
three on the equator, at longitudes 0°, 120° and −120°. It's the octahedron's arrangement with three equator
points instead of four.
- **6 faces**, so a level has 1.5 times the tetrahedron's triangles and three quarters of the octahedron's.
- **The largest level that can be built is 13**, as for the tetrahedron and octahedron.
- **Its edges aren't all equal:** √2 from a pole to the equator and √3 along the equator, as the radius is 1.
  So it isn't a Platonic solid, and its triangles are taller than they are wide. Subdividing keeps that
  stretch, a little less towards the poles.
- **The textured view is better at the poles:** each pole is a vertex, unlike the tetrahedron's south pole,
  which lies inside a face (section 29).

**In the app:** it's **Stacked tetrahedron** in the Platonic Base list, beside the tetrahedron.
- The enum value is added last, `StackedTetrahedron`, so no other geometry's value changes.
- Files save it by that name, as they do every geometry.
- The list now shows names with spaces. The other names are single words, so they're unchanged.

**Checked:**
- Tests: the base shape (poles, equator spacing, edge lengths); and with every other solid, closed meshes,
  winding, Euler counts, mesh sizes, previews and the largest level.
- In the app: the preview shows the poles and an equator vertex facing the camera, and generating works.

### 47. Every setting saved with the world (item 5)

**Newly saved:**
- **The panel's view settings:** Show as texture, Shade relief, the relief exaggeration, and split. These
  are now in a `View` element, and split is an attribute of `Maps`.
- **The camera:** the latitude and longitude at the centre of the view, and the distance.

**What counts as an unsaved change** (this changes section 30):
- **The panel's settings now count**, like every other saved setting. Before, they weren't saved, so they
  didn't count.
- **Turning the camera doesn't count.** It is saved whenever the world is, but looking around shouldn't make
  closing the tab ask to save.

**The distance waits for Generate.** A distance only means something for a generated world.
- The mesh isn't saved, so an opened world shows the preview until it's generated.
- The saved distance is applied at the first Generate, instead of fully zoomed out, and kept in the file
  until then.
- A world never generated saves no distance. Saving the preview's distance would be in the wrong units.

**How the view model sees the camera:** the camera belongs to the view's renderer. The view now hands it to
its tab's view model, which reads it when saving and sets a saved latitude and longitude on it.

**Files without these** open with the app's defaults: textured off, relief on, exaggeration 10, looking at
0° 0°, fully zoomed out. Values out of range are refused when opening, as other settings are.

**Checked:**
- Tests: the round trip, the defaults, invalid values, each new setting counting as a change, the camera not
  counting, and a saved distance kept until Generate.
- In the app: I set 35°, −60°, 15,000 km and textured, then saved. After reopening and generating, the view
  came back exactly there, textured.

### 48. The installer's pages (item 6)

**Before:** the MSI had no UI of its own, only Windows Installer's progress box.

**Now:** WiX's standard pages (WixUI's InstallDir set, from the `WixToolset.UI.wixext` package):
1. **Welcome**
2. **Destination folder:** `Program Files\PlateCarree` by default, with Change… to choose another.
3. **Ready to install, progress, and the last page.** The last page has **Launch Plate Carrée**, ticked. It
   starts the installed app as the user, not elevated, and only after a fresh install, not after a repair or
   removal.

**No licence page:** the repository has no licence yet. WixUI's InstallDir set always includes a licence page,
so the installer skips it.
- Welcome's Next goes straight to the folder, and the folder's Back to Welcome.
- These are extra events ordered after WixUI's own. Windows Installer follows a button's last NewDialog, so
  they win.
- Checked in the built MSI's ControlEvent table (order 2 against WixUI's 1), and by clicking through the
  pages.
- If you add a licence, removing those two events and setting `WixUILicenseRtf` brings the page back.

**The images**, drawn from the logo by a new script, `tools\Make-InstallerImages.ps1`:
- **Dialog.bmp (493 × 312):** the background of the first and last pages. The left 164 pixels are a
  Solarized dark panel with the logo and "Plate Carrée"; the right part stays white for the page's text.
- **Banner.bmp (493 × 58):** the strip along the other pages' top. It's white under their title, with the
  logo at the right.
- **Shared code:** both scripts read `Logo.svg` through a new `tools\Read-Logo.ps1`, moved out of
  Make-AppIcon. The icon and XAML logo it draws are byte for byte the same as before.

**Checked:**
- Both MSIs build with no warnings.
- I opened the x64 MSI and stepped Welcome → Destination folder → back, then closed it before Install.
  Nothing was installed. The pages show the images as intended.
- Not seen: the last page and its check box, which only appear after installing.

### 49. Split maps (item 1)

**Your decisions:** split per map; tiles up to 21600 pixels a side; siblings found by name, any tile replaceable
afterwards; the full detail used for the vertices, and only the displayed texture shrunk. So step 3 of the plan
(shrinking while decoding, and a Map detail setting) is dropped.

**The model (PlateCarree.Core):**
- `Map` is the new base: size, projection, bilinear sampling with the outline mask, and the plate carrée
  texture. Its subclasses only say what a pixel holds.
- `MapImage` keeps its pixels as BGRA8, Gray8 or Gray16. Topography and bathymetry are now one byte a pixel,
  or two from a 16-bit file, which keeps its precision (no more 35 m terraces).
- `TiledMap` reads eight equal plate carrée tiles as one image, each pixel from its own tile. A sample at a
  tile's edge blends with the next tile, and across the date line, exactly as the whole map would: the tests
  compare a tiled map with the same map whole, sample for sample.
- `MapTiles.SiblingPath` swaps the last A1 to D2 standing on its own in the file name, in the same case:
  `world.topo.200412.3x21600x21600.A1.png`, `gebco_08_rev_elev_a1_grey_geo.tif`.
- **The texture:** when a map is shrunk to fit Direct3D's 16384 limit, each texture pixel is now the average
  of every map pixel it covers (it used to be one bilinear sample). Fine detail blends rather than flickers.

**Decoding:** Windows' WIC wrapper (`BitmapDecoder.GetPixelDataAsync`) refuses Gray8 and Gray16 output from
any source and with any alpha mode, which the new tests found. So a height map is decoded as BGRA8 or RGBA16 a
64 MB strip at a time and averaged to grey. A 21600 × 21600 16-bit tile would be 3.7 GB as RGBA16, more than
one .NET array can hold; in strips it never is. On a 10800 × 5400 16-bit PNG, strips took 244 ms against 256 ms
whole, so they cost nothing.

**The panel:**
- Each map's Projection row has a **Split** check box. While it's ticked the projection list is disabled
  (tiles are plate carrée), and the picker shows the eight tiles, each over its own preview.
- Clicking a tile picks its file, then fills each still-empty tile from its sibling. Tiles already there are
  left alone, so one chosen by hand stays. A sibling that can't be loaded is reported after the rest are in.
- A tile of a different size is refused, naming both tiles.
- Under the picker, in the caution colour: "Pick any tile; the others are found by name.", then "Missing
  tiles: …" until all eight are in. Generate uses the map only when it's complete.
- Turning split off goes back to the single image; both are kept.
- Previews decode small (512 pixels wide for a single map, 160 for a tile), so eight previews of 21600-pixel
  tiles cost a few MB rather than 15 GB.

**Saving:** each map element has `split` and a `<Tile name="A1" path="…"/>` per loaded tile, relative to the
file as other paths are. A `.ptw` stores tiles as `maps/{kind}-{tile}.ext`, counted towards the 1 GB limit, so
a full Blue Marble set won't fit one and saving says so. An unknown tile name is refused on loading.

**Memory, for your 10800-pixel tiles:** vegetation takes 8 × 0.47 GB = 3.7 GB, and each 16-bit height map
8 × 0.23 GB = 1.9 GB. Tiles of 21600 would take four times that, which is why previews and greyscale were
worth doing first.

**Checked:**
- Tests: TiledMap against the whole map, the box-filtered texture, SiblingPath, Gray8 and Gray16 sampling,
  16-bit decoding keeping a step of 1/65535, a two-strip decode, the picker's tiles, messages and sizes, save
  and reopen (including a missing tile), and package tiles.
- In the app: a world with split topography and vegetation (the test maps cut into eight 256-pixel tiles)
  opens with both split and their lists disabled, generates, and textures with no seam where the map crosses
  tiles.

**Not done:** the texture of a very large tiled map is averaged pixel by pixel through the tiles. For
86400 × 43200 that's about 3.7 billion reads, spread over the cores; it may take some seconds after Generate.

### 50. The menus, first part (item 2)

Steps 1 and 2 of the plan in section 44, and the About dialog. Undo and redo come next, in their own commit.

**File:** New, Open, **Open recent ▸** (the start panel's list, numbered, then *Clear recent list*), Close tab,
Save, Save as, **Save all** (Ctrl+Alt+S), **Export as Wavefront OBJ…** (renamed from Export, so it says what
it makes), **Exit**.
- Open recent takes an active New tab's place, as the start panel does.
- Save all saves each world with unsaved changes, showing each in turn. One never saved asks where, and
  cancelling that stops there.
- Exit closes the window, so it asks about unsaved changes as the close button does.

**Edit:** Cut, Copy, Paste and Select all now work on the text or number box that last had focus, and are
greyed out when there isn't one or it can't (Cut and Copy need a selection). The boxes handle Ctrl+X, C, V and
A themselves, so the items only show those keys rather than taking them over.

**View** (new): Reset view (**Ctrl+0**, rather than the plan's Home, which sliders and boxes use for
themselves), Zoom in and out (Ctrl+= and Ctrl+−, or the number pad's + and −, a wheel notch each), **Look at ▸**
north pole, south pole, 0° 0°, the **Shade relief** and **Show as texture** ticks (the same settings as the
panel's check boxes), and **Full screen** (F11).

**World** (new): **Generate** (F5), the same as the button, enabled when it is.

**Help:** **Documentation** (F1, the README on GitHub), **Report a problem** (GitHub's new-issue page), **Open
data folder**, and **About Plate Carrée**.

**About:** a small dialog with the logo, the name, the version (with the commit it was built from, such as
"1.0.0 (aea5382)"), the licence, what the app is built with, and a link to
https://github.com/joshua-watkins/PlateCarree.
- **Licence:** there's no licence in the repository, so it says "No licence has been chosen yet: all rights
  are reserved by the author." Once you choose one, the dialog, the installer (section 48) and the README
  should name it.
- **Credits:** .NET, the Windows App SDK and Vortice.Windows (all MIT).

**Left for later in the plan:** Rename and Duplicate world, Copy view, export as image, the settings panel
toggle, the theme choice, Keyboard shortcuts, the right-click menus, and cancelling a Generate.

**Checked:**
- Tests for Save all (what's saved, what's asked, stopping at a cancel), Clear recent, Open recent replacing a
  New tab, Generate following the active world, and the view commands.
- In the app: each menu drawn; F5 generated a world; Look at › South pole turned the view; the About dialog
  showed the version; and with the Name box focused, Edit's items enabled as they should, Select all and Copy
  put "Test world" on the clipboard.
- The title-bar drag UI test now drags from further right, as the menus are wider.

### 51. Undo and redo (item 2)

**Edit > Undo (Ctrl+Z) and Redo (Ctrl+Y)** for each world tab's settings and maps: everything a saved world
records (section 47), so name, solid, resolution, tilt, ellipsoid, heights, bright-is check boxes, each map
with its projection, split and tiles, and the relief and texture settings. The camera isn't a step, as it
isn't a change (section 30), and neither is generating.

**How it works:**
- Each tab keeps its own history: snapshots of the whole setup. A map is kept by reference, decoded, so
  undoing a map pick is instant and needs the file no longer. The history keeps 100 steps; a step can hold a
  map that's no longer loaded, so that bounds the memory it keeps alive.
- **What's one step:**
  - Changes within 50 ms of each other are one action. Picking a preset ellipsoid sets its axes and heights,
    and loading a map sets the automatic resolution, each with its own notification; undoing gives back the
    whole action.
  - Changes to the same setting within a second of the last are one step, so a slider drag, or holding an
    arrow key on one, undoes in one go.
  - Undo or redo ends a step, so the next change is always a new one.
- A change after undoing clears the redo history, as usual.
- **In a text box**, Ctrl+Z and Ctrl+Y are the box's own undo of the typing, and the world's are left alone.
  A box's text becomes a step when the box loses focus.
- Undoing back to the saved state clears the unsaved-changes dot.

**Checked:**
- Tests: steps undo and redo in turn; a drag is one step; a preset and its axes are one step, and the custom
  axes come back; a map pick undoes to the same decoded map; split and tiles; the automatic resolution comes
  back with its map; redo is cleared by a change; the same setting after an undo is a new step; the camera
  isn't a step; the history is limited; the Edit menu follows the active tab.
- In the app: two arrow-key presses on Tilt undid as one step; Ctrl+Z undid Resolution then Tilt, Ctrl+Y
  redid; in the Name box, Ctrl+Z undid the typing and left the world as it was.

### 52. The alternative icons (item 7)

**The set:** nine globes in one PDF drawing. The top six show the Earth's continents
from six sides; the bottom three are wireframes, with coarse, medium and fine grids. Each is a single
even-odd shape: the rim and land filled, the sea cut out.

**Are the line drawings better than the current logo?** I drew all nine and the logo at 16, 20, 32, 48 and
256 pixels on the dark and light themes, and compared them.
- **At 256 pixels the current logo is the better picture.** Its blue front lines over grey back lines give it
  depth and colour, and the flat line drawings look generic beside it.
- **At icon sizes (16 to 32 pixels) the coarse line globe (bottom left) beats it.** It stays a crisp globe
  with a readable grid. The logo's fine blue and faint grey lines blur into a speckled disc, especially on
  the dark theme, even with the outlining it gets at small sizes (section 39). The two finer line globes
  blur the same way.
- **The continent globes read best of all when small.** They're the most recognisable, as solid shapes, but
  they say "Earth", where the app makes any world.
- **My suggestion:** keep the logo, but give its small sizes fewer, bolder lines, like the coarse line globe:
  the 16 to 32 pixel images in the .ico can be drawn differently from the large one. I haven't changed the
  logo; that's your call.

**The six continent globes as app icons:** View > **App icon ▸** offers the Plate Carrée logo (the default),
then Americas, Atlantic, Europe and Africa, North America, Asia and Australia, and Pacific.
- **What changes:** the window's icon (title bar, taskbar, Alt+Tab) and the logo at the title bar's left,
  drawn from the globe's own vector in the theme's blue. The .exe's own icon (Explorer, pinned shortcuts,
  Start) is fixed when it's built, so it stays the logo.
- **Kept as a preference** in `%LOCALAPPDATA%\PlateCarree\preferences.txt` (`AppIcon=Atlantic`). This is the
  app's first preference: a small name=value file, as forgiving of damage as the recent list, and it keeps
  lines it doesn't know.
- **The artwork in the repository:** as with the logo (section 39), only what's drawn from it is committed:
  `PlateCarree\Assets\Globes\*.svg`, one path each in Solarized blue, cut from the PDF into a square around
  each globe, and the `.ico` files made from them. The zip, PDF, AI, EPS and JPEG aren't committed.
- **Icons:** a new `tools\Make-GlobeIcons.ps1` makes the six `.ico` files with `Make-AppIcon.ps1`, which now
  takes the drawing and icon as parameters (`-SvgFile`, `-Icon`; the logo by default). Read-Logo now honours
  an even-odd `fill-rule`. The logo's icon and Logo.xaml come out byte for byte the same as before.

**Checked:**
- Tests: the preference's default, saving, ignoring unknown icons, keeping unknown lines, and that every
  globe has its SVG and icon.
- In the app, with a scratch data folder: the submenu lists the seven icons with the logo ticked. Choosing
  Atlantic changed the title bar's logo and the window's own icon, and saved `AppIcon=Atlantic`.
### 53. The broader vision: the plan (item 8)

Four pieces: a reworked start page, SVG maps, export for game engines, and worlds generated from scratch.
Nothing here is built yet.

**1. The start page**
- **From maps** replaces *Projection*: a world built from topography, bathymetry and vegetation images. Its
  **Base** list has the five Platonic solids, the stacked tetrahedron and today's latitude-longitude grid,
  and starts on the **octahedron**. This is today's world tab with a different default; worlds already saved
  open as they are.
- **Procedural** replaces *Platonic Solid*: a new kind of tab that makes a world from a seed and a few
  settings (part 4). It uses the same base solids, the same view and the same Generate.
- **Open file...** stays.

**2. SVG maps** (File > Export ▸ SVG map...)
- **What's drawn**, each layer an SVG group so it can be restyled or hidden in an editor:
  - the coastline;
  - contour lines above and below sea level, at a chosen interval (500 m by default), with every fifth one
    heavier;
  - the graticule (every 15° by default);
  - the map's outline.
- **Projections:** plate carrée, sinusoidal, Hammer and Mollweide, which the app already has, and a new
  **orthographic** (the globe as seen from space), centred on any latitude and longitude. Each map can be
  centred on any longitude.
- **Where the lines come from:** the generated world's mesh, by marching triangles. Each triangle's three
  heights give the stretch of a contour that crosses it, and the stretches join into lines. Working on the
  mesh, not the maps:
  - it draws exactly the world you see;
  - it works on every base solid;
  - it works for procedural worlds, which have no maps.
- **Then the lines are projected.** They're split where they cross the date line (or the edge of an
  orthographic view), and simplified to about a tenth of a pixel at the chosen size, so the file stays
  small.
- **Tests:** a cone's contours are circles of the right radii; lines join without gaps; lines crossing the
  date line split cleanly; the SVG parses.

**3. Export for game engines** (File > Export ▸ glTF...)
- **glTF 2.0 binary (.glb).** Godot, Unity (with its glTF package), Unreal and Blender all import it, and it
  carries everything in one file:
  - positions, normals, and 32-bit indices;
  - the vegetation map as a texture, with texture coordinates (the seam copies the textured view already
    makes);
  - or vertex colours when there's no vegetation map.
- **Units and axes:** metres, Y up, as glTF asks; this app works in kilometres with Z up.
- **Optional extra files** for engines that displace a smooth sphere instead: the height as a 16-bit plate
  carrée PNG, and a normal map.
- OBJ stays as it is.

**4. Worlds from scratch**

This is the largest piece, and it's built in stages. Each stage works end to end, and each later one makes
the worlds more realistic.
- **a. Noise.** Heights from fractal noise sampled in 3D on the sphere, so there's no seam or pole pinch.
  Sea level is set so a chosen share of the surface is land (29% by default, like Earth). Below it, a
  continental shelf, slope and abyssal plain. Vegetation is coloured by height and latitude.
- **b. Plates.** The sphere is split into 10 to 20 tectonic plates, each continental or oceanic, with a
  drift.
  - Where plates meet, the drift decides the landform:
    - colliding continents raise mountain ranges;
    - an ocean plate meeting a continent makes a trench and a coastal range;
    - plates pulling apart make mid-ocean ridges and rifts.
  - Noise then adds the detail. This is what makes land look like continents, with ranges along their
    edges, rather than noise blobs.
- **c. Climate.**
  - **Temperature** from latitude, axial tilt and height.
  - **Rain** from prevailing winds by latitude band (trade winds, westerlies, polar easterlies) carrying
    moisture inland from the sea, with rain shadows behind mountains.
  - **Vegetation colour** from a biome table of temperature and rain (Whittaker's): ice, tundra, taiga,
    temperate forest, grassland, desert, savanna, rainforest.
- **d. Erosion.** Rain carries soil downhill over the mesh. Valleys cut in, ridges sharpen, and sediment
  fills basins. Each pass costs time, so the number of passes is a setting.
- **e. Bake to maps.** The world is written out as three plate carrée maps: 16-bit topography and
  bathymetry, and colour vegetation. They can be edited elsewhere and opened with From maps.

**Saving:** a procedural world saves its seed and settings (a new `<Procedural>` element in the .xtw), not its
heights. The same seed and settings always make the same world, on any machine.

**The panel:** seed (with a button for a random one), the number of plates, land share, highest mountains,
roughness, axial tilt, erosion passes, and the base solid and resolution as today. A low-resolution preview
updates as settings change, and Generate builds the full world.

**Order of work:**
1. The start page.
2. SVG maps, with orthographic.
3. glTF export.
4. Procedural, stage by stage: 4a, then 4e (so its worlds can be checked as maps from the start), then 4b,
   4c and 4d.

**Decisions for you:**
- **SVG source:** the mesh (above), or the original maps? The maps can be finer than the mesh, but only
  imported worlds have them. I'd use the mesh, for one way that works for every world.
- **Engine format:** glTF as above, or do you have a target engine that wants something else (FBX, USD,
  Unreal heightmaps)?
- **Realism for procedural:** is plates plus climate (stages a to d) the target, or would noise plus biomes
  (stage a) be enough for a first version you can try?
- **From maps' base list:** keep the latitude-longitude grid there, or drop it now that the solids do better
  near the poles?

### 54. Three fixes from your review

- **The About dialog follows the Solarized theme.** It's a class of its own (`AboutDialog : ContentDialog`),
  and XAML's implicit styles apply only to the exact type they name, so it never got the app's
  `ContentDialog` style; it had named WinUI's default. That style now has a key as well,
  `AppContentDialogStyle`, and the About dialog uses it. The implicit style is now based on it, so the
  save prompts look the same as before.
- **A split map's tile buttons look like buttons until their tile is loaded**, as the single map's button
  does: an ordinary button, then the transparent one over the tile's preview with outlined text. Two
  `x:Bind` functions, `ShowUnloadedTile` and `ShowLoadedTile`, decide which button shows for each tile.
  Only the shown one is in the UI Automation tree, so a tile still has one button named "Bathymetry tile C2".
- **The three line drawings can be chosen as the app icon** to see how they look: View › App icon ›
  *Line drawing, coarse / medium / fine*, after a second separator. Their SVGs (`LinesCoarse`,
  `LinesMedium` and `LinesFine` in Assets\Globes) are made from the set's last three shapes in the same way
  as the six globes, and tools\Make-GlobeIcons.ps1 makes their icons. The other icons came out the same.

I checked all three in the app with screenshots: the dialog in dark Solarized, the eight empty
bathymetry tiles as buttons, and the window icon and title-bar globe changing to the fine line drawing.

### 55. Your answers on the broader vision, and the start page (item 8)

Your answers to section 53's questions:
- **SVG maps** trace the land and contours from the generated 3D world, and every projection the app has is
  offered for the output, not only plate carrée.
- **Engine export:** glTF as both `.glb` and `.gltf`, and an Unreal heightmap, as long as it needs no new
  dependency. These all go under a File menu item **Export...**, kept apart from saving.
- **Procedural** is modular: each stage (a to e) can be switched on or off. All five get built, then tuned.
- **From maps** shows the base list with the latitude-longitude grid in it, starting on the octahedron. The
  Procedural list leaves the grid out.

This step does the start page:
- **From maps** replaces *Projection* and *Platonic Solid*. It opens the world tab on the octahedron.
- The world tab's **Base** list (it was *Platonic Base*, hidden for the grid) is always shown. It has the six
  solids, then *Latitude-longitude grid*, so a grid world can now become a solid world and back. Its
  automation id is now `Base`.
- The names and order live in one place, `ViewModel.Bases`, for the procedural tab to share with
  `includeGrid: false`.
- The start page keeps the middle place for **Procedural**, which comes with its tab.

### 56. Export...: glTF, SVG maps and Unreal heightmaps (item 8, parts 2 and 3)

File > **Export...** (Ctrl+E) replaces *Export as Wavefront OBJ...*. It opens a dialog for the format and its
options, then a save dialog for that one file type. Each tab keeps its choices (`WorldTab.ExportSettings`),
so exporting again starts where you left off. Nothing new is a dependency: the PNG writer is our own
(about 150 lines, using .NET's zlib), and glTF's JSON uses `System.Text.Json`.

**What the world now keeps.** Generating stores each vertex's height (`World.GetElevations`), and the world
gives each vertex's direction (`GetDirections`, where the maps were read) and an area-weighted normal
(`GetNormals`). `GetTexturedBuffers(out sources)` says which world vertex each seam or pole copy came from,
so a copy gets its vertex's normal.

**glTF** (`Model.Export.Gltf`):
- It's written in metres with +Y up, as glTF asks. This app has +Z north in kilometres, so (x, y, z)
  becomes 1000·(x, z, −y), which is a rotation and keeps the triangles' facing. The triangles are swapped to
  counter-clockwise, as for OBJ.
- With a vegetation map, it carries the same texture the view shows, with the seam and pole copies. Without
  one, it carries vertex colours, converted from sRGB to linear as glTF asks.
- The material is matte: metallic 0, roughness 1.
- `.glb` holds everything and is limited to 4 GB, which the format can't pass; the error suggests `.gltf`.
  `.gltf` writes the `.bin`, then the `.png`, then the JSON that refers to them.
- The buffers are written in 64 K-vertex chunks, so a large world isn't copied whole.

**SVG maps** (`Contours`, `MapView`, `SvgMap`):
- **Contours** come from the mesh by marching triangles. A triangle with corners on both sides of a level
  holds one stretch, between the crossings on its two crossed edges. Neighbouring triangles share a crossing
  through their shared edge, so the stretches join into lines, closed on a closed mesh. A corner counts as
  above a level only if it's strictly higher, so ground exactly at sea level is sea.
- **The levels** run every interval (500 m by default) strictly between the lowest and highest point, with
  every fifth from sea level heavier. The coastline is drawn on its own.
- **Views.** The four map projections can be centred on any longitude, and lines are cut where they cross
  the meridian behind the centre. The new **orthographic** view (the globe from space, centred on any
  latitude and longitude) hides the far side and cuts lines at the horizon. A closed line that's cut has its
  last piece joined to its first.
- **Simplifying.** Lines are simplified by Douglas–Peucker to a tenth of a pixel at the chosen width.
- **Layers.** Ocean (the outline, filled), graticule (15° by default), depth contours, height contours,
  coastline and outline. Each is an `id`'d group or path, styled by classes in a `<style>` block.

**Unreal heightmap** (`UnrealHeightmap`):
- 16-bit plate carrée, as a PNG or a raw `.r16`. Sizes run from 1017 × 509 to 8129 × 4065, each a whole
  number of Unreal's 127-quad components, twice as wide as tall.
- Each value is a vertex: the first and last columns are both the date line, and the top and bottom rows
  are the poles.
- Sea level is 32768, so it lands at the landscape's own Z. The further of the highest and deepest points
  fills the range.
- A `.txt` beside it gives the scale for true proportions. For example, Z 3456.25 for ±8.848 km, and X and
  Y in centimetres per quad along the equator. Earth at true scale is far bigger than a level, so the note
  says to scale it down.
- The heights are sampled from the maps at full detail, as the relief shading is, not from the mesh.

**Tests:**
- Core:
  - PNGs read back through our own unfiltering, with every chunk's CRC checked.
  - The `.glb` header and chunks, its accessors and bounds, and every triangle facing outward
    counter-clockwise.
  - A `.gltf`'s file references.
  - Contours of height = z: one closed circle at each level, with no gaps.
  - Cutting at the date line and at the orthographic horizon.
  - Simplifying.
  - SVG maps in three projections: valid XML, every layer, and the coast at 30° N drawn a third of the way
    down.
  - The heightmap's values, sizes and scale.
- App: every format's files from a generated world, and Export asking for the format before the path (and
  nothing more once cancelled).
- I drove an orthographic SVG export through the dialogs in the app and rendered the file with Edge.

**For your review:** the SVG has no filled land yet, only lines over a filled ocean. Filling land needs each
cut coastline closed along the map's edge, which is fiddly at the poles; I'll add it if you want it.

### 57. Procedural worlds: stages a to e (item 8, part 1)

The start panel's middle button, **Procedural**, makes a world from scratch with a random seed. Its tab
swaps the three map pickers for a seed (with a random button), a checkbox per stage, and each stage's
settings. Every stage can be turned off, so they can be judged one at a time. Nothing is a new dependency.

**The stages** (`Model.Procedural`), run in order on the mesh's vertices:
- **a. Noise:** seeded Perlin fractal noise, domain-warped so it doesn't look gridded. *Roughness* sets how
  much the fine octaves count.
- **b. Plates:** random plate centres grown over the mesh with a wobble, so borders aren't straight. Some
  plates are continents, chosen until they cover most of the land share. Each plate moves; where two meet,
  how fast they close (smoothed along the border) raises ranges and trenches, or opens rifts and ridges.
  With noise on, noise is the detail on the plates.
- **Shaping:** sea level is put where the *land share* of the surface (by area) is above it. Vertices are
  ranked by height, so a plate's flat top that sits exactly at sea level still splits the right way. Land is
  scaled so the highest point is *Highest*; the sea floor gets a shelf, a slope and an abyss down to
  *Deepest*. With neither a nor b, the world is an even sea floor 4 km down.
- **c. Climate:** temperature at sea level from latitude and the tilt (an annual mean from North's
  formula: 27 °C at Earth's equator, −25 °C at its poles), 6.5 °C colder per km up. Rain comes from
  latitude bands, times moisture carried inland from the sea, which fades with distance, more against the
  wind and uphill. The ground is coloured by Whittaker biome; ice below −8 °C, sea ice below −20 °C.
  Without climate, colours follow height and latitude.
- **d. Erosion:** stream-power erosion, with flow from rain (or even rain without climate), sediment laid
  down where it slows, basins filled and steep slopes slumped. *Erosion passes* sets how long. The climate
  runs again afterwards, since the heights changed.
- **e. Bake:** the mesh drawn into plate carrée maps (1024 to 8192 wide, from the mesh's detail). They give
  the texture, the relief shading and the Unreal heightmap, and Export's new **Maps** format writes them as
  16-bit topography and bathymetry PNGs and a vegetation PNG, with an `.xtw` that opens them as a world from
  maps.

**Decisions:**
- A procedural world can't be on the latitude-longitude grid, so its Base list leaves the grid out.
- It starts at Earth's tilt, 23.44°, as its climate needs seasons. A world from maps still starts upright.
- It starts with **Show as texture** on: the baked maps hold more detail than the vertices.
- It starts at **resolution 8**, not 6. At 6, coastlines show the mesh's triangles as steps. At 8 (262,146
  vertices on the octahedron) the stages take about 1.5 s here: noise 0.3, plates 0.2, climate 0.15,
  erosion 0.75 and baking 0.1.
- Without stage e there are no maps, so relief and the texture are greyed out, and a heightmap or Maps export
  says to turn stage e on. glTF, OBJ and SVG come from the mesh and work either way.
- The `.xtw` keeps the settings, not the heights, in a `<Procedural>` element; the same settings make the
  same world on any machine (our own SplitMix64 generator, not `System.Random`).
- The Maps export uses the settings the world was generated with, so the maps' scale matches even if
  *Highest* changed since.

**Tests:** core: the same seed gives the same world and another seed another, the land share holds with
each mix of a and b, only the chosen stages run, erosion lowers the land, temperature and biomes, the mesh's
neighbours, baking fills every pixel and agrees with the vertices, the written maps reopen as a world from
maps, and the settings save. App: the start panel's button, the Base list, settings kept in range, the
random seed with undo, generating, the Maps export, and the clear errors without stage e. I generated a world
in the app.

**For your review:** this is a first tuning, meant to be adjusted:
- Erosion is mild at 30 passes and its numbers are rough.
- Plate borders can still look straight in places.

### 58. Procedural worlds, second tuning: detail, seasons, biomes, erosion and plates

You found the worlds rough and low in detail, asked whether there are biomes and climates, why the ice
was circles round the poles, and whether the tilt counted.

**Why the ice was circles.** The climate gave each place one yearly mean temperature, from latitude
(through the tilt) and height, and ice where that was below −8 °C. Over flat land and sea that's a
circle. The tilt did count, but only in how much colder the poles were.

**Seasons, from the tilt** (`ClimateStage`):
- Each place now has a warmest and a coldest month, from midsummer's and midwinter's sunlight at its
  latitude. With no tilt there are no seasons; with more tilt, stronger ones. The formula gives Yakutsk's
  swing, about ±28 °C.
- **Continentality.** Downwind of the sea, places take the sea's seasons, which are a fifth as strong.
  Open water can't cool below −1.8 °C, so maritime coasts have mild winters. A frozen sea can't warm
  above 0 °C, so its coasts have cold summers. Deep inland the swing is full: hot summers and very cold
  winters.
- **Currents.** A broad noise of ±3 °C stands in for ocean currents and weather.
- **Ice.** Land ice is now where even summer freezes, so it follows mountains and maritime polar coasts,
  while continental interiors at the same latitude have forest. Sea ice is where the sea's yearly mean
  is below −10 °C, and the ±3 °C anomaly makes its edge wander by 10° or more.
- I compared tilts 0° and 45° on one seed. At 0° the ice reaches about 50° and covers whole continents.
  At 45° the poles are ice-free, with forest.
- The yearly mean is now 27 °C at Earth's equator and −16 °C at its poles (it was −25 °C). The old
  curve was too cold in the mid-latitudes.

**Biomes and climates.** There were already biomes, from Whittaker's table of yearly temperature and
rain. They now follow Köppen's climates, which need the warmest and coldest months:
- ice cap (summer below 0 °C) and tundra (summer below 10 °C, the tree line);
- dry: desert, cold desert and steppe, where rain is under 20 mm per °C of the mean, plus 140;
- tropical (coldest month 18 °C or more): rainforest, monsoon forest and savanna;
- temperate (coldest month above −3 °C): temperate rainforest, temperate and subtropical forest, and
  shrubland;
- continental: taiga and continental forest.

A lake in a dry climate is a salt pan. The biomes are internal for now; nothing in the app names them.

**Detail** (stage e). The bake was the vertices' colours interpolated, so it was no sharper than the mesh.
Now each pixel is worked out on its own:
- The heights are interpolated, then fractal noise is added from the triangles' size down to the pixels'.
  It's gentle on low coasts, so they don't break into specks; stronger with height; and ridged in the
  mountains, so they have crests and valleys. The sea floor gets a little too.
- Temperature follows each pixel's own height, so snow lines and tree lines follow the ridges.
- A gentle noise makes biome borders and lake shores wander. Each pixel averages the biomes of four nearby
  climates, so the borders are soft rather than speckled.
- The maps are now at least 4096 wide (8192 from resolution 9).
- The pixels are worked out in parallel. Each pixel is drawn only by the last triangle that covers it, so
  the maps are the same on every run.
- At resolution 8 the bake takes about 0.5 s.

**Erosion** (stage d):
- **Routing.** Water now always reaches the sea. A priority-flood from the coast fills each basin to its
  outlet, and each vertex drains to its lowest neighbour or out of its basin.
- **Lakes.** Basins deeper than 30 m when erosion starts are kept as lakes.
- **Cutting.** Stream-power erosion is now solved implicitly from the sea upstream (Braun and Willett's
  method), so it stays stable however strong it is.
- **Uplift.** Each pass the ground rises back by 3% of its first height, never above it. Ridges keep their
  height while valleys deepen, until their rivers carry away as much as rises. Before, the lowlands were
  ground down to sea level.
- **Rivers.** Where more than 15,000 km² × m of rain a year flows (about the Thames), a river is drawn
  into the baked map, wider for more water. None are drawn on ice.

**Shaping.** Land is now `highest × r^1.25`, not `r^1.7`. Mean land height at resolution 8 went from
0.17 km (after erosion) to 0.34 km, so there's relief for the shading to show.

**Plates** (stage b):
- Plates now grow from random seeds at once, each at its own speed (up to 3.3 times another's). They grow
  over ground that two scales of noise make quicker or slower to cross. So plates differ in size, as
  Earth's do, and their borders wander at scales from 2000 km down to 200 km.
- **Continents** are a crust field of their own: broad noise, raised or lowered a little on each plate. So
  a plate can carry continent and ocean floor, and coastlines no longer follow plate borders. Each border's
  type (collision, subduction, island arc, rift, ridge) comes from the crust on either side of that stretch
  of border.

**Timings at resolution 8:** about 2.5 s for the stages: noise 0.26, plates 0.63, climate 0.33,
erosion 0.73 and bake 0.5. The core tests take 13 s, up from 2 s, as each baked test map is now 4096
wide.

**Tests:**
- Köppen biomes.
- Sunlight and seasons: none at the equator or without tilt, Yakutsk's swing, polar night.
- At some high latitudes there's both ice and ice-free land.
- After erosion, almost no land vertex is a pit.
- The bake is still the same from run to run.
- I checked every change in shaded renders of the baked map and in the app.

**For your review:**
- Rivers run straight between vertices, so they zigzag at the mesh's scale.
- Steep coasts (by trenches) can show the triangles as steps.
- Large continents still have broad deserts in the subtropics, as Earth's do. Their savanna and steppe are
  close in colour to desert.

### 59. Procedural worlds, third round: currents, rivers, rain and clouds

You asked for ocean currents and hydrology, rivers that aren't straight lines, typical cloud cover, a
biome map with a legend (section 60), and large deserts possible but unlikely.

**Ocean currents** (`Ocean`, new). On a 1° grid, from the winds:
- **Gyres.** The interior of each basin follows Sverdrup's balance: the stream function is the wind's curl
  times the distance to the shore to the east. It falls to zero within about 500 km of the western shore,
  where the water returns. That gives clockwise subtropical gyres in the north (anticlockwise in the
  south), subpolar gyres the other way, and fast poleward currents along the west of each ocean.
- **Drift.** On top, the water drifts with the wind, so a sea with no shore across it flows round the world.
- **Warmth.** The water's temperature is carried along the currents and relaxes towards its latitude's,
  solved upwind until it settles. It's cooled by up to 5 °C where the trades draw water up along a coast
  to the east of the sea. Western boundary currents end up a few degrees warmer than their latitude, the
  eastern sides of oceans a few degrees colder.
- The ±3 °C noise that stood in for currents is now ±1.5 °C, for the weather.

**Climate** (`ClimateStage`):
- **Sea-level temperature** is refitted to Earth's means by latitude: 26 °C at the equator, 20 °C at
  30°, 10 °C at 45° and −20 °C at the poles. The old curve was 17 °C at 30°, so subtropical deserts
  counted as cold deserts.
- **Warmth inland.** Each land vertex takes the anomaly of the sea its moisture came from, faded as the
  moisture is. Where winds from two coasts meet, it's blended rather than changing in a step.
- **Rain** now depends on more than latitude and distance from the sea:
  - **Warmth of the sea upwind.** Warm water gives more rain, cold water less, so a cold current makes a
    desert coast.
  - **Summer monsoon**, on land only. It adds up to 1100 mm in the subtropics, centred at
    10° + half the tilt, where moist air comes ashore. So east coasts at 20–30° are wet.
  - **Wider rain belts.** The tropical belt is stronger and the mid-latitude one wider.
  - **Rain recycled in the tropics.** Rain that falls on forest rises and falls again, so the tropics'
    rain fades less inland. An equatorial continent's interior is now rainforest, not steppe.
- **Moisture paths.** Moisture follows Dijkstra paths from the sea. Their cost now changes gradually with
  the wind's direction (it was a step), and the result is smoothed over land. The rain map no longer
  shows rays and creases.
- **Clouds**: a share of the sky, from the rain, plus some over the sea. Over cold subtropical water
  there are stratocumulus decks, as off Peru and Namibia. The field is smoothed across coasts.

**Deserts.** Across six seeds at resolution 7:
- Hot desert is 1–7% of land, cold desert 5–11%, and steppe 11–23%.
- Large deserts still form on large subtropical continents, mainly on their west sides and in the lee of
  ranges. Earth's figures are about 14% hot desert and 4% cold.
- The natural colours are further apart: steppe is a pale sage, savanna a darker olive-gold, and
  shrubland greener.

**Rivers** (`HydrologyStage`, new). It runs after the climate, whether or not erosion did:
- **Runoff.** Rain less evaporation, from Budyko's curve. Potential evaporation is 300 + 45 mm per °C of
  the yearly mean. A dry climate loses nearly all its rain to the air.
- **Routing.** Water is routed as erosion routes it. Basins deeper than 30 m are lakes.
- **Losses.** A river crossing land drier than it could be loses a quarter of the deficit over each
  vertex, and a lake in a dry climate all of it. Small rivers die out in deserts and only large ones cross
  them, as the Nile does.
- **Flow** is now in m³/s. Rivers are drawn from 60 m³/s, a little under the Thames.

**Drawing rivers**:
- Each river vertex is smoothed towards its main source upstream and its outlet downstream.
- Between vertices the course is a Catmull-Rom curve.
- The whole network is bent by a smooth field: broadly, so rivers wander, and finely in the lowlands, so
  they meander. The same bend applies wherever rivers meet, so tributaries still join.
- Rivers are stamped into a coverage mask: each pixel keeps the most any stamp gave it, so lines are even.
  The mask is drawn in water colour and carves a channel up to 40 m deep into the baked heights, so the
  shading follows the river.

**Layers.** `ProceduralWorld` (now a class) can bake its map as six layers: terrain, biomes,
temperature, rainfall, currents and clouds.
- **Shared samples.** Every layer comes from the same per-pixel samples as the terrain, so its coasts and
  borders match.
- **On demand.** Each layer other than the terrain is baked when it's first asked for, in about 0.3 s.
- **Legends.** Each layer has one. The biomes' entries give each biome's share of the land (or the sea).
- **Without a climate**, only terrain and biomes are offered.

**Timings at resolution 8:** about 3.3 s in all (it was 2.5 s). Climate went from 0.33 to about 0.8 s, run
twice: once before erosion and once after. Rivers take 15 ms, and drawing them is part of the bake's
0.6 s.

**Tests** (5 new; 359 core tests pass):
- **Ocean.** On a planet with one continent from pole to pole: a poleward western boundary current that
  is warm; equatorward flow in the gyre's interior and down the eastern side, which is cold; and
  westerlies and trades in the right directions.
- **Rain.** The subtropical east coast gets more than twice the west coast's rain, and the equator's
  interior is wet.
- **Clouds.** They follow the rain, and a cold sea in the subtropics is cloudier than a warm one.
- **Rivers.** Every drop reaches the sea or a lake without going round in circles, rivers big enough to
  draw reach the sea, and dry climates run off less of their rain.
- **Layers.** Each layer bakes to a full map with a legend, and a world without a climate falls back to
  the terrain for the others.

### 60. Map layers and a legend in the app

- **A Map list under Show as texture**, on procedural worlds only: Terrain, Biomes, Temperature, Rainfall,
  Ocean currents and Clouds.
  - It's enabled while the world is shown as a texture, since the layers are textures.
  - Each layer is baked the first time it's chosen, off the UI thread, and kept until the next Generate.
  - The choice is saved with the world (`layer` on the `View` element, left out for Terrain), counts as a
    change, and can be undone.
- **The legend** sits under the list. It lists each colour of the layer shown.
  - For terrain and biomes, it names every biome present, with its share of the land (or the sea). Shares
    under half a percent read "under 1%".
  - Drawn a colour per vertex, the legend is the terrain's.
- **Exports are unchanged.** glTF still uses the terrain texture, and the Maps export still writes the
  three maps a world from maps needs. Writing the other layers would be a small addition.

**Verified** in the running app:
- Generated a world and switched to Biomes, Ocean currents and Clouds; each redrew in a moment.
- Scrolled down to the legend. It lists the biomes with their swatches and shares.
- 2 app tests: the layer redraws the mesh and changes the legend, and is saved and opened.
- All tests pass: App 133, Core 359 and the 21 UI tests. x64 and ARM64 build.

**For your review:**
- On the Clouds layer the relief shading still comes from the ground, so mountains and trenches show
  through the clouds. Turn off Shade relief for a cleaner view of the clouds.
- Rivers are drawn on the Terrain and Biomes layers, not on the others.

### 61. Every layer in the Maps export, a generating overlay, no stage checkboxes

- **The Maps export writes every layer.** Besides the `.xtw` and its topography, bathymetry and
  vegetation maps, it writes "name biomes.png", "name temperature.png", "name rainfall.png",
  "name ocean currents.png" and "name clouds.png".
  - These are colour PNGs at the baked maps' size, for reference. The `.xtw` doesn't use them.
  - A layer not yet shown is baked during the export, and kept for showing it later.
- **A spinner over the view while generating**, replacing the progress bar under the button.
  - Under the spinner is a line of text naming the stage being run: noise, tectonic plates, climate,
    erosion, climate on the eroded ground, rivers and lakes, biomes, and baking the maps. Then
    "Shading the relief" and "Drawing the world".
  - A world from maps shows "Sampling the maps". A redraw shows "Drawing the rainfall map" (and so on)
    when it bakes a layer for the first time, or "Redrawing" otherwise.
  - The generator reports through an optional `IProgress<string>`. Reports from a Generate that a newer
    one has overtaken are ignored.
  - The overlay lets the pointer through, so the previous world can still be turned while it works.
    It has a fixed width so it doesn't jump as the text changes.
- **The stage checkboxes are gone; every stage always runs.**
  - The app turns every stage on for a world opened from a file that saved some off. That's no change
    to save: the file still lists the stages, all true.
  - The generator keeps its stage switches, which the tests use to make smaller worlds faster.
  - Plates, Roughness and Erosion passes are always enabled now.
  - The two errors that told you to turn stage e back on are gone with it.

**Verified:**
- In the running app, screenshots during Generate showed "Tectonic plates: continents and mountains"
  and then "Erosion: valleys and basins" under the spinner.
- New or changed tests:
  - the stages are reported in order;
  - the export writes the layer files and rejects a layer of the wrong size;
  - the app forces every stage on;
  - Generate says what it's doing while it runs.
- One app test was removed: the export errors without baking can no longer happen.

### 62. A linear progress bar in the overlay

You'd pictured the spinner over a transparent background. Since the overlay is a box covering the view
anyway, it now shows a linear bar that fills as the stages run, in place of the spinner.

- **The generator reports how far along it is**, as `GenerationProgress(Stage, Fraction)`.
  - Each stage's share of the bar is its typical time at resolution 8, measured on two seeds: noise 0.25 s,
    plates 0.65 s, climate 1 s, erosion 0.015 s a pass, climate again 0.5 s, rivers and biomes 0.05 s each,
    baking 0.65 s.
  - So 200 erosion passes take more of the bar than 30 do. Stages that don't run take none.
- **The app gives the stages the first 85% of the bar.**
  - Shading the relief starts at 85%, and drawing the world at 94% (85% without relief).
  - A world from maps has no stages, so sampling its maps takes the first half of the bar.
- **A redraw has no stages to count**, so its bar is indeterminate. Choosing a layer you haven't shown
  yet is a redraw.
- The bar is only as accurate as those typical times. On a slower machine, or at another resolution,
  each stage's share stays the same: the bar still moves steadily, just not at a constant speed.

**Verified:**
- Screenshots in the running app show the bar at about 6% with "Tectonic plates" under it, then about
  43% at "Erosion".
- The test of the stage reports now also checks the fractions: they start at 0 and always increase, and
  more erosion passes take more of the bar.

### 63. Fewer strips of land along plate borders

You saw too many long, thin strips of land along the plate borders. I measured where the land on ocean
crust comes from, over six seeds, with the plate stage temporarily instrumented:

| Raised by | Share of all land |
| --- | --- |
| Mid-ocean ridges | 10–22% |
| Island arcs | 6–10% |
| Everything else together | about 4% |

Both rose with how fast the plates met or parted, so on a fast border they climbed well above the ocean
floor (±0.3 in raw relief) and broke the surface along the whole border.

- **Mid-ocean ridges stay underwater.** A ridge now rises at most 0.12, approached smoothly (`tanh`) as the
  plates part faster. It's still a broad rise on the sea floor, but it reaches the surface only where the
  noise lifts it too, as at Iceland.
- **Island arcs are chains, not strips.**
  - Their height levels off for fast plates, at most 0.45.
  - Noise along the border (stream 12) raises them in stretches, from nothing to full height, so they
    break into islands.
- Continental collisions, coastal ranges, trenches and rifts are unchanged.

**Measured.** With plates alone, the share of land within three steps of a plate border fell from 32% to
24%, averaged over four seeds. Most of what's left is ranges where continents meet. A new test keeps it
under 28%.

**Seen.** Twelve seeds at resolution 7, before and after. Most worlds now have no strips along their
borders, and a few have one chain of islands. The land share is unchanged, since sea level is still set
by it, so the land the strips held went to the continents.

### 64. The legend over the view

The map's legend moved from the side panel to the bottom right corner of the view, as you asked.

- It's in a translucent box, like the generating overlay's, just left of the r slider.
- It scrolls if the window is too short to show all of it.
- Dragging on the legend doesn't turn the world, since the box takes the pointer so it can scroll.
- The side panel keeps the Map list.

**Verified** in the running app, on a generated world with its 17 biomes. All tests pass, including the 21
UI tests.

### 65. src, tests and pub folders

The projects moved out of the repository's root, as you asked. The installer went into `pub/`:

```
src/    PlateCarree, PlateCarree.Core, PlateCarree.Rendering, Wavefront Formats
tests/  PlateCarree.Tests, PlateCarree.App.Tests, PlateCarree.UITests
pub/    PlateCarree.Installer
tools/  docs/  PlateCarree.slnx  README.md
```

- **Moved with `git mv`**, so each file keeps its history.
- **Paths updated** in:
  - the solution and the project references;
  - the Preferences test that finds `src\PlateCarree\Assets` by walking up;
  - the default paths of the scripts in `tools`;
  - the README.
- **Names unchanged.** The projects and namespaces keep "PlateCarree" until the rename.
- **Built outputs moved too.** The app is now at `src\PlateCarree\bin\...` and the installer at
  `pub\PlateCarree.Installer\bin\...`.
- Older sections of this log still give the old paths; they were right at the time.

**Verified:** x64 and ARM64 build, including the installer. All tests pass: App 132, Core 361 and UI 21.
Every script in `tools` points at a folder that exists.

### 66. The OBJ writer moves into Core; the Wavefront project is gone

You asked whether the Wavefront Formats project was used at all.

- **Only one of its classes was used:** `WavefrontObjectWriter`, behind the OBJ export.
- **The rest were empty stubs** from the original UWP app. The OBJ reader and the material reader and
  writer only wrapped `StreamReader` and `StreamWriter`, and nothing used them.
- **What changed:**
  - The writer moved to `src\PlateCarree.Core\Model\Export\`, beside the glTF and SVG writers, keeping
    its history.
  - Its namespace changed from `Wavefront` to `PlateCarree.Model.Export`.
  - The stubs and the project are deleted, along with its references from the app, Core and the tests.
  - The `WavefrontFormats.dll` assembly, and its odd `System.IO` root namespace, went with the project.

**Verified:** x64 and ARM64 build. All tests pass, including the OBJ writer's. One UI test, the one that
opens the menus with the real mouse, failed once and passed when run again.

### 67. The installer project is called Setup

As you asked, `pub\PlateCarree.Installer` is now `pub\PlateCarree.Setup`, and its project is
`PlateCarree.Setup.wixproj`.

- The script that draws the installer's images is renamed to match: `tools\Make-SetupImages.ps1`.
- The MSIs keep their names, `PlateCarree-x64.msi` and `PlateCarree-arm64.msi`.
- Mentions of Windows Installer, Microsoft's engine that runs MSIs, are unchanged.

**Verified:** x64 and ARM64 build, and both MSIs are made fresh from the renamed project.

**Open questions you raised, answered but not acted on:**
- **Core stays its own project.** It's the model with no UI and no GPU, in plain .NET. That keeps its 361
  tests fast and free of WinUI. It's also what a command-line tool, an engine plugin or a server would
  reuse.
- **The three test projects test different layers:**
  - Tests: Core and Rendering, plain .NET.
  - App.Tests: the view models. It must target Windows and x64 or ARM64, because the app does.
  - UITests: the built app, driven from outside through UI Automation.
  - They could be one project, at the cost of making the model tests Windows-only. The recommendation:
    keep UITests apart, and rename Tests to Core.Tests.

## Fifth round: a library and an app

You asked for Core to become a NuGet package that generates worlds from a seed or from maps, with the app as
a GUI around it. You chose:
- this folder layout;
- net10.0 and net8.0 for the libraries;
- three test projects: Core, Application (the view models, the main tests) and Gui (local only).

The six steps follow in the order agreed, one commit each:
1. app state out of Core;
2. generating from maps into Core;
3. the tests reshuffled;
4. PNG reading;
5. a public API pass;
6. packaging.

### 68. Folders named for their role; the product name in one place

```
Directory.Build.props   SolutionName = PlateCarree
src/    Core/Core.csproj, Rendering/Rendering.csproj, Application/Application.csproj
tests/  Core/Core.Tests.csproj, Application/Application.Tests.csproj, Gui/Gui.Tests.csproj
pub/    Setup.wixproj and its .wxs files and Assets
```

- **`Directory.Build.props` sets `SolutionName`**, and every assembly is named after it:
  - `$(SolutionName).Core`, `.Rendering`, `.Core.Tests`, `.Application.Tests` and `.Gui.Tests`;
  - the app is `$(SolutionName)`, so the exe is still `PlateCarree.exe` and the MSI still
    `PlateCarree-x64.msi`;
  - `InternalsVisibleTo` follows the name too.
- **Where the value comes from.** Building the solution sets `SolutionName` from the `.slnx` file's name.
  Building a project on its own takes it from the props file. So renaming the product means renaming
  both, and then the namespaces.
- **The test project files end in `.Tests`**, so no two projects in the solution share a name, which
  Visual Studio refuses.
- **The solution has `src`, `tests` and `pub` folders**, so Visual Studio shows the same layout as the
  disk.
- **The installer** finds the app's publish output as `!(bindpath.Application)`. It used to be
  `!(bindpath.PlateCarree)`, named after the project it refers to.
- **Moved with `git mv`.** I deleted the old `bin` and `obj` folders first, so no stale output under the
  old names could be picked up.

**Verified:**
- x64 and ARM64 build.
- The exe, its `.pri` file and the MSI keep their names.
- All 514 tests pass, including the 21 Gui tests.

### 69. The libraries target net10.0 and net8.0

- **Core and Rendering** build for both `net10.0` and `net8.0`. The code compiled for .NET 8 unchanged.
- **The Core tests run on both**, so a .NET 8 caller gets tested behaviour, not only code that compiles.
  All 361 pass on each.
- **The app and its tests stay on .NET 10.** The app picks the `net10.0` build of Core.

### 70. Step 1: the app's own state leaves Core

Three classes were about the app, not about worlds, so they don't belong in a package:
- `Preferences`: the app icon and so on;
- `RecentWorlds`: the start panel's list;
- `PackageWorkspace`: the temporary folders that opened `.ptw` packages are extracted to.

- **Where they went:** `src\Application\State\`, in a new `PlateCarree.State` namespace. Nothing in Core
  used them.
- **Their tests** (18 of them) moved to `tests\Application`.
- **What users see is unchanged.** The files still live in `%LOCALAPPDATA%\PlateCarree`, and packages
  still extract under `%TEMP%\PlateCarree\Packages`.

**Verified:** builds. All tests pass: Core 343 on each of net10.0 and net8.0, Application 150, Gui 21.

## 71. Step 2: generating a world is one call into Core

Until now the view model put a world together itself: it made the mesh, ran the stages or sampled the maps,
applied the heights and made the textures. A program using Core would have had to repeat all of that. Now
`PlateCarree.Model.WorldGenerator` does it:
- `FromSeed(settings, options, progress)` runs the procedural stages;
- `FromMaps(maps, options, progress)` samples a topography map, and optionally bathymetry and vegetation maps;
- `Generate(setup, maps, progress)` does whichever a saved `WorldSetup` describes. A setup from maps holds only
  paths, so the caller passes the loaded maps (step 4 lets Core load them itself).

- **`WorldOptions`** holds the shape: solid, resolution, axes, highest, deepest and tilt. It defaults to an
  Earth-like world on the octahedron at resolution 8, and `From(setup)` reads a setup's.
- **`WorldMaps`** holds the maps and which way their brightness runs. The brightness-to-height rule (`Level`)
  moved here from the view model.
- **`GeneratedWorld`** is the result:
  - `Mesh`, the world;
  - `Elevation`, the heights between the vertices, and `HeightDetail`, how detailed they are;
  - `SampleHeights(width, height)`, a 16-bit grid of them;
  - `Layers` and `Texture(layer, maxSize)`, the textures;
  - `Legend(layer)`;
  - `Procedural`, the procedural details (null from maps).
- **The view model** makes one call and keeps only display: the relief shading (which needs the renderer's
  `Relief`), the lazy textures and the legend. A procedural world on the latitude-longitude grid is refused
  by Core now as well as by the UI.
- **What users see is unchanged.** The same steps run in the same order, with the same progress.

**Tests:** 12 new Core tests: a seed is repeatable, each layer is a texture, not baking leaves no textures,
progress is in order, bright or dark topography and bathymetry give the right heights, vegetation colours the
mesh, a missing topography map is refused, and `Generate` follows a setup.

**Verified:** builds for x64 and ARM64. All tests pass: Core 355 on each of net10.0 and net8.0,
Application 150, Gui 21. `AMissingMap_IsReported_AndTheRestOfTheSetupStillOpens` failed once and passed on
rerun, as it has before.

## 72. Step 3: each test project tests one thing

- **The renderer tests** (42) moved from `tests\Core` to `tests\Application`. Core's tests now need only
  Core, so they run anywhere .NET does, on both net10.0 and net8.0. The renderer is Windows-only and only
  the app uses it, so its tests sit with the app's. Rendering's `InternalsVisibleTo` follows them.
- **The Gui tests are local only.** When `CI` (GitHub Actions and most others) or `TF_BUILD` (Azure
  Pipelines) is set, `Gui.Tests.csproj` sets `IsTestProject` to false. The project still builds, so a
  build break is still caught, but `dotnet test` passes it by. Locally nothing changes.

**Verified:** builds for x64 and ARM64. Locally all tests pass: Core 313 on each framework, Application 192,
Gui 21. With `CI=true`, `dotnet test` runs Core and Application and skips Gui.

## 73. Step 4: Core reads PNG maps itself

Core already took decoded pixels (`MapImage`). Only the app could decode them, with Windows' codecs, which a
library on .NET 8 or off Windows can't reach. Now:
- **`PngReader.Read(path or stream, greyscale, projection)`** reads a PNG straight into a `MapImage`:
  - Every colour type (grey, RGB, palette, grey with alpha, RGBA) and every bit depth (1 to 16).
  - All five row filters, and data split over any number of IDAT chunks.
  - A height map becomes 16-bit grey from a 16-bit image, and 8-bit grey otherwise. A colour map becomes BGRA.
  - Gamma, colour profiles and transparency are ignored, as the app ignores them.
  - Decoding goes a row at a time into the map, so it needs only the map's own memory.
  - Checksums are checked; a damaged or cut-short file throws `InvalidDataException`.
  - **Interlaced PNGs aren't read** (`NotSupportedException`). They're rare for maps, and reading them would
    mean holding all seven passes.
- **`WorldMaps.Load(setup)`** reads the maps a setup names, whole or as tiles, in their projections. So
  `WorldGenerator.Generate(setup)` now works on a setup from maps without being handed the maps.

**The app uses it too, for PNGs.** Checking Core's reader against Windows' found that **Windows' decoder
rounds 16-bit grey**: 16,510 of the 65,536 values came back one level off, through its conversion to 16-bit
colour. Core's reader is exact, and on an 8192 × 4096 16-bit map it took 0.4–0.5 s against Windows' 1.0–1.2 s.
Colour maps take about the same either way. So `ProjectionPicker.DecodeAsync` now reads PNGs with Core,
and a world from the same files is the same in the app and in a program. Other formats, and interlaced PNGs,
still go to Windows' codecs. One difference from before: 16-bit colour PNGs read as colour now round to 8
bits (v × 255 / 65535), where Windows' rounding came out one level higher about half the time.

**Tests:**
- Core, 21:
  - Each colour type and depth, against PNGs written by a separate encoder in the test that uses all five
    filters and two IDAT chunks.
  - What `PngWriter` writes reads back.
  - Damage, truncation, interlacing and a palette index out of range.
  - `Generate` from a setup naming a PNG and eight PNG tiles.
- Application, 4:
  - Every 16-bit value survives the app's decoding.
  - The app reads a PNG as Core does.
  - An interlaced PNG and a BMP still open, through Windows.

**Verified:** builds for x64 and ARM64. All tests pass: Core 334 on each framework, Application 196, Gui 21.

## 74. Step 5: Core's public API

What's public is what a program needs. Everything else is internal: Core's own tests still reach it, but the
app doesn't.
- **The way in is `WorldGenerator`** (section 71), with `WorldOptions`, `WorldMaps` and `GeneratedWorld`.
- **Supporting it, public:**
  - maps (`Map`, `MapImage`, `TiledMap`, `MapTiles`, `PngReader`) and `Projections`;
  - `World`, the mesh's buffers, and `Geometry`, `Geoid` and `ReferenceEllipsoids`;
  - `ProceduralSettings`, `ProceduralWorld`, `BakedMaps`, `MapLayer` and `LegendEntry`;
  - `WorldSetup` and `WorldPackage`, the file formats;
  - the exports: `Gltf`, `SvgMap`, `UnrealHeightmap`, `PngWriter` and `World.ExportObj`.
- **Made internal:**
  - `Generator`, the stage runner behind `WorldGenerator`;
  - the mesh's building blocks: `Vertex`, `Face`, `PlatonicSolidWorld` and `ProjectionWorld`;
  - `Geoids`; `Contours`, `GlobeLine` and `MapView`, the SVG map's insides; `WavefrontObjectWriter`;
  - `ProceduralWorld`'s per-vertex arrays and timings: they were writable arrays, and the mesh holds them now;
  - `World.IsExpectedResolution`.
- **`SvgMap.ProjectionNames` and `SvgMap.OrthographicName`** replace the app's use of `MapView`.
- **`World` and `Projection` can't be subclassed outside Core** (their constructors are `private protected`).
  A world names its projections and solids in saved files, so only Core's own can be read back. `Map` can
  still be subclassed, for maps computed rather than stored.
- **Everything public is documented.** Core builds its XML documentation file, and a public member without a
  comment is a warning (CS1591). CS1573 is off: not every parameter needs its own tag.

**Verified:** builds for x64 and ARM64 with no warnings. All tests pass: Core 334 on each framework, Application 196,
Gui 21 (`AMissingMap_IsReported_AndTheRestOfTheSetupStillOpens` failed once again and passed on rerun).

## 75. Plate Carrée becomes Tellurion

The app generates worlds first and reads maps second, so it's no longer named after a map projection.
- **The name comes from one place.** `Directory.Build.props` sets `SolutionName` to Tellurion, and the solution
  is `Tellurion.slnx`. The assemblies follow from it: `Tellurion.Core`, `Tellurion.Rendering`, `Tellurion.exe`,
  `Tellurion-x64.msi` and `Tellurion-arm64.msi`.
- **Every project's default namespace starts with `SolutionName`**, and the code's namespaces match:
  - `Tellurion.Model…` in Core, `Tellurion.Rendering` and `Tellurion` (with `.View`, `.ViewModel` and `.State`)
    in the app;
  - the tests are `Tellurion.Core.Tests`, `Tellurion.Application.Tests` and `Tellurion.Gui.Tests`, the same as
    their assemblies. They were `.Tests`, `.ViewModelTests` and `.UITests`.
- **What users see:** the window title, About, the start panel ("Tellurion World Generator"), the installer and
  its Start menu entry. Exported glTF, SVG and OBJ files name Tellurion as their maker.
- **The projection keeps its name.** The plate carrée projection is still `Projections.PlateCarree`, and saved
  worlds still name it "PlateCarree", so older files open as before.
- **Upgrading works.** WiX 6 and later derive the upgrade code from the package's `Id` when it has no
  `UpgradeCode`, so renaming the `Id` would have made Tellurion install beside Plate Carrée. The upgrade code
  is now set explicitly to the one the old `Id` gave, `{340CB335-5D2D-5A93-991F-547B9BD6DD6D}`, read from a
  built MSI. So Tellurion's installer replaces an installed Plate Carrée, and its folder moves to
  `Program Files\Tellurion`.
- **The user's files carry over.** The app now keeps them in `%LOCALAPPDATA%\Tellurion`. The first time it
  looks there and finds nothing, it copies `%LOCALAPPDATA%\PlateCarree`'s files across (copied, not moved).
  Extracted packages go under `%TEMP%\Tellurion`. The environment variables are `TELLURION_DATA_FOLDER` and
  `TELLURION_UITEST_CAPTURES`.
- **Not renamed:**
  - the repository and its folder, and the GitHub links in About, which point at it;
  - the `.xtw` and `.ptw` extensions, and their descriptions;
  - this log's history.
- **Fixed on the way:** `tools\Make-SolarizedThemes.ps1` still read `PlateCarree.csproj`, which hadn't existed
  since the projects moved (section 69). It reads `Application.csproj` now.

**The Gui test that kept failing** (`AMissingMap_IsReported_AndTheRestOfTheSetupStillOpens`) failed in every full
run lately, but never alone. It was a race in the test: it waited for the dialog's title, then looked once for
the message naming the missing file. While the other test projects keep the machine busy, the title reaches UI
Automation a moment before the text does. It polls for the text now, as the rest of the tests wait for things.

**Tests:** 2 new Application tests: the old data folder is copied once, into a new folder only; without an old
folder, nothing is made.

**Verified:** builds for x64 and ARM64 from clean, making `Tellurion.exe` and both MSIs. All tests pass in one
full run: Core 334 on each framework, Application 198, Gui 21.

## 76. Step 6: Tellurion.Core, the NuGet package

- **The package is `Tellurion.Core` 0.1.0**, made by `dotnet pack src\Core\Core.csproj`:
  - for net10.0 and net8.0, with no dependencies;
  - with its XML documentation, its own README (`src\Core\README.md`) and the MIT licence;
  - with a symbols package, and the repository and commit for Source Link.
- **Its version stays 0.x** until the API settles, so a minor version can still change it.
- **Only Core is packable.** `Directory.Build.props` makes `IsPackable` false for every project, and sets the
  shared author, copyright and repository. Core turns `IsPackable` on.
- **The licence is MIT:** `LICENSE.md` at the root, and `PackageLicenseExpression` in the package.
- **The package's README is about the library:**
  - a world from a seed, then exported as OBJ, a terrain texture and a 16-bit heightmap;
  - a world from maps;
  - a saved world;
  - progress.
  The root README gains a short "The library" section and the licence.
- **Not in it yet:**
  - **An icon.** NuGet wants a PNG, and the logo is an SVG and an .ico. A 128-pixel PNG from
    `tools\Make-AppIcon.ps1` would do.
  - **A glTF export in the library.** The app's conversion (metres, +Y up, the texture's seam) is still in the
    view model. A program can use the mesh buffers, or write OBJ.
- **Nothing is published.** Pushing to nuget.org is a separate decision.

**Checking the README:** its four C# examples, as written, were compiled into a .NET 8 console app with
nullable checks on. The app installed the package from a local folder, with its own package cache. No
warnings. Run, they made:
- from a seed: 327,680 triangles on the icosahedron at resolution 7, an OBJ, and a 4096 × 2048 texture and
  heightmap;
- from those PNGs as maps: 2,097,152 triangles;
- from a saved `.xtw`: 32,768 triangles;
- progress reported each stage.
The whole run took 6 s.

**Verified:** builds for x64 and ARM64. All tests pass in one full run: Core 334 on each framework, Application
198, Gui 21.

## 77. Each project's namespace is the product's name and its own

- **Every project except the app** sets `<RootNamespace>$(SolutionName).$(MSBuildProjectName)</RootNamespace>` in
  its own `.csproj`, so nothing after the product's name is written by hand:
  - `Tellurion.Core` and `Tellurion.Rendering`;
  - `Tellurion.Core.Tests`, `Tellurion.Application.Tests` and `Tellurion.Gui.Tests`.
- **The app's namespace is `Tellurion` alone.**
- **Core's code follows its project:** `Tellurion.Model…` is now `Tellurion.Core.Model…` (`.World`, `.Export`,
  `.Import`, `.Procedural` and `.Projection`). The app's short references, such as `Model.Export.PngWriter`, are
  now `Core.Model.…`.
- **The package README's examples** use the new namespaces. They were compiled and run again against a fresh
  `dotnet pack`.

**A Gui test failed during this:** `TheTitleBar_DragsTheWindow` failed twice. It passed on the last commit, and
then passed twice more with these changes, once the desktop was left alone. It had been failing because the desktop
was in use while the test dragged the window with the mouse: these tests need the desktop to themselves
(section 72).

**Verified:** builds for x64 and ARM64 with no warnings. Core 334 on each framework and Application 198 pass, and
Gui 21 pass on two runs with nothing else using the desktop.

## 78. The solution lists its projects directly

`Tellurion.slnx` had solution folders mirroring the directories: `/src/`, `/tests/` and `/pub/`. Now the seven
projects sit directly under the solution, and the paths on disk already say where each one is. One folder is
left, `/docs/`, for the files that aren't in a project: `Directory.Build.props`, the worklog, `LICENSE.md` and
the two READMEs. A `.slnx` can only list a file inside a folder.

**Verified:** `dotnet sln list` shows the seven projects. The ARM64 build succeeds with no warnings. The x64
build compiled, but couldn't copy its libraries into the app's folder while a copy of Tellurion was running
from there.

## 79. The licence, in the app and the installer

- **About:** the licence line, which said none had been chosen, now reads "MIT licence. Copyright © 2026 Joshua
  Watkins." The logo's artwork is licensed for complete, unattributed use, so the credit for it is gone: from
  About and from the comments in the globe icons' SVGs. `LICENSE.md` needs no exception for the logo files.
- **The installer's licence page is back**, between Welcome and the install folder (section 48 skipped it). It
  shows `LICENSE.md` itself: `Setup.wixproj` turns the file into the RTF WixUI needs (`obj\License.rtf`) and
  hands it over as `WixUILicenseRtf`. A small inline task does the conversion: blank lines separate
  paragraphs, the lines within one are joined so the page wraps them, and `\ { }` are escaped. Changing
  `LICENSE.md` rewrites the RTF, and WiX rebuilds the MSI because it tracks the files it binds.
- **The copyright holder**, Joshua Watkins, is confirmed. You'll rename the GitHub repository yourself; the
  About link, the Help menu's GitHub page and the package's `RepositoryUrl` still point at `PlateCarree`.

**Name checks for Tellurion** (2026-12-10; a search, not legal advice):

- **Trademark:** one live US registration for TELLURION, owned by Tellurion Mobile (Tempe, Arizona): serial
  97001027, registered 2022-09-27 in class 9, which covers software. Two other filings of theirs are dead.
  Class 9 overlaps a desktop app, so a lawyer's look is worth it before any commercial release; for a free
  open-source project the risk is low, but not nil.
- **Software of the same name:** a popular macOS terminal for AI coding agents on GitHub
  (`steventsvik/Tellurion`, about 150 stars), and a 2007 planetary visualization at UIC's Electronic
  Visualization Laboratory, which is close to this app's subject. Nothing named Tellurion in the Microsoft
  Store turned up.
- **NuGet:** `Tellurion` and `Tellurion.Core` are both free. `Tellurian.Geospatial` (with an *a*) exists.
- **Domains:** `tellurion.com` (registered since 1998), `.app`, `.dev`, `.org` and `.io` are all taken.

**Verified:** the ARM64 installer builds with no warnings. Its `LicenseAgreementDlg` holds the RTF made from
`LICENSE.md`, and Welcome's Next leads to it on a fresh install.

## 80. Tellurion becomes Platosphere

The trademark search in section 79 found a live registration for TELLURION in class 9, and an active project of
the name on GitHub. You chose **Platosphere** (a sphere made from a Platonic solid, which is how every world is
built) from names with no NuGet package and no GitHub repository or account of the name. The .com is taken, which
you said doesn't matter.

- **Everything named Tellurion is now Platosphere**, as section 75 did for Plate Carrée: the solution
  (`Platosphere.slnx`), every namespace (`Platosphere.Core.Model.…`), the package (`Platosphere.Core`), the app
  and its exe, the icon file, the installer (`Platosphere-x64.msi`, Program Files\Platosphere), the environment
  variables (`PLATOSPHERE_DATA_FOLDER`, `PLATOSPHERE_UITEST_CAPTURES`) and the README. The sections above keep
  the names they had at the time.
- **The installer's upgrade code stays pinned**, so Platosphere replaces an installed Tellurion or Plate Carrée.
- **Saved data:** the first run copies `%LOCALAPPDATA%\Tellurion`, or failing that `%LOCALAPPDATA%\PlateCarree`,
  into `%LOCALAPPDATA%\Platosphere`. A new test checks the more recent name wins when both exist.
- **The GitHub repository** is now `joshua-watkins/Platosphere` (you renamed it). The About link, the Help
  menu's GitHub page and the package's `RepositoryUrl` point there, and so does the local clone's `origin`.
- **Unchanged:** the `.xtw` and `.ptw` extensions, and the Plate Carrée projection's saved name, "PlateCarree".

**Verified:** builds for x64 with no warnings; Core 334 on each framework, Application 199 and Gui 21 pass. The
installer builds as `Platosphere-x64.msi`, and the package packs as `Platosphere.Core.0.1.0.nupkg`.

## 81. Latitudes, the logo

You chose the medium line drawing as the app's icon and named it **Latitudes**. The old logo (the two-tone
wireframe globe) and the coarse and fine line drawings are gone; the six views of the Earth stay as the
alternatives in View > App icon.

- **The drawing** moved from `Assets\Globes\LinesMedium.svg` to `Assets\Latitudes.svg`, which replaces
  `Logo.svg` as the source of everything drawn from the logo:
  - the exe's and installer's icon, `Platosphere.ico`, pixel for pixel the same as the old `LinesMedium.ico`;
  - the logo the app draws in its title bar, start page and About dialog (`View\Logo.xaml`): now one even-odd
    path in the theme's blue, so the code that outlined the old logo's thin lines at small sizes is gone;
  - the installer's side image and banner.
- **The tools** lost their outlining, which only the old logo needed: `Make-AppIcon.ps1` has no
  `-OutlineUpTo` any more, and `Read-Logo.ps1` reads any drawing of one or more paths.
- **The installer's side image said "Plate Carrée"**, missed by both renames because `Make-SetupImages.ps1`
  drew the name itself. It now says Platosphere.
- **Saved choices:** View > App icon lists Latitudes, then the six globes. A preference naming an icon that's
  gone ("Logo", "LinesCoarse", "LinesMedium", "LinesFine") reads as Latitudes; a test checks each.

**Verified:** builds for x64 and ARM64 with no warnings, and the installer builds. Core 334 on each framework,
Application 203 and Gui 21 pass.

## 82. New file extensions, descriptions and the package icon

- **The world files are now `.xwd` (Extensible World) and `.pwd` (Packaged World)**, which drop "Terminus", a
  name from before Plate Carrée. A package holds its setup as `world.xwd`. Explorer, the Save As dialog and the
  README use the new names.
- **Older files aren't supported:** at your request, `.xtw` and `.ptw` files (and packages holding `world.xtw`)
  no longer open, and the installer no longer registers those extensions. An older file can be opened again by
  renaming it to the new extension: the contents are the same, except that a package's `world.xtw` must be
  renamed inside the zip to `world.xwd`.
- **The old data folders aren't copied any more**, also at your request: the app no longer looks in
  `%LOCALAPPDATA%\Tellurion` or `%LOCALAPPDATA%\PlateCarree` (sections 75 and 80), so a first run starts with
  an empty recent list and the default preferences. The old folders are left where they are.
- **Then `.pxw` and `.ppw`:** `.xwd` turned out to be the X Window Dump image format (GIMP and ImageMagick open
  it), and `.pwd` is Solid Edge's weldment documents, Pocket Word's and some password managers' (it reads as
  "password"). fileinfo.com lists neither `.pxw` nor `.ppw`, so worlds are now `.pxw` (Platosphere Extensible
  World) and `.ppw` (Platosphere Packaged World), and a package holds `world.pxw`. The descriptions stay
  "Extensible World" and "Packaged World". `.xwd` and `.pwd` aren't supported either.

## 83. A sharp installer at high display scaling

You found the installer fuzzy. This machine runs at 150% scaling, and the installer wasn't DPI-aware, so
Windows drew its pages at 100% and stretched the whole window, text included. Its images were also drawn at
their 100% size, 493 x 312 and 493 x 58, so even a sharp window would have scaled them up.

- **`MSIDPIAWARE`** (Package.wxs) has Windows Installer draw the pages at the display's scaling.
- **The images are drawn twice as large** (`Make-SetupImages.ps1 -Scale 2`, the default): 986 x 624 and
  986 x 116. Windows scales them down to their place, which stays sharp at 150% and is exact at 200%.

**Verified:** the installer builds with `MSIDPIAWARE` set, and the images look right at their new size. I
haven't opened the installer to see its pages, as that's for you to do.

## 84. The installed app wouldn't start, the uninstaller's icon, and 3x installer images

**The installed app closed at once**, from the installer's last page and from the Start menu alike. Windows'
event log showed it failing inside WinUI's XAML library (`0xc000027b`), and the installer's copy of the app
did the same when run directly. The cause: the publish the installer packs had none of the app's own
resources: no `Platosphere.pri`, which holds its compiled XAML, so it couldn't load its window. A plain
`dotnet publish` left it out too, so WiX wasn't to blame. The Windows App SDK step that adds the file to a
publish (`AddProjectPriToResolvedFileToPublish`) only loads with `EnableMsixTooling`, which wasn't set. The
project hasn't changed since section 27, when an extracted copy of the installer ran, so the toolchain has:
most likely the .NET SDK 11 that came with the Visual Studio update. `Application.csproj` now sets
`EnableMsixTooling`, and the publish includes the file; the app stays unpackaged.

**The uninstaller showed a generic icon.** I changed `Make-AppIcon.ps1` to store the icons' sizes below 256 as
bitmaps rather than PNGs, and later set `ARPINSTALLLOCATION`, to give Installed apps the icon and Start an
Uninstall item. Neither showed the icon. You asked for both reverted: the icons, their script and Package.wxs
are as they were before this section, and the uninstaller's icon can stay generic. The missing Uninstall item
had another cause (section 85).

**The installer's images are drawn at three times their 100% size** (1479 x 936 and 1479 x 174), as you
chose: little or no scaling up at any display scaling up to 300%, and exactly half at 150%.

**Verified:** builds with no warnings; Core 334 on each framework, Application 200 and Gui 21 pass. The
installer's copy of the app now opens its window, and the MSI holds `Platosphere.pri`. Whether the
uninstaller now shows Latitudes needs an install to see.
- **The descriptions** in the About dialog and the installer (Start menu shortcut, Programs and Features) said
  the app builds worlds from maps. They now lead with growing a world from a seed, as the README does.
- **The package icon:** `Make-AppIcon.ps1` also draws `src\Core\icon.png`, Latitudes at 128 pixels, which
  `Platosphere.Core` packs as its `PackageIcon`.

## 85. Uninstall on the Start menu shortcut

**Right-clicking the Start menu shortcut offered Open file location, not Uninstall.** On your install, the
shortcut was an advertised one, the kind Windows Installer can repair on launch, and has been since the
installer was first written. Start identifies an advertised shortcut by an installer descriptor
rather than by the exe's path, so it can't tie it to the entry in Installed apps; its menu was Open, Open file
location and Create shortcut. Apps whose Start entries point at their exe get Uninstall.

The shortcut is now an ordinary one to `Platosphere.exe`. Windows Installer wants such a shortcut in a
component of its own, keyed by a registry value (`HKCU\Software\Platosphere`), so it has one. It shows the
exe's icon. The file types stay advertised.

**Verified:** the installer builds with no warnings, and its Shortcut table points at the exe. Whether Start
now offers Uninstall needs an install to see. (It does: you checked.)

## 86. Versions from the build's date

**Every assembly, the Core package and the installer now share one version, year.month.day.build**, set in
`Directory.Build.props`, all in UTC, as you chose: the year without its century, the month and the day of the
month without leading zeros, and as the build number the revision WiX's `fun.AutoVersion` gives, seconds since
midnight halved. A build at 06:12:44 UTC on 11 December 2026 is `26.12.11.11182`. (`fun.AutoVersion` makes
major.minor.days-since-2000.revision, all in UTC; I checked against a test package.) Before this the app was
1.0.0 and Core 0.1.0.

- **Why not `fun.AutoVersion` itself:** it runs only inside WiX and versions only the installer, so the exe,
  About and the Core package would have said otherwise. MSBuild computes the build number the same way and gives
  every assembly the version, and the installer keeps taking the exe's, so the two match exactly.
- **Why year.month.day, not year and day of the year:** Windows Installer wants a minor version below 256, and
  WiX warns that versions beyond the limits behave unpredictably. With the month as minor, the day of the month
  can't go backwards.
- **Same-day builds:** Windows Installer ignores the fourth part, so they're the same version to it, and the
  installer still replaces a copy of the same version.
- **Each project reads the clock when it's evaluated**, so in one build two assemblies could differ by a few
  seconds in the fourth part; in the builds I checked they matched. Pass `-p:Version=...` for a version by hand.
- The version changes with every build, so each build recompiles; a build with nothing changed still took about
  9 seconds, as with a fixed version.

**Verified:** builds with no warnings; Core 334 on each framework, Application 200 and Gui 21 pass. The exe,
Core and Rendering show the same version, and the MSI's ProductVersion is the exe's. Once, a solution build's
installer step failed with files missing from the app's publish folder; it didn't recur in three more solution builds.
(It was the editor: section 87.)

## 87. The installer's publish folder vanishing mid-build

**Solution builds sometimes failed in the installer step**, with the app's files missing from its publish folder
or WiX's cabinet step crashing ("The pipe is being closed"). After the failures the folder was gone entirely,
though the build had emptied it only once, at its start. The cause was the editor: VS Code's C# tooling runs
background (design-time) builds of each project whenever a project file changes, and for Setup.wixproj that ran
`CleanAppPublish`, which empties the folder. Updating Setup.wixproj's timestamp after a good build deleted the
folder within 10 seconds. That's why the failures followed edits to the installer or `Directory.Build.props`.
`CleanAppPublish` now skips design-time builds (`DesignTimeBuild`), which publish nothing anyway; the folder now
survives the same test. One build also failed once on a locked resource file (`PRI175`, MakePri) in the app
project; it didn't recur.

## 88. Default worlds

**The installed app comes with five worlds, which start the recent list**: Earth (a packaged world from maps,
7.1 MB with its three 4096 x 2048 maps) and four grown from seeds (Beauty, Northern, Balanced and Southern, under
1 KB each), as you supplied them. They're in `pub\Worlds`, copied from your desktop, and the installer puts them
in a `Worlds` folder beside the app. A build that isn't installed has none.

- **The recent list:** the first run, with no list yet, starts it with them in the order you gave, Earth first.
  Worlds you open and save push them off the end, as any older entry; removed or cleared, they stay gone, since
  the list is then written. With no default worlds (a build that isn't installed) the list isn't written, so an
  install can still start it later. An existing list isn't changed, so to see them on a machine that already has
  one, delete `%LOCALAPPDATA%\Platosphere\recent.txt`.
- **Not saved over:** saving a default world always asks where (Save works as Save As), and choosing the default
  worlds' folder is refused with a message. The installed folder is read-only to a user anyway; this makes the
  rule the app's, not only Windows'.
- **Opening one leaves its place on the list**, so the defaults don't jump to the top and the user's own worlds
  still push them out. One that's been taken off the list goes back on top when opened, as any world.
- **The order** is in `State\DefaultWorlds.cs` (`FileNames`); a test checks that `pub\Worlds` holds exactly those
  files, that each reads, and that Earth brings its three maps. Decoding the maps needs the app's UI thread, so
  the tests don't; you've opened Earth in the app.
- **No credit for the maps:** they're public domain, and nothing suggests NASA endorses the app, as you decided.

**Verified:** builds with no warnings; Core 334 on each framework, Application 212 (12 new) and Gui 21 pass. The
MSI holds the five worlds in `INSTALLFOLDER\Worlds`. Earth's saved view is textured (`textured="true"`) since
your re-save.

## 89. Recent worlds as a row of pictures

**The start panel's Recent list is now a row of cards, scrolling sideways**: each world's picture as last seen,
with its name below, an × to remove it, and its full path as the tooltip. A world with no picture shows its file
name in the picture's place, as you asked.

- **The cache** (`State\WorldPreviews.cs`): `%LOCALAPPDATA%\Platosphere\Previews`, as you chose, one 384-pixel
  PNG per world, named by a hash of its full path, so the world files are unchanged. A moved world loses its
  picture until it's next seen. Each run deletes the pictures of worlds that are neither on the list nor default
  worlds.
- **When a picture is taken:** when a world is saved, when its tab closes and when the window closes, but only of
  a generated world (`WorldTab.CapturePreview`): the renderer draws it off-screen on a transparent background, so
  the card's colour shows around the globe.
- **Framing:** every picture is fully zoomed out, centred on 0° 0°, as you chose, whatever the view shows; the
  world's tilt, relief and texture are as shown. It's drawn through a camera of its own
  (`MeshRenderer.RenderToImage` takes one), so taking it doesn't move the view, whose camera the sliders follow.
- **The scroll bar** shows, while the mouse moves over the row, as a thin light line just under the names. I hid
  it when you asked about that line, and put it back once you saw it was the scroll bar. The mouse wheel also
  scrolls the row sideways (checked in the app), as do touch and the arrow keys. The gap between cards is 6
  pixels.
- **The default worlds' pictures** are in `pub\Worlds\Previews`, and the installer puts them in
  `Worlds\Previews`. An installer for every user can't write to each user's own folder, so the app copies them
  into the cache when it runs, unless a world already has a picture (one taken since).
- **Making those pictures:** `tools\Make-WorldPreviews.ps1` runs `Platosphere.exe --preview <world> <picture>`,
  which opens and generates the world with no window, saves its picture and exits (0 if saved, 1 if not). It runs
  in the app because reading maps needs its UI thread.
- **Core:** `PngWriter.WriteRgbaFromBgra`, for the transparency.

**Verified:** builds with no warnings; Core 335 on each framework, Application 220 (8 new) and Gui 21 pass. I
looked at the panel in the app with the five default worlds and one without a picture: the cards show the
pictures and the file name, and the row scrolls to the sixth.

## 90. Opening a world generates it, and generating can be cancelled

**An opened world is generated as soon as its tab is shown**, as it was saved: the settings, the camera (where
it looked and how far away) and the view options were already restored; now the world is built too. It starts
when the view gives the tab its renderer (`WorldTab.Renderer`), since generating needs one, and only once. A world
whose topography map couldn't be found waits for Generate, as before. `--preview` waits for that same Generate
(`WorldTab.GeneratingOnOpen`).

**Cancel** is on the progress box, at its bottom right as a dialog's buttons are, while a Generate runs (not for a
redraw, which is quick). World > Cancel generating (Esc) does the same. The tab keeps its settings and goes on showing what it showed before: the solid, or the last
world it generated. No error is shown. Closing the tab cancels its Generate too. Starting another Generate can't
happen while one runs (the command is disabled), so that case from the plan doesn't arise.

- **The token** goes through all of generating: `WorldGenerator.FromSeed`, `FromMaps` and `Generate`, the
  procedural stages (checked as each stage starts, inside the plates, climate and baking, and each erosion pass),
  `World.ApplyMaps` and `ApplyHeights` (every 4,096 vertices), `HeightGrid.Sample` for the relief, and between
  the steps of building the mesh. Each takes it as an optional last parameter, so existing calls are unchanged.
  A step already under way finishes first: the box says "Cancelling" until it does, usually well under a second.
- **The progress box now takes the pointer**, for its button; around it the world can still be turned.
- **The menu item** follows the active world, like World > Generate, and owns Esc, so one key isn't claimed
  twice. It was left out at first and added when you asked.

**Verified:** builds with no warnings; Core 340 on each framework (5 new), Application 226 (6 new) and Gui 22 (1
new: opening a setup generates it; the Generate test now changes the resolution first, since the opened world is
already drawn) pass. Through UI Automation in the app, the button is enabled while Earth generates, and pressing
it leaves the solid shown with no error. Two mouse-driven GUI tests that open no world failed once each and passed on a rerun. In the
app, Earth.ppw opened straight to the saved view, and a capture while it generated shows the Cancel button.

## 91. Only the Windows App SDK components the app uses

**The installer is 66.6 MB, down from 88.1 MB, and installs about 182 MB, down from about 245 MB.** About 56 MB of
the app's folder was AI and search libraries it never calls (onnxruntime, DirectML, semantic search, widgets),
there because the app referenced the whole `Microsoft.WindowsAppSDK` package, which bundles every component.

- **The app and its tests now reference `Microsoft.WindowsAppSDK.WinUI`**, which brings Base, Foundation and
  InteractiveExperiences. Not AI, ML, Search, Widgets, DWrite (WinUI doesn't need DWriteCore; the text draws as
  before) or Runtime (only for apps that use the shared runtime, not one that bundles it).
- **Vortice.WinUI is gone.** It depends on the whole `Microsoft.WindowsAppSDK` 1.8, so it brought everything
  back. The app used it for one call, attaching the renderer's swap chain to the panel; `View\SwapChainPanelNative.cs`
  now makes that COM call itself, through a function pointer (hence `AllowUnsafeBlocks`).
- **What's left in the app's folder (175 MB):** the .NET runtime 76 MB, the Windows SDK projection
  (`Microsoft.Windows.SDK.NET.dll`) 26 MB, and WinUI with the rest of the Windows App SDK and the app 73 MB. The
  default worlds add 7 MB. Trimming would shrink the first two, but isn't safe yet: a trimmed build generates
  worlds (`--preview` works) but its window fails when WinUI is handed the list of tabs, as the WinRT interop's
  interface tables for our own types are trimmed away. It needs that interop's compile-time generation
  (`CsWinRTAotOptimizerEnabled`, with the classes WinUI receives made `partial`) and a test run of the trimmed
  build. A trial trimmed publish was 146 MB with the AI libraries still in, so roughly 80 to 90 MB more is there
  to save.

**Verified:** builds with no warnings; Core 340 on each framework, Application 226 and Gui 22 pass (the title bar
drag test failed once, as it has before, and passed alone). The published app, as the installer takes it, opens
Earth.ppw, draws the solid while generating and then the world, with its text as before.
## 92. The installer's app is trimmed

**The installer is 40.2 MB, down from 66.6 MB, and installs about 99 MB (92 MB of app and 7 MB of worlds), down
from about 182 MB.** Publishing, which only the installer does, now trims away what the app never uses from .NET
and the Windows SDK projection.

- **`PublishTrimmed`** is on for the self-contained publish only: the SDK refuses it in a build that isn't
  self-contained, even one that never publishes. The trim analyzer runs in every build (`EnableTrimAnalyzer`),
  so code trimming would break shows up as warnings straight away. There are none from our code.
- **`CsWinRTAotOptimizerEnabled`** has the WinRT interop's source generator write, at build time, the interface
  tables WinUI uses to call into our objects. Without it the trimmed window failed when given the list of tabs.
  None of our classes needed to be marked partial; the generator raised no warnings.
- **`Microsoft.WinUI` is kept whole** (`TrimmerRootAssembly`, about 7 MB). Trimmed, the window crashed at start
  in Microsoft.UI.Xaml.dll (0xc000027b, reporting `Windows.ApplicationModel.LimitedAccessFeatures`, which turned
  out to be a red herring). I found it by keeping assemblies whole one group at a time: the Windows App SDK's own
  projections, WinRT.Runtime, or the Windows SDK projection didn't help; WinUI's projection alone did. The
  interop looks WinUI's types up by name when WinUI hands it objects, which trimming can't see.
- **SharpGen.Runtime** (Vortice's COM layer) still warns (IL2104), about its reflection fallback for COM
  callbacks into C# objects. The app has none (it never implements a COM interface for native code to call), so
  that path isn't used.
- **The Gui tests can drive any build:** the `PLATOSPHERE_APP_UNDER_TEST` environment variable names the exe,
  such as `pub\obj\x64\Debug\publish\Application\Platosphere.exe`; without it they run the everyday build.

**Verified:** builds with no warnings but SharpGen's; Core 340 on each framework, Application 226 and Gui 22 pass,
and the Gui 22 also pass against the trimmed published app. On the trimmed app I also checked, through UI
Automation, what the Gui tests don't reach: the Export and About dialogs open with their contents, the Open file
dialog appears and closes, and `--preview` renders Earth. The code uses no reflection-based serializers or
lookups that trimming would break.

## 93. Core reads interlaced PNGs; 16-bit colour rounding checked

**Core's PNG reader now reads interlaced (Adam7) images**, so a program using Core can open every PNG, and the
app no longer sends interlaced ones to Windows' decoder: every PNG goes through Core, as section 73 meant.

- **How:** an interlaced image is seven smaller images (passes), each a sparser grid of the pixels. Each pass is
  unfiltered row by row as a plain image is (a row's filter refers to the row above in the same pass), converted
  to the map's format, and its pixels written to their places in the map. A plain image is the same code with one
  pass of every pixel, so nothing about reading those changed. A pass with no pixels (an image narrower than 5 or
  shorter than 5) has no data at all, as the standard says.
- **Memory:** no more than before; each pass is decoded straight into the map, with one row's worth extra.
- **Tests:** a test PNG writer now interlaces too, and nine images of different sizes (1 x 1 to 17 x 11, so that
  some passes are empty) and formats (grey, colour, grey with alpha, colour with alpha, palette; 1, 4, 8 and 16
  bits) read the same interlaced as not, as grey and as colour. In the app's tests, an interlaced PNG written by
  Windows' own encoder reads with the right colours through Core.

**16-bit colour rounding (the other loose end) needed no change.** Core turns a 16-bit channel into 8 bits as
round(v x 255 / 65535), exactly; a new test checks all 65,536 values, and that each 8-bit level written as 16
bits (level x 257) reads back as itself. What differed from before is Windows' decoder, which the app used until
section 73: it came out one level higher for about half the values. So a 16-bit colour map may look a fraction
different from how it looked in older builds, and now matches what Core gives any program.

**Verified:** builds with no warnings but SharpGen's; Core 350 on each framework (10 new), Application 226 pass.

## 94. The occasional build error in the app project (PRI175 and WMC0601)

**The installer's build of the app now waits for the everyday build to finish** (a `BuildDependency` of
Setup.wixproj on Application.csproj in `Platosphere.slnx`), instead of running beside it.

- **What happened:** while working on section 93, three solution builds in a row failed in the app project with
  the XAML compiler reporting a missing `obj\...\win-x64\App.xaml`. A one-at-a-time build (`-m:1`) passed, and
  after it the ordinary parallel build passed again, as it always had.
- **What the logs show:** in a solution build, the app is built twice at the same moment: the everyday build,
  and the installer's self-contained, trimmed publish. They have separate output folders (section 92) but the
  same project file, sources and restore files. The missing `App.xaml` belongs to the trimmed build, whose XAML
  compiler copies every page into its folder; the everyday build, whose compiler copies only pages with
  `x:Bind`, has never had one. So something crossed between the two builds while both ran. The `PRI175` error
  (MakePri finding a resource file locked, section 87) came from the same project, in the step after the XAML
  compiler, and is most likely the same overlap.
- **Not proven:** I couldn't make it fail again, with or without the change, in seven more builds (touching a
  page or a code file first). The change costs little: the installer's publish starts once the everyday app build
  is done; solution builds with it took 1:00 to 1:10 here after a small change (the first, which rebuilt
  everything, took 6 minutes). If either error
  comes back, a build with `-m:1` gets past it, and it's worth noting what was edited just before.
- **Update, later the same night: that wasn't the cause.** WMC0601 came back twice in a build of the test
  project alone, which builds the app once, with no installer build beside it. What I could pin down: each time,
  the XAML compiler's second pass expected its edited copy of App.xaml in `obj\x64\Debug\...\win-x64` (its first
  pass listed it as written), and the file wasn't there; once a build wrote it again, every build passed. I
  couldn't find what deletes it. Deleting it by hand and building again (after touching a page, or a code
  file) doesn't fail: the compiler writes it again. A simulated background (design-time) build didn't delete it
  either. Both times it followed edits made while VS Code was open on the repository, whose C# extension builds
  the projects in the background in the same folders (section 87), so that remains the likeliest suspect, but
  it's unproven. The build dependency is harmless and stays. **To get past it:** build again; if it persists,
  delete `src\Application\obj\x64\Debug\net10.0-windows10.0.26100.0\win-x64\XamlSaveStateFile.xml`, which
  makes the XAML compiler start afresh.
- **One thing that was wrong, now fixed (it may or may not be the cause):** the app compiled against two
  different copies of Core, depending on how it was built. Built on its own or through a test project with
  `-p:Platform=x64`, it passed x64 down to Core and Rendering, which built into `bin\x64\Debug`; in the solution,
  which builds them as AnyCPU, it used `bin\Debug`. Both shared the one `obj\x64\Debug\...` folder, so the XAML
  compiler's saved state (`XamlSaveStateFile.xml`) flipped between the two each time the kind of build changed,
  which is just the sort of thing that makes it redo or skip work it shouldn't. The app's references to Core and
  Rendering (and the Gui tests' to Core) now say `SetPlatform="Platform=AnyCPU"`, so every build uses
  `bin\Debug`: checked by building the app alone and then the solution, and reading the saved state after each.
  WMC0601 never came reliably, so this can't be shown to fix it. If it comes back, it's worth noting it.
  The old `bin\x64\Debug` folders under `src\Core` and `src\Rendering` are no longer written and can be deleted.
- **Resolved (closed, not fixed in the build):** the project also stays open in Visual Studio, whose background
  XAML compile writes to the same `obj` folder and which holds files there open, which fits both WMC0601 (a
  page copy gone mid-build) and PRI175 (a locked file). The failures came while Visual Studio was in use during
  command-line builds. Giving command-line builds their own `obj` and `bin` folders was considered and not
  taken: it's an editor overlap, not a fault in the build. If either error shows up, build again.

## 95. Rename and Duplicate world

**World > Rename (F2)** puts the cursor in the world's Name box with the name selected, so typing replaces it.
The name is what the tab shows and what the world saves, so that's what renaming means here; the file keeps
its name (Save as is for that). From a tab that isn't shown (its own menu, section 98), the tab is shown first.

**World > Duplicate (Ctrl+Shift+D)** opens a copy in a new tab just after the original, and shows it.

- **What's copied:** every setting and map (the same decoded maps, so nothing is read again), the view (where
  the camera looks, and its distance for a generated world) and the export format last chosen. A procedural
  world stays procedural.
- **Its name:** the original's title plus " copy" ("Earth copy"), so the two tabs can be told apart. F2 changes
  it.
- **Never saved, and not marked as changed:** like a new world, it has nothing to lose until it's changed,
  since the original still has it all. Its undo history starts at the copy.
- **Generated when shown**, if the original had been generated, as an opened world is (section 90), so it
  looks the same. Generating is deterministic, so it's the same world; sharing the original's mesh instead would
  tie the two tabs' memory together.
- **A packaged world's maps** live in a folder extracted from the package, deleted when its tab closes. The
  copy shares that folder (`PackageWorkspace.Share`), which is now deleted only when every tab using it has
  closed, so the copy can still be saved as an `.pxw` (which copies the maps out) after the original closes.

**Verified:** builds with no warnings; 9 new Application tests pass (the copy's settings, maps and history,
generating when shown with the same view, the commands' place and availability, Rename showing the tab first,
and the shared package folder). The focus going to the Name box is the view's part and isn't covered by a
test; I couldn't look at it with the screen locked.

## 96. Copy view

**Edit > Copy view (Ctrl+Shift+C)** puts a picture of the active world's view on the clipboard: what the view
shows (the solid before a world is generated, or the world), through its camera, with its tilt, relief and
texture, at its size on screen in physical pixels, on the view's own background colour.

- **How:** the view's renderer draws the scene again off-screen (`MeshRenderer.RenderToImage`, as the recent
  list's pictures are drawn) at the view's size, which the renderer now reports (`PixelWidth`, `PixelHeight`).
  The view hands the tab its background colour from the theme (`WorldTab.ViewBackground`).
- **On the clipboard** as a PNG through `DataPackage.SetBitmap`; Windows offers it to other programs as a
  bitmap too, so it pastes into Word, Paint, Photoshop and so on. It's flushed, so it's still there after the
  app closes. Opaque: many programs paste a transparent bitmap with a black background. A transparent picture
  is Export's Image format (section 97).
- **The keys:** Ctrl+C stays the text boxes' copy; Ctrl+Shift+C was free, and sits beside the
  copy it varies.
- **Tests** replace the clipboard (`Main.PutImageOnClipboard`), as they do the file dialogs; the clipboard
  itself wants the app's UI thread.

**Verified:** builds with no warnings; 4 new Application tests pass: the picture is the view's size at 150%
scaling, has the background in the corner and the world in the middle, matches what the renderer draws through
the view's camera, follows the camera, and nothing is copied from a view of no size. The real clipboard isn't
covered by a test, and I couldn't paste one with the screen locked: worth a try.

## 97. Export as image

**File > Export... has a new format, Image of the view (.png)**: the world as the view shows it, through the
view's camera (where it looks, how close, and the tilt, relief and texture shown), at a size you choose.

- **Options:** width and height in pixels, 1920 × 1080 to start, 16 to 8192 a side; and **Transparent
  background**, off to start, which leaves the space around the world transparent (an RGBA PNG) instead of
  the view's background colour (RGB). Each tab keeps its choices, as for the other formats.
- **The shape:** the camera's view widens or narrows with the picture, as the view does when the window is
  resized; a wider picture shows more to the sides, the world the same size.
- **The limit** is 8192, not the 16,384 a graphics card can draw: at 16,384 the picture alone takes 1 GB
  before it's written.
- **How:** the view's renderer draws it off-screen, on the UI thread as the view itself draws, and the PNG is
  written in the background. Like the other formats it needs a generated world; Copy view (section 96) works
  before that too.
- **In the list** after the SVG map, the other picture. Its file type in the save dialog is "PNG image".

**Verified:** builds with no warnings; 3 new Application tests pass: the PNG is the chosen size, RGB or RGBA,
with the background (blue or transparent) in its corner and the world in its middle; and the size stays in
range, an empty box keeping the last value. The dialog's new options weren't looked at with the screen locked.

## 98. Right-click menus

The two menus from the plan (section 44), with the same commands as the menu bar where there are any.

**A tab:** Close, Close others, then (for a world) Rename, Duplicate, Copy path and Open containing folder. Each
acts on the tab right-clicked, whether or not it's the one shown.

- **Close others** offers to save each tab with changes, in order, as closing the window does, and stops at
  the first one kept open (Cancel, or a cancelled Save As); the rest stay too. Afterwards the tab right-clicked
  is shown.
- **Copy path** and **Open containing folder** are for a world that's been saved; before that, they're
  disabled. Open containing folder opens File Explorer with the file selected.
- **Rename** was added to the plan's list, as it's the tab's name that changes. A New tab has only Close and
  Close others.
- **How:** the menu is made when it opens (`View.Main.ShowTabMenu`), so it reflects that moment; it opens for
  the right mouse button, the menu key and Shift+F10 on a focused tab. Only on the tab itself: a right-click in
  its page goes to what's there.

**A map:** Choose... (Replace... once one is loaded), Remove, and Open containing folder.

- **Remove** takes the map away, which wasn't possible before: the single image, or, split, every tile (one
  tile is replaced by clicking it). It's one undo step, like choosing a map. Without topography, Generate is
  disabled again. Choose/Replace is hidden when split, where each tile is clicked instead.
- **Open containing folder** shows the image's file, or, split, the first tile's. A packaged world's maps are in
  the folder they were extracted to.

**Tests** replace the clipboard and File Explorer (`Main.CopyText`, `Main.ShowFileInFolder`,
`ProjectionPicker.ShowFileInFolder`; the real ones are in `ViewModel\Shell.cs`).

**Verified:** builds with no warnings; 6 new Application tests pass: Close others closing the rest and showing
the tab, asking to save and stopping at Cancel; Copy path and Open containing folder only once saved; Remove
for one image (and undoing it) and for tiles; Open containing folder for an image and a tile. The menus
themselves weren't opened with the screen locked.

## 99. Help > Keyboard shortcuts

**Help > Keyboard shortcuts** shows a dialog listing every shortcut, under the name of its menu (File, Edit,
View, World, Help), in the menus' order, each as a key cap beside what it does; then a short list of what no
menu shows: dragging the view turns the world, the mouse wheel zooms, right-click opens a tab's or a map's menu,
and Tab moves between boxes.

- **Read from the menu bar** when it opens (`View.Main.MenuShortcuts`), so it can't drift from the menus: a
  shortcut added to a menu item appears in the list by itself. An item's keys are the text that overrides them
  where there is one (Zoom in and out, whose several keys show as "Ctrl+=" and "Ctrl+-"; the text commands;
  Exit's Alt+F4), or else its first keyboard accelerator, named as the menus name them ("Ctrl+Shift+S", "F5",
  "Esc"; `ViewModel.KeyboardShortcuts.Format`). Items without keys, and menus with none, are left out.
- **No shortcut of its own:** there's no common Windows key for it (F1 is Documentation), and Ctrl+/ depends
  on the keyboard layout.
- **Not in the list:** WinUI's tab control doesn't switch tabs with Ctrl+Tab by itself, and the app doesn't add
  that, so the list doesn't claim it.

**Verified:** builds with no warnings; 12 new Application tests pass: naming keys and modifiers (letters,
digits, F keys, Esc, the = and - keys, the number pad, Windows), dropping a menu item's "...", and grouping
(menu order, empty menus left out, the view's list last). Walking the real menu bar needs the window, so it's
not covered by a test, and I couldn't open the dialog with the screen locked.

## 100. View > Settings panel and View > Theme

The last two items of the menu plan (section 44).

**View > Settings panel (Ctrl+B)** is a tick. Off, every world tab folds away its settings and the gap before
them, so the view, its sliders and the legend have the whole tab; on, they come back.

- **For every tab, and kept between runs** (`SettingsPanel=Hidden` in `preferences.txt`), as VS Code's side
  bar is, rather than per world: it's about the window, not the world, so it isn't saved in world files.
- **Rename (F2) shows the panel first**, since the Name box is in it.
- The tick follows the preference however it changes (`Main.IsSettingsPanelShown`, raised from the
  preferences' Changed event), so Ctrl+B and a click agree.

**View > Theme** offers System, Light and Dark, kept as `Theme=` in `preferences.txt`. System, the default,
is as before: light or dark as Windows is set.

- **It changes at once**, without restarting: the window's page gets `RequestedTheme` Light or Dark (or Default
  for System, which inherits the app's, which follows Windows). `Application.RequestedTheme` can only be set at
  startup, which is why the theme goes on the page.
- **What that needed:**
  - Three places took colours from `Application.Current.Resources`: the caption buttons, the window title's
    active and inactive colours, and the 3D view's background. That gives the app's theme, which follows
    Windows whatever the page shows. `View.ThemeResources` looks a key up in the Solarized dictionary for the
    theme an element shows instead.
  - **Only the page is told when its theme changes.** The world tab's own `ActualThemeChanged` didn't come
    when I switched the theme with the app running (the view's background stayed light while the rest went
    dark), so the view listens to the page's.
  - **Dialogs** (About, Keyboard shortcuts, Export, saving, errors) are given the page's theme when they open,
    as a dialog doesn't take it by itself.
  - **Menus needed nothing:** with Windows in dark mode and the app set to Light, the menus and submenus open
    light.
- **An unknown or damaged value** reads as System, and a panel value other than "Hidden" as shown, so a newer
  copy's settings can't break an older one.

**Verified:**

- 15 new Application tests pass (275 in all): the preferences' defaults, keeping, reading back, and unknown
  values; the main view model's toggle, theme, change notices, letting go of an old preferences object, and
  Rename showing the panel.
- **On screen, from screenshots,** with the app started on a scratch data folder and the menus driven by UI
  Automation, not the mouse:
  - Light with the panel hidden.
  - Dark with View > Theme open.
  - Light with the menu open, with Windows in dark mode.
  - The About dialog in Light.
  - Switching Light to Dark with the app running: everything changes, the view's background included (after
    the fix above).
  - Hiding the panel from the menu with the app running, which also saved the preference.

## 101. The renderer without Vortice: CsWin32

The renderer called Direct3D through Vortice (section 1). It now calls it through declarations that
[CsWin32](https://github.com/microsoft/CsWin32) generates as the project builds, from the names listed in
`src\Rendering\NativeMethods.txt`. You asked for fewer dependencies and for the trimming warning to go, and
CsWin32 is a source generator: a build-time package (`PrivateAssets="all"`) that ships nothing with the app.

**I tried a C++ renderer first.** A C++ DLL with a C interface and its own C++ tests worked, but you found the
change too messy and I reverted it. It also meant building with Visual Studio's MSBuild instead of `dotnet build`,
and a DLL per platform.

**How it's called:**

- **`allowMarshaling: false`** (`NativeMethods.json`): COM interfaces come out as structs that call through each
  object's function table, with no runtime marshalling, so they're trim-safe. The renderer holds each object as
  a pointer that owns one reference, and releases it itself (`Release`), as C++ does with `ComPtr`; `Dispose`
  releases them all, as before.
- **Internal:** everything CsWin32 generates is internal to Rendering (`"public": false`), so nothing of it leaks
  into the app.
- **Failures:** CsWin32's methods throw on a failed HRESULT, as Vortice's did. `Present` returns its HRESULT, so
  a lost device is still caught and rebuilt.
- **Shaders:** still compiled when the device is created, with Windows' own `D3DCompiler_47.dll`, as Vortice
  did. Moving them to build time would have needed fxc and the Windows SDK to build.
- **Windows only:** CsWin32 marks its APIs as Windows-only, which the platform analyzer (CA1416) then warns about
  in a project targeting plain `net10.0`. The assembly is marked `SupportedOSPlatform("windows10.0")` instead,
  and so is the test project.
- **Interface IDs** are passed from the generated `IID_Guid` fields. CsWin32's generic `QueryInterface<T>` reads
  them with `typeof(T).GUID`, by reflection; it works trimmed, but there's no need to depend on it.

**The public interface hardly changed:** `UpdateFrame` and `RenderToImage` take the background as a
`System.Numerics.Vector4` (red, green, blue, alpha) instead of Vortice's `Color4`. `SwapChain` is the
IDXGISwapChain1 pointer, as a `nint`, which is all the app did with it (`SwapChainPanelNative`). An internal
`SwapChainSize` is there for the tests. The About dialog no longer credits Vortice.

**Tests:** the renderer's tests move from `tests\Application\RenderingTests.cs` to a new project,
`tests\Rendering` (`Rendering.Tests.csproj`), unchanged apart from the colour type and the swap chain's size.
They test the renderer without the app, on each framework Rendering targets (.NET 10 and 8). Rendering's
internals are visible to it instead of to the Application tests.

**Verified:**

- The solution builds with no warnings for x64 and ARM64, the trimmed publish included: SharpGen's IL2104 is
  gone. The installer's folder has no Vortice or SharpGen files.
- **Size, hardly changed:** comparing Release publishes of before and after, the six Vortice and SharpGen DLLs
  (173 KB trimmed) are gone and `Platosphere.Rendering.dll` grew from 32 KB to 73 KB, but
  `Platosphere.Rendering.pdb` grew from 17 KB to 452 KB, because the compiler embeds the 236 files CsWin32
  generates in it. So the app's folder is 0.3 MB larger (91.9 MB), while the x64 installer, compressed, is
  0.1 MB smaller (40.1 MB). The larger PDB doesn't reach users: `pub\App.wxs` leaves every `*.pdb` out of the
  installer, as it has since the installer was made.
- Rendering 42 on each framework, Application 233 (275 less the 42 moved), Core 350 on each framework, Gui 22.
- **On screen,** on the real GPU: Balanced opens with its texture, relief shading and the dark background, as
  before.
- **Not tested:** rebuilding after a lost device, which can't be caused on demand; the code is the same as
  before.

**Building ARM64 with Visual Studio open on x64** failed with NETSDK1047, before this change too. A project has
one `project.assets.json`, the runtime it was restored for followed the platform, and Visual Studio restores it
again for its own platform as soon as it changes. The app and its tests now list both runtimes
(`RuntimeIdentifiers`), so the file holds both whichever platform restored it. With Visual Studio open on x64,
`dotnet build -p:Platform=ARM64` now succeeds straight away.

**Trim warnings are errors.** With SharpGen's IL2104 gone, nothing is left that we accept, so:

- `.editorconfig` raises the trim analyzer's category (`dotnet_analyzer_diagnostic.category-Trimming.severity =
  error`), which covers its IL2xxx diagnostics in every build of the app, Core and Rendering. A throwaway
  `Type.GetType(name)` in Rendering failed the build with IL2057.
- `ILLinkTreatWarningsAsErrors` in Application.csproj does the same for the trimmer itself when the installer
  publishes, which catches what the analyzer can't see, such as a whole assembly that isn't trim-safe.
- CsWinRT1032, the WinRT interop's own trimming warning, is an error too. It appeared once the code moved to
  collection expressions: `MapLayerNames` was `IReadOnlyList<string> = [...]`, a hidden compiler type that the
  interop can't make WinUI's interface tables for at build time, and the list is a combo box's items. It's now
  `(string[])[...]`, which the warning itself suggests.

## 102. The installer didn't build in Release from Visual Studio

Rebuilding in Release from Visual Studio failed in Setup, with WMC1006 and CS0006: no `Platosphere.Core.dll` or
`Platosphere.Rendering.dll` in their `bin\x64\Release\self-contained` folders.

- **Cause:** Setup gives the app's self-contained build output folders of its own (section 92), as global
  properties, which MSBuild passes on to the projects the app references. `dotnet build` then built Core and
  Rendering again into such folders. Visual Studio builds only the solution's own configurations, not references,
  so there the app looked for libraries that nothing had built.
- **Debug had the same fault, hidden:** command-line builds had left libraries in the Debug folders, so Visual
  Studio's Debug installer built, but with those old copies of Core and Rendering instead of the current ones.
- **Fix:** the app's references to Core and Rendering drop those properties (`GlobalPropertiesToRemove` in
  Application.csproj), so both builds of the app use the same `bin\Release` or `bin\Debug` libraries. The
  `self-contained` folders under `src\Core\bin` and `src\Rendering\bin` are no longer written and can be deleted.
- **Verified:** a Release x64 rebuild with Visual Studio's `devenv.com`, which failed the same way before, builds
  everything, and the app it publishes for the installer starts. The Debug installer's build has the current
  libraries. `dotnet build` for ARM64 Debug passes with no warnings. In Release: Core 350 and Rendering 42 on
  each framework, Application 233. The Gui tests weren't run.
- **WMC0601 (section 94) came back** in the everyday x64 Debug build, and this time building again didn't clear it.
  It isn't from this change: the original Application.csproj failed the same way on the same `obj` folder. Every
  page's edited copy was in `obj` except App.xaml's, which the compiler looked for without writing it again.
  Deleting `XamlSaveStateFile.xml`, as section 94 says, fixed it, and the next build passed too. What removes
  App.xaml's copy is still unknown.

## Considerations for your review (third round)

1. **Show as texture uses the vegetation map**, the only colour map. Since
   section 47 it's saved with the world, as the camera is.
2. **Textures keep the map's shape**, and a smaller map isn't scaled up.
3. **The tetrahedron's south pole** still twists a little when textured
   (section 29).
4. **Every generated world keeps each vertex's longitude and latitude**, 8
   bytes per vertex (about 17% more memory than before). That's so the
   texture can be switched on after generating.
5. **What counts as unsaved** (section 30): view settings and the generated
   mesh don't, and changing something back clears it.
6. **The save prompt selects the tab it asks about** and, when the window
   closes, asks tab by tab, stopping at the first Cancel.
7. **New shortcuts:** Ctrl+N, Ctrl+O, Ctrl+S and Ctrl+Shift+S.
8. **The start panel replaces the Start page**, and **+** shows it in a tab
   (section 31). Closing the last tab shows it instead of a separate page.
9. **The recent list holds 10**, and only worlds you open or save, not maps.
10. **The list's file** is `%LOCALAPPDATA%\PlateCarree\recent.txt`, plain
    text.
11. **35-pixel title bar** (VS Code with Command Center). The minimize,
    maximize and close buttons stay Windows' standard 32 pixels tall, at the
    top of the bar: Windows offers 32 or 48, not 35. Their hover highlight
    stops 3 pixels short of the tabs.
12. **The window title is just "Plate Carrée"**, not the active world's name
    as VS Code shows the file's. Adding it is one binding.
13. **Tab colours** (section 32). I only checked them in the dark theme; this
    machine runs dark mode. The light theme has matching values.
14. **The app's icon** is on the exe, the taskbar and the installer's shortcut
    and file types since section 38.

## Skipped (as requested)

Items 16 (split maps) and 18 (Edit and Help menus) now have plans: sections 43
and 44.

## Noticed but not fixed

These came up during the work but weren't on the list:


- **The file dialogs aren't tested by automation**, not even by the UI tests
  (section 22), so Open, Save As and Export through the dialogs deserve a
  manual click-through.
- **Each UI Automation action takes about 2 seconds** on this machine, before
  and after these changes (section 25).
