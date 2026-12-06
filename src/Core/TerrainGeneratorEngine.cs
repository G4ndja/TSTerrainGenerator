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
        public int WaterDepthSteps;
        public int WaterBedStep;
        public float WaterInwardDistance;
        public SurfaceTile2x2Def BedTile;
        public byte BedRotationCode;
        public bool IsShoreline;
        public float ShoreDistance;
        public WaterBodyKind NearestWaterKind;
        public int ColumnStackCount;
        public bool IsRoad;
        public bool IsManualRoad;
        public bool IsRoadShoulder;
        public bool IsBridge;
        public bool IsBridgeOverWater;
        public bool IsStoneBridge;
        public int BridgeWaterStep;
        public int BridgeUnderGroundStep;
        public SurfaceTile2x2Def UnderBridgeGroundTile;
        public byte UnderBridgeGroundRotCode;
        public float RoadDistance;
        public float RoadCutDepth;
        public float RoadFillHeight;
        public float NearbyRoadCut;
        public float NearbyRoadFill;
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
        public int BridgeCellCount { get; set; }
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
        /// Pass an existing buffer in <paramref name="reuseBuffer"/> to avoid LOH allocations during live edits.
        /// Highlights painted/procedural water, medieval roads with subtle borders, and prop dots when ShowPropsOnPreview is enabled.
        /// </summary>
        public RgbColor[] RenderPreviewPixels(PreviewRenderMode mode)
        {
            return RenderPreviewPixels(mode, null);
        }

        public RgbColor[] RenderPreviewPixels(PreviewRenderMode mode, RgbColor[] reuseBuffer)
        {
            int pixelCount = Width2x2 * Depth2x2;
            var pixels = reuseBuffer != null && reuseBuffer.Length == pixelCount
                ? reuseBuffer
                : new RgbColor[pixelCount];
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
                                case WaterBodyKind.Sea:
                                    heightCol = new RgbColor(20, 78, 158);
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

                        if (cell.IsBridge)
                        {
                            RgbColor bridgeTint = cell.IsStoneBridge
                                ? new RgbColor(220, 224, 236)
                                : new RgbColor(232, 168, 92);
                            RgbColor underTint = cell.IsBridgeOverWater
                                ? new RgbColor(42, 132, 220)
                                : heightCol;
                            pixels[idx] = RgbColor.Lerp(underTint, bridgeTint, isRoadBorder ? 0.85f : 0.68f);
                        }
                        else if (cell.IsRoad)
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
                    if (cell.IsBridge)
                    {
                        baseCol = cell.RoadTile != null
                            ? cell.RoadTile.PreviewColor
                            : (cell.IsStoneBridge ? new RgbColor(176, 182, 194) : new RgbColor(146, 104, 64));
                        if (isRoadBorder)
                        {
                            RgbColor railCol = cell.IsStoneBridge ? new RgbColor(92, 98, 112) : new RgbColor(86, 56, 32);
                            baseCol = RgbColor.Lerp(baseCol, railCol, 0.45f);
                        }
                    }
                    else if (cell.IsRoad)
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
                        if (cell.WaterKind == WaterBodyKind.Sea)
                        {
                            if (cell.WaterDepthSteps == 1)
                                waterCol = RgbColor.Lerp(waterCol, new RgbColor(92, 210, 232), isWaterShoreEdge ? 0.46f : 0.28f);
                            else if (cell.WaterDepthSteps == 2)
                                waterCol = RgbColor.Lerp(waterCol, new RgbColor(52, 162, 214), 0.22f);
                            else if (cell.WaterDepthSteps >= 4)
                                waterCol = waterCol.Scale(0.76f);
                            else
                                waterCol = waterCol.Scale(0.88f);
                        }
                        else if (cell.WaterDepthSteps == 1)
                            waterCol = RgbColor.Lerp(waterCol, new RgbColor(116, 204, 242), isWaterShoreEdge ? 0.28f : 0.14f);
                        else if (cell.WaterDepthSteps >= 3)
                            waterCol = waterCol.Scale(0.84f);
                        else if (cell.WaterDepthSteps == 2)
                            waterCol = waterCol.Scale(0.93f);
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
                    {
                        finalFactor = (cell.WaterKind == WaterBodyKind.River || cell.WaterKind == WaterBodyKind.Stream)
                            ? PerlinNoise2D.Clamp(0.94f + (-dx * 0.05f + dz * 0.05f), 0.86f, 1.10f)
                            : 0.96f;
                    }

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
                case WaterBodyKind.Sea:
                    return new RgbColor(24, 86, 168);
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
            var shoreTileNoise = new PerlinNoise2D(settings.Seed ^ 0x6A2D95E1);
            var desertPatchNoise = new PerlinNoise2D(settings.Seed ^ 0x5D17A429);

            var combinedHeight = new float[w, d];
            var stepFloat = new float[w, d];
            bool applyHeightOverlay = overlay != null && overlay.HasHeightEdits;
            bool applyBiomeOverlay = overlay != null && overlay.HasBiomeEdits;

            // Pass 1a: Evaluate base procedural Perlin heightfield and apply manual height sculpting deltas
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
                }
            }

            // Pass 1b-hydro: Procedural & manual hydrology (valley-routing A* rivers, tributaries, low-basin lakes,
            // monotonic non-climbing channels, and wide multi-ring concave valley / flush beach grading).
            // Runs BEFORE road pathfinding so A* roads naturally avoid rivers/lakes and follow carved valleys.
            HydrologyResult hydro = HydrologyGenerator.Generate(settings, overlay, combinedHeight, stepFloat);

            // Pass 1b-roads: Generate auto-roads, merge manual road paint/erase overlay, smooth road profile & grade shoulders
            RoadNetworkResult roadNet = RoadGenerator.Generate(settings, combinedHeight, hydro.IsWater, overlay, hydro.StepFloat);
            bool hasRoads = roadNet.HasAnyRoads;

            int maxAllowedStep = Math.Max(settings.MaxElevationSteps, hydro.MaxWaterStep);
            if (hasRoads)
                maxAllowedStep = Math.Max(maxAllowedStep, Math.Max(settings.MaxElevationSteps, hydro.MaxWaterStep) + Math.Max(0, settings.RoadElevationOffsetSteps) + 3);
            maxAllowedStep = Math.Min(36, Math.Max(0, maxAllowedStep));

            // Extend 3D bridges out over BOTH sloped dry riverbanks (so 1-tile streams get 5+ tile bridges and wide rivers
            // span from bank crest to bank crest) and grade smooth <= 1-slab-per-tile valley slopes underneath & beside bridges!
            bool[,] isExtendedDryBridge = null;
            int[,] dryBridgeGroundStep = null;
            int[,] dryBridgeRefWaterStep = null;
            WaterBodyKind[,] dryBridgeRefWaterKind = null;
            float[,] bridgeFlankStepFloat = null;

            if (hasRoads && hydro?.IsWater != null)
            {
                ComputeExtendedBridgeSpansAndBankSlopes(
                    settings,
                    hydro,
                    roadNet,
                    maxAllowedStep,
                    w,
                    d,
                    out isExtendedDryBridge,
                    out dryBridgeGroundStep,
                    out dryBridgeRefWaterStep,
                    out dryBridgeRefWaterKind,
                    out bridgeFlankStepFloat);
            }

            int minStep = int.MaxValue;
            int maxStep = int.MinValue;

            // Pass 1c: Final elevation steps, biomes (with riparian moisture & overlay overrides), and 2x2 surface / shoreline / road tiles
            for (int gz = 0; gz < d; gz++)
            {
                float nz = d > 1 ? gz / (float)(d - 1) : 0.5f;
                for (int gx = 0; gx < w; gx++)
                {
                    float nx = w > 1 ? gx / (float)(w - 1) : 0.5f;

                    bool isRoad = hasRoads && roadNet.IsRoad[gx, gz];
                    bool isManualRoad = hasRoads && roadNet.IsManualRoad[gx, gz];
                    bool isRoadShoulder = hasRoads && roadNet.IsRoadShoulder[gx, gz];
                    float roadDist = hasRoads ? roadNet.RoadDistance[gx, gz] : 999f;
                    float roadCutDepth = hasRoads ? roadNet.RoadCutDepth[gx, gz] : 0f;
                    float roadFillHeight = hasRoads ? roadNet.RoadFillHeight[gx, gz] : 0f;
                    float nearbyRoadCut = hasRoads ? roadNet.NearbyRoadCut[gx, gz] : 0f;
                    float nearbyRoadFill = hasRoads ? roadNet.NearbyRoadFill[gx, gz] : 0f;

                    float continuousStep = bridgeFlankStepFloat != null
                        ? bridgeFlankStepFloat[gx, gz]
                        : (hasRoads ? roadNet.FinalStepFloat[gx, gz] : hydro.StepFloat[gx, gz]);

                    int step = maxAllowedStep > 0
                        ? Math.Clamp((int)Math.Round(continuousStep), 0, maxAllowedStep)
                        : 0;

                    bool isWater = false;
                    bool isBridge = false;
                    bool isBridgeOverWater = false;
                    bool isStoneBridge = false;
                    int bridgeWaterStep = 0;
                    int bridgeUnderGroundStep = step;
                    bool cellManualWater = false;
                    WaterBodyKind cellWaterKind = WaterBodyKind.None;
                    float shoreDist = hydro.ShoreDistance[gx, gz];
                    WaterBodyKind nearestWaterKind = hydro.NearestWaterKind[gx, gz];

                    if (isRoad && !hydro.ForcedDry[gx, gz] && hydro.IsWater[gx, gz])
                    {
                        isBridge = true;
                        isBridgeOverWater = true;
                        isStoneBridge = RoadCatalog.ResolveBridgeIsStone(
                            settings.RoadBridgeStyle,
                            settings.RoadType,
                            settings.RoadMaterial);
                        bridgeWaterStep = Math.Clamp((int)Math.Round(hydro.StepFloat[gx, gz]), 0, maxAllowedStep);
                        cellWaterKind = hydro.WaterKind[gx, gz];
                        step = Math.Clamp(Math.Max(step, bridgeWaterStep + 2), 0, 36);
                    }
                    else if (isRoad && isExtendedDryBridge != null && isExtendedDryBridge[gx, gz])
                    {
                        isBridge = true;
                        isBridgeOverWater = false;
                        isStoneBridge = RoadCatalog.ResolveBridgeIsStone(
                            settings.RoadBridgeStyle,
                            settings.RoadType,
                            settings.RoadMaterial);
                        bridgeWaterStep = dryBridgeRefWaterStep[gx, gz];
                        bridgeUnderGroundStep = dryBridgeGroundStep[gx, gz];
                        cellWaterKind = dryBridgeRefWaterKind[gx, gz];
                        step = Math.Clamp(Math.Max(step, Math.Max(bridgeWaterStep + 2, bridgeUnderGroundStep + 1)), 0, 36);
                        if (bridgeUnderGroundStep >= step)
                            bridgeUnderGroundStep = Math.Max(0, step - 1);
                    }
                    else if (!isRoad)
                    {
                        if (hydro.ForcedDry[gx, gz])
                        {
                            isWater = false;
                            if (settings.EnableWaterLevel && step <= settings.WaterLevelStep)
                                step = Math.Min(Math.Max(maxAllowedStep, settings.WaterLevelStep + 1), settings.WaterLevelStep + 1);
                            else if (shoreDist <= 1.5f && step < hydro.NearestWaterStep[gx, gz])
                                step = hydro.NearestWaterStep[gx, gz];
                        }
                        else if (hydro.IsWater[gx, gz])
                        {
                            isWater = true;
                            cellManualWater = hydro.IsManualWater[gx, gz];
                            cellWaterKind = hydro.WaterKind[gx, gz];
                            step = Math.Clamp((int)Math.Round(hydro.StepFloat[gx, gz]), 0, maxAllowedStep);
                        }
                        else if (shoreDist <= 1.5f && step < hydro.NearestWaterStep[gx, gz])
                        {
                            // Keep dry banks at least flush with adjacent water even if a nearby cut-road shoulder pulled them down
                            step = hydro.NearestWaterStep[gx, gz];
                        }
                    }

                    float normHeightForGrid;
                    if (settings.MaxElevationSteps > 0)
                    {
                        normHeightForGrid = PerlinNoise2D.Clamp01(step / (float)settings.MaxElevationSteps);
                    }
                    else
                    {
                        normHeightForGrid = combinedHeight[gx, gz];
                    }

                    result.NormalizedHeightGrid[gx, gz] = normHeightForGrid;

                    float effectiveNormHeight = settings.MaxElevationSteps > 0
                        ? PerlinNoise2D.Clamp01(step / (float)settings.MaxElevationSteps)
                        : 0f;

                    float riparianMoistureBoost = shoreDist < 6.5f
                        ? (1f - shoreDist / 6.5f) * 0.16f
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
                        riparianMoistureBoost,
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
                    SurfaceTile2x2Def bedTile = null;
                    SurfaceTile2x2Def underBridgeGroundTile = null;
                    RoadTileDef roadTile = null;
                    byte rotCode;
                    byte bedRotCode = 0;
                    byte underBridgeGroundRotCode = 0;
                    int waterDepthSteps = 0;
                    int waterBedStep = step;
                    bool isShorelineTile = false;

                    float micro01 = PerlinNoise2D.Clamp01(
                        tileMicroNoise.Sample01(gx * 0.42f, gz * 0.42f) * 0.65f +
                        PerlinNoise2D.Hash01(settings.Seed, gx, gz, 11) * 0.35f);

                    if (isBridge)
                    {
                        int mask4 = ComputeRoadNeighborMask4(roadNet.IsRoad, gx, gz, w, d);
                        roadTile = RoadCatalog.SelectBridgeDeckTile(
                            isStoneBridge,
                            settings.RoadMaterial,
                            mask4,
                            settings.Seed,
                            gx,
                            gz,
                            settings.RandomizeTileRotation,
                            out rotCode);
                        topTile = roadTile.AsSurfaceTileDef;

                        if (isBridgeOverWater)
                        {
                            waterDepthSteps = Math.Max(1, hydro.WaterDepthSteps[gx, gz]);
                            waterBedStep = bridgeWaterStep - waterDepthSteps;
                            bedTile = BiomeCatalog.SelectUnderwaterBedTile(resolvedBiome, cellWaterKind, waterDepthSteps, micro01);
                            bedRotCode = settings.RandomizeTileRotation
                                ? PerlinNoise2D.HashRotation90Code(settings.Seed, gx, gz, 67)
                                : (byte)0;
                        }
                        else
                        {
                            SurfaceTile2x2Def candUnderShore = null;
                            if (settings.BlendShorelineTiles && shoreDist <= (nearestWaterKind == WaterBodyKind.Sea ? 14.5f : 8.5f))
                            {
                                float patch01 = shoreTileNoise.SampleFbm01(gx, gz, 7.5f, 2, 0.5f, 2.0f);
                                float dither01 = PerlinNoise2D.Clamp01(
                                    patch01 * 0.42f +
                                    PerlinNoise2D.Hash01(settings.Seed, gx, gz, 173) * 0.58f);
                                int stepsAboveWater = bridgeUnderGroundStep - hydro.NearestWaterStep[gx, gz];
                                candUnderShore = BiomeCatalog.TrySelectShorelineTile(
                                    resolvedBiome,
                                    hydro.NearestWaterKind[gx, gz],
                                    shoreDist,
                                    stepsAboveWater,
                                    settings.ShoreBlendCells,
                                    patch01,
                                    micro01,
                                    dither01);
                            }

                            float underNormH = settings.MaxElevationSteps > 0
                                ? PerlinNoise2D.Clamp01(bridgeUnderGroundStep / (float)settings.MaxElevationSteps)
                                : 0f;
                            underBridgeGroundTile = candUnderShore ?? SelectSurfaceTileForBiome(resolvedBiome, underNormH, micro01, desertPatchNoise, gx, gz);
                            underBridgeGroundRotCode = settings.RandomizeTileRotation
                                ? PerlinNoise2D.HashRotation90Code(settings.Seed, gx, gz, 23)
                                : (byte)0;
                            waterBedStep = bridgeUnderGroundStep;
                        }
                    }
                    else if (isRoad)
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

                        waterDepthSteps = Math.Max(1, hydro.WaterDepthSteps[gx, gz]);
                        waterBedStep = step - waterDepthSteps;
                        bedTile = BiomeCatalog.SelectUnderwaterBedTile(resolvedBiome, cellWaterKind, waterDepthSteps, micro01);
                        bedRotCode = settings.RandomizeTileRotation
                            ? PerlinNoise2D.HashRotation90Code(settings.Seed, gx, gz, 67)
                            : (byte)0;
                    }
                    else
                    {
                        SurfaceTile2x2Def candidateShore = null;
                        if (settings.BlendShorelineTiles && shoreDist <= (nearestWaterKind == WaterBodyKind.Sea ? 14.5f : 8.5f))
                        {
                            float patch01 = shoreTileNoise.SampleFbm01(gx, gz, 7.5f, 2, 0.5f, 2.0f);
                            float dither01 = PerlinNoise2D.Clamp01(
                                patch01 * 0.42f +
                                PerlinNoise2D.Hash01(settings.Seed, gx, gz, 173) * 0.58f);
                            int stepsAboveWater = step - hydro.NearestWaterStep[gx, gz];

                            candidateShore = BiomeCatalog.TrySelectShorelineTile(
                                resolvedBiome,
                                hydro.NearestWaterKind[gx, gz],
                                shoreDist,
                                stepsAboveWater,
                                settings.ShoreBlendCells,
                                patch01,
                                micro01,
                                dither01);
                        }

                        if (candidateShore != null)
                        {
                            topTile = candidateShore;
                            isShorelineTile = true;
                        }
                        else
                        {
                            topTile = SelectSurfaceTileForBiome(resolvedBiome, effectiveNormHeight, micro01, desertPatchNoise, gx, gz);
                        }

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
                        WaterDepthSteps = waterDepthSteps,
                        WaterBedStep = waterBedStep,
                        WaterInwardDistance = (isWater || isBridgeOverWater) ? hydro.InwardWaterDistance[gx, gz] : 0f,
                        BedTile = bedTile,
                        BedRotationCode = bedRotCode,
                        IsShoreline = isShorelineTile || (!isWater && !isBridge && shoreDist <= 1.45f),
                        ShoreDistance = (isWater || isBridgeOverWater) ? 0f : shoreDist,
                        NearestWaterKind = nearestWaterKind,
                        ColumnStackCount = 1,
                        IsRoad = isRoad,
                        IsManualRoad = isManualRoad,
                        IsRoadShoulder = isRoadShoulder,
                        IsBridge = isBridge,
                        IsBridgeOverWater = isBridgeOverWater,
                        IsStoneBridge = isStoneBridge,
                        BridgeWaterStep = bridgeWaterStep,
                        BridgeUnderGroundStep = bridgeUnderGroundStep,
                        UnderBridgeGroundTile = underBridgeGroundTile,
                        UnderBridgeGroundRotCode = underBridgeGroundRotCode,
                        RoadDistance = roadDist,
                        RoadCutDepth = roadCutDepth,
                        RoadFillHeight = roadFillHeight,
                        NearbyRoadCut = nearbyRoadCut,
                        NearbyRoadFill = nearbyRoadFill,
                        RoadTile = roadTile,
                        RoadMaterial = settings.RoadMaterial
                    };

                    if (step < minStep) minStep = step;
                    if (step > maxStep) maxStep = step;

                    if (isRoad)
                        result.RoadCellCount++;
                    if (isBridge)
                        result.BridgeCellCount++;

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

            // Keep Desert Ground Dry 01 strictly in cohesive multi-tile islands (prune tiny 1..4-cell specks back into sand)
            if (result.BiomeCellCounts.TryGetValue(BiomeId.Desert, out int desertCells) && desertCells > 0)
                CleanupSmallDesertDrySpecks(result, w, d);

            // Prune tiny 1-2 cell orphan Stream/River stubs that were paved over along their length by a road
            if (hasRoads && result.WaterCellCount > 0)
                PruneRoadSeveredWaterStubs(result, settings, tileMicroNoise, w, d);

            // Ensure non-negative vertical headroom for underwater riverbeds/lakebeds (e.g. when water sits at Step 0 or 1).
            // Shifting all cells uniformly adds ZERO extra slabs to dry plains while guaranteeing true multi-step underwater beds.
            if (result.WaterCellCount > 0 || result.BridgeCellCount > 0)
            {
                int minFloorStep = int.MaxValue;
                for (int gz = 0; gz < d; gz++)
                {
                    for (int gx = 0; gx < w; gx++)
                    {
                        ref TerrainCell2x2 c = ref result.Cells[gx, gz];
                        int floor = (c.IsWater || c.IsBridgeOverWater)
                            ? c.WaterBedStep
                            : (c.IsBridge ? c.BridgeUnderGroundStep : c.ElevationStep);
                        if (floor < minFloorStep)
                            minFloorStep = floor;
                    }
                }

                if (minFloorStep < 0)
                {
                    int lift = -minFloorStep;
                    for (int gz = 0; gz < d; gz++)
                    {
                        for (int gx = 0; gx < w; gx++)
                        {
                            ref TerrainCell2x2 c = ref result.Cells[gx, gz];
                            c.ElevationStep += lift;
                            c.WaterBedStep += lift;
                            c.BridgeWaterStep += lift;
                            c.BridgeUnderGroundStep += lift;
                            c.WorldY = c.ElevationStep * TerrainGenerationResult.TileStepHeightUnits;
                        }
                    }
                    result.MinElevationStep += lift;
                    result.MaxElevationStep += lift;
                }
            }

            // Pass 2: Build 2x2 tile placement list with full 8-neighbor 1-slab under-support,
            // smooth underwater riverbed/lakebed floor slabs, and double-stacked half-thickness Cobblestone + Rock foundation.
            var uniqueGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int extraOverlap = Math.Max(0, settings.UnderSlabOverlapLayers - 1);

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    ref TerrainCell2x2 cell = ref result.Cells[gx, gz];
                    int stackCount = 0;
                    float relX = gx * TerrainGenerationResult.TileFootprintUnits;
                    float relZ = gz * TerrainGenerationResult.TileFootprintUnits;

                    if (cell.IsWater || cell.IsBridgeOverWater)
                    {
                        // 1. Place solid underwater bed slab(s) (sand/gravel/mud/river-slate) at WaterBedStep,
                        // adding under-support ONLY where an adjacent bed cell steps deeper.
                        int waterSurfaceStep = cell.IsBridge ? cell.BridgeWaterStep : cell.ElevationStep;
                        int bedTop = Math.Max(0, cell.WaterBedStep);
                        int bedBottom = bedTop;
                        int minAdjWaterSurface = waterSurfaceStep;

                        if (settings.FillVerticalGaps)
                        {
                            int minBedNeighbor = bedTop;
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                int nz = gz + dz;
                                if ((uint)nz >= (uint)d) continue;
                                for (int dx = -1; dx <= 1; dx++)
                                {
                                    if (dx == 0 && dz == 0) continue;
                                    int nx = gx + dx;
                                    if ((uint)nx >= (uint)w) continue;

                                    ref TerrainCell2x2 nb = ref result.Cells[nx, nz];
                                    int nbFloor = GetCellGroundOrBedStep(ref nb);
                                    if (nbFloor < minBedNeighbor)
                                        minBedNeighbor = nbFloor;

                                    if (nb.IsWater || nb.IsBridgeOverWater)
                                    {
                                        int nbWaterSurf = nb.IsBridge ? nb.BridgeWaterStep : nb.ElevationStep;
                                        if (nbWaterSurf < minAdjWaterSurface)
                                            minAdjWaterSurface = nbWaterSurf;
                                    }
                                }
                            }

                            if (bedTop > minBedNeighbor)
                            {
                                int desiredBedBottom = Math.Max(0, minBedNeighbor - extraOverlap);
                                int maxAllowedDrop = Math.Max(1, settings.MaxColumnStackCap - 1);
                                bedBottom = Math.Max(desiredBedBottom, bedTop - maxAllowedDrop);
                            }
                        }

                        SurfaceTile2x2Def bedTileDef = cell.BedTile ?? BiomeCatalog.ShoreGravelPebble;
                        for (int s = bedBottom; s <= bedTop; s++)
                        {
                            result.PlacedTiles.Add(new PlacedTile2x2
                            {
                                TileGuid = bedTileDef.Guid,
                                Biome = cell.ResolvedBiome,
                                GridX = gx,
                                GridZ = gz,
                                ElevationStep = s,
                                RelX = relX,
                                RelY = s * TerrainGenerationResult.TileStepHeightUnits,
                                RelZ = relZ,
                                RotationCode = cell.BedRotationCode
                            });
                            stackCount++;
                        }
                        uniqueGuids.Add(bedTileDef.Guid);

                        // 2. Place translucent water surface tile at waterSurfaceStep (flowing uninterrupted under bridges too!)
                        int waterTop = waterSurfaceStep;
                        int waterBottom = settings.FillVerticalGaps
                            ? Math.Max(bedTop + 1, minAdjWaterSurface)
                            : waterTop;
                        if (waterBottom > waterTop)
                            waterBottom = waterTop;

                        byte waterRot = settings.RandomizeTileRotation
                            ? PerlinNoise2D.HashRotation90Code(settings.Seed, gx, gz, 23)
                            : (byte)0;

                        for (int s = waterBottom; s <= waterTop; s++)
                        {
                            result.PlacedTiles.Add(new PlacedTile2x2
                            {
                                TileGuid = BiomeCatalog.WaterTile2x2.Guid,
                                Biome = cell.ResolvedBiome,
                                GridX = gx,
                                GridZ = gz,
                                ElevationStep = s,
                                RelX = relX,
                                RelY = s * TerrainGenerationResult.TileStepHeightUnits,
                                RelZ = relZ,
                                RotationCode = cell.IsBridge ? waterRot : cell.RotationCode
                            });
                            stackCount++;
                        }
                        uniqueGuids.Add(BiomeCatalog.WaterTile2x2.Guid);

                        // 3. For 3D Bridges over water: span the wooden/stone bridge deck cleanly at cell.ElevationStep
                        //    above the open water channel (NO solid dam blocks between waterTop and deckStep!).
                        if (cell.IsBridge && cell.RoadTile != null)
                        {
                            EmitElevatedBridgeDeckTile(result, ref cell, gx, gz, Math.Max(waterTop + 1, cell.ElevationStep), relX, relZ, ref stackCount, uniqueGuids);
                        }

                        cell.ColumnStackCount = stackCount;
                        continue;
                    }

                    // Extended 3D Bridge Span over Sloped Dry Riverbank (Green-Line Bank Slope, ZERO 5-slab wall!):
                    // Places the gently sloped riverbank ground at BridgeUnderGroundStep, open air above it, and the bridge deck at ElevationStep!
                    if (cell.IsBridge && !cell.IsBridgeOverWater)
                    {
                        int groundTop = Math.Max(0, cell.BridgeUnderGroundStep);
                        int groundBottom = groundTop;

                        if (settings.FillVerticalGaps && groundTop > 0)
                        {
                            int minNbFloor = groundTop;
                            for (int dz = -1; dz <= 1; dz++)
                            {
                                int nz = gz + dz;
                                if ((uint)nz >= (uint)d) continue;
                                for (int dx = -1; dx <= 1; dx++)
                                {
                                    if (dx == 0 && dz == 0) continue;
                                    int nx = gx + dx;
                                    if ((uint)nx >= (uint)w) continue;
                                    int nbFloor = GetCellGroundOrBedStep(ref result.Cells[nx, nz]);
                                    if (nbFloor < minNbFloor)
                                        minNbFloor = nbFloor;
                                }
                            }

                            if (groundTop > minNbFloor)
                            {
                                int desiredBottom = Math.Max(0, minNbFloor - extraOverlap);
                                int maxAllowedDrop = Math.Max(1, settings.MaxColumnStackCap - 1);
                                groundBottom = Math.Max(desiredBottom, groundTop - maxAllowedDrop);
                            }
                        }

                        SurfaceTile2x2Def groundTileDef = cell.UnderBridgeGroundTile ?? BiomeCatalog.ShoreGravelPebble;
                        for (int s = groundBottom; s <= groundTop; s++)
                        {
                            result.PlacedTiles.Add(new PlacedTile2x2
                            {
                                TileGuid = groundTileDef.Guid,
                                Biome = cell.ResolvedBiome,
                                GridX = gx,
                                GridZ = gz,
                                ElevationStep = s,
                                RelX = relX,
                                RelY = s * TerrainGenerationResult.TileStepHeightUnits,
                                RelZ = relZ,
                                RotationCode = cell.UnderBridgeGroundRotCode
                            });
                            stackCount++;
                        }
                        uniqueGuids.Add(groundTileDef.Guid);

                        if (cell.RoadTile != null)
                        {
                            EmitElevatedBridgeDeckTile(result, ref cell, gx, gz, Math.Max(groundTop + 1, cell.ElevationStep), relX, relZ, ref stackCount, uniqueGuids);
                        }

                        cell.ColumnStackCount = stackCount;
                        continue;
                    }

                    int topStep = cell.ElevationStep;
                    int bottomStep = topStep;

                    if (settings.FillVerticalGaps && topStep > 0)
                    {
                        int minNeighborFloor = topStep;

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

                                int nbFloor = GetCellGroundOrBedStep(ref result.Cells[nx, nz]);
                                if (nbFloor < minNeighborFloor)
                                    minNeighborFloor = nbFloor;
                            }
                        }

                        if (topStep > minNeighborFloor)
                        {
                            int desiredBottom = Math.Max(0, minNeighborFloor - extraOverlap);
                            int maxAllowedDrop = Math.Max(1, settings.MaxColumnStackCap - 1);
                            bottomStep = Math.Max(desiredBottom, topStep - maxAllowedDrop);
                        }
                    }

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

        private static void PruneRoadSeveredWaterStubs(
            TerrainGenerationResult result,
            TerrainGenSettings settings,
            PerlinNoise2D tileMicroNoise,
            int w,
            int d)
        {
            var visited = new bool[w, d];
            var q = new Queue<(int x, int z)>(16);
            var comp = new List<(int x, int z)>(16);
            int[] dx4 = { 0, 1, 0, -1 };
            int[] dz4 = { 1, 0, -1, 0 };

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    ref TerrainCell2x2 start = ref result.Cells[gx, gz];
                    if (!start.IsWater || start.IsManualWater || visited[gx, gz])
                        continue;
                    if (start.WaterKind != WaterBodyKind.Stream && start.WaterKind != WaterBodyKind.River)
                        continue;

                    comp.Clear();
                    visited[gx, gz] = true;
                    q.Enqueue((gx, gz));
                    bool touchesRoad = false;
                    bool touchesOtherWater = false;

                    while (q.Count > 0)
                    {
                        var cur = q.Dequeue();
                        comp.Add(cur);
                        for (int dir = 0; dir < 4; dir++)
                        {
                            int nx = cur.x + dx4[dir];
                            int nz = cur.z + dz4[dir];
                            if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                                continue;

                            ref TerrainCell2x2 nb = ref result.Cells[nx, nz];
                            if (nb.IsBridgeOverWater)
                                touchesOtherWater = true; // Water flows continuously underneath bridges!
                            else if (nb.IsRoad)
                                touchesRoad = true;

                            if (!nb.IsWater)
                                continue;

                            if (nb.WaterKind == WaterBodyKind.Lake || nb.WaterKind == WaterBodyKind.Natural || nb.IsManualWater)
                                touchesOtherWater = true;

                            if (!visited[nx, nz] && (nb.WaterKind == WaterBodyKind.Stream || nb.WaterKind == WaterBodyKind.River))
                            {
                                visited[nx, nz] = true;
                                q.Enqueue((nx, nz));
                            }
                        }
                    }

                    if (touchesRoad && !touchesOtherWater && comp.Count <= 2)
                    {
                        for (int i = 0; i < comp.Count; i++)
                        {
                            int cx = comp[i].x;
                            int cz = comp[i].z;
                            ref TerrainCell2x2 cell = ref result.Cells[cx, cz];
                            float micro01 = PerlinNoise2D.Clamp01(
                                tileMicroNoise.Sample01(cx * 0.42f, cz * 0.42f) * 0.65f +
                                PerlinNoise2D.Hash01(settings.Seed, cx, cz, 11) * 0.35f);

                            cell.IsWater = false;
                            cell.WaterKind = WaterBodyKind.None;
                            cell.WaterDepthSteps = 0;
                            cell.WaterBedStep = cell.ElevationStep;
                            cell.WaterInwardDistance = 0f;
                            cell.BedTile = null;
                            cell.TopTile = BiomeCatalog.SelectTileForBiome(cell.ResolvedBiome, cell.NormalizedHeight, micro01);

                            result.WaterCellCount = Math.Max(0, result.WaterCellCount - 1);
                            result.BiomeCellCounts.TryGetValue(cell.ResolvedBiome, out int prev);
                            result.BiomeCellCounts[cell.ResolvedBiome] = prev + 1;
                        }
                    }
                }
            }
        }

        private static int GetCellGroundOrBedStep(ref TerrainCell2x2 c)
        {
            if (c.IsWater || c.IsBridgeOverWater)
                return Math.Max(0, c.WaterBedStep);
            if (c.IsBridge)
                return Math.Max(0, c.BridgeUnderGroundStep);
            return c.ElevationStep;
        }

        private static void EmitElevatedBridgeDeckTile(
            TerrainGenerationResult result,
            ref TerrainCell2x2 cell,
            int gx,
            int gz,
            int deckStep,
            float relX,
            float relZ,
            ref int stackCount,
            HashSet<string> uniqueGuids)
        {
            float deckBaseY = deckStep * TerrainGenerationResult.TileStepHeightUnits;
            if (cell.RoadTile.IsHalfThickness)
            {
                result.PlacedTiles.Add(new PlacedTile2x2
                {
                    TileGuid = cell.RoadTile.Guid,
                    Biome = cell.ResolvedBiome,
                    GridX = gx,
                    GridZ = gz,
                    ElevationStep = deckStep,
                    RelX = relX,
                    RelY = deckBaseY,
                    RelZ = relZ,
                    RotationCode = cell.RotationCode
                });
                result.PlacedTiles.Add(new PlacedTile2x2
                {
                    TileGuid = cell.RoadTile.Guid,
                    Biome = cell.ResolvedBiome,
                    GridX = gx,
                    GridZ = gz,
                    ElevationStep = deckStep,
                    RelX = relX,
                    RelY = deckBaseY + 0.25f,
                    RelZ = relZ,
                    RotationCode = cell.RotationCode
                });
                stackCount += 2;
            }
            else
            {
                result.PlacedTiles.Add(new PlacedTile2x2
                {
                    TileGuid = cell.RoadTile.Guid,
                    Biome = cell.ResolvedBiome,
                    GridX = gx,
                    GridZ = gz,
                    ElevationStep = deckStep,
                    RelX = relX,
                    RelY = deckBaseY,
                    RelZ = relZ,
                    RotationCode = cell.RotationCode
                });
                stackCount++;
            }
            uniqueGuids.Add(cell.RoadTile.Guid);
        }

        /// <summary>
        /// Extends every water-crossing bridge outward along IsRoad across BOTH dry riverbanks (2..5 tiles per side)
        /// so even 1-tile stream crossings become 5..7-tile valley bridges, and grades <= 1-slab-per-tile bank slopes
        /// both underneath the extended bridge deck AND on the adjacent valley banks flanking the bridge!
        /// </summary>
        private static void ComputeExtendedBridgeSpansAndBankSlopes(
            TerrainGenSettings settings,
            HydrologyResult hydro,
            RoadNetworkResult roadNet,
            int maxAllowedStep,
            int w,
            int d,
            out bool[,] isExtendedDryBridge,
            out int[,] dryBridgeGroundStep,
            out int[,] dryBridgeRefWaterStep,
            out WaterBodyKind[,] dryBridgeRefWaterKind,
            out float[,] adjustedStepFloat)
        {
            isExtendedDryBridge = new bool[w, d];
            dryBridgeGroundStep = new int[w, d];
            dryBridgeRefWaterStep = new int[w, d];
            dryBridgeRefWaterKind = new WaterBodyKind[w, d];
            adjustedStepFloat = (float[,])roadNet.FinalStepFloat.Clone();

            var roadBridgeDist = new float[w, d];
            var q = new Queue<(int x, int z)>(128);
            bool anyWetBridge = false;

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (roadNet.IsRoad[gx, gz] && !hydro.ForcedDry[gx, gz] && hydro.IsWater[gx, gz])
                    {
                        roadBridgeDist[gx, gz] = 0f;
                        dryBridgeRefWaterStep[gx, gz] = Math.Clamp((int)Math.Round(hydro.StepFloat[gx, gz]), 0, maxAllowedStep);
                        dryBridgeRefWaterKind[gx, gz] = hydro.WaterKind[gx, gz];
                        q.Enqueue((gx, gz));
                        anyWetBridge = true;
                    }
                    else
                    {
                        roadBridgeDist[gx, gz] = 999f;
                    }
                }
            }

            if (!anyWetBridge)
                return;

            int[] dx8 = { 0, 1, 0, -1, 1, 1, -1, -1 };
            int[] dz8 = { 1, 0, -1, 0, 1, -1, -1, 1 };
            float[] len8 = { 1f, 1f, 1f, 1f, 1.41421356f, 1.41421356f, 1.41421356f, 1.41421356f };

            // 1. Propagate distance along IsRoad outward from wet bridge cells onto dry approach banks (up to 5.5 tiles)
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                float curD = roadBridgeDist[cur.x, cur.z];
                if (curD >= 5.5f)
                    continue;

                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = cur.x + dx8[dir];
                    int nz = cur.z + dz8[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                        continue;
                    if (!roadNet.IsRoad[nx, nz] || hydro.IsWater[nx, nz])
                        continue;

                    float nextD = curD + len8[dir];
                    if (nextD + 1e-4f < roadBridgeDist[nx, nz] && nextD <= 5.6f)
                    {
                        roadBridgeDist[nx, nz] = nextD;
                        dryBridgeRefWaterStep[nx, nz] = dryBridgeRefWaterStep[cur.x, cur.z];
                        dryBridgeRefWaterKind[nx, nz] = dryBridgeRefWaterKind[cur.x, cur.z];
                        q.Enqueue((nx, nz));
                    }
                }
            }

            // 2. Determine extended dry-bank bridge cells (2..5 tiles per bank) and their smooth 1-slab-per-tile under-bridge ground slope
            var allBridgeDist = new float[w, d];
            var flankRefWater = new int[w, d];
            q.Clear();

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    allBridgeDist[gx, gz] = 999f;
                    if (roadBridgeDist[gx, gz] == 0f)
                    {
                        int W0 = dryBridgeRefWaterStep[gx, gz];
                        adjustedStepFloat[gx, gz] = Math.Max(adjustedStepFloat[gx, gz], W0 + 2);
                        allBridgeDist[gx, gz] = 0f;
                        flankRefWater[gx, gz] = W0;
                        q.Enqueue((gx, gz));
                        continue;
                    }

                    float dRoad = roadBridgeDist[gx, gz];
                    if (dRoad > 5.5f)
                        continue;

                    int W = dryBridgeRefWaterStep[gx, gz];
                    int rawDeck = Math.Clamp((int)Math.Round(roadNet.FinalStepFloat[gx, gz]), W + 2, maxAllowedStep);
                    int H = Math.Max(2, rawDeck - W);
                    int spanPerSide = Math.Clamp(H, 2, 5);

                    if (dRoad <= spanPerSide + 0.35f && hydro.ShoreDistance[gx, gz] <= spanPerSide + 0.45f)
                    {
                        isExtendedDryBridge[gx, gz] = true;
                        adjustedStepFloat[gx, gz] = Math.Max(adjustedStepFloat[gx, gz], rawDeck);
                        float sDist = Math.Max(1.0f, hydro.ShoreDistance[gx, gz]);
                        float progress01 = PerlinNoise2D.Clamp01((sDist - 1.0f) / Math.Max(1.0f, spanPerSide - 0.85f));
                        int idealSlope = Math.Clamp(W + (int)Math.Round(progress01 * (H - 1)), W, rawDeck - 1);
                        dryBridgeGroundStep[gx, gz] = idealSlope;

                        allBridgeDist[gx, gz] = 0f;
                        flankRefWater[gx, gz] = W;
                        q.Enqueue((gx, gz));
                    }
                }
            }

            // 2b. Ensure smooth <= 1-slab-per-tile approach ramps where extended bridges land onto lower dry road cells
            var rampQueue = new Queue<(int x, int z)>(64);
            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (roadBridgeDist[gx, gz] == 0f || isExtendedDryBridge[gx, gz])
                        rampQueue.Enqueue((gx, gz));
                }
            }

            while (rampQueue.Count > 0)
            {
                var cur = rampQueue.Dequeue();
                float curDeck = adjustedStepFloat[cur.x, cur.z];
                float minNeighborRoad = curDeck - 1.0f;
                if (minNeighborRoad <= 0f)
                    continue;

                for (int dir = 0; dir < 4; dir++)
                {
                    int nx = cur.x + dx8[dir];
                    int nz = cur.z + dz8[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                        continue;
                    if (!roadNet.IsRoad[nx, nz] || hydro.IsWater[nx, nz] || isExtendedDryBridge[nx, nz])
                        continue;

                    if (adjustedStepFloat[nx, nz] < minNeighborRoad - 0.01f)
                    {
                        adjustedStepFloat[nx, nz] = Math.Min(maxAllowedStep, minNeighborRoad);
                        rampQueue.Enqueue((nx, nz));
                    }
                }
            }

            // 3. Gently grade non-road valley banks flanking any bridge (within 4.5 tiles) so steep valley walls beside bridges
            //    also open into smooth <= 1-slab-per-tile green slopes matching the under-bridge bank profile!
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                float curD = allBridgeDist[cur.x, cur.z];
                if (curD >= 4.6f)
                    continue;

                for (int dir = 0; dir < 8; dir++)
                {
                    int nx = cur.x + dx8[dir];
                    int nz = cur.z + dz8[dir];
                    if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                        continue;

                    float nextD = curD + len8[dir];
                    if (nextD + 1e-4f < allBridgeDist[nx, nz] && nextD <= 4.8f)
                    {
                        allBridgeDist[nx, nz] = nextD;
                        flankRefWater[nx, nz] = flankRefWater[cur.x, cur.z];
                        q.Enqueue((nx, nz));
                    }
                }
            }

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    float bDist = allBridgeDist[gx, gz];
                    if (bDist <= 0f || bDist > 4.6f || roadNet.IsRoad[gx, gz] || hydro.IsWater[gx, gz])
                        continue;

                    int W = flankRefWater[gx, gz];
                    float sDist = Math.Max(1.0f, hydro.ShoreDistance[gx, gz]);
                    float maxGentleBank = W + Math.Max(0f, sDist - 0.85f);
                    float curH = adjustedStepFloat[gx, gz];

                    if (curH > maxGentleBank)
                    {
                        float blendOut = PerlinNoise2D.SmoothStep(1.0f, 4.6f, bDist);
                        adjustedStepFloat[gx, gz] = maxGentleBank + (curH - maxGentleBank) * blendOut;
                    }
                }
            }
        }

        private static SurfaceTile2x2Def SelectSurfaceTileForBiome(
            BiomeId biome,
            float elevationNorm01,
            float micro01,
            PerlinNoise2D desertPatchNoise,
            int gx,
            int gz)
        {
            if (biome == BiomeId.Desert)
            {
                float dryPatch01 = desertPatchNoise.SampleWarpedFbm01(
                    gx + 19.3f,
                    gz + 63.7f,
                    13.5f,
                    2,
                    0.45f,
                    2.0f,
                    0.42f);
                return BiomeCatalog.SelectDesertTile(elevationNorm01, dryPatch01);
            }

            return BiomeCatalog.SelectTileForBiome(biome, elevationNorm01, micro01);
        }

        private static void CleanupSmallDesertDrySpecks(TerrainGenerationResult result, int w, int d)
        {
            var desertTiles = BiomeCatalog.GetBiome(BiomeId.Desert).Tiles;
            if (desertTiles == null || desertTiles.Count < 2)
                return;

            SurfaceTile2x2Def sandTile = desertTiles[0];
            string dryGuid = BiomeCatalog.ShoreSandDamp.Guid; // Desert Ground Dry 01
            string sandstoneGuid = desertTiles.Count > 2 ? desertTiles[2].Guid : null;

            var visited = new bool[w, d];
            var queue = new Queue<(int x, int z)>(32);
            var comp = new List<(int x, int z)>(32);
            int[] dx4 = { 0, 1, 0, -1 };
            int[] dz4 = { 1, 0, -1, 0 };

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    if (visited[gx, gz])
                        continue;

                    ref TerrainCell2x2 start = ref result.Cells[gx, gz];
                    if (start.ResolvedBiome != BiomeId.Desert || start.IsWater || start.IsRoad || start.TopTile == null)
                        continue;

                    string targetGuid = start.TopTile.Guid;
                    bool isDry = string.Equals(targetGuid, dryGuid, StringComparison.OrdinalIgnoreCase);
                    bool isSandstone = !isDry && sandstoneGuid != null &&
                                       string.Equals(targetGuid, sandstoneGuid, StringComparison.OrdinalIgnoreCase);
                    if (!isDry && !isSandstone)
                        continue;

                    int minIslandCells = isDry ? 5 : 3;
                    comp.Clear();
                    visited[gx, gz] = true;
                    queue.Enqueue((gx, gz));

                    while (queue.Count > 0)
                    {
                        var cur = queue.Dequeue();
                        comp.Add(cur);

                        for (int dir = 0; dir < 4; dir++)
                        {
                            int nx = cur.x + dx4[dir];
                            int nz = cur.z + dz4[dir];
                            if ((uint)nx >= (uint)w || (uint)nz >= (uint)d || visited[nx, nz])
                                continue;

                            ref TerrainCell2x2 nb = ref result.Cells[nx, nz];
                            if (nb.ResolvedBiome != BiomeId.Desert || nb.IsWater || nb.IsRoad || nb.TopTile == null)
                                continue;
                            if (!string.Equals(nb.TopTile.Guid, targetGuid, StringComparison.OrdinalIgnoreCase))
                                continue;

                            visited[nx, nz] = true;
                            queue.Enqueue((nx, nz));
                        }
                    }

                    if (comp.Count < minIslandCells)
                    {
                        for (int i = 0; i < comp.Count; i++)
                        {
                            var pt = comp[i];
                            result.Cells[pt.x, pt.z].TopTile = sandTile;
                        }
                    }
                }
            }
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
                    int wCells = Math.Max(4, settings.GridWidth2x2);
                    int dCells = Math.Max(4, settings.GridDepth2x2);
                    float centerOffset = elevationNoise.Sample(gx / Math.Max(4f, settings.NoiseScale), gz / Math.Max(4f, settings.NoiseScale)) * 0.22f;

                    // Orient canyon along the longer board axis and measure width in isotropic cell units (no stretching on elongated boards!)
                    float halfNarrow = Math.Max(6f, Math.Min(wCells - 1, dCells - 1) * 0.5f);
                    float crossSigned = dCells >= wCells
                        ? (gx - (wCells - 1) * 0.5f) / halfNarrow
                        : (gz - (dCells - 1) * 0.5f) / halfNarrow;

                    float distFromAxis = Math.Abs(crossSigned + centerOffset * 2.0f);
                    float valleyEnvelope = PerlinNoise2D.SmoothStep(0.12f, 0.92f, PerlinNoise2D.Clamp01(distFromAxis));
                    h = PerlinNoise2D.Clamp01(valleyEnvelope * 0.70f + baseFbm * 0.30f);
                    break;
                }

                case ReliefProfile.Island:
                {
                    int wCells = Math.Max(4, settings.GridWidth2x2);
                    int dCells = Math.Max(4, settings.GridDepth2x2);
                    float rimCells = Math.Clamp(Math.Min(wCells, dCells) * 0.38f, 4f, 48f);

                    // Isotropic rounded-stadium distance to board borders -> uniform beach/coast width on all 4 sides of elongated boards!
                    float halfW = (wCells - 1) * 0.5f;
                    float halfD = (dCells - 1) * 0.5f;
                    float coreHalfW = Math.Max(0f, halfW - rimCells);
                    float coreHalfD = Math.Max(0f, halfD - rimCells);

                    float ex = Math.Max(0f, Math.Abs(gx - halfW) - coreHalfW);
                    float ez = Math.Max(0f, Math.Abs(gz - halfD) - coreHalfD);
                    float rimDist01 = (float)Math.Sqrt(ex * ex + ez * ez) / rimCells;

                    float falloff = 1f - PerlinNoise2D.SmoothStep(0.18f, 1.02f, rimDist01);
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
            float riparianMoistureBoost,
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

            float rawMoisture = biomeMoistureNoise.SampleWarpedFbm01(
                gx + 143.1f,
                gz + 29.8f,
                settings.BiomeNoiseScale * 0.95f,
                3,
                0.50f,
                2.0f,
                0.35f);
            moisture01 = PerlinNoise2D.Clamp01(rawMoisture + riparianMoistureBoost);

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
                    float spanX = Math.Max(0, settings.GridWidth2x2 - 1);
                    float spanZ = Math.Max(0, settings.GridDepth2x2 - 1);
                    float halfW = spanX * 0.5f;
                    float halfD = spanZ * 0.5f;
                    float projSpan = Math.Max(1f, Math.Abs(cos) * spanX + Math.Abs(sin) * spanZ);
                    float proj = ((gx - halfW) * cos + (gz - halfD) * sin) / projSpan + 0.5f;
                    float warp = (temperature01 - 0.5f) * 0.34f;
                    rawField01 = PerlinNoise2D.Clamp01(proj + warp);
                    break;
                }

                case BiomeBlendMode.DualRadial:
                {
                    float halfW = (settings.GridWidth2x2 - 1) * 0.5f;
                    float halfD = (settings.GridDepth2x2 - 1) * 0.5f;
                    float refRadius = Math.Max(1f, Math.Min(settings.GridWidth2x2 - 1, settings.GridDepth2x2 - 1) * 0.5f);
                    float dx = (gx - halfW) / refRadius;
                    float dz = (gz - halfD) / refRadius;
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
