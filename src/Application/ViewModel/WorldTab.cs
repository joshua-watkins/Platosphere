using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Platosphere.Core.Model;
using Platosphere.Core.Model.Procedural;
using Platosphere.Core.Model.World;
using Geometry = Platosphere.Core.Model.World.Geometry;

namespace Platosphere.ViewModel
{
    public class WorldTab : Tab
    {
        private static int newCount = 0;

        private WorldTab()
        {
            GenerateWorld = new AsyncRelayCommand<Rendering.MeshRenderer>(Generate, _ => CanGenerate, "Couldn't generate the world");
            CancelGenerating = new RelayCommand(CancelGeneration, () => CanCancelGenerating);

            // Generate becomes available once a topography map is loaded.
            TopographyPicker.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(ProjectionPicker.IsComplete))
                {
                    OnPropertyChanged(nameof(IsTopographyLoaded));
                    GenerateWorld.OnCanExecuteChanged();
                }
            };
            VegetationPicker.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(ProjectionPicker.IsComplete))
                {
                    OnPropertyChanged(nameof(IsVegetationLoaded));
                    OnPropertyChanged(nameof(CanShowTexture));
                }
            };
            // Any map can add detail, so automatic resolution follows all three.
            foreach (ProjectionPicker picker in new[] { TopographyPicker, BathymetryPicker, VegetationPicker })
                picker.PropertyChanged += (sender, e) =>
                {
                    if (e.PropertyName == nameof(ProjectionPicker.Map))
                        UpdateAutoResolution();
                    else if (e.PropertyName is nameof(ProjectionPicker.FilePath) or nameof(ProjectionPicker.Projection)
                        or nameof(ProjectionPicker.IsSplit) or nameof(ProjectionPicker.TilePaths))
                    {
                        UpdateIsDirty();
                        RecordStep(e.PropertyName);
                    }
                };
            PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName is not (nameof(IsDirty) or nameof(CanUndo) or nameof(CanRedo)))
                {
                    UpdateIsDirty();
                    RecordStep(e.PropertyName);
                }
            };
            RandomSeed = new RelayCommand(() => Seed = Random.Shared.Next());
            Undo = new RelayCommand(() => Step(undo, redo), () => CanUndo);
            Redo = new RelayCommand(() => Step(redo, undo), () => CanRedo);
        }

        #region Undo

        /// <summary>One step of the history: the settings, and each picker as it was (its decoded maps included).</summary>
        private sealed record UndoState(SavedState Settings, ProjectionPicker.State Topography, ProjectionPicker.State Bathymetry, ProjectionPicker.State Vegetation);

        private UndoState CaptureUndoState()
            => new UndoState(CurrentState(), TopographyPicker.Capture(), BathymetryPicker.Capture(), VegetationPicker.Capture());

        /// <summary>The most steps kept. Each can hold maps that are no longer loaded, so the history isn't endless.</summary>
        public const int MaxUndoSteps = 100;

        /// <summary>
        /// Changes this close together are one step: one action often sets several settings (a preset ellipsoid sets
        /// its axes and heights; a map sets the automatic resolution), each with its own notification.
        /// </summary>
        public static readonly TimeSpan SameActionWindow = TimeSpan.FromMilliseconds(50);

        /// <summary>Changes to the same setting this close together are one step, so a slider drag undoes in one go.</summary>
        public static readonly TimeSpan SameSettingWindow = TimeSpan.FromSeconds(1);

        /// <summary>The clock steps are timed by. Tests set their own.</summary>
        public Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;

        private readonly List<UndoState> undo = new List<UndoState>(), redo = new List<UndoState>();
        /// <summary>The state as of the latest step, which the next change is compared with. Null while setting up.</summary>
        private UndoState current;
        private string lastStepSetting;
        private DateTime lastStepTime;
        private bool isRestoring;

        public bool CanUndo => undo.Count > 0;
        public bool CanRedo => redo.Count > 0;

        /// <summary>Edit > Undo (Ctrl+Z): puts the settings and maps back as they were before the last change.</summary>
        public RelayCommand Undo { get; }

        /// <summary>Edit > Redo (Ctrl+Y): puts back what Undo took away.</summary>
        public RelayCommand Redo { get; }

        /// <summary>
        /// After a notification: if the settings or maps changed, the state before becomes an undo step, unless this
        /// change is part of the same action or drag as the last step. Any redo history is then lost.
        /// </summary>
        private void RecordStep(string setting)
        {
            if (current == null || isRestoring)
                return;
            UndoState now = CaptureUndoState();
            if (now.Settings == current.Settings && SamePickers(now, current))
                return;

            DateTime time = Now();
            bool isSameStep = undo.Count > 0 && (time - lastStepTime < SameActionWindow
                || (setting == lastStepSetting && time - lastStepTime < SameSettingWindow));
            if (!isSameStep)
            {
                undo.Add(current);
                if (undo.Count > MaxUndoSteps)
                    undo.RemoveAt(0);
                lastStepSetting = setting;
            }
            lastStepTime = time;
            current = now;
            redo.Clear();
            OnHistoryChanged();
        }

        /// <summary>
        /// The pickers hold the same maps. Their paths are in the settings, but a map reloaded from the same file (or
        /// one with no file, as in tests) is still a change.
        /// </summary>
        private static bool SamePickers(UndoState a, UndoState b)
        {
            static bool Same(ProjectionPicker.State x, ProjectionPicker.State y)
                => x.SingleMap == y.SingleMap && x.Tiles.SequenceEqual(y.Tiles);
            return Same(a.Topography, b.Topography) && Same(a.Bathymetry, b.Bathymetry) && Same(a.Vegetation, b.Vegetation);
        }

        /// <summary>Undo or redo: the latest state of <paramref name="from"/> is restored, and the present goes on <paramref name="to"/>.</summary>
        private void Step(List<UndoState> from, List<UndoState> to)
        {
            if (from.Count == 0)
                return;
            UndoState target = from[^1];
            from.RemoveAt(from.Count - 1);
            to.Add(current);
            Restore(target);
            current = CaptureUndoState();
            (lastStepSetting, lastStepTime) = (null, DateTime.MinValue); // The next change is a step of its own.
            OnHistoryChanged();
        }

        private void Restore(UndoState state)
        {
            isRestoring = true;
            try
            {
                // Maps first: they can set the automatic resolution, which the settings then put back.
                TopographyPicker.Restore(state.Topography);
                BathymetryPicker.Restore(state.Bathymetry);
                VegetationPicker.Restore(state.Vegetation);
                SavedState s = state.Settings;
                Procedural = s.Procedural;
                Geometry = s.Geometry;
                IsAutoResolution = s.IsAutoResolution;
                Resolution = s.Resolution;
                Tilt = s.Tilt;
                IsTopographyBrightHigh = s.IsTopographyBrightHigh;
                IsBathymetryBrightDeep = s.IsBathymetryBrightDeep;
                // A preset sets its own axes and heights; Custom keeps them, to be set next.
                EllipsoidName = s.Ellipsoid;
                Axes = s.Axes;
                Highest = s.Highest;
                Deepest = s.Deepest;
                Name = s.Name ?? "";
                IsTextured = s.IsTextured;
                IsReliefShaded = s.IsReliefShaded;
                ReliefExaggeration = s.ReliefExaggeration;
                MapLayer = s.MapLayer;
            }
            finally
            {
                isRestoring = false;
            }
            UpdateIsDirty();
        }

        private bool couldUndo, couldRedo;

        /// <summary>Tells the menus when Undo or Redo becomes available or stops being.</summary>
        private void OnHistoryChanged()
        {
            if (CanUndo != couldUndo)
            {
                couldUndo = CanUndo;
                OnPropertyChanged(nameof(CanUndo));
                Undo.OnCanExecuteChanged();
            }
            if (CanRedo != couldRedo)
            {
                couldRedo = CanRedo;
                OnPropertyChanged(nameof(CanRedo));
                Redo.OnCanExecuteChanged();
            }
        }

        #endregion

        /// <summary>Everything a saved world records, to tell whether the tab has changed since it was saved.</summary>
        private sealed record SavedState(string Name, Geometry Geometry, int Resolution, bool IsAutoResolution, float Tilt,
            bool IsTopographyBrightHigh, bool IsBathymetryBrightDeep, string Ellipsoid, Geoid Axes, float Highest, float Deepest,
            MapState Topography, MapState Bathymetry, MapState Vegetation, bool IsTextured, bool IsReliefShaded, float ReliefExaggeration,
            ProceduralSettings Procedural, MapLayer MapLayer);

        /// <summary>What a saved world records of one map. The tiles' paths are joined, so the record compares them by value.</summary>
        private sealed record MapState(string Path, Core.Model.Projection.Projection Projection, bool IsSplit, string Tiles)
        {
            public static MapState Of(ProjectionPicker picker)
                => new MapState(picker.FilePath, picker.Projection, picker.IsSplit, string.Join("\n", picker.TilePaths));
        }

        private SavedState CurrentState() => new SavedState(string.IsNullOrEmpty(Name) ? null : Name, Geometry, Resolution,
            IsAutoResolution, Tilt, IsTopographyBrightHigh, IsBathymetryBrightDeep, EllipsoidName, Axes, Highest, Deepest,
            MapState.Of(TopographyPicker), MapState.Of(BathymetryPicker), MapState.Of(VegetationPicker), IsTextured, IsReliefShaded, ReliefExaggeration,
            Procedural, MapLayer);

        /// <summary>The state when the tab was last saved, opened or created.</summary>
        private SavedState savedState;
        private bool isDirty;

        /// <summary>
        /// True when the settings or maps differ from the file (or, for a world never saved, from how it started).
        /// Changing something back clears it again. The generated mesh isn't saved, so it doesn't count. The camera
        /// is saved, but turning the world to look at it isn't a change worth asking about on its own.
        /// </summary>
        public override bool IsDirty => isDirty;

        private void UpdateIsDirty()
        {
            if (savedState == null)
                return; // Still being set up.
            bool dirty = CurrentState() != savedState;
            if (dirty != isDirty)
            {
                isDirty = dirty;
                OnPropertyChanged(nameof(IsDirty));
            }
        }

        /// <summary>Takes the current state as the saved one.</summary>
        private void MarkSaved()
        {
            savedState = CurrentState();
            current ??= CaptureUndoState(); // The history starts once the tab is set up.
            UpdateIsDirty();
        }

        /// <summary>
        /// With automatic resolution on, sets the resolution that shows the detail of the most detailed map loaded,
        /// without steps that only add memory (see <see cref="World.AutoResolution"/>). With no map loaded, the
        /// resolution is left as it is.
        /// </summary>
        private void UpdateAutoResolution()
        {
            if (!IsAutoResolution || Geometry == Geometry.Unknown)
                return;
            int widest = new[] { TopographyPicker.Map, BathymetryPicker.Map, VegetationPicker.Map }.Max(map => map?.Width ?? 0);
            if (widest > 0)
                Resolution = World.AutoResolution(Geometry, widest);
        }

        /// <summary>
        /// Builds the mesh on a background thread, so the window stays responsive, then hands it to the renderer.
        /// From maps, topography is required; bathymetry defaults to sea level and vegetation to white when not
        /// loaded. A procedural world runs every stage instead, reporting each in <see cref="GenerationStage"/>; its
        /// relief and texture come from the baked maps. <see cref="CancelGenerating"/> stops it: the tab keeps its
        /// settings and goes on showing what it showed before.
        /// </summary>
        private async Task Generate(Rendering.MeshRenderer renderer)
        {
            if (IsClosed)
                return;
            // Snapshot everything the worker reads, so changes made in the UI while it runs can't affect it.
            Geometry geometry = Geometry;
            int resolution = Resolution;
            Map topography = TopographyPicker.Map, bathymetry = BathymetryPicker.Map, vegetation = VegetationPicker.Map;
            bool brightIsHigh = IsTopographyBrightHigh, brightIsDeep = IsBathymetryBrightDeep, textured = IsTextured, shaded = IsReliefShaded;
            MapLayer layer = MapLayer;
            Geoid geoid = Axes;
            float highest = Highest, deepest = Deepest, tilt = Tilt;
            ProceduralSettings procedural = Procedural;
            WorldSetup setup = ToSetup();
            if (procedural == null && topography == null)
                return;

            World world;
            Rendering.Mesh mesh;
            Rendering.Relief relief;
            GeneratedHeights heights;
            Lazy<Texture> texture;
            BakedMaps maps;
            ProceduralWorld made;
            Dictionary<MapLayer, Lazy<Texture>> layers;
            int generation = ++generationCount;
            using CancellationTokenSource cancel = new CancellationTokenSource();
            CancellationToken token = cancel.Token;
            generating?.Cancel(); // The command can't overlap itself, so there's never one; but if there were, it's overtaken.
            generating = cancel;
            OnCanCancelChanged();
            // Reports come back on this (the UI) thread; one from a Generate that's been overtaken or cancelled is ignored.
            IProgress<GenerationProgress> progress = new Progress<GenerationProgress>(step =>
            {
                if (generation == generationCount && !token.IsCancellationRequested)
                    ShowProgress(step.Stage, step.Fraction);
            });
            // The stages take the first part of the bar; relief and the mesh the rest.
            double stagesShare = procedural != null ? 0.85 : 0.5;
            IProgress<GenerationProgress> stages = new ScaledProgress(progress, stagesShare);
            ShowProgress("Building the mesh", 0);
            SetBusy(true);
            try
            {
                (world, heights, texture, maps, made, layers, relief, mesh) = await Task.Run(() =>
                {
                    WorldOptions options = new() { Geometry = geometry, Resolution = resolution, Axes = geoid, Highest = highest, Deepest = deepest, Tilt = tilt };
                    Core.Model.GeneratedWorld generated = procedural != null
                        ? WorldGenerator.FromSeed(procedural, options, stages, token)
                        : WorldGenerator.FromMaps(new WorldMaps(topography, bathymetry, vegetation)
                            { IsTopographyBrightHigh = brightIsHigh, IsBathymetryBrightDeep = brightIsDeep }, options, stages, token);
                    World world = generated.Mesh;
                    ProceduralWorld made = generated.Procedural;
                    BakedMaps maps = made?.Maps;
                    GeneratedHeights heights = generated.Elevation == null ? null
                        : new GeneratedHeights(generated.Elevation, generated.HeightDetail, geoid, highest, deepest);
                    // Each layer is made the first time it's shown: a procedural one baked, the vegetation map shrunk to
                    // what a graphics card holds.
                    Dictionary<MapLayer, Lazy<Texture>> layers = generated.Layers.ToDictionary(l => l,
                        l => new Lazy<Texture>(() => new Texture(generated.Texture(l, Rendering.Mesh.MaxTextureSize).Value)));
                    Lazy<Texture> texture = layers.GetValueOrDefault(MapLayer.Terrain);
                    Lazy<Texture> shown = layers.GetValueOrDefault(layer) ?? texture;
                    if (made == null)
                        layers = null;
                    token.ThrowIfCancellationRequested();
                    if (shaded && heights != null)
                        progress.Report(new GenerationProgress("Shading the relief", stagesShare));
                    Rendering.Relief relief = shaded && heights != null ? heights.ToRelief(token) : null;
                    token.ThrowIfCancellationRequested();
                    progress.Report(new GenerationProgress("Drawing the world", stagesShare + (1 - stagesShare) * (shaded ? 0.6 : 0)));
                    Rendering.Mesh mesh = BuildMesh(world, textured ? shown : null, relief);
                    token.ThrowIfCancellationRequested();
                    return (world, heights, texture, maps, made, layers, relief, mesh);
                }, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return; // Cancelled, which isn't a failure: the tab shows what it did before.
            }
            finally
            {
                SetBusy(false);
                if (generating == cancel)
                {
                    generating = null;
                    OnCanCancelChanged();
                }
            }

            // Back on the UI thread. A Generate started since then has the newer world; one cancelled as it finished
            // is still cancelled.
            if (generation != generationCount || IsClosed || token.IsCancellationRequested)
                return;
            GeneratedWorld = world;
            generatedTexture = texture;
            generatedHeights = heights;
            generatedRelief = relief;
            generatedMaps = maps;
            generatedSetup = setup;
            generatedProcedural = made;
            generatedLayers = layers;
            UpdateLegend();
            meshRenderer = renderer;
            ++meshBuild; // Any redraw still running is of the old world.
            renderer.Mesh = mesh; // Also keeps the camera above the world's highest point.
            // Fully zoomed out, to see the whole world, unless the file opened had a distance of its own.
            renderer.Camera.Radius = pendingViewDistance ?? renderer.Camera.MaxRadius;
            pendingViewDistance = null;
            if (textured != IsTextured || shaded != IsReliefShaded || layer != MapLayer) // Changed while generating.
                await RedrawAsync();
        }

        /// <summary>The heights a world was generated from, to shade its relief: they're only sampled when shown.</summary>
        private sealed class GeneratedHeights(Func<float, float, float> elevation, int widestMap, Geoid geoid, float highest, float deepest)
        {
            /// <summary>The height in km at a longitude and latitude, in degrees: above sea level, or negative below it.</summary>
            public Func<float, float, float> Elevation => elevation;

            /// <summary>How far the heights can reach from sea level, up or down, in km.</summary>
            public float Range => Math.Max(highest, deepest);

            /// <summary>
            /// The heights on a grid as detailed as the most detailed height map (within the texture limit), from the
            /// deepest to the highest a world can be. CPU-bound.
            /// </summary>
            public Rendering.Relief ToRelief(CancellationToken cancellationToken = default)
            {
                (int width, int height) = HeightGrid.SizeFor(widestMap, Rendering.Mesh.MaxTextureSize);
                ushort[] grid = HeightGrid.Sample(elevation, width, height, -deepest, highest, cancellationToken);
                return new Rendering.Relief(grid, width, height, -deepest, highest, new System.Numerics.Vector3(geoid.A, geoid.B, geoid.C));
            }
        }

        private int busyCount;
        /// <summary>Generating and redrawing can overlap; the progress bar shows while either runs.</summary>
        private void SetBusy(bool starting)
        {
            busyCount += starting ? 1 : -1;
            IsGenerating = busyCount > 0;
        }

        /// <summary>
        /// The mesh to draw for a generated world: one colour per vertex, or, given a texture, the map drawn over
        /// it at full detail (shrunk to the largest texture a graphics card is sure to hold). With relief, it's
        /// shaded by the slope of the ground.
        /// </summary>
        private static Rendering.Mesh BuildMesh(World world, Lazy<Texture> texture, Rendering.Relief relief)
        {
            if (texture == null)
                return Rendering.Mesh.FromColors(world.GetVertexBuffer(), world.GetColorBuffer(), world.GetIndexBuffer(), relief);
            (float[] vertices, float[] coordinates, int[] indices) = world.GetTexturedBuffers();
            Texture pixels = texture.Value;
            return Rendering.Mesh.FromCoordinates(vertices, coordinates, indices, pixels.Pixels, pixels.Width, pixels.Height, relief);
        }

        /// <summary>A map as a plate carrée texture: BGRA, top row first.</summary>
        private sealed record Texture(byte[] Pixels, int Width, int Height)
        {
            public Texture((byte[] Pixels, int Width, int Height) texture) : this(texture.Pixels, texture.Width, texture.Height) { }
        }

        /// <summary>Corner colours for the preview, in turn: the first four are the original tetrahedron's.</summary>
        private static readonly float[][] PreviewPalette =
        {
            new[] { 1f, 1f, 1f }, new[] { 1f, 0f, 0f }, new[] { 0f, 1f, 0f }, new[] { 0f, 0f, 1f },
            new[] { 1f, 1f, 0f }, new[] { 0f, 1f, 1f }, new[] { 1f, 0f, 1f },
        };

        /// <summary>
        /// The chosen geometry before subdivision (see <see cref="World.CreatePreview"/>), shown until a world is
        /// generated, its corners coloured in turn so the faces stand apart. Null for an unknown geometry.
        /// </summary>
        public Rendering.Mesh PreviewMesh
        {
            get
            {
                if (Geometry == Geometry.Unknown)
                    return null;
                World preview = World.CreatePreview(Geometry);
                float[] vertices = preview.GetVertexBuffer();
                float[] colors = new float[vertices.Length];
                for (int i = 0; i < colors.Length; i++)
                    colors[i] = PreviewPalette[i / 3 % PreviewPalette.Length][i % 3];
                return Rendering.Mesh.FromColors(vertices, colors, preview.GetIndexBuffer());
            }
        }

        /// <summary>
        /// The renderer the world was last generated into, the vegetation map and heights it used, and the relief
        /// sampled from those heights (null until it's first shown).
        /// </summary>
        private Rendering.MeshRenderer meshRenderer;
        private Lazy<Texture> generatedTexture;
        private GeneratedHeights generatedHeights;
        private Rendering.Relief generatedRelief;
        /// <summary>A procedural world's baked maps (null from maps), and the setup it was generated with.</summary>
        private BakedMaps generatedMaps;
        private WorldSetup generatedSetup;
        /// <summary>A procedural world as generated, and its map's layers as textures, each baked when first shown; null from maps.</summary>
        private ProceduralWorld generatedProcedural;
        private Dictionary<MapLayer, Lazy<Texture>> generatedLayers;
        /// <summary>
        /// Count Generates and mesh builds, so a slow one that finishes after a newer one started doesn't replace
        /// its result.
        /// </summary>
        private int generationCount, meshBuild;

        /// <summary>
        /// Rebuilds the generated world's mesh with or without its texture and relief, without generating it again.
        /// The world is drawn from the maps it was generated from, so a map chosen since then waits for Generate.
        /// </summary>
        private async Task RedrawAsync()
        {
            World world = GeneratedWorld;
            Rendering.MeshRenderer renderer = meshRenderer;
            if (world == null || renderer == null)
                return;
            Lazy<Texture> texture = !IsTextured ? null : generatedLayers?.GetValueOrDefault(MapLayer) ?? generatedTexture;
            bool shaded = IsReliefShaded;
            Rendering.Relief relief = generatedRelief;
            GeneratedHeights heights = generatedHeights;
            int build = ++meshBuild;
            if (!IsGenerating) // A Generate under way says what it's doing.
                ShowProgress(texture != null && texture == generatedLayers?.GetValueOrDefault(MapLayer) && !texture.IsValueCreated
                    ? $"Drawing the {MapLayerNames[(int)MapLayer].ToLowerInvariant()} map" : "Redrawing", null);
            SetBusy(true);
            try
            {
                Rendering.Mesh mesh;
                (relief, mesh) = await Task.Run(() =>
                {
                    Rendering.Relief shown = shaded ? relief ?? heights?.ToRelief() : null;
                    return (shown ?? relief, BuildMesh(world, texture, shown));
                });
                if (world == GeneratedWorld && !IsClosed)
                    generatedRelief = relief; // Sampled once, even if a newer redraw doesn't show it.
                if (build == meshBuild && world == GeneratedWorld && !IsClosed)
                    renderer.Mesh = mesh;
            }
            finally
            {
                SetBusy(false);
            }
        }

        private bool isTextured;
        /// <summary>
        /// True to draw the vegetation map over the world as a texture, at the map's own detail, instead of one colour
        /// per vertex. Changing it redraws a generated world straight away.
        /// </summary>
        public bool IsTextured
        {
            get => isTextured;
            set
            {
                if (value != isTextured)
                {
                    isTextured = value;
                    OnPropertyChanged(nameof(IsTextured));
                    OnPropertyChanged(nameof(CanChooseMapLayer));
                    UpdateLegend();
                    Redrawing = RedrawReportingErrorsAsync();
                }
            }
        }

        private bool isReliefShaded = true;
        /// <summary>
        /// True to shade the generated world by the slope of its ground, from the topography and bathymetry maps at
        /// their own detail, so the relief shows between the vertices. Changing it redraws a generated world straight
        /// away.
        /// </summary>
        public bool IsReliefShaded
        {
            get => isReliefShaded;
            set
            {
                if (value != isReliefShaded)
                {
                    isReliefShaded = value;
                    OnPropertyChanged(nameof(IsReliefShaded));
                    Redrawing = RedrawReportingErrorsAsync();
                }
            }
        }

        /// <summary>The range of <see cref="ReliefExaggeration"/>.</summary>
        public const float MinReliefExaggeration = WorldSetup.MinReliefExaggeration, MaxReliefExaggeration = WorldSetup.MaxReliefExaggeration;

        private float reliefExaggeration = 10;
        /// <summary>
        /// How many times steeper than real the relief is shaded: at true scale, slopes over the tens of kilometres
        /// a map pixel spans are too gentle to see on a whole world. Only the shading; the mesh keeps its true
        /// heights.
        /// </summary>
        public float ReliefExaggeration
        {
            get => reliefExaggeration;
            set
            {
                value = Math.Clamp(value, MinReliefExaggeration, MaxReliefExaggeration);
                if (value != reliefExaggeration)
                {
                    reliefExaggeration = value;
                    OnPropertyChanged(nameof(ReliefExaggeration));
                }
            }
        }
        public float MinimumReliefExaggeration => MinReliefExaggeration;
        public float MaximumReliefExaggeration => MaxReliefExaggeration;

        /// <summary>
        /// The redraw the last change of <see cref="IsTextured"/> or <see cref="IsReliefShaded"/> started, to wait
        /// for; it never throws.
        /// </summary>
        public Task Redrawing { get; private set; } = Task.CompletedTask;

        private async Task RedrawReportingErrorsAsync()
        {
            try
            {
                await RedrawAsync();
            }
            catch (Exception e) // Such as running out of memory for a large texture.
            {
                await App.ShowErrorAsync("Couldn't redraw the world", e);
            }
        }

        /// <summary>
        /// A new world: from maps, or, given <paramref name="procedural"/> settings, made from scratch. A procedural
        /// world can't be on the latitude-longitude grid, so it's put on the default solid instead.
        /// </summary>
        public WorldTab(Geometry geometry, ProceduralSettings procedural = null) : this()
        {
            defaultTitle = "World" + ++newCount;
            Title = defaultTitle;
            this.procedural = procedural == null ? null : WithEveryStage(procedural);
            BaseGeometries = Bases.Names(includeGrid: !IsProcedural);
            ExportSettings = new ExportSettings(includeMaps: IsProcedural);
            if (IsProcedural)
            {
                if (geometry == Geometry.Projection)
                    geometry = Bases.Default;
                Tilt = EarthTilt; // Its climate needs seasons; a world from maps is shown upright.
                IsTextured = true; // The baked maps are more detailed than the vertices.
                Resolution = ProceduralResolution;
            }
            Geometry = geometry;
            MarkSaved(); // A new world has nothing to lose until it's changed.
        }

        /// <summary>The tilt a new procedural world starts with: Earth's, in degrees.</summary>
        public const float EarthTilt = 23.44f;

        /// <summary>
        /// The resolution a new procedural world starts at: below it, coastlines show the mesh's triangles as steps.
        /// On the octahedron its stages take about 1.5 s.
        /// </summary>
        public const int ProceduralResolution = 8;

        #region Procedural

        private ProceduralSettings procedural;
        /// <summary>
        /// The settings a procedural world is made from, or null for a world from maps. Which kind a tab is is fixed
        /// when it's made; settings that aren't valid, or that would change the kind, are ignored.
        /// </summary>
        public ProceduralSettings Procedural
        {
            get => procedural;
            set
            {
                if (procedural == null || value == null || value.Validate() != null)
                    return;
                value = WithEveryStage(value);
                if (value == procedural)
                    return;
                procedural = value;
                OnPropertyChanged(nameof(Procedural));
                foreach (string name in new[] { nameof(Seed), nameof(LandSharePercent), nameof(PlateCount), nameof(Roughness), nameof(ErosionPasses) })
                    OnPropertyChanged(name);
            }
        }

        /// <summary>The app always runs every stage, whatever a file saved by an older version says.</summary>
        private static ProceduralSettings WithEveryStage(ProceduralSettings settings)
            => settings with { Noise = true, Plates = true, Climate = true, Erosion = true, Bake = true };

        /// <summary>True for a world made from scratch; false for one from maps.</summary>
        public bool IsProcedural => procedural != null;
        public bool IsFromMaps => procedural == null;

        private void ChangeProcedural(Func<ProceduralSettings, ProceduralSettings> change)
        {
            if (procedural != null)
                Procedural = change(procedural);
        }

        /// <summary>The seed every random choice follows: the same settings always make the same world.</summary>
        public int Seed
        {
            get => procedural?.Seed ?? 0;
            set => ChangeProcedural(p => p with { Seed = value });
        }

        /// <summary>Procedural: a new seed, chosen at random.</summary>
        public RelayCommand RandomSeed { get; }

        /// <summary>The share of the surface above sea level, in percent, from 5 to 95. An empty box (NaN) changes nothing.</summary>
        public double LandSharePercent
        {
            get => Math.Round((procedural?.LandShare ?? 0) * 100.0, 1);
            set
            {
                if (!double.IsNaN(value))
                    ChangeProcedural(p => p with { LandShare = (float)Math.Clamp(value / 100, ProceduralSettings.MinLandShare, ProceduralSettings.MaxLandShare) });
            }
        }
        public double MinLandSharePercent => ProceduralSettings.MinLandShare * 100.0;
        public double MaxLandSharePercent => ProceduralSettings.MaxLandShare * 100.0;

        /// <summary>How many tectonic plates stage b splits the surface into.</summary>
        public int PlateCount
        {
            get => procedural?.PlateCount ?? 0;
            set => ChangeProcedural(p => p with { PlateCount = Math.Clamp(value, ProceduralSettings.MinPlates, ProceduralSettings.MaxPlates) });
        }
        public int MinPlates => ProceduralSettings.MinPlates;
        public int MaxPlates => ProceduralSettings.MaxPlates;

        /// <summary>How rugged stage a's noise is, from 0 (smooth) to 1 (rough).</summary>
        public double Roughness
        {
            get => Math.Round(procedural?.Roughness ?? 0, 2);
            set
            {
                if (!double.IsNaN(value))
                    ChangeProcedural(p => p with { Roughness = (float)Math.Clamp(value, 0, 1) });
            }
        }

        /// <summary>How many times stage d's erosion runs over the whole world.</summary>
        public int ErosionPasses
        {
            get => procedural?.ErosionPasses ?? 0;
            set => ChangeProcedural(p => p with { ErosionPasses = Math.Clamp(value, 0, ProceduralSettings.MaxErosionPasses) });
        }
        public int MaxErosionPasses => ProceduralSettings.MaxErosionPasses;

        /// <summary>A texture needs a vegetation map, or a procedural world's baked maps, which it always has.</summary>
        public bool CanShowTexture => IsProcedural || IsVegetationLoaded;

        /// <summary>Relief shading needs the heights between the vertices, from the maps or from a procedural world's baked maps.</summary>
        public bool CanShadeRelief => true;

        /// <summary>The layers a procedural world's map can show, in <see cref="Core.Model.Procedural.MapLayer"/>'s order, as the list names them.</summary>
        public IReadOnlyList<string> MapLayerNames { get; } = new[] { "Terrain", "Biomes", "Temperature", "Rainfall", "Ocean currents", "Clouds" };

        private MapLayer mapLayer;
        /// <summary>
        /// Which layer of a procedural world's baked map is drawn as its texture. Each is baked the first time it's
        /// shown; without stage c, only the terrain and biomes differ. Changing it redraws straight away.
        /// </summary>
        public MapLayer MapLayer
        {
            get => mapLayer;
            set
            {
                if (value != mapLayer && Enum.IsDefined(value))
                {
                    mapLayer = value;
                    OnPropertyChanged(nameof(MapLayer));
                    OnPropertyChanged(nameof(MapLayerIndex));
                    UpdateLegend();
                    Redrawing = RedrawReportingErrorsAsync();
                }
            }
        }

        /// <summary><see cref="MapLayer"/> as a position in <see cref="MapLayerNames"/>, for the list.</summary>
        public int MapLayerIndex
        {
            get => (int)MapLayer;
            set
            {
                if (value >= 0)
                    MapLayer = (MapLayer)value;
            }
        }

        /// <summary>The map's layer can be chosen for a procedural world that's baked, while it's shown as a texture.</summary>
        public bool CanChooseMapLayer => IsProcedural && IsTextured;

        /// <summary>
        /// What the colours of the generated procedural world stand for: the layer shown, or the terrain's biomes when
        /// it's drawn a colour per vertex. Empty from maps, and until a procedural world is generated.
        /// </summary>
        public System.Collections.ObjectModel.ObservableCollection<LegendItem> Legend { get; } = new System.Collections.ObjectModel.ObservableCollection<LegendItem>();

        public bool HasLegend => Legend.Count > 0;

        private void UpdateLegend()
        {
            Legend.Clear();
            if (generatedProcedural != null)
            {
                MapLayer shown = IsTextured && generatedProcedural.Maps != null && generatedProcedural.Layers.Contains(MapLayer) ? MapLayer : MapLayer.Terrain;
                foreach (LegendEntry entry in generatedProcedural.Legend(shown))
                    Legend.Add(new LegendItem(entry.Label, Windows.UI.Color.FromArgb(255, entry.Red, entry.Green, entry.Blue)));
            }
            OnPropertyChanged(nameof(HasLegend));
        }

        #endregion

        /// <summary>The range of the Resolution slider: every level World accepts.</summary>
        public int MinResolution => World.MinResolution;
        public int MaxResolution => World.MaxResolution;

        /// <summary>
        /// Why the chosen resolution may be a problem, or null if it's in the expected range. Levels outside it are
        /// allowed; this is only shown as a warning.
        /// </summary>
        public string ResolutionWarning
        {
            get
            {
                if (Geometry == Geometry.Unknown)
                    return null;
                if (World.GetResolutionError(Geometry, Resolution) is string error)
                    return error + " Lower the resolution to generate.";

                long triangles = World.MeshSize(Geometry, Resolution).Triangles;
                string size = string.Format(CultureInfo.CurrentCulture, "{0:N0} triangles", triangles);
                if (Resolution < World.MinExpectedResolution)
                    return string.Create(CultureInfo.CurrentCulture, $"Below the usual {World.MinExpectedResolution}–{World.MaxExpectedResolution}: the world will look coarse ({size}).");
                if (Resolution > World.MaxExpectedResolution)
                    return string.Create(CultureInfo.CurrentCulture, $"Above the usual {World.MinExpectedResolution}–{World.MaxExpectedResolution}: {size}, which may be slow to generate and need a lot of memory.");
                return null;
            }
        }
        public bool HasResolutionWarning => ResolutionWarning != null;

        private void OnResolutionWarningChanged()
        {
            OnPropertyChanged(nameof(ResolutionWarning));
            OnPropertyChanged(nameof(HasResolutionWarning));
            GenerateWorld?.OnCanExecuteChanged();
        }

        /// <summary>Generate needs a topography map and a mesh size that can actually be built.</summary>
        private bool CanGenerate => (IsProcedural || IsTopographyLoaded) && World.GetResolutionError(Geometry, Resolution) == null;

        /// <summary>The file this tab was opened from or last saved to, or null if it has never been saved.</summary>
        public string SaveFilePath { get; private set; }

        private string name;
        /// <summary>The world's name, shown as the tab title when set.</summary>
        public string Name
        {
            get => name;
            set
            {
                if (value != name)
                {
                    name = value;
                    OnPropertyChanged(nameof(Name));
                    UpdateTitle();
                }
            }
        }

        private readonly string defaultTitle;

        /// <summary>The title is the world's name if it has one, else the file name, else "World n".</summary>
        private void UpdateTitle()
        {
            Title = !string.IsNullOrWhiteSpace(Name) ? Name
                : SaveFilePath != null ? Path.GetFileNameWithoutExtension(SaveFilePath)
                : defaultTitle;
        }
        private Geometry geometry;
        public Geometry Geometry
        {
            get => geometry;
            set
            {
                if (value != geometry)
                {
                    geometry = value;
                    OnPropertyChanged(nameof(Geometry));
                    OnPropertyChanged(nameof(GeometryName));
                    OnPropertyChanged(nameof(PreviewMesh));
                    OnResolutionWarningChanged();
                    UpdateAutoResolution(); // The same level is a different size on another solid.
                }
            }
        }
        /// <summary>
        /// The Base list: the solids, then, for a world from maps, the latitude-longitude grid. A new world starts on
        /// the octahedron.
        /// </summary>
        public List<string> BaseGeometries { get; }

        /// <summary>The base by its shown name, for the Base list. A name that isn't one of <see cref="BaseGeometries"/> is ignored.</summary>
        public string GeometryName
        {
            get => Bases.DisplayName(Geometry);
            set
            {
                if (Bases.Find(value, includeGrid: IsFromMaps) is Geometry chosen)
                    Geometry = chosen;
            }
        }

        /// <summary>
        /// Opens a saved setup in a new tab and loads its maps. A map that can't be loaded doesn't stop the tab
        /// opening; it's listed in the returned problems instead, so the user can pick a replacement.
        /// </summary>
        public static async Task<(WorldTab Tab, List<string> Problems)> OpenAsync(string path)
        {
            // A package's maps are extracted to a folder of their own, so they load like any other map file.
            string extractTo = IsPackage(path) ? App.PackageWorkspace.CreateFolder() : null;
            WorldSetup setup = await Task.Run(() =>
            {
                using FileStream stream = File.OpenRead(path);
                return extractTo != null
                    ? WorldPackage.Load(stream, extractTo)
                    : WorldSetup.Load(stream, Path.GetDirectoryName(path));
            });

            WorldTab tab = new WorldTab(setup.Geometry, setup.Procedural)
            {
                packageFolder = extractTo,
                SaveFilePath = path,
                Name = setup.Name,
                Resolution = setup.Resolution, // Already within World's valid range; unusual levels show a warning.
                IsAutoResolution = setup.IsAutoResolution,
                Tilt = setup.Tilt,
                EllipsoidName = setup.Ellipsoid, // A preset sets its axes and heights; the file's own follow.
                Axes = setup.Axes,
                Highest = setup.Highest,
                Deepest = setup.Deepest,
                IsTopographyBrightHigh = setup.IsTopographyBrightHigh,
                IsBathymetryBrightDeep = setup.IsBathymetryBrightDeep,
                IsTextured = setup.IsTextured,
                IsReliefShaded = setup.IsReliefShaded,
                ReliefExaggeration = setup.ReliefExaggeration,
                MapLayer = setup.MapLayer,
                pendingView = (setup.ViewLatitude, setup.ViewLongitude),
                pendingViewDistance = setup.ViewDistance,
            };
            tab.UpdateTitle();
            // Before the maps load, so they're read in their own projections.
            tab.TopographyPicker.Projection = Core.Model.Projection.Projections.Find(setup.TopographyProjection);
            tab.BathymetryPicker.Projection = Core.Model.Projection.Projections.Find(setup.BathymetryProjection);
            tab.VegetationPicker.Projection = Core.Model.Projection.Projections.Find(setup.VegetationProjection);
            tab.TopographyPicker.IsSplit = setup.IsTopographySplit;
            tab.BathymetryPicker.IsSplit = setup.IsBathymetrySplit;
            tab.VegetationPicker.IsSplit = setup.IsVegetationSplit;

            List<string> problems = new List<string>();
            async Task LoadMap(ProjectionPicker picker, string mapPath, string kind)
            {
                if (mapPath == null)
                    return;
                try
                {
                    await picker.LoadFromPathAsync(mapPath);
                }
                catch (Exception e)
                {
                    problems.Add($"The {kind} map \"{mapPath}\" couldn't be loaded: {e.Message}");
                }
            }
            await LoadMap(tab.TopographyPicker, setup.TopographyPath, "topography");
            await LoadMap(tab.BathymetryPicker, setup.BathymetryPath, "bathymetry");
            await LoadMap(tab.VegetationPicker, setup.VegetationPath, "vegetation");
            // Each tile as saved: tiles chosen by hand stay as they were, rather than being found by name again.
            foreach ((ProjectionPicker picker, string[] tiles, string kind) in new[]
                { (tab.TopographyPicker, setup.TopographyTiles, "topography"), (tab.BathymetryPicker, setup.BathymetryTiles, "bathymetry"), (tab.VegetationPicker, setup.VegetationTiles, "vegetation") })
                for (int i = 0; i < MapTiles.Names.Count; i++)
                {
                    if (tiles[i] == null)
                        continue;
                    try
                    {
                        await picker.LoadTileFromPathAsync(MapTiles.Names[i], tiles[i]);
                    }
                    catch (Exception e)
                    {
                        problems.Add($"The {kind} map's tile {MapTiles.Names[i]} \"{tiles[i]}\" couldn't be loaded: {e.Message}");
                    }
                }
            // As opened. A map that couldn't be loaded counts as missing from then on, so it isn't a change.
            tab.MarkSaved();
            // Shown as it was saved: generated as soon as a view gives it a renderer, unless its topography is missing.
            tab.generatesWhenShown = tab.CanGenerate;
            return (tab, problems);
        }

        /// <summary>
        /// World > Duplicate: a new tab with this one's settings, maps and view, never saved, named "… copy". It's
        /// generated as soon as it's shown if this one has been, so it looks the same. Its maps are the same decoded
        /// maps, so nothing is read again; a packaged world's extracted maps are kept until both tabs have closed.
        /// Like a new world, it has nothing to lose until it's changed: this tab still has it all.
        /// </summary>
        public WorldTab Duplicate()
        {
            WorldTab copy = new WorldTab(Geometry, Procedural);
            copy.packageFolder = App.PackageWorkspace.Share(packageFolder);
            copy.Restore(CaptureUndoState());
            copy.Name = Title + " copy";
            copy.pendingView = Camera != null ? (Camera.Latitude, Camera.Longitude) : pendingView;
            copy.pendingViewDistance = GeneratedWorld != null ? Camera?.Radius : pendingViewDistance;
            copy.ExportSettings.Format = ExportSettings.Format;
            // The history and the unsaved state start here, not from the blank world it was made as.
            (copy.savedState, copy.current) = (null, null);
            copy.undo.Clear();
            copy.redo.Clear();
            copy.OnHistoryChanged();
            copy.MarkSaved();
            copy.generatesWhenShown = GeneratedWorld != null && copy.CanGenerate;
            return copy;
        }

        /// <summary>
        /// Raised by <see cref="RequestRename"/>: the view puts the cursor in the Name box, with the name selected, so
        /// typing replaces it.
        /// </summary>
        public event EventHandler RenameRequested;

        /// <summary>World > Rename (F2): the world's name is what the tab shows. Its file keeps its name; that's Save as.</summary>
        public void RequestRename() => RenameRequested?.Invoke(this, EventArgs.Empty);

        /// <summary>True for an opened world until it's first given a <see cref="Renderer"/>, which starts generating it.</summary>
        private bool generatesWhenShown;

        /// <summary>
        /// The Generate an opened world started when it was first given a <see cref="Renderer"/>, to wait for; it
        /// never throws. Already complete for any other tab.
        /// </summary>
        public Task GeneratingOnOpen { get; private set; } = Task.CompletedTask;

        /// <summary>Where this tab's package was extracted, if it was opened from one; null otherwise.</summary>
        private string packageFolder;

        /// <summary>
        /// Lets go of the generated world (often the largest thing in memory) and deletes the maps extracted from
        /// this tab's package, if any. Maps saved beside an .pxw were copied out first, so nothing still needs them.
        /// </summary>
        protected override void OnClosed()
        {
            generating?.Cancel(); // Nothing would use it.
            generatesWhenShown = false;
            GeneratedWorld = null;
            generatedTexture = null;
            generatedHeights = null;
            generatedRelief = null;
            generatedMaps = null;
            generatedSetup = null;
            generatedProcedural = null;
            generatedLayers = null;
            meshRenderer = null;
            App.PackageWorkspace.Release(packageFolder);
            packageFolder = null;
        }

        /// <summary>
        /// The generated world as a square picture <paramref name="size"/> pixels wide, drawn off-screen on a
        /// transparent background: 32-bit BGRA, top row first. It's seen fully zoomed out from above 0° 0°, whatever
        /// the view shows, so every world's picture is framed alike; its tilt, relief and texture are as shown. Null
        /// until a world has been generated, or if it can't be drawn; a picture is never worth an error.
        /// </summary>
        public byte[] CapturePreview(int size)
        {
            if (GeneratedWorld == null || meshRenderer == null || IsClosed)
                return null;
            try
            {
                Rendering.OrbitalCamera view = meshRenderer.Camera, picture = new Rendering.OrbitalCamera();
                picture.SetRadiusRange(view.MinRadius, view.MaxRadius);
                picture.Radius = view.MaxRadius; // Latitude and longitude start at 0.
                return meshRenderer.RenderToImage(size, size, new Vortice.Mathematics.Color4(0, 0, 0, 0), picture);
            }
            catch (Exception e)
            {
                System.Diagnostics.Debug.WriteLine($"No preview of {Title}: {e}");
                return null;
            }
        }

        /// <summary>
        /// The colour behind the world in the view, set by the view from the theme, so a picture of the view looks as
        /// the view does. Opaque black until then.
        /// </summary>
        public Vortice.Mathematics.Color4 ViewBackground { get; set; } = new Vortice.Mathematics.Color4(0, 0, 0, 1);

        /// <summary>
        /// Edit > Copy view: the view as it's shown, at its size on screen in physical pixels, with its background:
        /// 32-bit BGRA, top row first. Whatever the view shows: the solid before a world is generated, or the world.
        /// Null with no view, or one of no size.
        /// </summary>
        public (byte[] Pixels, int Width, int Height)? CaptureView()
        {
            if (Renderer is not Rendering.MeshRenderer view || IsClosed || view.PixelWidth < 1 || view.PixelHeight < 1)
                return null;
            return (view.RenderToImage(view.PixelWidth, view.PixelHeight, ViewBackground), view.PixelWidth, view.PixelHeight);
        }

        /// <summary>The setup this tab would save.</summary>
        public WorldSetup ToSetup() => new WorldSetup()
        {
            Name = Name ?? "",
            Geometry = Geometry,
            Resolution = Resolution,
            IsAutoResolution = IsAutoResolution,
            Tilt = Tilt,
            Ellipsoid = EllipsoidName,
            Axes = Axes,
            Highest = Highest,
            Deepest = Deepest,
            IsTopographyBrightHigh = IsTopographyBrightHigh,
            IsBathymetryBrightDeep = IsBathymetryBrightDeep,
            TopographyPath = TopographyPicker.FilePath,
            BathymetryPath = BathymetryPicker.FilePath,
            VegetationPath = VegetationPicker.FilePath,
            TopographyProjection = TopographyPicker.Projection.Name,
            BathymetryProjection = BathymetryPicker.Projection.Name,
            VegetationProjection = VegetationPicker.Projection.Name,
            IsTopographySplit = TopographyPicker.IsSplit,
            IsBathymetrySplit = BathymetryPicker.IsSplit,
            IsVegetationSplit = VegetationPicker.IsSplit,
            TopographyTiles = TopographyPicker.TilePaths.ToArray(),
            BathymetryTiles = BathymetryPicker.TilePaths.ToArray(),
            VegetationTiles = VegetationPicker.TilePaths.ToArray(),
            IsTextured = IsTextured,
            IsReliefShaded = IsReliefShaded,
            ReliefExaggeration = ReliefExaggeration,
            MapLayer = MapLayer,
            Procedural = Procedural,
            ViewLatitude = Camera?.Latitude ?? pendingView?.Latitude ?? 0,
            ViewLongitude = Camera?.Longitude ?? pendingView?.Longitude ?? 0,
            // A distance from before the world was generated is the preview's, not this world's.
            ViewDistance = GeneratedWorld != null ? Camera?.Radius : pendingViewDistance,
        };

        private Rendering.OrbitalCamera camera;
        /// <summary>
        /// The view's camera, set by the view that shows this tab, so the camera can be saved with the world and a
        /// saved one restored. Null until then.
        /// </summary>
        public Rendering.OrbitalCamera Camera
        {
            get => camera;
            set
            {
                camera = value;
                if (camera != null && pendingView is (float latitude, float longitude))
                {
                    camera.Latitude = latitude;
                    camera.Longitude = longitude;
                    pendingView = null;
                }
            }
        }

        /// <summary>
        /// The view's renderer, set by the view that shows this tab, so the menus can generate and zoom without the
        /// view. Null until then. An opened world starts generating when it's first given one, so it's shown as
        /// it was saved (see <see cref="GeneratingOnOpen"/>).
        /// </summary>
        public Rendering.MeshRenderer Renderer
        {
            get => renderer;
            set
            {
                renderer = value;
                if (value != null && generatesWhenShown && !IsClosed)
                {
                    generatesWhenShown = false;
                    if (GenerateWorld.CanExecute(value))
                        GeneratingOnOpen = GenerateWorld.ExecuteAsync(value);
                }
            }
        }
        private Rendering.MeshRenderer renderer;

        /// <summary>View > Reset view: looking at 0° 0°, fully zoomed out.</summary>
        public void ResetView()
        {
            LookAt(0, 0);
            if (Camera != null)
                Camera.Radius = Camera.MaxRadius;
        }

        /// <summary>Turns the camera to look straight down at a point, at the same distance.</summary>
        public void LookAt(float latitude, float longitude)
        {
            if (Camera == null)
                return;
            Camera.Latitude = latitude;
            Camera.Longitude = longitude;
        }

        /// <summary>View > Zoom in and out: as many mouse wheel notches; positive is closer.</summary>
        public void Zoom(double steps) => Renderer?.Zoom(steps);

        /// <summary>
        /// Where the opened file's camera looked, until there's a camera to give it to; and its distance, until the
        /// world is generated (a distance only means something for a generated world).
        /// </summary>
        private (float Latitude, float Longitude)? pendingView;
        private float? pendingViewDistance;

        /// <summary>True for a packaged world (.ppw); anything else is treated as a setup file (.pxw).</summary>
        public static bool IsPackage(string path)
            => string.Equals(Path.GetExtension(path), WorldPackage.FileExtension, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Saves the setup (not the generated mesh) and makes <paramref name="path"/> this tab's file. A .ppw path
        /// saves a package with copies of the maps; anything else saves an .pxw that refers to them.
        /// </summary>
        public async Task SaveAsync(string path)
        {
            if (IsPackage(path))
            {
                WorldSetup setup = ToSetup();
                await WriteFileAsync(path, stream => WorldPackage.Save(stream, setup));
            }
            else
            {
                await CopyPackagedMapsBesideAsync(path);
                WorldSetup setup = ToSetup();
                await WriteFileAsync(path, stream => setup.Save(stream, Path.GetDirectoryName(path)));
            }
            SaveFilePath = path;
            UpdateTitle();
            MarkSaved();
        }

        /// <summary>
        /// Maps opened from a package live in a temporary folder that's deleted when the app closes, so an .pxw can't
        /// refer to them there. Copies them beside the .pxw first ("World topography.png" and so on, never
        /// overwriting an existing file), and uses the copies from then on.
        /// </summary>
        private async Task CopyPackagedMapsBesideAsync(string setupPath)
        {
            string directory = Path.GetDirectoryName(setupPath), name = Path.GetFileNameWithoutExtension(setupPath);
            foreach ((ProjectionPicker picker, string kind) in new[] { (TopographyPicker, "topography"), (BathymetryPicker, "bathymetry"), (VegetationPicker, "vegetation") })
            {
                string source = picker.FilePath;
                if (App.PackageWorkspace.Contains(source))
                    picker.Relocate(await Task.Run(() => State.PackageWorkspace.CopyBeside(source, directory, name + " " + kind)));
                for (int i = 0; i < MapTiles.Names.Count; i++)
                {
                    string tile = MapTiles.Names[i], tileSource = picker.TilePaths[i];
                    if (App.PackageWorkspace.Contains(tileSource))
                        picker.RelocateTile(tile, await Task.Run(() => State.PackageWorkspace.CopyBeside(tileSource, directory, name + " " + kind + " " + tile)));
                }
            }
        }

        /// <summary>Writes the generated world as a Wavefront OBJ file.</summary>
        public Task ExportObjAsync(string path)
        {
            World world = GeneratedWorld ?? throw new InvalidOperationException("Generate the world before exporting it.");
            return WriteFileAsync(path, world.ExportObj);
        }

        /// <summary>What File > Export... last wrote from this tab, and its options.</summary>
        public ExportSettings ExportSettings { get; }

        /// <summary>
        /// Writes the generated world in a format of <see cref="ExportSettings"/>. Some formats write files beside
        /// <paramref name="path"/> as well: a .gltf its .bin and texture, a heightmap a note of its scale. Returns every
        /// file written.
        /// </summary>
        public async Task<List<string>> ExportAsync(ExportSettings settings, string path)
        {
            ArgumentNullException.ThrowIfNull(settings);
            World world = GeneratedWorld ?? throw new InvalidOperationException("Generate the world before exporting it.");
            string name = string.IsNullOrWhiteSpace(Name) ? Title : Name;
            string Beside(string extension) => Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + extension);
            List<string> written = new List<string> { path };
            switch (settings.Format)
            {
                case ExportFormat.Obj:
                    await ExportObjAsync(path);
                    break;

                case ExportFormat.Glb:
                case ExportFormat.Gltf:
                    Core.Model.Export.Gltf gltf = await Task.Run(() => ToGltf(world, name, generatedTexture));
                    if (settings.Format == ExportFormat.Glb)
                        await WriteFileAsync(path, gltf.WriteGlb);
                    else
                    {
                        string bin = Beside(".bin"), image = Beside(".png");
                        // The data and texture first, so the .gltf that refers to them is written last.
                        await WriteFileAsync(bin, gltf.WriteGltfBinary);
                        written.Add(bin);
                        if (gltf.WritesImage)
                        {
                            await WriteFileAsync(image, stream => stream.Write(gltf.TexturePng));
                            written.Add(image);
                        }
                        await WriteFileAsync(path, stream => gltf.WriteGltfJson(stream, Path.GetFileName(bin), Path.GetFileName(image)));
                    }
                    break;

                case ExportFormat.Svg:
                    Core.Model.Export.SvgMapOptions options = settings.SvgOptions;
                    (float[] directions, float[] elevations, int[] indices) = (world.GetDirections(), world.GetElevations(), world.GetIndexBuffer());
                    await WriteFileAsync(path, stream => Core.Model.Export.SvgMap.Write(stream, name, options, directions, elevations, indices));
                    break;

                case ExportFormat.UnrealPng:
                case ExportFormat.UnrealRaw:
                    GeneratedHeights heights = generatedHeights
                        ?? throw new InvalidOperationException("A heightmap needs the heights between the vertices, from the maps or a procedural world's baked maps. Generate the world again.");
                    (int width, int height) = settings.Size;
                    float range = heights.Range;
                    ushort[] values = await Task.Run(() => Core.Model.Export.UnrealHeightmap.Sample(heights.Elevation, width, height, range));
                    if (settings.Format == ExportFormat.UnrealPng)
                        await WriteFileAsync(path, stream => Core.Model.Export.UnrealHeightmap.WritePng(stream, values, width, height));
                    else
                        await WriteFileAsync(path, stream => Core.Model.Export.UnrealHeightmap.WriteRaw(stream, values));
                    string notes = Beside(".txt");
                    string text = Core.Model.Export.UnrealHeightmap.Notes(name, width, height, range, world.Geoid.A);
                    await WriteFileAsync(notes, stream => stream.Write(System.Text.Encoding.UTF8.GetBytes(text)));
                    written.Add(notes);
                    break;

                case ExportFormat.Image:
                    // Drawn by the view's renderer, on this (the UI) thread as the view draws; only the PNG is
                    // written in the background.
                    Rendering.MeshRenderer view = Renderer ?? meshRenderer
                        ?? throw new InvalidOperationException("The world is drawn by its view; show its tab, then export again.");
                    (int imageWidth, int imageHeight) = settings.ImageSize;
                    bool transparent = settings.IsTransparent;
                    byte[] pixels = view.RenderToImage(imageWidth, imageHeight, transparent ? new Vortice.Mathematics.Color4(0, 0, 0, 0) : ViewBackground);
                    await WriteFileAsync(path, stream =>
                    {
                        if (transparent)
                            Core.Model.Export.PngWriter.WriteRgbaFromBgra(stream, pixels, imageWidth, imageHeight);
                        else
                            Core.Model.Export.PngWriter.WriteRgbFromBgra(stream, pixels, imageWidth, imageHeight);
                    });
                    break;

                case ExportFormat.Maps:
                    BakedMaps maps = generatedMaps
                        ?? throw new InvalidOperationException("Only a procedural world can be exported as maps.");
                    // As generated: its heights give the maps' scale, whatever has been changed since.
                    WorldSetup setup = generatedSetup;
                    // The other layers beside them, each baked now if it hasn't been shown.
                    Dictionary<MapLayer, Lazy<Texture>> layers = generatedLayers;
                    written = (await Task.Run(() => maps.WriteWorld(path, setup,
                        layers?.Where(l => l.Key != MapLayer.Terrain).OrderBy(l => l.Key)
                            .Select(l => KeyValuePair.Create(MapLayers.FileName(l.Key), l.Value.Value.Pixels))))).ToList();
                    break;
            }
            ExportSettings.Format = settings.Format;
            return written;
        }

        /// <summary>
        /// The world as glTF: with its vegetation map as a texture if it had one (the same one the view shows), or else
        /// its vertex colours. CPU-bound.
        /// </summary>
        private static Core.Model.Export.Gltf ToGltf(World world, string name, Lazy<Texture> texture)
        {
            float[] normals = world.GetNormals();
            if (texture == null)
                return new Core.Model.Export.Gltf(name, world.GetVertexBuffer(), normals, world.GetIndexBuffer()) { Colors = world.GetColorBuffer() };

            (float[] vertices, float[] coordinates, int[] indices) = world.GetTexturedBuffers(out int[] sources);
            float[] texturedNormals = new float[vertices.Length];
            for (int i = 0; i < sources.Length; i++)
                Array.Copy(normals, 3 * sources[i], texturedNormals, 3 * i, 3);
            Texture pixels = texture.Value;
            using MemoryStream png = new MemoryStream();
            Core.Model.Export.PngWriter.WriteRgbFromBgra(png, pixels.Pixels, pixels.Width, pixels.Height);
            return new Core.Model.Export.Gltf(name, vertices, texturedNormals, indices) { TextureCoordinates = coordinates, TexturePng = png.ToArray() };
        }

        /// <summary>
        /// Writes a file on a background thread. The data goes to a temporary file that then replaces the target,
        /// so a failure part-way never leaves a truncated file behind.
        /// </summary>
        private static Task WriteFileAsync(string path, Action<Stream> write) => Task.Run(() =>
        {
            string temporary = path + ".tmp";
            try
            {
                using (FileStream stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
                    write(stream);
                File.Move(temporary, path, overwrite: true);
            }
            catch
            {
                File.Delete(temporary);
                throw;
            }
        });

        private World generatedWorld;
        /// <summary>The most recently generated world, or null.</summary>
        public World GeneratedWorld
        {
            get => generatedWorld;
            private set
            {
                generatedWorld = value;
                OnPropertyChanged(nameof(GeneratedWorld));
            }
        }

        // Each tab owns its pickers for its lifetime; the views bind to them once.
        // Height maps are read only by brightness, so they're stored as grey.
        public ProjectionPicker TopographyPicker { get; } = new ProjectionPicker(isGreyscale: true);
        public ProjectionPicker BathymetryPicker { get; } = new ProjectionPicker(isGreyscale: true);
        public ProjectionPicker VegetationPicker { get; } = new ProjectionPicker();

        /// <summary>The choices of <see cref="EllipsoidName"/>: the presets, then Custom.</summary>
        public List<string> EllipsoidNames { get; } = ReferenceEllipsoids.All.Select(e => e.Name).Append(ReferenceEllipsoids.Custom).ToList();

        private string ellipsoidName = ReferenceEllipsoids.WGS84.Name;
        /// <summary>
        /// The world's shape at sea level: a preset, which sets <see cref="Axes"/>, <see cref="Highest"/> and
        /// <see cref="Deepest"/> to its own, or Custom, which keeps them for setting by hand. A name that isn't
        /// one of <see cref="EllipsoidNames"/> is ignored.
        /// </summary>
        public string EllipsoidName
        {
            get => ellipsoidName;
            set
            {
                ReferenceEllipsoid preset = ReferenceEllipsoids.Find(value);
                if (value == ellipsoidName || (preset == null && value != ReferenceEllipsoids.Custom))
                    return;
                ellipsoidName = value;
                OnPropertyChanged(nameof(EllipsoidName));
                OnPropertyChanged(nameof(IsCustomEllipsoid));
                if (preset != null)
                {
                    Axes = preset.Axes;
                    Highest = preset.Highest;
                    Deepest = preset.Deepest;
                }
            }
        }
        /// <summary>True when the axes are set by hand.</summary>
        public bool IsCustomEllipsoid => EllipsoidName == ReferenceEllipsoids.Custom;

        private Geoid axes = ReferenceEllipsoids.WGS84.Axes;
        /// <summary>
        /// The ellipsoid's semi-axes in kilometres. Settable while <see cref="IsCustomEllipsoid"/>; otherwise they're
        /// the preset's, and a change is ignored. Invalid axes (see <see cref="ReferenceEllipsoids.IsValidAxis"/>) are
        /// ignored too.
        /// </summary>
        public Geoid Axes
        {
            get => axes;
            set
            {
                if (value.Equals(axes) || !ReferenceEllipsoids.AreValidAxes(value)
                    || (!IsCustomEllipsoid && !value.Equals(ReferenceEllipsoids.Find(EllipsoidName)?.Axes)))
                    return;
                axes = value;
                OnPropertyChanged(nameof(Axes));
                OnPropertyChanged(nameof(AxisA));
                OnPropertyChanged(nameof(AxisB));
                OnPropertyChanged(nameof(AxisC));
            }
        }
        /// <summary>The axes one at a time, for the boxes: along longitude 0°, along 90°, and to the pole.</summary>
        public float AxisA { get => Axes.A; set => Axes = Geoid.FromAxes(value, Axes.B, Axes.C); }
        public float AxisB { get => Axes.B; set => Axes = Geoid.FromAxes(Axes.A, value, Axes.C); }
        public float AxisC { get => Axes.C; set => Axes = Geoid.FromAxes(Axes.A, Axes.B, value); }
        public float MaximumAxis => ReferenceEllipsoids.MaxAxis;

        private float highest = ReferenceEllipsoids.WGS84.Highest;
        /// <summary>
        /// Kilometres above sea level that the topography map's top value (white, or black reversed) stands for.
        /// Above 0, so the map has a range; values outside the range are ignored.
        /// </summary>
        public float Highest
        {
            get => highest;
            set
            {
                if (value != highest && ReferenceEllipsoids.IsValidHighest(value))
                {
                    highest = value;
                    OnPropertyChanged(nameof(Highest));
                }
            }
        }

        private float deepest = ReferenceEllipsoids.WGS84.Deepest;
        /// <summary>Kilometres below sea level that the bathymetry map's bottom value stands for. Values outside the range are ignored.</summary>
        public float Deepest
        {
            get => deepest;
            set
            {
                if (value != deepest && ReferenceEllipsoids.IsValidDeepest(value))
                {
                    deepest = value;
                    OnPropertyChanged(nameof(Deepest));
                }
            }
        }
        public float MaximumHeight => ReferenceEllipsoids.MaxHeight;

        private bool isTopographyBrightHigh = true;
        /// <summary>
        /// True when bright topography pixels are high ground and black is sea level; false when black is high and
        /// white is sea level.
        /// </summary>
        public bool IsTopographyBrightHigh
        {
            get => isTopographyBrightHigh;
            set
            {
                if (value != isTopographyBrightHigh)
                {
                    isTopographyBrightHigh = value;
                    OnPropertyChanged(nameof(IsTopographyBrightHigh));
                }
            }
        }

        private bool isBathymetryBrightDeep;
        /// <summary>
        /// True when bright bathymetry pixels are deep water and black is sea level; false when black is deep and
        /// white is sea level.
        /// </summary>
        public bool IsBathymetryBrightDeep
        {
            get => isBathymetryBrightDeep;
            set
            {
                if (value != isBathymetryBrightDeep)
                {
                    isBathymetryBrightDeep = value;
                    OnPropertyChanged(nameof(IsBathymetryBrightDeep));
                }
            }
        }

        public bool IsTopographyLoaded => TopographyPicker.IsComplete;
        public bool IsBathymetryLoaded => BathymetryPicker.IsComplete;
        public bool IsVegetationLoaded => VegetationPicker.IsComplete;

        private int resolution = 6;
        public int Resolution
        {
            get => resolution;
            set
            {
                if (value != resolution)
                {
                    resolution = value;
                    OnPropertyChanged(nameof(Resolution));
                    OnResolutionWarningChanged();
                }
            }
        }
        private bool isAutoResolution = false;
        /// <summary>
        /// When true, the resolution follows the loaded maps (see <see cref="UpdateAutoResolution"/>) and can't be
        /// set by hand. Turning it off keeps the level it chose.
        /// </summary>
        public bool IsAutoResolution
        {
            get => isAutoResolution;
            set
            {
                if (value != isAutoResolution)
                {
                    isAutoResolution = value;
                    OnPropertyChanged(nameof(IsAutoResolution));
                    OnPropertyChanged(nameof(IsManualResolution));
                    UpdateAutoResolution();
                }
            }
        }
        public bool IsManualResolution => !IsAutoResolution;


        private float tilt;
        /// <summary>Axial tilt of the world in the view, in degrees.</summary>
        public float Tilt
        {
            get => tilt;
            set
            {
                if (value != tilt)
                {
                    tilt = value;
                    OnPropertyChanged(nameof(Tilt));
                }
            }
        }

        public AsyncRelayCommand<Rendering.MeshRenderer> GenerateWorld { get; private set; }

        private string generationStage = "";
        /// <summary>What generating or redrawing is doing now, shown under the progress bar over the view while <see cref="IsGenerating"/>.</summary>
        public string GenerationStage
        {
            get => generationStage;
            private set
            {
                if (value != generationStage)
                {
                    generationStage = value;
                    OnPropertyChanged(nameof(GenerationStage));
                }
            }
        }

        private double generationPercent;
        /// <summary>Roughly how far generating has got, from 0 to 100, from what each stage usually takes.</summary>
        public double GenerationPercent
        {
            get => generationPercent;
            private set
            {
                if (value != generationPercent)
                {
                    generationPercent = value;
                    OnPropertyChanged(nameof(GenerationPercent));
                }
            }
        }

        private bool isGenerationIndeterminate;
        /// <summary>True when there's no telling how far along it is, as for a redraw: the bar just moves.</summary>
        public bool IsGenerationIndeterminate
        {
            get => isGenerationIndeterminate;
            private set
            {
                if (value != isGenerationIndeterminate)
                {
                    isGenerationIndeterminate = value;
                    OnPropertyChanged(nameof(IsGenerationIndeterminate));
                }
            }
        }

        /// <summary>Shows a stage under the bar, and how far along it is (0 to 1), or null if that can't be told.</summary>
        private void ShowProgress(string stage, double? fraction)
        {
            GenerationStage = stage;
            IsGenerationIndeterminate = fraction == null;
            GenerationPercent = Math.Round(100 * Math.Clamp(fraction ?? 0, 0, 1), 1);
        }

        /// <summary>Passes reports on with their fractions scaled into the first <paramref name="share"/> of the bar.</summary>
        private sealed class ScaledProgress(IProgress<GenerationProgress> to, double share) : IProgress<GenerationProgress>
        {
            public void Report(GenerationProgress value) => to.Report(value with { Fraction = value.Fraction * share });
        }

        private bool isGenerating;
        /// <summary>True while a world is generated or redrawn: the view shows a spinner over the world.</summary>
        public bool IsGenerating
        {
            get => isGenerating;
            private set
            {
                if (value != isGenerating)
                {
                    isGenerating = value;
                    OnPropertyChanged(nameof(IsGenerating));
                }
            }
        }

        /// <summary>Cancels the Generate under way, or null when none is.</summary>
        private CancellationTokenSource generating;

        /// <summary>True while a Generate runs (not only a redraw): the overlay offers to cancel it.</summary>
        public bool IsGeneratingWorld => generating != null;

        /// <summary>True while a Generate runs and hasn't been cancelled yet.</summary>
        public bool CanCancelGenerating => generating != null && !generating.IsCancellationRequested;

        /// <summary>
        /// The overlay's Cancel button (and Esc): stops the Generate under way. The tab keeps its settings, and the
        /// view goes on showing what it did before, the solid or the last world generated.
        /// </summary>
        public RelayCommand CancelGenerating { get; }

        private void CancelGeneration()
        {
            if (!CanCancelGenerating)
                return;
            generating.Cancel();
            ShowProgress("Cancelling", null); // The stages stop at their next step.
            OnCanCancelChanged();
        }

        private void OnCanCancelChanged()
        {
            OnPropertyChanged(nameof(IsGeneratingWorld));
            OnPropertyChanged(nameof(CanCancelGenerating));
            CancelGenerating.OnCanExecuteChanged();
        }
    }

    /// <summary>One line of a world's legend: a colour and what it stands for.</summary>
    public sealed record LegendItem(string Label, Windows.UI.Color Color);
}
