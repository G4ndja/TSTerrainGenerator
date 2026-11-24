using System;
using System.Collections.Generic;

namespace TSTerrainGenerator.Core
{
    public struct TerrainCell2x2
    {
        public int GridX;
        public int GridZ;
        public float NormalizedHeight;
        public int ElevationStep;
        public float WorldY;
        public BiomeId ResolvedBiome;
        public float SecondaryBlendWeight;
        public float Temperature01;
        public float Moisture01;
        public SurfaceTile2x2Def TopTile;
        public byte RotationCode;
        public bool IsWater;
        public bool IsManualWater;
        public WaterBodyKind WaterKind;
        public int ColumnStackCount;
        public bool IsRoad;
        public bool IsManualRoad;
        public bool IsRoadShoulder;
        public RoadTileDef RoadTile;
        public RoadMaterial RoadMaterial;

        public int TopStep => ElevationStep;
    }

    public struct PlacedTile2x2
    {
        public string TileGuid;
        public BiomeId Biome;
        public int GridX;
        public int GridZ;
        public int ElevationStep;
        public float RelX;
        public float RelY;
        public float RelZ;
        public byte RotationCode;
    }

    public sealed class TerrainGenerationResult
    {
        public const float TileFootprintUnits = 2.0f;
        public const float TileStepHeightUnits = 0.5f;

        public TerrainGenSettings SettingsSnapshot { get; }
        public int Width2x2 { get; }
        public int Depth2x2 { get; }
        public TerrainCell2x2[,] Cells { get; }
        public List<PlacedTile2x2> PlacedTiles { get; }
        public List<PropPlacement> Props { get; }
        public Dictionary<BiomeId, int> BiomeCellCounts { get; }
        public float[,] BaseNormalizedHeightGrid { get; }
        public float[,] NormalizedHeightGrid { get; }
        public byte[,] CellPropPreviewCategory { get; }
        public byte[,] CellPropCount { get; }
        public int WaterCellCount { get; set; }
        public int ManualWaterCellCount { get; set; }
        public int RoadCellCount { get; set; }
        public int TotalPropCount { get; set; }
        public int TreePropCount { get; set; }
        public int GrassPropCount { get; set; }
        public int RockPropCount { get; set; }
        public int DebrisPropCount { get; set; }
        public int MinElevationStep { get; set; }
        public int MaxElevationStep { get; set; }
        public int UniqueTileAssetCount { get; set; }
        public int UniquePropAssetCount { get; set; }

        public int SurfaceCellCount => Width2x2 * Depth2x2;
        public int TotalPlacedTileCount => PlacedTiles.Count;
        public int TotalPlaceableCount => PlacedTiles.Count + Props.Count;
        public float WorldWidthUnits => Width2x2 * TileFootprintUnits;
        public float WorldDepthUnits => Depth2x2 * TileFootprintUnits;
        public float MaxWorldHeightUnits => MaxElevationStep * TileStepHeightUnits;

        public TerrainGenerationResult(TerrainGenSettings settings, int width2x2, int depth2x2)
        {
            SettingsSnapshot = settings;
            Width2x2 = width2x2;
            Depth2x2 = depth2x2;
            Cells = new TerrainCell2x2[width2x2, depth2x2];
            BaseNormalizedHeightGrid = new float[width2x2, depth2x2];
            NormalizedHeightGrid = new float[width2x2, depth2x2];
            CellPropPreviewCategory = new byte[width2x2, depth2x2];
            CellPropCount = new byte[width2x2, depth2x2];
            PlacedTiles = new List<PlacedTile2x2>(width2x2 * depth2x2 * 2);
            Props = new List<PropPlacement>(width2x2 * depth2x2);
            BiomeCellCounts = new Dictionary<BiomeId, int>();
        }

