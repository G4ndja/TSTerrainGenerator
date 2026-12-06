using System;
using System.Collections.Generic;

namespace TSTerrainGenerator.Core
{
    public enum WaterBrushType
    {
        Stream = 0,
        River = 1,
        Lake = 2
    }

    public enum WaterBodyKind
    {
        None = 0,
        Natural = 1,
        Stream = 2,
        River = 3,
        Lake = 4,
        Sea = 5
    }

    public enum PaintToolMode
    {
        None = 0,
        HeightRaise = 1,
        HeightLower = 2,
        HeightFlatten = 3,
        HeightSmooth = 4,
        BiomePaint = 5,
        BiomeErase = 6,
        RoadPaint = 7,
        RoadErase = 8,
        WaterPaint = 9,
        WaterErase = 10,
        PropPaint = 11,
        PropErase = 12
    }

    /// <summary>
    /// Stores user-painted manual overrides over procedural terrain:
    /// additive height sculpting, height smoothing/flattening, biome overrides, painted/erased road masks,
    /// painted/erased water channels & lakes, and prop brush masks — with grid-resize resampling
    /// and 24-step undo/redo history. Pure C# with zero Unity dependencies.
    /// </summary>
    public sealed class TerrainPaintOverlay
    {
        public const sbyte BiomeNone = -1;

        public const byte RoadMaskNone = 0;
        public const byte RoadMaskPaint = 1;
        public const byte RoadMaskErase = 2;

        public const byte WaterMaskNone = 0;
        public const byte WaterMaskStream = 1;
        public const byte WaterMaskRiver = 2;
        public const byte WaterMaskLake = 3;
        public const byte WaterMaskErase = 4;
        public const short WaterTargetStepAuto = short.MinValue;

        public const sbyte PropMaskNone = -2;
        public const sbyte PropMaskErase = -1;
        public const sbyte PropMaskAllBiome = 0;
        public const sbyte PropMaskTrees = 1;
        public const sbyte PropMaskGrass = 2;
        public const sbyte PropMaskRocks = 3;
        public const sbyte PropMaskDebris = 4;

        public const int MaxUndoSteps = 24;

        private sealed class OverlaySnapshot
        {
            public int Width2x2;
            public int Depth2x2;
            public float[,] HeightDeltaNorm;
            public float[,] SmoothBlendMask;
            public sbyte[,] BiomeOverride;
            public byte[,] ManualRoadMask;
            public byte[,] ManualWaterMask;
            public short[,] ManualWaterTargetStep;
            public sbyte[,] ManualPropCategoryMask;
            public float[,] ManualPropDensityMask;
        }

        private readonly List<OverlaySnapshot> _undoStack = new List<OverlaySnapshot>(MaxUndoSteps + 1);
        private readonly List<OverlaySnapshot> _redoStack = new List<OverlaySnapshot>(MaxUndoSteps + 1);
        private OverlaySnapshot _pendingStrokeSnapshot;
        private float[] _smoothScratch;

        public int Width2x2 { get; private set; }
        public int Depth2x2 { get; private set; }

        /// <summary>Additive normalized height delta in [-1, 1] added to procedural base Perlin elevation.</summary>
        public float[,] HeightDeltaNorm { get; private set; }

        /// <summary>Accumulated smooth-brush influence mask in [0, 1] for inspection/diagnostics.</summary>
        public float[,] SmoothBlendMask { get; private set; }

        /// <summary>Biome override per cell: -1 = procedural, 0..10 = (sbyte)BiomeId.</summary>
        public sbyte[,] BiomeOverride { get; private set; }

        /// <summary>Manual road mask per cell: 0 = none (allow auto-road), 1 = painted road, 2 = explicitly erased road.</summary>
        public byte[,] ManualRoadMask { get; private set; }

        /// <summary>Manual water mask per cell: 0 = none, 1 = Stream, 2 = River, 3 = Lake, 4 = Erase water.</summary>
        public byte[,] ManualWaterMask { get; private set; }

        /// <summary>Optional target elevation step for flat lakes (short.MinValue = follow carved terrain).</summary>
        public short[,] ManualWaterTargetStep { get; private set; }

        /// <summary>Manual prop paint mask: -2 = None, -1 = Erase, 0 = AllBiome, 1 = Trees, 2 = Grass, 3 = Rocks, 4 = Debris.</summary>
        public sbyte[,] ManualPropCategoryMask { get; private set; }

        /// <summary>Manual prop density boost in [0, 1] painted by PropPaint brush.</summary>
        public float[,] ManualPropDensityMask { get; private set; }

        public bool HasHeightEdits { get; private set; }
        public bool HasBiomeEdits { get; private set; }
        public bool HasRoadEdits { get; private set; }
        public bool HasWaterEdits { get; private set; }
        public bool HasPropEdits { get; private set; }
        public bool HasAnyEdits => HasHeightEdits || HasBiomeEdits || HasRoadEdits || HasWaterEdits || HasPropEdits;

        public bool CanUndo => _undoStack.Count > 0;
        public bool CanRedo => _redoStack.Count > 0;
        public int UndoCount => _undoStack.Count;
        public int RedoCount => _redoStack.Count;

        public TerrainPaintOverlay(int width2x2 = 32, int depth2x2 = 32)
        {
            EnsureSize(width2x2, depth2x2);
        }