        /// <summary>
        /// Renders a 2D preview pixel buffer (Width2x2 * Depth2x2) for the UI RawImage / Texture2D.
        /// Highlights painted/procedural water, medieval roads with subtle borders, and prop dots when ShowPropsOnPreview is enabled.
        /// </summary>
        public RgbColor[] RenderPreviewPixels(PreviewRenderMode mode)
        {
            var pixels = new RgbColor[Width2x2 * Depth2x2];
            int stepSpan = Math.Max(1, MaxElevationStep - MinElevationStep);
            bool showPropDots = SettingsSnapshot != null && SettingsSnapshot.EnableProps && SettingsSnapshot.ShowPropsOnPreview;

            for (int gz = 0; gz < Depth2x2; gz++)
            {
                for (int gx = 0; gx < Width2x2; gx++)
                {
                    ref TerrainCell2x2 cell = ref Cells[gx, gz];
                    int idx = gz * Width2x2 + gx;

                    bool isRoadBorder = false;
                    if (cell.IsRoad)
                    {
                        isRoadBorder =
                            (gx > 0 && !Cells[gx - 1, gz].IsRoad) ||
                            (gx + 1 < Width2x2 && !Cells[gx + 1, gz].IsRoad) ||
                            (gz > 0 && !Cells[gx, gz - 1].IsRoad) ||
                            (gz + 1 < Depth2x2 && !Cells[gx, gz + 1].IsRoad);
                    }

                    bool isWaterShoreEdge = false;
                    if (cell.IsWater)
                    {
                        isWaterShoreEdge =
                            (gx > 0 && !Cells[gx - 1, gz].IsWater) ||
                            (gx + 1 < Width2x2 && !Cells[gx + 1, gz].IsWater) ||
                            (gz > 0 && !Cells[gx, gz - 1].IsWater) ||
                            (gz + 1 < Depth2x2 && !Cells[gx, gz + 1].IsWater);
                    }

                    if (mode == PreviewRenderMode.Heightmap)
                    {
                        float h = (cell.ElevationStep - MinElevationStep) / (float)stepSpan;
                        byte v = (byte)Math.Clamp((int)Math.Round(28 + h * 220f), 0, 255);
                        RgbColor heightCol;
                        if (cell.IsWater)
                        {
                            // Distinct water tones by WaterBodyKind on heightmap too
                            switch (cell.WaterKind)
                            {
                                case WaterBodyKind.Stream:
                                    heightCol = RgbColor.Lerp(new RgbColor(72, 168, 224), new RgbColor(138, 222, 255), h);
                                    break;
                                case WaterBodyKind.River:
                                    heightCol = RgbColor.Lerp(new RgbColor(40, 126, 212), new RgbColor(86, 174, 242), h);
                                    break;
                                case WaterBodyKind.Lake:
                                    heightCol = new RgbColor(30, 96, 174);
                                    break;
                                default:
                                    heightCol = new RgbColor(46, 118, 192);
                                    break;
                            }
                        }
                        else
                        {
                            heightCol = new RgbColor(v, v, (byte)Math.Min(255, v + 10));
                        }

                        if (cell.IsRoad)
                        {
                            var mat = RoadCatalog.GetMaterial(cell.RoadMaterial);
                            RgbColor roadTint = isRoadBorder ? mat.BorderColor : new RgbColor(236, 188, 102);
                            pixels[idx] = RgbColor.Lerp(heightCol, roadTint, isRoadBorder ? 0.48f : 0.42f);
                        }
                        else
                        {
                            pixels[idx] = heightCol;
                        }
                        continue;
                    }

                    if (mode == PreviewRenderMode.BiomeMask)
                    {
                        RgbColor maskCol;
                        if (cell.IsRoad)
                        {
                            var mat = RoadCatalog.GetMaterial(cell.RoadMaterial);
                            maskCol = isRoadBorder
                                ? RgbColor.Lerp(mat.PreviewColor, mat.BorderColor, 0.34f)
                                : mat.PreviewColor;
                        }
                        else if (cell.IsWater)
                        {
                            RgbColor waterMaskCol = GetWaterPreviewColor(cell.WaterKind, 0.5f);
                            maskCol = isWaterShoreEdge
                                ? RgbColor.Lerp(waterMaskCol, new RgbColor(126, 204, 244), 0.25f)
                                : waterMaskCol;
                        }
                        else
                        {
                            maskCol = BiomeCatalog.GetBiome(cell.ResolvedBiome).AccentColor;
                        }

                        if (showPropDots && !cell.IsRoad && CellPropCount[gx, gz] > 0)
                            maskCol = ApplyPropPreviewDot(maskCol, (PropCategory)CellPropPreviewCategory[gx, gz], CellPropCount[gx, gz], 0.55f);

                        pixels[idx] = maskCol;
                        continue;
                    }

                    RgbColor baseCol;
                    if (cell.IsRoad)
                    {
                        var mat = RoadCatalog.GetMaterial(cell.RoadMaterial);
                        baseCol = cell.RoadTile != null ? cell.RoadTile.PreviewColor : mat.PreviewColor;
                        if (isRoadBorder)
                            baseCol = RgbColor.Lerp(baseCol, mat.BorderColor, 0.28f);
                    }
                    else if (cell.IsWater)
                    {
                        float h = (cell.ElevationStep - MinElevationStep) / (float)stepSpan;
                        RgbColor waterCol = GetWaterPreviewColor(cell.WaterKind, h);
                        if (isWaterShoreEdge)
                            waterCol = RgbColor.Lerp(waterCol, new RgbColor(128, 206, 244), cell.WaterKind == WaterBodyKind.Stream ? 0.16f : 0.22f);
                        baseCol = waterCol;
                    }
                    else
                    {
                        baseCol = cell.TopTile != null
                            ? cell.TopTile.PreviewColor
                            : BiomeCatalog.GetBiome(cell.ResolvedBiome).AccentColor;
                    }

                    int hL = Cells[Math.Max(0, gx - 1), gz].ElevationStep;
                    int hR = Cells[Math.Min(Width2x2 - 1, gx + 1), gz].ElevationStep;
                    int hD = Cells[gx, Math.Max(0, gz - 1)].ElevationStep;
                    int hU = Cells[gx, Math.Min(Depth2x2 - 1, gz + 1)].ElevationStep;

                    float dx = (hR - hL) * 0.5f;
                    float dz = (hU - hD) * 0.5f;

                    float shade = 1.0f + (-dx * 0.11f + dz * 0.11f);
                    float elevBoost = ((cell.ElevationStep - MinElevationStep) / (float)stepSpan - 0.4f) * 0.18f;
                    float finalFactor = PerlinNoise2D.Clamp(shade + elevBoost, 0.58f, 1.32f);

                    if (cell.IsWater)
                        finalFactor = cell.IsManualWater ? PerlinNoise2D.Clamp(0.92f + (-dx * 0.06f + dz * 0.06f), 0.84f, 1.12f) : 0.96f;

                    RgbColor shadedCol = baseCol.Scale(finalFactor);

                    if (showPropDots && !cell.IsRoad && CellPropCount[gx, gz] > 0)
                        shadedCol = ApplyPropPreviewDot(shadedCol, (PropCategory)CellPropPreviewCategory[gx, gz], CellPropCount[gx, gz], 1.0f);

                    pixels[idx] = shadedCol;
                }
            }

            return pixels;
        }

        private static RgbColor GetWaterPreviewColor(WaterBodyKind kind, float elevNorm01)
        {
            switch (kind)
            {
                case WaterBodyKind.Stream:
                    return RgbColor.Lerp(new RgbColor(76, 178, 232), new RgbColor(112, 204, 246), elevNorm01 * 0.55f);
                case WaterBodyKind.River:
                    return RgbColor.Lerp(new RgbColor(42, 132, 220), new RgbColor(64, 156, 236), elevNorm01 * 0.45f);
                case WaterBodyKind.Lake:
                    return new RgbColor(32, 98, 178);
                case WaterBodyKind.Natural:
                default:
                    return BiomeCatalog.WaterTile2x2.PreviewColor;
            }
        }

        private static RgbColor ApplyPropPreviewDot(RgbColor baseColor, PropCategory cat, byte count, float strengthScale)
        {
            RgbColor dotCol = PropCatalog.GetCategoryPreviewColor(cat);
            float baseWeight;
            switch (cat)
            {
                case PropCategory.Trees: baseWeight = count >= 2 ? 0.46f : 0.38f; break;
                case PropCategory.Rocks: baseWeight = 0.30f; break;
                case PropCategory.Debris: baseWeight = 0.28f; break;
                case PropCategory.Grass: baseWeight = 0.18f; break;
                default: baseWeight = 0.22f; break;
            }
            return RgbColor.Lerp(baseColor, dotCol, PerlinNoise2D.Clamp01(baseWeight * strengthScale));
        }
    }

    /// <summary>
    /// Procedural 2x2 surface terrain generator driven by multi-octave Perlin noise, relief shaping,
    /// multi-mode biome blending, user paint overlays, and medieval road generation with embankment/cut grading.
    /// </summary>
    public static class TerrainGeneratorEngine
    {
        public static string GetWaterBodyKindNameRu(WaterBodyKind kind) => TerrainPaintOverlay.GetWaterBodyKindNameRu(kind);

        public static TerrainGenerationResult Generate(TerrainGenSettings settings, TerrainPaintOverlay overlay = null)
        {
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));

            settings.ClampAndValidate();

            int w = settings.GridWidth2x2;
            int d = settings.GridDepth2x2;

            if (overlay != null)
                overlay.EnsureSize(w, d);

            var result = new TerrainGenerationResult(settings, w, d);

            var elevationNoise = new PerlinNoise2D(settings.Seed);
            var ridgeDetailNoise = new PerlinNoise2D(settings.Seed ^ 0x2C1B3C6D);
            var biomePrimaryNoise = new PerlinNoise2D(settings.Seed ^ 0x5851F42D);
            var biomeMoistureNoise = new PerlinNoise2D(settings.Seed ^ 0x14057B7E);
            var tileMicroNoise = new PerlinNoise2D(settings.Seed ^ 0x7F4A7C15);

            var combinedHeight = new float[w, d];
            var stepFloat = new float[w, d];
            var waterMask = new bool[w, d];
            var isManualWater = new bool[w, d];
            var manualWaterKind = new WaterBodyKind[w, d];
            var forcedDry = new bool[w, d];
            bool applyHeightOverlay = overlay != null && overlay.HasHeightEdits;
            bool applyBiomeOverlay = overlay != null && overlay.HasBiomeEdits;
            bool applyWaterOverlay = overlay != null && overlay.HasWaterEdits;

            // Pass 1a: Evaluate base procedural Perlin heightfield, apply overlay height deltas, and preliminary water mask
            for (int gz = 0; gz < d; gz++)
            {
                float nz = d > 1 ? gz / (float)(d - 1) : 0.5f;
                for (int gx = 0; gx < w; gx++)
                {
                    float nx = w > 1 ? gx / (float)(w - 1) : 0.5f;

                    float baseH01 = EvaluateNormalizedElevation(
                        settings,
                        elevationNoise,
                        ridgeDetailNoise,
                        gx,
                        gz,
                        nx,
                        nz);

                    result.BaseNormalizedHeightGrid[gx, gz] = baseH01;

                    float h01 = applyHeightOverlay
                        ? PerlinNoise2D.Clamp01(baseH01 + overlay.HeightDeltaNorm[gx, gz])
                        : baseH01;

                    combinedHeight[gx, gz] = h01;
                    stepFloat[gx, gz] = h01 * settings.MaxElevationSteps;

                    int preStep = settings.MaxElevationSteps > 0
                        ? Math.Clamp((int)Math.Round(stepFloat[gx, gz]), 0, settings.MaxElevationSteps)
                        : 0;
                    waterMask[gx, gz] = settings.EnableWaterLevel && preStep <= settings.WaterLevelStep;
                }
            }

            // Pass 1a-water: Apply painted Stream / River / Lake / WaterErase BEFORE road pathfinding
            // so A* auto-roads avoid painted water (unless RoadAllowBridgesOverWater is enabled).
            int maxWaterTargetStep = 0;
            if (applyWaterOverlay)
            {
                maxWaterTargetStep = ApplyManualWaterOverlay(
                    settings,
                    overlay,
                    combinedHeight,
                    stepFloat,
                    waterMask,
                    isManualWater,
                    manualWaterKind,
                    forcedDry,
                    w,
                    d);
            }

            // Pass 1b: Generate auto-roads, merge manual road paint/erase overlay, smooth road profile & grade shoulders
            RoadNetworkResult roadNet = RoadGenerator.Generate(settings, combinedHeight, waterMask, overlay, stepFloat);
            bool hasRoads = roadNet.HasAnyRoads;

            int maxAllowedStep = Math.Max(settings.MaxElevationSteps, maxWaterTargetStep);
            if (hasRoads)
                maxAllowedStep = Math.Max(maxAllowedStep, Math.Max(settings.MaxElevationSteps, 0) + Math.Max(0, settings.RoadElevationOffsetSteps));
            maxAllowedStep = Math.Min(36, Math.Max(0, maxAllowedStep));

            int minStep = int.MaxValue;
            int maxStep = int.MinValue;