        /// <summary>
        /// Ensures internal edit grids match (width2x2, depth2x2).
        /// When resizing an existing overlay, bilinearly resamples continuous fields and nearest-resamples discrete masks.
        /// </summary>
        public void EnsureSize(int width2x2, int depth2x2)
        {
            int targetW = Math.Clamp(width2x2, TerrainGenSettings.MinGridSize2x2, TerrainGenSettings.MaxGridSize2x2);
            int targetD = Math.Clamp(depth2x2, TerrainGenSettings.MinGridSize2x2, TerrainGenSettings.MaxGridSize2x2);

            if (HeightDeltaNorm != null && Width2x2 == targetW && Depth2x2 == targetD)
                return;

            var newHeight = new float[targetW, targetD];
            var newSmooth = new float[targetW, targetD];
            var newBiome = CreateFilledSByteGrid(targetW, targetD, BiomeNone);
            var newRoad = new byte[targetW, targetD];
            var newWater = new byte[targetW, targetD];
            var newWaterStep = CreateFilledShortGrid(targetW, targetD, WaterTargetStepAuto);
            var newPropCat = CreateFilledSByteGrid(targetW, targetD, PropMaskNone);
            var newPropDens = new float[targetW, targetD];

            if (HeightDeltaNorm != null && Width2x2 > 0 && Depth2x2 > 0 && HasAnyEdits)
            {
                ResampleAll(
                    HeightDeltaNorm, SmoothBlendMask, BiomeOverride, ManualRoadMask,
                    ManualWaterMask, ManualWaterTargetStep, ManualPropCategoryMask, ManualPropDensityMask,
                    Width2x2, Depth2x2,
                    newHeight, newSmooth, newBiome, newRoad,
                    newWater, newWaterStep, newPropCat, newPropDens,
                    targetW, targetD);
            }

            Width2x2 = targetW;
            Depth2x2 = targetD;
            HeightDeltaNorm = newHeight;
            SmoothBlendMask = newSmooth;
            BiomeOverride = newBiome;
            ManualRoadMask = newRoad;
            ManualWaterMask = newWater;
            ManualWaterTargetStep = newWaterStep;
            ManualPropCategoryMask = newPropCat;
            ManualPropDensityMask = newPropDens;

            RecomputeEditFlags();
        }

        /// <summary>
        /// Saves the current state to the Undo stack (up to 24 snapshots) and clears the Redo stack.
        /// Call once before a single-shot mutation (e.g., Clear layer).
        /// </summary>
        public void PushUndoSnapshot()
        {
            if (HeightDeltaNorm == null)
                return;

            _pendingStrokeSnapshot = null;
            _undoStack.Add(CaptureSnapshot());
            if (_undoStack.Count > MaxUndoSteps)
                _undoStack.RemoveAt(0);

            _redoStack.Clear();
        }

        /// <summary>
        /// Captures a pre-stroke snapshot without modifying Undo/Redo stacks yet.
        /// Pair with <see cref="CommitUndoStroke(bool)"/> so no-op strokes never waste Undo slots or clear Redo.
        /// </summary>
        public void BeginUndoStroke()
        {
            if (HeightDeltaNorm == null)
                return;

            _pendingStrokeSnapshot = CaptureSnapshot();
        }

        /// <summary>
        /// Commits the snapshot captured by <see cref="BeginUndoStroke"/> if any cell changed,
        /// or discards it cleanly if the stroke was a no-op.
        /// </summary>
        public void CommitUndoStroke(bool anyCellChanged)
        {
            var snap = _pendingStrokeSnapshot;
            _pendingStrokeSnapshot = null;
            if (!anyCellChanged || snap == null)
                return;

            _undoStack.Add(snap);
            if (_undoStack.Count > MaxUndoSteps)
                _undoStack.RemoveAt(0);

            _redoStack.Clear();
        }

        public bool Undo()
        {
            if (_undoStack.Count == 0)
                return false;

            _redoStack.Add(CaptureSnapshot());
            if (_redoStack.Count > MaxUndoSteps)
                _redoStack.RemoveAt(0);

            int last = _undoStack.Count - 1;
            var snap = _undoStack[last];
            _undoStack.RemoveAt(last);

            RestoreSnapshot(snap);
            return true;
        }

        public bool Redo()
        {
            if (_redoStack.Count == 0)
                return false;

            _undoStack.Add(CaptureSnapshot());
            if (_undoStack.Count > MaxUndoSteps)
                _undoStack.RemoveAt(0);

            int last = _redoStack.Count - 1;
            var snap = _redoStack[last];
            _redoStack.RemoveAt(last);

            RestoreSnapshot(snap);
            return true;
        }

        /// <summary>
        /// Applies a single circular brush stamp centered at (cx, cz).
        /// For HeightSmooth and HeightFlatten, pass result.BaseNormalizedHeightGrid as baseNormalizedHeight
        /// so the brush operates on the actual combined heightfield (base + HeightDeltaNorm).
        /// Returns true if any cell value changed.
        /// </summary>
        public bool ApplyBrush(
            PaintToolMode tool,
            int cx,
            int cz,
            float radiusCells,
            float strength01,
            BiomeId paintBiome = BiomeId.Grassland,
            float flattenTargetNormalized01 = 0.5f,
            float[,] baseNormalizedHeight = null,
            WaterBrushType waterType = WaterBrushType.River,
            short lakeTargetStep = WaterTargetStepAuto,
            PropCategory paintPropCategory = PropCategory.AllBiome)
        {
            if (tool == PaintToolMode.None || HeightDeltaNorm == null || float.IsNaN(radiusCells) || float.IsInfinity(radiusCells))
                return false;

            float r = PerlinNoise2D.Clamp(radiusCells, 1f, 32f);
            float strength = float.IsNaN(strength01) || float.IsInfinity(strength01)
                ? 0.5f
                : PerlinNoise2D.Clamp(strength01, 0.05f, 1.0f);

            int intR = (int)Math.Ceiling(r);
            int minX = Math.Max(0, cx - intR);
            int maxX = Math.Min(Width2x2 - 1, cx + intR);
            int minZ = Math.Max(0, cz - intR);
            int maxZ = Math.Min(Depth2x2 - 1, cz + intR);

            if (minX > maxX || minZ > maxZ)
                return false;

            bool hasBase = baseNormalizedHeight != null &&
                           baseNormalizedHeight.GetLength(0) == Width2x2 &&
                           baseNormalizedHeight.GetLength(1) == Depth2x2;

            switch (tool)
            {
                case PaintToolMode.HeightRaise:
                case PaintToolMode.HeightLower:
                    return ApplyHeightRaiseLower(tool == PaintToolMode.HeightRaise ? 1f : -1f, cx, cz, r, strength, minX, maxX, minZ, maxZ);

                case PaintToolMode.HeightFlatten:
                    return ApplyHeightFlatten(cx, cz, r, strength, PerlinNoise2D.Clamp01(flattenTargetNormalized01), hasBase ? baseNormalizedHeight : null, minX, maxX, minZ, maxZ);

                case PaintToolMode.HeightSmooth:
                    return ApplyHeightSmooth(cx, cz, r, strength, hasBase ? baseNormalizedHeight : null, minX, maxX, minZ, maxZ);

                case PaintToolMode.BiomePaint:
                    return ApplyBiomeBrush((sbyte)paintBiome, cx, cz, r, minX, maxX, minZ, maxZ);

                case PaintToolMode.BiomeErase:
                    return ApplyBiomeBrush(BiomeNone, cx, cz, r, minX, maxX, minZ, maxZ);

                case PaintToolMode.RoadPaint:
                    return ApplyRoadBrush(RoadMaskPaint, cx, cz, r, minX, maxX, minZ, maxZ);

                case PaintToolMode.RoadErase:
                    return ApplyRoadBrush(RoadMaskErase, cx, cz, r, minX, maxX, minZ, maxZ);

                case PaintToolMode.WaterPaint:
                    return ApplyWaterBrush(WaterTypeToMask(waterType), waterType == WaterBrushType.Lake ? lakeTargetStep : WaterTargetStepAuto, cx, cz, r, minX, maxX, minZ, maxZ);

                case PaintToolMode.WaterErase:
                    return ApplyWaterBrush(WaterMaskErase, WaterTargetStepAuto, cx, cz, r, minX, maxX, minZ, maxZ);

                case PaintToolMode.PropPaint:
                    return ApplyPropBrush((sbyte)paintPropCategory, strength, cx, cz, r, minX, maxX, minZ, maxZ);

                case PaintToolMode.PropErase:
                    return ApplyPropBrush(PropMaskErase, 0f, cx, cz, r, minX, maxX, minZ, maxZ);

                default:
                    return false;
            }
        }

        /// <summary>
        /// Applies an interpolated continuous brush stroke from (x0, z0) to (x1, z1).
        /// Crisp tools (Biome/Road/Water/Prop) step densely so no gaps appear; smooth height tools step proportionally to radius.
        /// Set skipStartPoint=true when chaining segments after OnStrokeBegin already stamped (x0, z0).
        /// </summary>
        public bool ApplyBrushLine(
            PaintToolMode tool,
            int x0,
            int z0,
            int x1,
            int z1,
            float radiusCells,
            float strength01,
            BiomeId paintBiome = BiomeId.Grassland,
            float flattenTargetNormalized01 = 0.5f,
            float[,] baseNormalizedHeight = null,
            bool skipStartPoint = false,
            WaterBrushType waterType = WaterBrushType.River,
            short lakeTargetStep = WaterTargetStepAuto,
            PropCategory paintPropCategory = PropCategory.AllBiome)
        {
            if (tool == PaintToolMode.None || HeightDeltaNorm == null || float.IsNaN(radiusCells) || float.IsInfinity(radiusCells))
                return false;

            int dx = x1 - x0;
            int dz = z1 - z0;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);

            if (dist < 0.01f)
            {
                if (skipStartPoint)
                    return false;
                return ApplyBrush(tool, x1, z1, radiusCells, strength01, paintBiome, flattenTargetNormalized01, baseNormalizedHeight, waterType, lakeTargetStep, paintPropCategory);
            }

            bool isCrisp = tool == PaintToolMode.BiomePaint ||
                           tool == PaintToolMode.BiomeErase ||
                           tool == PaintToolMode.RoadPaint ||
                           tool == PaintToolMode.RoadErase ||
                           tool == PaintToolMode.WaterPaint ||
                           tool == PaintToolMode.WaterErase ||
                           tool == PaintToolMode.PropPaint ||
                           tool == PaintToolMode.PropErase;

            float spacing = isCrisp ? 0.75f : Math.Max(1.0f, radiusCells * 0.35f);
            int steps = Math.Max(1, (int)Math.Ceiling(dist / spacing));

            bool changed = false;
            int lastPx = skipStartPoint ? x0 : int.MinValue;
            int lastPz = skipStartPoint ? z0 : int.MinValue;
            bool needOrthoBridge = isCrisp && radiusCells < 1.5f;

            int startIdx = skipStartPoint ? 1 : 0;
            for (int i = startIdx; i <= steps; i++)
            {
                float t = i / (float)steps;
                int px = (int)Math.Round(x0 + dx * t);
                int pz = (int)Math.Round(z0 + dz * t);

                if (px == lastPx && pz == lastPz)
                    continue;

                if (needOrthoBridge && lastPx != int.MinValue && px != lastPx && pz != lastPz)
                {
                    // Insert an orthogonal bridge cell so 1-cell-wide diagonal strokes remain 4-connected
                    if (ApplyBrush(tool, px, lastPz, radiusCells, strength01, paintBiome, flattenTargetNormalized01, baseNormalizedHeight, waterType, lakeTargetStep, paintPropCategory))
                        changed = true;
                }

                lastPx = px;
                lastPz = pz;

                if (ApplyBrush(tool, px, pz, radiusCells, strength01, paintBiome, flattenTargetNormalized01, baseNormalizedHeight, waterType, lakeTargetStep, paintPropCategory))
                    changed = true;
            }

            return changed;
        }

        public void ClearHeights(bool recordUndo = true)
        {
            if (!HasHeightEdits || HeightDeltaNorm == null)
                return;

            if (recordUndo)
                PushUndoSnapshot();

            Array.Clear(HeightDeltaNorm, 0, HeightDeltaNorm.Length);
            Array.Clear(SmoothBlendMask, 0, SmoothBlendMask.Length);
            HasHeightEdits = false;
        }