            // Pass 1c: Final elevation steps, biomes (with overlay overrides), and 2x2 surface / road tile selection
            for (int gz = 0; gz < d; gz++)
            {
                float nz = d > 1 ? gz / (float)(d - 1) : 0.5f;
                for (int gx = 0; gx < w; gx++)
                {
                    float nx = w > 1 ? gx / (float)(w - 1) : 0.5f;

                    bool isRoad = hasRoads && roadNet.IsRoad[gx, gz];
                    bool isManualRoad = hasRoads && roadNet.IsManualRoad[gx, gz];
                    bool isRoadShoulder = hasRoads && roadNet.IsRoadShoulder[gx, gz];

                    float continuousStep = hasRoads
                        ? roadNet.FinalStepFloat[gx, gz]
                        : stepFloat[gx, gz];

                    int step = maxAllowedStep > 0
                        ? Math.Clamp((int)Math.Round(continuousStep), 0, maxAllowedStep)
                        : 0;

                    bool isWater = false;
                    bool cellManualWater = false;
                    WaterBodyKind cellWaterKind = WaterBodyKind.None;
                    if (!isRoad)
                    {
                        if (forcedDry[gx, gz])
                        {
                            isWater = false;
                            if (settings.EnableWaterLevel && step <= settings.WaterLevelStep)
                                step = Math.Min(Math.Max(maxAllowedStep, settings.WaterLevelStep + 1), settings.WaterLevelStep + 1);
                        }
                        else if (isManualWater[gx, gz])
                        {
                            isWater = true;
                            cellManualWater = true;
                            cellWaterKind = manualWaterKind[gx, gz];
                        }
                        else if (settings.EnableWaterLevel && step <= settings.WaterLevelStep)
                        {
                            step = settings.WaterLevelStep;
                            isWater = true;
                            cellWaterKind = WaterBodyKind.Natural;
                        }
                    }

                    float normHeightForGrid;
                    if (settings.MaxElevationSteps > 0)
                    {
                        normHeightForGrid = PerlinNoise2D.Clamp01(continuousStep / settings.MaxElevationSteps);
                    }
                    else
                    {
                        normHeightForGrid = combinedHeight[gx, gz];
                    }

                    result.NormalizedHeightGrid[gx, gz] = normHeightForGrid;

                    float effectiveNormHeight = settings.MaxElevationSteps > 0
                        ? PerlinNoise2D.Clamp01(step / (float)settings.MaxElevationSteps)
                        : 0f;

                    BiomeId resolvedBiome = ResolveBiomeForCell(
                        settings,
                        biomePrimaryNoise,
                        biomeMoistureNoise,
                        gx,
                        gz,
                        nx,
                        nz,
                        effectiveNormHeight,
                        out float secondaryBlendWeight,
                        out float temp01,
                        out float moist01);

                    if (applyBiomeOverlay)
                    {
                        sbyte ovBiome = overlay.BiomeOverride[gx, gz];
                        if (BiomeCatalog.IsValidBiomeId(ovBiome))
                        {
                            resolvedBiome = (BiomeId)ovBiome;
                            secondaryBlendWeight = 0f;
                        }
                    }

                    SurfaceTile2x2Def topTile;
                    RoadTileDef roadTile = null;
                    byte rotCode;

                    if (isRoad)
                    {
                        int mask4 = ComputeRoadNeighborMask4(roadNet.IsRoad, gx, gz, w, d);
                        roadTile = RoadCatalog.SelectRoadTile(
                            settings.RoadMaterial,
                            mask4,
                            settings.Seed,
                            gx,
                            gz,
                            settings.RandomizeTileRotation,
                            out rotCode);
                        topTile = roadTile.AsSurfaceTileDef;
                    }
                    else if (isWater)
                    {
                        topTile = BiomeCatalog.WaterTile2x2;
                        rotCode = settings.RandomizeTileRotation
                            ? PerlinNoise2D.HashRotation90Code(settings.Seed, gx, gz, 23)
                            : (byte)0;
                    }
                    else
                    {
                        float micro01 = PerlinNoise2D.Clamp01(
                            tileMicroNoise.Sample01(gx * 0.42f, gz * 0.42f) * 0.65f +
                            PerlinNoise2D.Hash01(settings.Seed, gx, gz, 11) * 0.35f);
                        topTile = BiomeCatalog.SelectTileForBiome(resolvedBiome, effectiveNormHeight, micro01);
                        rotCode = settings.RandomizeTileRotation
                            ? PerlinNoise2D.HashRotation90Code(settings.Seed, gx, gz, 23)
                            : (byte)0;
                    }

                    result.Cells[gx, gz] = new TerrainCell2x2
                    {
                        GridX = gx,
                        GridZ = gz,
                        NormalizedHeight = normHeightForGrid,
                        ElevationStep = step,
                        WorldY = step * TerrainGenerationResult.TileStepHeightUnits,
                        ResolvedBiome = resolvedBiome,
                        SecondaryBlendWeight = secondaryBlendWeight,
                        Temperature01 = temp01,
                        Moisture01 = moist01,
                        TopTile = topTile,
                        RotationCode = rotCode,
                        IsWater = isWater,
                        IsManualWater = cellManualWater,
                        WaterKind = cellWaterKind,
                        ColumnStackCount = 1,
                        IsRoad = isRoad,
                        IsManualRoad = isManualRoad,
                        IsRoadShoulder = isRoadShoulder,
                        RoadTile = roadTile,
                        RoadMaterial = settings.RoadMaterial
                    };

                    if (step < minStep) minStep = step;
                    if (step > maxStep) maxStep = step;

                    if (isRoad)
                        result.RoadCellCount++;

                    if (isWater)
                    {
                        result.WaterCellCount++;
                        if (cellManualWater)
                            result.ManualWaterCellCount++;
                    }
                    else
                    {
                        result.BiomeCellCounts.TryGetValue(resolvedBiome, out int prevCount);
                        result.BiomeCellCounts[resolvedBiome] = prevCount + 1;
                    }
                }
            }

            result.MinElevationStep = minStep == int.MaxValue ? 0 : minStep;
            result.MaxElevationStep = maxStep == int.MinValue ? 0 : maxStep;

            // Pass 2: Build 2x2 tile placement list with full 8-neighbor 1-slab under-support
            // (covering raised road embankments, recessed road cut banks, shoreline banks, mountain stream waterfalls / perched lakes,
            // AND double-stacked half-thickness Cobblestone + Rock foundation so ZERO vertical gaps ever appear).
            var uniqueGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int extraOverlap = Math.Max(0, settings.UnderSlabOverlapLayers - 1);

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    ref TerrainCell2x2 cell = ref result.Cells[gx, gz];
                    int topStep = cell.ElevationStep;
                    int bottomStep = topStep;

                    if (settings.FillVerticalGaps && topStep > 0)
                    {
                        int minNeighborStep = topStep;

                        // Check all 8 neighbors (4 orthogonal + 4 diagonal) so neither edge nor corner transitions leave holes
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            int nz = gz + dz;
                            if (nz < 0 || nz >= d)
                                continue;

                            for (int dx = -1; dx <= 1; dx++)
                            {
                                if (dx == 0 && dz == 0)
                                    continue;

                                int nx = gx + dx;
                                if (nx < 0 || nx >= w)
                                    continue;

                                ref TerrainCell2x2 nb = ref result.Cells[nx, nz];
                                int nbEffectiveStep = nb.ElevationStep;

                                // If a non-water (land/road) cell borders a water cell, extend 1 step below the water surface
                                // so shoreline banks and road causeway piers seal cleanly beneath the water tile edge.
                                if (!cell.IsWater && nb.IsWater && nbEffectiveStep > 0)
                                    nbEffectiveStep = nbEffectiveStep - 1;

                                if (nbEffectiveStep < minNeighborStep)
                                    minNeighborStep = nbEffectiveStep;
                            }
                        }

                        // Whenever this cell is higher than ANY neighbor by >= 1 slab (topStep > minNeighborStep),
                        // place supporting slabs down to minNeighborStep (or minNeighborStep - extraOverlap).
                        if (topStep > minNeighborStep)
                        {
                            int desiredBottom = Math.Max(0, minNeighborStep - extraOverlap);
                            int maxAllowedDrop = Math.Max(1, settings.MaxColumnStackCap - 1);
                            bottomStep = Math.Max(desiredBottom, topStep - maxAllowedDrop);
                        }
                    }

                    int stackCount = 0;
                    float relX = gx * TerrainGenerationResult.TileFootprintUnits;
                    float relZ = gz * TerrainGenerationResult.TileFootprintUnits;

                    bool isHalfThicknessRoad = cell.IsRoad && cell.RoadTile != null && cell.RoadTile.IsHalfThickness;

                    if (isHalfThicknessRoad)
                    {
                        // Half-thickness tiles (Cobblestone, ExtY=0.125, thickness 0.25u):
                        // 1. Place full-thickness rock foundation slabs for all under-support steps (bottomStep .. topStep - 1)
                        var matDef = RoadCatalog.GetMaterial(cell.RoadMaterial);
                        string foundationGuid = !string.IsNullOrEmpty(matDef.FoundationGuid)
                            ? matDef.FoundationGuid
                            : RoadCatalog.RockFoundationGuid;

                        for (int s = bottomStep; s < topStep; s++)
                        {
                            result.PlacedTiles.Add(new PlacedTile2x2
                            {
                                TileGuid = foundationGuid,
                                Biome = cell.ResolvedBiome,
                                GridX = gx,
                                GridZ = gz,
                                ElevationStep = s,
                                RelX = relX,
                                RelY = s * TerrainGenerationResult.TileStepHeightUnits,
                                RelZ = relZ,
                                RotationCode = cell.RotationCode
                            });
                            stackCount++;
                            uniqueGuids.Add(foundationGuid);
                        }

                        // 2. At topStep S, stack TWO half-thickness Cobblestone tiles:
                        //    - Lower half at RelY = S*0.5f        -> occupies [S*0.5f, S*0.5f + 0.25f]
                        //    - Upper half at RelY = S*0.5f + 0.25f -> occupies [S*0.5f + 0.25f, S*0.5f + 0.5f]
                        //    Top surface is 100% flush with normal 0.5u tiles at S*0.5f + 0.5f with ZERO vertical gaps!
                        float baseY = topStep * TerrainGenerationResult.TileStepHeightUnits;
                        result.PlacedTiles.Add(new PlacedTile2x2
                        {
                            TileGuid = cell.RoadTile.Guid,
                            Biome = cell.ResolvedBiome,
                            GridX = gx,
                            GridZ = gz,
                            ElevationStep = topStep,
                            RelX = relX,
                            RelY = baseY,
                            RelZ = relZ,
                            RotationCode = cell.RotationCode
                        });
                        result.PlacedTiles.Add(new PlacedTile2x2
                        {
                            TileGuid = cell.RoadTile.Guid,
                            Biome = cell.ResolvedBiome,
                            GridX = gx,
                            GridZ = gz,
                            ElevationStep = topStep,
                            RelX = relX,
                            RelY = baseY + 0.25f,
                            RelZ = relZ,
                            RotationCode = cell.RotationCode
                        });
                        stackCount += 2;
                        uniqueGuids.Add(cell.RoadTile.Guid);
                    }
                    else
                    {
                        for (int s = bottomStep; s <= topStep; s++)
                        {
                            result.PlacedTiles.Add(new PlacedTile2x2
                            {
                                TileGuid = cell.TopTile.Guid,
                                Biome = cell.ResolvedBiome,
                                GridX = gx,
                                GridZ = gz,
                                ElevationStep = s,
                                RelX = relX,
                                RelY = s * TerrainGenerationResult.TileStepHeightUnits,
                                RelZ = relZ,
                                RotationCode = cell.RotationCode
                            });
                            stackCount++;
                        }
                        uniqueGuids.Add(cell.TopTile.Guid);
                    }

                    cell.ColumnStackCount = stackCount;
                }
            }

            result.UniqueTileAssetCount = uniqueGuids.Count;

            // Pass 3: Populate procedural & brush-painted Medieval Fantasy biome props flush on 2x2 top surfaces
            PropGenerator.PopulateProps(result, settings, overlay);

            return result;
        }

        private static int ApplyManualWaterOverlay(
            TerrainGenSettings settings,
            TerrainPaintOverlay overlay,
            float[,] combinedHeight,
            float[,] stepFloat,
            bool[,] waterMask,
            bool[,] isManualWater,
            WaterBodyKind[,] manualWaterKind,
            bool[,] forcedDry,
            int w,
            int d)
        {
            byte[,] mask = overlay.ManualWaterMask;
            short[,] targetSteps = overlay.ManualWaterTargetStep;
            var channelCells = new List<(int x, int z)>(128);
            var bankSeeds = new List<(int x, int z, byte kind)>(128);
            int maxTargetStep = 0;

            // Precompute fallback lake elevation for any lake cells that didn't specify a concrete ManualWaterTargetStep
            var visitedLake = new bool[w, d];
            var resolvedLakeStep = new int[w, d];
            for (int gz = 0; gz < d; gz++)
                for (int gx = 0; gx < w; gx++)
                    resolvedLakeStep[gx, gz] = -1;

            int[] orthoDx = { 0, 1, 0, -1 };
            int[] orthoDz = { 1, 0, -1, 0 };

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (mask[gx, gz] != TerrainPaintOverlay.WaterMaskLake || visitedLake[gx, gz])
                        continue;

                    if (targetSteps[gx, gz] != TerrainPaintOverlay.WaterTargetStepAuto)
                    {
                        int concrete = Math.Clamp((int)targetSteps[gx, gz], 0, 36);
                        resolvedLakeStep[gx, gz] = concrete;
                        visitedLake[gx, gz] = true;
                        continue;
                    }

                    // BFS connected auto-elevation lake patch so it gets a single flat water surface
                    var comp = new List<(int x, int z)>();
                    var queue = new Queue<(int x, int z)>();
                    visitedLake[gx, gz] = true;
                    queue.Enqueue((gx, gz));
                    float sumH = 0f;
                    int explicitStep = -1;

                    while (queue.Count > 0)
                    {
                        var cur = queue.Dequeue();
                        comp.Add(cur);
                        sumH += stepFloat[cur.x, cur.z];
                        if (targetSteps[cur.x, cur.z] != TerrainPaintOverlay.WaterTargetStepAuto)
                            explicitStep = Math.Clamp((int)targetSteps[cur.x, cur.z], 0, 36);

                        for (int dir = 0; dir < 4; dir++)
                        {
                            int nx = cur.x + orthoDx[dir];
                            int nz = cur.z + orthoDz[dir];
                            if ((uint)nx >= (uint)w || (uint)nz >= (uint)d) continue;
                            if (visitedLake[nx, nz] || mask[nx, nz] != TerrainPaintOverlay.WaterMaskLake) continue;
                            visitedLake[nx, nz] = true;
                            queue.Enqueue((nx, nz));
                        }
                    }

                    int flatStep = explicitStep >= 0
                        ? explicitStep
                        : Math.Max(0, (int)Math.Round(sumH / Math.Max(1, comp.Count) - 1.0f));

                    for (int i = 0; i < comp.Count; i++)
                        resolvedLakeStep[comp[i].x, comp[i].z] = flatStep;
                }
            }

            // Apply erase, lake, stream, and river edits
            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    byte m = mask[gx, gz];
                    if (m == TerrainPaintOverlay.WaterMaskNone)
                        continue;

                    if (m == TerrainPaintOverlay.WaterMaskErase)
                    {
                        forcedDry[gx, gz] = true;
                        waterMask[gx, gz] = false;
                        if (settings.EnableWaterLevel && stepFloat[gx, gz] < settings.WaterLevelStep + 1f)
                            stepFloat[gx, gz] = settings.WaterLevelStep + 1f;
                    }
                    else if (m == TerrainPaintOverlay.WaterMaskLake)
                    {
                        int lakeStep = resolvedLakeStep[gx, gz] >= 0
                            ? resolvedLakeStep[gx, gz]
                            : Math.Max(0, (int)Math.Round(stepFloat[gx, gz] - 1f));
                        stepFloat[gx, gz] = lakeStep;
                        waterMask[gx, gz] = true;
                        isManualWater[gx, gz] = true;
                        manualWaterKind[gx, gz] = WaterBodyKind.Lake;
                        bankSeeds.Add((gx, gz, m));
                        if (lakeStep > maxTargetStep)
                            maxTargetStep = lakeStep;
                    }
                    else if (m == TerrainPaintOverlay.WaterMaskStream)
                    {
                        stepFloat[gx, gz] = Math.Max(0f, stepFloat[gx, gz] - 1.0f);
                        waterMask[gx, gz] = true;
                        isManualWater[gx, gz] = true;
                        manualWaterKind[gx, gz] = WaterBodyKind.Stream;
                        channelCells.Add((gx, gz));
                        bankSeeds.Add((gx, gz, m));
                    }
                    else if (m == TerrainPaintOverlay.WaterMaskRiver)
                    {
                        stepFloat[gx, gz] = Math.Max(0f, stepFloat[gx, gz] - 2.0f);
                        waterMask[gx, gz] = true;
                        isManualWater[gx, gz] = true;
                        manualWaterKind[gx, gz] = WaterBodyKind.River;
                        channelCells.Add((gx, gz));
                        bankSeeds.Add((gx, gz, m));
                    }
                }
            }

            // Smooth connected Stream & River channels longitudinally (keeping flat Lake cells pinned)
            if (channelCells.Count > 1)
            {
                var nextChannel = new float[w, d];
                const int ChannelSmoothIters = 5;

                for (int iter = 0; iter < ChannelSmoothIters; iter++)
                {
                    for (int i = 0; i < channelCells.Count; i++)
                    {
                        int gx = channelCells[i].x;
                        int gz = channelCells[i].z;
                        float sum = stepFloat[gx, gz] * 2.0f;
                        float wt = 2.0f;

                        for (int dz = -1; dz <= 1; dz++)
                        {
                            int nz = gz + dz;
                            if ((uint)nz >= (uint)d) continue;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                if (dx == 0 && dz == 0) continue;
                                int nx = gx + dx;
                                if ((uint)nx >= (uint)w) continue;
                                if (!isManualWater[nx, nz]) continue;

                                float kw = (dx == 0 || dz == 0) ? 1.0f : 0.6f;
                                sum += stepFloat[nx, nz] * kw;
                                wt += kw;
                            }
                        }

                        nextChannel[gx, gz] = sum / wt;
                    }

                    for (int i = 0; i < channelCells.Count; i++)
                    {
                        int gx = channelCells[i].x;
                        int gz = channelCells[i].z;
                        stepFloat[gx, gz] = nextChannel[gx, gz];
                    }
                }
            }

            // Gentle shoreline bank grading (radius 1 for Stream, radius 2 for River/Lake) onto adjacent non-water land
            if (bankSeeds.Count > 0)
            {
                var distGrid = new int[w, d];
                var bankKind = new byte[w, d];
                var targetWaterStep = new float[w, d];

                for (int gz = 0; gz < d; gz++)
                    for (int gx = 0; gx < w; gx++)
                        distGrid[gx, gz] = -1;

                var currentRing = new List<(int x, int z)>(bankSeeds.Count);
                var nextRing = new List<(int x, int z)>(bankSeeds.Count);

                for (int i = 0; i < bankSeeds.Count; i++)
                {
                    var s = bankSeeds[i];
                    distGrid[s.x, s.z] = 0;
                    bankKind[s.x, s.z] = s.kind;
                    targetWaterStep[s.x, s.z] = stepFloat[s.x, s.z];
                    currentRing.Add((s.x, s.z));
                }

                for (int ring = 1; ring <= 2; ring++)
                {
                    nextRing.Clear();
                    for (int i = 0; i < currentRing.Count; i++)
                    {
                        int cx = currentRing[i].x;
                        int cz = currentRing[i].z;
                        byte seedKind = bankKind[cx, cz];
                        // Streams only grade 1 cell out; Rivers and Lakes grade 2 cells out
                        if (ring == 2 && seedKind == TerrainPaintOverlay.WaterMaskStream)
                            continue;

                        for (int dir = 0; dir < 4; dir++)
                        {
                            int nx = cx + orthoDx[dir];
                            int nz = cz + orthoDz[dir];
                            if ((uint)nx >= (uint)w || (uint)nz >= (uint)d) continue;
                            if (distGrid[nx, nz] != -1 || waterMask[nx, nz] || forcedDry[nx, nz]) continue;

                            distGrid[nx, nz] = ring;
                            bankKind[nx, nz] = seedKind;
                            nextRing.Add((nx, nz));
                        }
                    }

                    if (nextRing.Count == 0)
                        break;

                    for (int i = 0; i < nextRing.Count; i++)
                    {
                        int gx = nextRing[i].x;
                        int gz = nextRing[i].z;

                        float sum = 0f;
                        float wt = 0f;
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            int nz = gz + dz;
                            if ((uint)nz >= (uint)d) continue;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                if (dx == 0 && dz == 0) continue;
                                int nx = gx + dx;
                                if ((uint)nx >= (uint)w) continue;
                                if (distGrid[nx, nz] != ring - 1) continue;

                                float kw = (dx == 0 || dz == 0) ? 1.0f : 0.6f;
                                sum += targetWaterStep[nx, nz] * kw;
                                wt += kw;
                            }
                        }

                        float refWaterStep = wt > 1e-5f ? (sum / wt) : stepFloat[gx, gz];
                        targetWaterStep[gx, gz] = refWaterStep;

                        float desiredBank = refWaterStep + 1.0f;
                        float orig = stepFloat[gx, gz];
                        if (orig > desiredBank)
                        {
                            float blend = ring == 1
                                ? (bankKind[gx, gz] == TerrainPaintOverlay.WaterMaskStream ? 0.28f : 0.45f)
                                : 0.20f;
                            stepFloat[gx, gz] = orig + (desiredBank - orig) * blend;
                        }
                    }

                    var tmp = currentRing;
                    currentRing = nextRing;
                    nextRing = tmp;
                }
            }

            // Keep combinedHeight synced with carved water/bank heights for A* pathfinding
            if (settings.MaxElevationSteps > 0)
            {
                float invMax = 1f / settings.MaxElevationSteps;
                for (int gz = 0; gz < d; gz++)
                    for (int gx = 0; gx < w; gx++)
                        combinedHeight[gx, gz] = PerlinNoise2D.Clamp01(stepFloat[gx, gz] * invMax);
            }

            return maxTargetStep;
        }

        private static int ComputeRoadNeighborMask4(bool[,] roadMask, int gx, int gz, int w, int d)
        {
            int mask = 0;
            if (gz + 1 < d && roadMask[gx, gz + 1]) mask |= RoadCatalog.DirNorth;
            if (gx + 1 < w && roadMask[gx + 1, gz]) mask |= RoadCatalog.DirEast;
            if (gz - 1 >= 0 && roadMask[gx, gz - 1]) mask |= RoadCatalog.DirSouth;
            if (gx - 1 >= 0 && roadMask[gx - 1, gz]) mask |= RoadCatalog.DirWest;
            return mask;
        }

        private static float EvaluateNormalizedElevation(
            TerrainGenSettings settings,
            PerlinNoise2D elevationNoise,
            PerlinNoise2D ridgeDetailNoise,
            int gx,
            int gz,
            float nx,
            float nz)
        {
            if (settings.MaxElevationSteps <= 0)
                return 0f;

            float baseFbm = elevationNoise.SampleWarpedFbm01(
                gx,
                gz,
                settings.NoiseScale,
                settings.Octaves,
                settings.Persistence,
                settings.Lacunarity,
                settings.DomainWarpStrength);

            float h = baseFbm;

            switch (settings.Profile)
            {
                case ReliefProfile.Plains:
                    h = PerlinNoise2D.SmoothStep(0.15f, 0.85f, baseFbm);
                    break;

                case ReliefProfile.RollingHills:
                    h = baseFbm;
                    break;

                case ReliefProfile.MountainRidges:
                {
                    float ridged = ridgeDetailNoise.SampleRidged01(
                        gx,
                        gz,
                        settings.NoiseScale * 1.1f,
                        settings.Octaves,
                        settings.Persistence,
                        settings.Lacunarity);
                    h = PerlinNoise2D.Clamp01(ridged * 0.72f + baseFbm * 0.28f);
                    break;
                }

                case ReliefProfile.TerracedPlateau:
                    h = PerlinNoise2D.SmoothStep(0.08f, 0.92f, baseFbm);
                    break;

                case ReliefProfile.ValleyCanyon:
                {
                    float centerOffset = elevationNoise.Sample(gx / Math.Max(4f, settings.NoiseScale), gz / Math.Max(4f, settings.NoiseScale)) * 0.22f;
                    float distFromAxis = Math.Abs((nx - 0.5f) + centerOffset) * 2.0f;
                    float valleyEnvelope = PerlinNoise2D.SmoothStep(0.12f, 0.88f, PerlinNoise2D.Clamp01(distFromAxis));
                    h = PerlinNoise2D.Clamp01(valleyEnvelope * 0.70f + baseFbm * 0.30f);
                    break;
                }

                case ReliefProfile.Island:
                {
                    float dx = (nx - 0.5f) * 2.0f;
                    float dz = (nz - 0.5f) * 2.0f;
                    float radialDist = (float)Math.Sqrt(dx * dx + dz * dz);
                    float falloff = 1f - PerlinNoise2D.SmoothStep(0.25f, 1.02f, radialDist);
                    h = PerlinNoise2D.Clamp01(baseFbm * 0.68f + 0.32f) * falloff;
                    break;
                }
            }

            h = PerlinNoise2D.Clamp01(h);
            if (Math.Abs(settings.ElevationCurvePower - 1.0f) > 0.01f)
                h = (float)Math.Pow(h, settings.ElevationCurvePower);

            int terraces = settings.TerraceSteps;
            if (settings.Profile == ReliefProfile.TerracedPlateau && terraces <= 1)
                terraces = 4;

            if (terraces >= 2)
            {
                float scaled = h * terraces;
                float floor = (float)Math.Floor(scaled);
                float frac = scaled - floor;
                float shelf = floor + PerlinNoise2D.SmoothStep(0.65f, 0.95f, frac);
                h = PerlinNoise2D.Clamp01(shelf / terraces);
            }

            return PerlinNoise2D.Clamp01(h);
        }

        private static BiomeId ResolveBiomeForCell(
            TerrainGenSettings settings,
            PerlinNoise2D biomePrimaryNoise,
            PerlinNoise2D biomeMoistureNoise,
            int gx,
            int gz,
            float nx,
            float nz,
            float elevationNorm01,
            out float secondaryBlendWeight,
            out float temperature01,
            out float moisture01)
        {
            temperature01 = biomePrimaryNoise.SampleWarpedFbm01(
                gx + 37.5f,
                gz + 91.2f,
                settings.BiomeNoiseScale,
                3,
                0.50f,
                2.0f,
                0.40f);

            moisture01 = biomeMoistureNoise.SampleWarpedFbm01(
                gx + 143.1f,
                gz + 29.8f,
                settings.BiomeNoiseScale * 0.95f,
                3,
                0.50f,
                2.0f,
                0.35f);

            if (settings.BlendMode == BiomeBlendMode.SingleBiome ||
                (settings.BlendMode != BiomeBlendMode.MultiBiomeClimate && settings.PrimaryBiome == settings.SecondaryBiome))
            {
                secondaryBlendWeight = 0f;
                return settings.PrimaryBiome;
            }

            if (settings.BlendMode == BiomeBlendMode.MultiBiomeClimate)
            {
                return ResolveMultiBiomeClimate(
                    settings,
                    gx,
                    gz,
                    elevationNorm01,
                    temperature01,
                    moisture01,
                    out secondaryBlendWeight);
            }

            float rawField01;
            switch (settings.BlendMode)
            {
                case BiomeBlendMode.DualPerlinPatches:
                    rawField01 = temperature01;
                    break;

                case BiomeBlendMode.DualElevation:
                {
                    float jitter = (temperature01 - 0.5f) * 0.22f;
                    rawField01 = PerlinNoise2D.Clamp01(elevationNorm01 + jitter);
                    break;
                }

                case BiomeBlendMode.DualGradient:
                {
                    float rad = settings.GradientAngleDegrees * ((float)Math.PI / 180f);
                    float cos = (float)Math.Cos(rad);
                    float sin = (float)Math.Sin(rad);
                    float cx = nx - 0.5f;
                    float cz = nz - 0.5f;
                    float proj = (cx * cos + cz * sin) + 0.5f;
                    float warp = (temperature01 - 0.5f) * 0.34f;
                    rawField01 = PerlinNoise2D.Clamp01(proj + warp);
                    break;
                }

                case BiomeBlendMode.DualRadial:
                {
                    float dx = (nx - 0.5f) * 2.0f;
                    float dz = (nz - 0.5f) * 2.0f;
                    float dist = (float)Math.Sqrt(dx * dx + dz * dz) * 0.75f;
                    float warp = (temperature01 - 0.5f) * 0.26f;
                    rawField01 = PerlinNoise2D.Clamp01(dist + warp);
                    break;
                }

                default:
                    rawField01 = temperature01;
                    break;
            }

            float mix = PerlinNoise2D.Clamp01(settings.BiomeMixBalance);
            if (mix <= 0.001f)
            {
                secondaryBlendWeight = 0f;
                return settings.PrimaryBiome;
            }
            if (mix >= 0.999f)
            {
                secondaryBlendWeight = 1f;
                return settings.SecondaryBiome;
            }

            float threshold = 1.0f - mix;
            float halfBand = Math.Max(0.008f, (1.0f - settings.BiomeTransitionSharpness) * 0.36f);

            secondaryBlendWeight = PerlinNoise2D.SmoothStep(threshold - halfBand, threshold + halfBand, rawField01);

            if (secondaryBlendWeight <= 0.001f)
                return settings.PrimaryBiome;
            if (secondaryBlendWeight >= 0.999f)
                return settings.SecondaryBiome;

            float dither = PerlinNoise2D.Clamp01(
                moisture01 * 0.55f +
                PerlinNoise2D.Hash01(settings.Seed, gx, gz, 97) * 0.45f);

            return dither < secondaryBlendWeight
                ? settings.SecondaryBiome
                : settings.PrimaryBiome;
        }

        private static BiomeId ResolveMultiBiomeClimate(
            TerrainGenSettings settings,
            int gx,
            int gz,
            float elevationNorm01,
            float temperature01,
            float moisture01,
            out float runnerUpWeight)
        {
            float effectiveTemp = PerlinNoise2D.Clamp01(temperature01 - elevationNorm01 * 0.28f);
            float effectiveMoist = moisture01;

            var allBiomes = BiomeCatalog.AllBiomes;
            BiomeId bestBiome = settings.PrimaryBiome;
            BiomeId secondBiome = settings.PrimaryBiome;
            float bestScore = -1e9f;
            float secondScore = -1e9f;

            for (int i = 0; i < allBiomes.Count; i++)
            {
                var b = allBiomes[i];
                if (!settings.IsBiomeEnabledInMultiMode(b.Id))
                    continue;

                float dt = effectiveTemp - b.IdealTemperature;
                float dm = effectiveMoist - b.IdealMoisture;
                float de = elevationNorm01 - b.IdealElevation;

                float distSq = dt * dt * 1.15f + dm * dm * 1.10f + de * de * 0.75f;
                float score = -distSq;

                if (score > bestScore)
                {
                    secondScore = bestScore;
                    secondBiome = bestBiome;
                    bestScore = score;
                    bestBiome = b.Id;
                }
                else if (score > secondScore)
                {
                    secondScore = score;
                    secondBiome = b.Id;
                }
            }

            if (bestBiome == secondBiome || secondScore <= -1e8f)
            {
                runnerUpWeight = 0f;
                return bestBiome;
            }

            float scoreDiff = Math.Max(0f, bestScore - secondScore);
            float featherWidth = Math.Max(0.005f, (1f - settings.BiomeTransitionSharpness) * 0.12f);
            if (scoreDiff >= featherWidth)
            {
                runnerUpWeight = 0f;
                return bestBiome;
            }

            runnerUpWeight = 0.5f * (1f - scoreDiff / featherWidth);
            float dither = PerlinNoise2D.Hash01(settings.Seed, gx, gz, 131);
            return dither < runnerUpWeight ? secondBiome : bestBiome;
        }
    }
}