        public void ClearBiomes(bool recordUndo = true)
        {
            if (!HasBiomeEdits || BiomeOverride == null)
                return;

            if (recordUndo)
                PushUndoSnapshot();

            for (int gz = 0; gz < Depth2x2; gz++)
                for (int gx = 0; gx < Width2x2; gx++)
                    BiomeOverride[gx, gz] = BiomeNone;

            HasBiomeEdits = false;
        }

        public void ClearRoads(bool recordUndo = true)
        {
            if (!HasRoadEdits || ManualRoadMask == null)
                return;

            if (recordUndo)
                PushUndoSnapshot();

            Array.Clear(ManualRoadMask, 0, ManualRoadMask.Length);
            HasRoadEdits = false;
        }

        public void ClearWater(bool recordUndo = true)
        {
            if (!HasWaterEdits || ManualWaterMask == null)
                return;

            if (recordUndo)
                PushUndoSnapshot();

            Array.Clear(ManualWaterMask, 0, ManualWaterMask.Length);
            for (int gz = 0; gz < Depth2x2; gz++)
                for (int gx = 0; gx < Width2x2; gx++)
                    ManualWaterTargetStep[gx, gz] = WaterTargetStepAuto;

            HasWaterEdits = false;
        }

        public void ClearProps(bool recordUndo = true)
        {
            if (!HasPropEdits || ManualPropCategoryMask == null)
                return;

            if (recordUndo)
                PushUndoSnapshot();

            for (int gz = 0; gz < Depth2x2; gz++)
                for (int gx = 0; gx < Width2x2; gx++)
                    ManualPropCategoryMask[gx, gz] = PropMaskNone;

            Array.Clear(ManualPropDensityMask, 0, ManualPropDensityMask.Length);
            HasPropEdits = false;
        }

        public void ClearAll(bool recordUndo = true)
        {
            if (!HasAnyEdits || HeightDeltaNorm == null)
                return;

            if (recordUndo)
                PushUndoSnapshot();

            Array.Clear(HeightDeltaNorm, 0, HeightDeltaNorm.Length);
            Array.Clear(SmoothBlendMask, 0, SmoothBlendMask.Length);
            for (int gz = 0; gz < Depth2x2; gz++)
            {
                for (int gx = 0; gx < Width2x2; gx++)
                {
                    BiomeOverride[gx, gz] = BiomeNone;
                    ManualWaterTargetStep[gx, gz] = WaterTargetStepAuto;
                    ManualPropCategoryMask[gx, gz] = PropMaskNone;
                }
            }
            Array.Clear(ManualRoadMask, 0, ManualRoadMask.Length);
            Array.Clear(ManualWaterMask, 0, ManualWaterMask.Length);
            Array.Clear(ManualPropDensityMask, 0, ManualPropDensityMask.Length);

            HasHeightEdits = false;
            HasBiomeEdits = false;
            HasRoadEdits = false;
            HasWaterEdits = false;
            HasPropEdits = false;
        }

        public int GetModifiedHeightCellCount()
        {
            if (!HasHeightEdits || HeightDeltaNorm == null)
                return 0;

            int count = 0;
            for (int gz = 0; gz < Depth2x2; gz++)
                for (int gx = 0; gx < Width2x2; gx++)
                    if (Math.Abs(HeightDeltaNorm[gx, gz]) > 1e-4f)
                        count++;
            return count;
        }

        public int GetBiomeOverrideCellCount()
        {
            if (!HasBiomeEdits || BiomeOverride == null)
                return 0;

            int count = 0;
            for (int gz = 0; gz < Depth2x2; gz++)
                for (int gx = 0; gx < Width2x2; gx++)
                    if (BiomeOverride[gx, gz] != BiomeNone)
                        count++;
            return count;
        }

        public int GetPaintedRoadCellCount()
        {
            if (!HasRoadEdits || ManualRoadMask == null)
                return 0;

            int count = 0;
            for (int gz = 0; gz < Depth2x2; gz++)
                for (int gx = 0; gx < Width2x2; gx++)
                    if (ManualRoadMask[gx, gz] == RoadMaskPaint)
                        count++;
            return count;
        }

        public int GetPaintedWaterCellCount()
        {
            if (!HasWaterEdits || ManualWaterMask == null)
                return 0;

            int count = 0;
            for (int gz = 0; gz < Depth2x2; gz++)
            {
                for (int gx = 0; gx < Width2x2; gx++)
                {
                    byte m = ManualWaterMask[gx, gz];
                    if (m == WaterMaskStream || m == WaterMaskRiver || m == WaterMaskLake)
                        count++;
                }
            }
            return count;
        }

        public int GetPaintedPropCellCount()
        {
            if (!HasPropEdits || ManualPropCategoryMask == null)
                return 0;

            int count = 0;
            for (int gz = 0; gz < Depth2x2; gz++)
                for (int gx = 0; gx < Width2x2; gx++)
                    if (ManualPropCategoryMask[gx, gz] >= PropMaskAllBiome)
                        count++;
            return count;
        }

        /// <summary>
        /// Counts edited cells across all five paint layers in a single pass over the grid.
        /// </summary>
        public void GetLayerEditCounts(
            out int heightCells,
            out int biomeCells,
            out int waterCells,
            out int roadCells,
            out int propCells)
        {
            heightCells = 0;
            biomeCells = 0;
            waterCells = 0;
            roadCells = 0;
            propCells = 0;

            if (!HasAnyEdits || HeightDeltaNorm == null)
                return;

            bool checkH = HasHeightEdits;
            bool checkB = HasBiomeEdits;
            bool checkW = HasWaterEdits;
            bool checkR = HasRoadEdits;
            bool checkP = HasPropEdits;

            for (int gz = 0; gz < Depth2x2; gz++)
            {
                for (int gx = 0; gx < Width2x2; gx++)
                {
                    if (checkH && Math.Abs(HeightDeltaNorm[gx, gz]) > 1e-4f)
                        heightCells++;
                    if (checkB && BiomeOverride[gx, gz] != BiomeNone)
                        biomeCells++;
                    if (checkW)
                    {
                        byte wm = ManualWaterMask[gx, gz];
                        if (wm == WaterMaskStream || wm == WaterMaskRiver || wm == WaterMaskLake)
                            waterCells++;
                    }
                    if (checkR && ManualRoadMask[gx, gz] == RoadMaskPaint)
                        roadCells++;
                    if (checkP && ManualPropCategoryMask[gx, gz] >= PropMaskAllBiome)
                        propCells++;
                }
            }
        }

        public static string GetToolNameRu(PaintToolMode mode)
        {
            switch (mode)
            {
                case PaintToolMode.None: return Loc.Tr("Inspect / Pan", "Просмотр / Навигация");
                case PaintToolMode.HeightRaise: return Loc.Tr("Raise Terrain", "Поднять рельеф");
                case PaintToolMode.HeightLower: return Loc.Tr("Lower Terrain", "Опустить рельеф");
                case PaintToolMode.HeightFlatten: return Loc.Tr("Flatten Height", "Выровнять высоту");
                case PaintToolMode.HeightSmooth: return Loc.Tr("Smooth Terrain", "Сгладить рельеф");
                case PaintToolMode.BiomePaint: return Loc.Tr("Paint Biome", "Кисть биома");
                case PaintToolMode.BiomeErase: return Loc.Tr("Erase Biome", "Стереть биом");
                case PaintToolMode.RoadPaint: return Loc.Tr("Paint Road", "Нарисовать дорогу");
                case PaintToolMode.RoadErase: return Loc.Tr("Erase Road", "Стереть дорогу");
                case PaintToolMode.WaterPaint: return Loc.Tr("Paint Water", "Нарисовать воду");
                case PaintToolMode.WaterErase: return Loc.Tr("Erase Water", "Стереть воду");
                case PaintToolMode.PropPaint: return Loc.Tr("Paint Details", "Кисть декора (пропы)");
                case PaintToolMode.PropErase: return Loc.Tr("Erase Details", "Стереть декор (пропы)");
                default: return mode.ToString();
            }
        }

        public static string GetWaterBrushTypeNameRu(WaterBrushType waterType)
        {
            switch (waterType)
            {
                case WaterBrushType.Stream: return Loc.Tr("Stream", "Ручей");
                case WaterBrushType.River: return Loc.Tr("River", "Река");
                case WaterBrushType.Lake: return Loc.Tr("Lake", "Озеро");
                default: return waterType.ToString();
            }
        }

        public static string GetWaterBodyKindNameRu(WaterBodyKind kind)
        {
            switch (kind)
            {
                case WaterBodyKind.None: return "—";
                case WaterBodyKind.Natural: return Loc.Tr("Water", "Вода");
                case WaterBodyKind.Stream: return Loc.Tr("Stream", "Ручей");
                case WaterBodyKind.River: return Loc.Tr("River", "Река");
                case WaterBodyKind.Lake: return Loc.Tr("Lake", "Озеро");
                case WaterBodyKind.Sea: return Loc.Tr("Sea", "Море");
                default: return kind.ToString();
            }
        }

        private static byte WaterTypeToMask(WaterBrushType waterType)
        {
            switch (waterType)
            {
                case WaterBrushType.Stream: return WaterMaskStream;
                case WaterBrushType.Lake: return WaterMaskLake;
                case WaterBrushType.River:
                default: return WaterMaskRiver;
            }
        }

        private bool ApplyHeightRaiseLower(
            float sign,
            int cx,
            int cz,
            float radius,
            float strength,
            int minX,
            int maxX,
            int minZ,
            int maxZ)
        {
            const float MaxDeltaPerStamp = 0.08f;
            bool changed = false;

            for (int gz = minZ; gz <= maxZ; gz++)
            {
                for (int gx = minX; gx <= maxX; gx++)
                {
                    float falloff = ComputeSmoothFalloff(gx - cx, gz - cz, radius);
                    if (falloff <= 0f)
                        continue;

                    float delta = sign * MaxDeltaPerStamp * strength * falloff;
                    float prev = HeightDeltaNorm[gx, gz];
                    float next = PerlinNoise2D.Clamp(prev + delta, -1f, 1f);
                    if (Math.Abs(next - prev) > 1e-6f)
                    {
                        HeightDeltaNorm[gx, gz] = next;
                        changed = true;
                    }
                }
            }

            if (changed)
                HasHeightEdits = true;

            return changed;
        }

        private bool ApplyHeightFlatten(
            int cx,
            int cz,
            float radius,
            float strength,
            float targetNorm01,
            float[,] baseHeight,
            int minX,
            int maxX,
            int minZ,
            int maxZ)
        {
            bool changed = false;

            for (int gz = minZ; gz <= maxZ; gz++)
            {
                for (int gx = minX; gx <= maxX; gx++)
                {
                    float falloff = ComputeSmoothFalloff(gx - cx, gz - cz, radius);
                    if (falloff <= 0f)
                        continue;

                    float baseH = baseHeight != null ? baseHeight[gx, gz] : 0.5f;
                    float currentCombined = PerlinNoise2D.Clamp01(baseH + HeightDeltaNorm[gx, gz]);
                    float alpha = PerlinNoise2D.Clamp01(falloff * strength);
                    float nextCombined = currentCombined + (targetNorm01 - currentCombined) * alpha;
                    float nextDelta = PerlinNoise2D.Clamp(nextCombined - baseH, -1f, 1f);

                    if (Math.Abs(nextDelta - HeightDeltaNorm[gx, gz]) > 1e-6f)
                    {
                        HeightDeltaNorm[gx, gz] = nextDelta;
                        changed = true;
                    }
                }
            }

            if (changed)
                HasHeightEdits = true;

            return changed;
        }

        private bool ApplyHeightSmooth(
            int cx,
            int cz,
            float radius,
            float strength,
            float[,] baseHeight,
            int minX,
            int maxX,
            int minZ,
            int maxZ)
        {
            int padMinX = Math.Max(0, minX - 1);
            int padMaxX = Math.Min(Width2x2 - 1, maxX + 1);
            int padMinZ = Math.Max(0, minZ - 1);
            int padMaxZ = Math.Min(Depth2x2 - 1, maxZ + 1);

            int bufW = padMaxX - padMinX + 1;
            int bufD = padMaxZ - padMinZ + 1;
            int needed = bufW * bufD;
            if (_smoothScratch == null || _smoothScratch.Length < needed)
                _smoothScratch = new float[needed];
            float[] combinedBuf = _smoothScratch;

            for (int gz = padMinZ; gz <= padMaxZ; gz++)
            {
                int rowOffset = (gz - padMinZ) * bufW;
                for (int gx = padMinX; gx <= padMaxX; gx++)
                {
                    float baseH = baseHeight != null ? baseHeight[gx, gz] : 0.5f;
                    combinedBuf[rowOffset + (gx - padMinX)] = PerlinNoise2D.Clamp01(baseH + HeightDeltaNorm[gx, gz]);
                }
            }

            bool changed = false;
            for (int gz = minZ; gz <= maxZ; gz++)
            {
                for (int gx = minX; gx <= maxX; gx++)
                {
                    float falloff = ComputeSmoothFalloff(gx - cx, gz - cz, radius);
                    if (falloff <= 0f)
                        continue;

                    float weightedSum = 0f;
                    float weightTotal = 0f;
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        int nz = gz + dz;
                        if (nz < padMinZ || nz > padMaxZ) continue;
                        int nRowOffset = (nz - padMinZ) * bufW;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = gx + dx;
                            if (nx < padMinX || nx > padMaxX) continue;

                            float kw = (dx == 0 && dz == 0) ? 4f : (dx == 0 || dz == 0) ? 2f : 1f;
                            weightedSum += combinedBuf[nRowOffset + (nx - padMinX)] * kw;
                            weightTotal += kw;
                        }
                    }

                    if (weightTotal <= 1e-5f)
                        continue;

                    float currentCombined = combinedBuf[(gz - padMinZ) * bufW + (gx - padMinX)];
                    float localAvg = weightedSum / weightTotal;
                    float alpha = PerlinNoise2D.Clamp01(falloff * strength * 0.85f);
                    float nextCombined = currentCombined + (localAvg - currentCombined) * alpha;

                    float baseH = baseHeight != null ? baseHeight[gx, gz] : 0.5f;
                    float nextDelta = PerlinNoise2D.Clamp(nextCombined - baseH, -1f, 1f);

                    if (Math.Abs(nextDelta - HeightDeltaNorm[gx, gz]) > 1e-6f)
                    {
                        HeightDeltaNorm[gx, gz] = nextDelta;
                        changed = true;

                        float nextMask = Math.Max(SmoothBlendMask[gx, gz], falloff * strength);
                        if (nextMask > SmoothBlendMask[gx, gz] + 1e-5f)
                            SmoothBlendMask[gx, gz] = PerlinNoise2D.Clamp01(nextMask);
                    }
                }
            }

            if (changed)
                HasHeightEdits = true;

            return changed;
        }

        private bool ApplyBiomeBrush(
            sbyte value,
            int cx,
            int cz,
            float radius,
            int minX,
            int maxX,
            int minZ,
            int maxZ)
        {
            float crispR = Math.Max(0.25f, radius - 0.5f);
            float crispRSq = crispR * crispR;
            bool changed = false;

            for (int gz = minZ; gz <= maxZ; gz++)
            {
                int dz = gz - cz;
                for (int gx = minX; gx <= maxX; gx++)
                {
                    int dx = gx - cx;
                    if (dx * dx + dz * dz > crispRSq + 1e-4f)
                        continue;

                    if (BiomeOverride[gx, gz] != value)
                    {
                        BiomeOverride[gx, gz] = value;
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                if (value != BiomeNone)
                    HasBiomeEdits = true;
                else
                    RecomputeBiomeEditFlag();
            }

            return changed;
        }

        private bool ApplyRoadBrush(
            byte maskValue,
            int cx,
            int cz,
            float radius,
            int minX,
            int maxX,
            int minZ,
            int maxZ)
        {
            float crispR = Math.Max(0.25f, radius - 0.5f);
            float crispRSq = crispR * crispR;
            bool changed = false;

            for (int gz = minZ; gz <= maxZ; gz++)
            {
                int dz = gz - cz;
                for (int gx = minX; gx <= maxX; gx++)
                {
                    int dx = gx - cx;
                    if (dx * dx + dz * dz > crispRSq + 1e-4f)
                        continue;

                    if (ManualRoadMask[gx, gz] != maskValue)
                    {
                        ManualRoadMask[gx, gz] = maskValue;
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                if (maskValue != RoadMaskNone)
                    HasRoadEdits = true;
                else
                    RecomputeRoadEditFlag();
            }

            return changed;
        }

        private bool ApplyWaterBrush(
            byte maskValue,
            short targetStep,
            int cx,
            int cz,
            float radius,
            int minX,
            int maxX,
            int minZ,
            int maxZ)
        {
            float crispR = Math.Max(0.25f, radius - 0.5f);
            float crispRSq = crispR * crispR;
            bool changed = false;

            for (int gz = minZ; gz <= maxZ; gz++)
            {
                int dz = gz - cz;
                for (int gx = minX; gx <= maxX; gx++)
                {
                    int dx = gx - cx;
                    if (dx * dx + dz * dz > crispRSq + 1e-4f)
                        continue;

                    if (ManualWaterMask[gx, gz] != maskValue || ManualWaterTargetStep[gx, gz] != targetStep)
                    {
                        ManualWaterMask[gx, gz] = maskValue;
                        ManualWaterTargetStep[gx, gz] = targetStep;
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                if (maskValue != WaterMaskNone)
                    HasWaterEdits = true;
                else
                    RecomputeWaterEditFlag();
            }

            return changed;
        }

        private bool ApplyPropBrush(
            sbyte categoryMask,
            float density01,
            int cx,
            int cz,
            float radius,
            int minX,
            int maxX,
            int minZ,
            int maxZ)
        {
            float crispR = Math.Max(0.25f, radius - 0.5f);
            float crispRSq = crispR * crispR;
            float clampedDens = PerlinNoise2D.Clamp01(density01);
            bool changed = false;

            for (int gz = minZ; gz <= maxZ; gz++)
            {
                int dz = gz - cz;
                for (int gx = minX; gx <= maxX; gx++)
                {
                    int dx = gx - cx;
                    if (dx * dx + dz * dz > crispRSq + 1e-4f)
                        continue;

                    sbyte prevCat = ManualPropCategoryMask[gx, gz];
                    float prevDens = ManualPropDensityMask[gx, gz];
                    float nextDens = categoryMask == PropMaskErase
                        ? 0f
                        : (prevCat == categoryMask ? Math.Max(prevDens, clampedDens) : clampedDens);

                    if (prevCat != categoryMask || Math.Abs(prevDens - nextDens) > 1e-4f)
                    {
                        ManualPropCategoryMask[gx, gz] = categoryMask;
                        ManualPropDensityMask[gx, gz] = nextDens;
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                if (categoryMask != PropMaskNone)
                    HasPropEdits = true;
                else
                    RecomputePropEditFlag();
            }

            return changed;
        }

        private static float ComputeSmoothFalloff(int dx, int dz, float radius)
        {
            if (radius <= 1.01f)
                return (dx == 0 && dz == 0) ? 1.0f : 0f;

            float distSq = dx * dx + dz * dz;
            float rSq = radius * radius;
            if (distSq >= rSq)
                return 0f;

            float u = 1f - distSq / rSq;
            return u * u;
        }

        private OverlaySnapshot CaptureSnapshot()
        {
            // Store null for untouched layers so undo/redo snapshots don't allocate ~1.2 MB per untouched 256x256 stroke.
            return new OverlaySnapshot
            {
                Width2x2 = Width2x2,
                Depth2x2 = Depth2x2,
                HeightDeltaNorm = HasHeightEdits ? (float[,])HeightDeltaNorm.Clone() : null,
                SmoothBlendMask = HasHeightEdits ? (float[,])SmoothBlendMask.Clone() : null,
                BiomeOverride = HasBiomeEdits ? (sbyte[,])BiomeOverride.Clone() : null,
                ManualRoadMask = HasRoadEdits ? (byte[,])ManualRoadMask.Clone() : null,
                ManualWaterMask = HasWaterEdits ? (byte[,])ManualWaterMask.Clone() : null,
                ManualWaterTargetStep = HasWaterEdits ? (short[,])ManualWaterTargetStep.Clone() : null,
                ManualPropCategoryMask = HasPropEdits ? (sbyte[,])ManualPropCategoryMask.Clone() : null,
                ManualPropDensityMask = HasPropEdits ? (float[,])ManualPropDensityMask.Clone() : null
            };
        }

        private void RestoreSnapshot(OverlaySnapshot snap)
        {
            if (snap.Width2x2 == Width2x2 && snap.Depth2x2 == Depth2x2)
            {
                // Snap was already popped from undo/redo stack, so ownership of non-null arrays transfers directly without double-cloning.
                if (snap.HeightDeltaNorm != null)
                {
                    HeightDeltaNorm = snap.HeightDeltaNorm;
                    SmoothBlendMask = snap.SmoothBlendMask ?? new float[Width2x2, Depth2x2];
                }
                else if (HasHeightEdits)
                {
                    Array.Clear(HeightDeltaNorm, 0, HeightDeltaNorm.Length);
                    Array.Clear(SmoothBlendMask, 0, SmoothBlendMask.Length);
                }

                if (snap.BiomeOverride != null)
                {
                    BiomeOverride = snap.BiomeOverride;
                }
                else if (HasBiomeEdits)
                {
                    FillSByteGrid(BiomeOverride, BiomeNone);
                }

                if (snap.ManualRoadMask != null)
                {
                    ManualRoadMask = snap.ManualRoadMask;
                }
                else if (HasRoadEdits)
                {
                    Array.Clear(ManualRoadMask, 0, ManualRoadMask.Length);
                }

                if (snap.ManualWaterMask != null)
                {
                    ManualWaterMask = snap.ManualWaterMask;
                    ManualWaterTargetStep = snap.ManualWaterTargetStep ?? CreateFilledShortGrid(Width2x2, Depth2x2, WaterTargetStepAuto);
                }
                else if (HasWaterEdits)
                {
                    Array.Clear(ManualWaterMask, 0, ManualWaterMask.Length);
                    FillShortGrid(ManualWaterTargetStep, WaterTargetStepAuto);
                }

                if (snap.ManualPropCategoryMask != null)
                {
                    ManualPropCategoryMask = snap.ManualPropCategoryMask;
                    ManualPropDensityMask = snap.ManualPropDensityMask ?? new float[Width2x2, Depth2x2];
                }
                else if (HasPropEdits)
                {
                    FillSByteGrid(ManualPropCategoryMask, PropMaskNone);
                    Array.Clear(ManualPropDensityMask, 0, ManualPropDensityMask.Length);
                }
            }
            else
            {
                var newHeight = new float[Width2x2, Depth2x2];
                var newSmooth = new float[Width2x2, Depth2x2];
                var newBiome = CreateFilledSByteGrid(Width2x2, Depth2x2, BiomeNone);
                var newRoad = new byte[Width2x2, Depth2x2];
                var newWater = new byte[Width2x2, Depth2x2];
                var newWaterStep = CreateFilledShortGrid(Width2x2, Depth2x2, WaterTargetStepAuto);
                var newPropCat = CreateFilledSByteGrid(Width2x2, Depth2x2, PropMaskNone);
                var newPropDens = new float[Width2x2, Depth2x2];

                ResampleAll(
                    snap.HeightDeltaNorm, snap.SmoothBlendMask, snap.BiomeOverride, snap.ManualRoadMask,
                    snap.ManualWaterMask, snap.ManualWaterTargetStep, snap.ManualPropCategoryMask, snap.ManualPropDensityMask,
                    snap.Width2x2, snap.Depth2x2,
                    newHeight, newSmooth, newBiome, newRoad,
                    newWater, newWaterStep, newPropCat, newPropDens,
                    Width2x2, Depth2x2);

                HeightDeltaNorm = newHeight;
                SmoothBlendMask = newSmooth;
                BiomeOverride = newBiome;
                ManualRoadMask = newRoad;
                ManualWaterMask = newWater;
                ManualWaterTargetStep = newWaterStep;
                ManualPropCategoryMask = newPropCat;
                ManualPropDensityMask = newPropDens;
            }

            RecomputeEditFlags();
        }

        private static void ResampleAll(
            float[,] srcHeight,
            float[,] srcSmooth,
            sbyte[,] srcBiome,
            byte[,] srcRoad,
            byte[,] srcWater,
            short[,] srcWaterStep,
            sbyte[,] srcPropCat,
            float[,] srcPropDens,
            int srcW,
            int srcD,
            float[,] dstHeight,
            float[,] dstSmooth,
            sbyte[,] dstBiome,
            byte[,] dstRoad,
            byte[,] dstWater,
            short[,] dstWaterStep,
            sbyte[,] dstPropCat,
            float[,] dstPropDens,
            int dstW,
            int dstD)
        {
            // Center-anchored 1:1 cell crop/pad so changing Width or Depth cleanly crops or extends the board
            // without stretching or squishing painted strokes!
            int offsetX = (dstW - srcW) / 2;
            int offsetZ = (dstD - srcD) / 2;

            for (int gz = 0; gz < dstD; gz++)
            {
                int sz = gz - offsetZ;
                if ((uint)sz >= (uint)srcD)
                    continue;

                for (int gx = 0; gx < dstW; gx++)
                {
                    int sx = gx - offsetX;
                    if ((uint)sx >= (uint)srcW)
                        continue;

                    if (srcHeight != null) dstHeight[gx, gz] = srcHeight[sx, sz];
                    if (srcSmooth != null) dstSmooth[gx, gz] = srcSmooth[sx, sz];
                    if (srcPropDens != null) dstPropDens[gx, gz] = srcPropDens[sx, sz];
                    if (srcBiome != null) dstBiome[gx, gz] = srcBiome[sx, sz];
                    if (srcRoad != null) dstRoad[gx, gz] = srcRoad[sx, sz];
                    if (srcWater != null) dstWater[gx, gz] = srcWater[sx, sz];
                    if (srcWaterStep != null) dstWaterStep[gx, gz] = srcWaterStep[sx, sz];
                    if (srcPropCat != null) dstPropCat[gx, gz] = srcPropCat[sx, sz];
                }
            }
        }

        private static sbyte[,] CreateFilledSByteGrid(int w, int d, sbyte fillValue)
        {
            var grid = new sbyte[w, d];
            FillSByteGrid(grid, fillValue);
            return grid;
        }

        private static void FillSByteGrid(sbyte[,] grid, sbyte fillValue)
        {
            int w = grid.GetLength(0);
            int d = grid.GetLength(1);
            for (int gz = 0; gz < d; gz++)
                for (int gx = 0; gx < w; gx++)
                    grid[gx, gz] = fillValue;
        }

        private static short[,] CreateFilledShortGrid(int w, int d, short fillValue)
        {
            var grid = new short[w, d];
            FillShortGrid(grid, fillValue);
            return grid;
        }

        private static void FillShortGrid(short[,] grid, short fillValue)
        {
            int w = grid.GetLength(0);
            int d = grid.GetLength(1);
            for (int gz = 0; gz < d; gz++)
                for (int gx = 0; gx < w; gx++)
                    grid[gx, gz] = fillValue;
        }

        private void RecomputeEditFlags()
        {
            RecomputeHeightEditFlag();
            RecomputeBiomeEditFlag();
            RecomputeRoadEditFlag();
            RecomputeWaterEditFlag();
            RecomputePropEditFlag();
        }

        private void RecomputeHeightEditFlag()
        {
            HasHeightEdits = false;
            if (HeightDeltaNorm == null) return;
            for (int gz = 0; gz < Depth2x2; gz++)
            {
                for (int gx = 0; gx < Width2x2; gx++)
                {
                    if (Math.Abs(HeightDeltaNorm[gx, gz]) > 1e-5f)
                    {
                        HasHeightEdits = true;
                        return;
                    }
                }
            }
        }

        private void RecomputeBiomeEditFlag()
        {
            HasBiomeEdits = false;
            if (BiomeOverride == null) return;
            for (int gz = 0; gz < Depth2x2; gz++)
            {
                for (int gx = 0; gx < Width2x2; gx++)
                {
                    if (BiomeOverride[gx, gz] != BiomeNone)
                    {
                        HasBiomeEdits = true;
                        return;
                    }
                }
            }
        }

        private void RecomputeRoadEditFlag()
        {
            HasRoadEdits = false;
            if (ManualRoadMask == null) return;
            for (int gz = 0; gz < Depth2x2; gz++)
            {
                for (int gx = 0; gx < Width2x2; gx++)
                {
                    if (ManualRoadMask[gx, gz] != RoadMaskNone)
                    {
                        HasRoadEdits = true;
                        return;
                    }
                }
            }
        }

        private void RecomputeWaterEditFlag()
        {
            HasWaterEdits = false;
            if (ManualWaterMask == null) return;
            for (int gz = 0; gz < Depth2x2; gz++)
            {
                for (int gx = 0; gx < Width2x2; gx++)
                {
                    if (ManualWaterMask[gx, gz] != WaterMaskNone)
                    {
                        HasWaterEdits = true;
                        return;
                    }
                }
            }
        }

        private void RecomputePropEditFlag()
        {
            HasPropEdits = false;
            if (ManualPropCategoryMask == null) return;
            for (int gz = 0; gz < Depth2x2; gz++)
            {
                for (int gx = 0; gx < Width2x2; gx++)
                {
                    if (ManualPropCategoryMask[gx, gz] != PropMaskNone)
                    {
                        HasPropEdits = true;
                        return;
                    }
                }
            }
        }
    }
}
