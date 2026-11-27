using System;
using System.Collections.Generic;

namespace TSTerrainGenerator.Core
{
    public struct PropPlacement
    {
        public Guid AssetId;
        public int GridX;
        public int GridZ;
        public float RelX;
        public float RelY;
        public float RelZ;
        public byte RotationCode;
        public PropCategory Category;
        public string AssetName;
    }

    /// <summary>
    /// Procedural and brush-painted biome prop scatter engine for TaleSpire 2x2 terrain.
    /// Places verified Medieval Fantasy props flush on 2x2 tile top surfaces with exact 0.01u XZ placement,
    /// 24-angle (15-degree) rotation, natural Perlin clustering, strict per-cell object caps,
    /// wide-rock flatness enforcement, road/slope avoidance, strict water-body flora separation
    /// (NO lilies on Rivers/Streams; lilies on calm Lakes & Swamp water), and water-kind-specific shorelines.
    /// </summary>
    public static class PropGenerator
    {
        private const float CellMinInset = 0.22f;
        private const float CellMaxInset = 1.78f;
        private const float WideRockFootprintThreshold = 0.85f;
        private const float WideRockMaxJitter = 0.25f;
        private const float LargePropMaxJitter = 0.42f;
        private const float SmallPropMaxJitter = 0.76f;

        private static readonly int[] OrthoDx = { 0, 1, 0, -1 };
        private static readonly int[] OrthoDz = { 1, 0, -1, 0 };

        public static void PopulateProps(
            TerrainGenerationResult result,
            TerrainGenSettings settings,
            TerrainPaintOverlay overlay = null)
        {
            result.Props.Clear();
            result.TotalPropCount = 0;
            result.TreePropCount = 0;
            result.GrassPropCount = 0;
            result.RockPropCount = 0;
            result.DebrisPropCount = 0;
            result.UniquePropAssetCount = 0;

            int w = result.Width2x2;
            int d = result.Depth2x2;
            Array.Clear(result.CellPropCount, 0, result.CellPropCount.Length);
            Array.Clear(result.CellPropPreviewCategory, 0, result.CellPropPreviewCategory.Length);

            if (!settings.EnableProps || settings.MaxPropsPerCell <= 0)
                return;

            int maxPerCell = Math.Clamp(settings.MaxPropsPerCell, 0, 8);
            int maxLargePerCell = (settings.TreesPerCell > 1.2f && maxPerCell > 3) ? 2 : 1;

            bool hasPropOverlay = overlay != null && overlay.HasPropEdits &&
                                  overlay.ManualPropCategoryMask != null &&
                                  overlay.ManualPropDensityMask != null &&
                                  overlay.Width2x2 == w && overlay.Depth2x2 == d;

            var forestNoise = new PerlinNoise2D(settings.Seed ^ 0x3A91C215);
            var floraNoise = new PerlinNoise2D(settings.Seed ^ 0x6D4B21F3);
            var rockNoise = new PerlinNoise2D(settings.Seed ^ 0x19E84A7D);
            var debrisNoise = new PerlinNoise2D(settings.Seed ^ 0x52C7139B);
            var underwaterNoise = new PerlinNoise2D(settings.Seed ^ 0x47E2B8D1);

            var uniquePropGuids = new HashSet<Guid>();
            Span<float> placedX = stackalloc float[8];
            Span<float> placedZ = stackalloc float[8];
            Span<float> placedRadius = stackalloc float[8];
            Span<PropCategory> order = stackalloc PropCategory[4];

            float globalDensity = PerlinNoise2D.Clamp01(settings.PropGlobalDensity);

            for (int gz = 0; gz < d; gz++)
            {
                for (int gx = 0; gx < w; gx++)
                {
                    ref TerrainCell2x2 cell = ref result.Cells[gx, gz];

                    // 1. Check overlay PropErase -> strictly 0 props
                    sbyte propMask = hasPropOverlay ? overlay.ManualPropCategoryMask[gx, gz] : TerrainPaintOverlay.PropMaskNone;
                    float paintDensity = hasPropOverlay ? PerlinNoise2D.Clamp01(overlay.ManualPropDensityMask[gx, gz]) : 0f;
                    if (propMask == TerrainPaintOverlay.PropMaskErase)
                        continue;

                    // 2a. Procedural 3D Bridge Structural Assembly (railings/parapets & riverbed-to-deck support piles/piers)
                    if (cell.IsBridge)
                    {
                        PopulateBridgeStructureForCell(
                            result,
                            ref cell,
                            gx,
                            gz,
                            w,
                            d,
                            settings.Seed,
                            uniquePropGuids);
                        continue;
                    }

                    // 2b. Road carriageway stays clear for travel unless manually painted by PropPaint brush;
                    //     roadside shoulders & verges are NEVER banned — they transition smoothly via RoadsideVergePools!
                    if (cell.IsRoad && propMask < TerrainPaintOverlay.PropMaskAllBiome)
                        continue;

                    // 3. Neighbor inspection: max orthogonal slope, adjacent water kind, near-land, and bridge portal clearance
                    int maxOrthoDelta = 0;
                    WaterBodyKind adjacentWaterKind = WaterBodyKind.None;
                    bool isNearLand = false;
                    bool touchesBridge = false;

                    for (int dir = 0; dir < 4; dir++)
                    {
                        int nx = gx + OrthoDx[dir];
                        int nz = gz + OrthoDz[dir];
                        if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                            continue;

                        ref TerrainCell2x2 nb = ref result.Cells[nx, nz];
                        int delta = Math.Abs(cell.ElevationStep - nb.ElevationStep);
                        if (delta > maxOrthoDelta)
                            maxOrthoDelta = delta;

                        if (nb.IsWater)
                            adjacentWaterKind = PickPrimaryWaterKind(adjacentWaterKind, nb.WaterKind);
                        else
                            isNearLand = true;
                    }

                    for (int dz = -1; dz <= 1 && !touchesBridge; dz++)
                    {
                        int nz = gz + dz;
                        if ((uint)nz >= (uint)d) continue;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dz == 0) continue;
                            int nx = gx + dx;
                            if ((uint)nx >= (uint)w) continue;
                            if (result.Cells[nx, nz].IsBridge)
                            {
                                touchesBridge = true;
                                break;
                            }
                        }
                    }

                    bool isWideSeaBeach = !cell.IsWater && cell.NearestWaterKind == WaterBodyKind.Sea && cell.ShoreDistance <= 5.2f;
                    if (isWideSeaBeach && adjacentWaterKind == WaterBodyKind.None)
                        adjacentWaterKind = WaterBodyKind.Sea;

                    bool isShoreline = adjacentWaterKind != WaterBodyKind.None;
                    bool isSteep = settings.PropsAvoidSteepSlopes && maxOrthoDelta >= 3;
                    bool allowWideRocks = maxOrthoDelta <= 1;
                    float surfaceTopY = (cell.ElevationStep + 1) * TerrainGenerationResult.TileStepHeightUnits;

                    int cellPlacedCount = 0;
                    int cellLargeCount = 0;
                    byte dominantPreviewCat = 0;

                    // 4. Water cells:
                    //    a) Calm surface lily pads ONLY on flat Lakes & Swamp/Jungle Natural water (0 on Rivers/Streams), max 1.
                    //    b) Lightweight underwater bed scatter (pebbles, weeds, shells, sunken logs) on the riverbed/lakebed,
                    //       strictly <= 1 total prop per water cell and completely independent of user detail density sliders!
                    if (cell.IsWater)
                    {
                        bool canHaveSurfaceLilies =
                            maxOrthoDelta == 0 &&
                            (cell.WaterKind == WaterBodyKind.Lake ||
                             (cell.WaterKind == WaterBodyKind.Natural &&
                              (cell.ResolvedBiome == BiomeId.Swamp || (cell.ResolvedBiome == BiomeId.Jungle && isNearLand))));

                        if (canHaveSurfaceLilies)
                        {
                            var waterPool = PropCatalog.GetWaterProps(PropCategory.Grass);
                            if (waterPool.Count > 0)
                            {
                                float expectedWater;
                                if (propMask >= TerrainPaintOverlay.PropMaskAllBiome)
                                {
                                    expectedWater = 0.55f + paintDensity * 0.45f;
                                }
                                else
                                {
                                    float calmFactor = cell.WaterKind == WaterBodyKind.Lake
                                        ? (isNearLand ? 0.30f : 0.12f)
                                        : (cell.ResolvedBiome == BiomeId.Swamp ? 0.26f : 0.15f);
                                    float patch = floraNoise.SampleFbm01(gx, gz, 8f, 2, 0.5f, 2.0f);
                                    float cluster = PerlinNoise2D.SmoothStep(0.36f, 0.84f, patch) * 1.5f;
                                    expectedWater = Math.Min(0.85f, settings.GrassPerCell * globalDensity * calmFactor * cluster);
                                }

                                if (PerlinNoise2D.Hash01(settings.Seed, gx, gz, 211) < expectedWater)
                                {
                                    var chosenLily = PickWeightedProp(waterPool, allowLarge: true, allowWideRocks: true, settings.Seed, gx, gz, 220);
                                    if (chosenLily != null && chosenLily.AllowOnWater &&
                                        TryPlacePropInCell(
                                            chosenLily, gx, gz, surfaceTopY, settings.Seed, 300,
                                            placedX, placedZ, placedRadius, ref cellPlacedCount,
                                            out PropPlacement lilyPlacement))
                                    {
                                        result.Props.Add(lilyPlacement);
                                        uniquePropGuids.Add(lilyPlacement.AssetId);
                                        result.GrassPropCount++;
                                        dominantPreviewCat = UpdateDominantPreviewCategory(dominantPreviewCat, lilyPlacement.Category);
                                        result.CellPropCount[gx, gz] = 1;
                                        result.CellPropPreviewCategory[gx, gz] = dominantPreviewCat;
                                    }
                                }
                            }
                        }

                        // Underwater bed scatter: strictly <= 1 object per water cell, independent of user density sliders
                        if (cellPlacedCount == 0 && cell.WaterDepthSteps >= 1)
                        {
                            TryPlaceUnderwaterBedProp(
                                result,
                                ref cell,
                                gx,
                                gz,
                                w,
                                d,
                                settings.Seed,
                                underwaterNoise,
                                placedX,
                                placedZ,
                                placedRadius,
                                ref cellPlacedCount,
                                uniquePropGuids);
                        }

                        continue;
                    }

                    // 5. Dry land cells: biome multipliers + organic Perlin clustering + manual PropPaint boosts
                    GetBiomeCategoryMultipliers(
                        cell.ResolvedBiome,
                        out float treeBiomeMult,
                        out float grassBiomeMult,
                        out float rockBiomeMult,
                        out float debrisBiomeMult);

                    float rawTreeNoise = forestNoise.SampleFbm01(gx, gz, 14f, 3, 0.5f, 2.0f);
                    // Taiga maintains a thick boreal canopy with natural mossy breathing pockets (never suffocatingly solid)
                    float forestCluster = cell.ResolvedBiome == BiomeId.Taiga
                        ? (0.36f + PerlinNoise2D.SmoothStep(0.20f, 0.82f, rawTreeNoise) * 1.65f)
                        : (PerlinNoise2D.SmoothStep(0.26f, 0.82f, rawTreeNoise) * 2.1f);
                    float floraCluster = 0.25f + floraNoise.SampleFbm01(gx, gz, 9f, 2, 0.5f, 2.0f) * 1.55f;
                    float rockCluster = PerlinNoise2D.SmoothStep(0.28f, 0.84f, rockNoise.SampleFbm01(gx, gz, 11f, 2, 0.5f, 2.0f)) * 1.95f;
                    float debrisCluster = 0.20f + debrisNoise.SampleFbm01(gx, gz, 10f, 2, 0.5f, 2.0f) * 1.65f;

                    float expTrees = settings.TreesPerCell * globalDensity * treeBiomeMult * forestCluster;
                    float expGrass = settings.GrassPerCell * globalDensity * grassBiomeMult * floraCluster;
                    float expRocks = settings.RocksPerCell * globalDensity * rockBiomeMult * rockCluster;
                    float expDebris = settings.DebrisPerCell * globalDensity * debrisBiomeMult * debrisCluster;

                    // Detect actual 2x2 surface tile material so woodland mushrooms, pinecones, maple leaves & mossy logs
                    // NEVER spawn on sandy beaches/sandbars or bare gravel riverbars!
                    bool isSandyTile = cell.TopTile != null && cell.TopTile.Biome == BiomeId.Desert;
                    bool isTrueInlandDesert = cell.ResolvedBiome == BiomeId.Desert &&
                                              cell.NearestWaterKind != WaterBodyKind.Sea &&
                                              cell.ShoreDistance > 3.5f;
                    bool isSandyBeachTile = isSandyTile && !isTrueInlandDesert;
                    bool isBareGravelOrRockShore = !isSandyBeachTile && cell.IsShoreline && cell.TopTile != null &&
                                                   (cell.TopTile.Guid == BiomeCatalog.ShoreGravelPebble.Guid ||
                                                    cell.TopTile.Guid == BiomeCatalog.ShoreRiverRock.Guid ||
                                                    cell.TopTile.Guid == BiomeCatalog.ShoreDarkSlate.Guid);

                    WaterBodyKind beachWaterKind = adjacentWaterKind != WaterBodyKind.None
                        ? adjacentWaterKind
                        : (cell.NearestWaterKind != WaterBodyKind.None ? cell.NearestWaterKind : WaterBodyKind.Lake);

                    if (isSandyBeachTile)
                    {
                        bool palmBiome = cell.ResolvedBiome == BiomeId.Jungle || cell.ResolvedBiome == BiomeId.Desert;
                        bool isMarine = beachWaterKind == WaterBodyKind.Sea;

                        expTrees = cell.ShoreDistance < 2.0f
                            ? 0f
                            : expTrees * (palmBiome ? 0.24f : 0.06f);

                        if (isMarine)
                        {
                            expGrass = cell.ShoreDistance <= 3.2f ? expGrass * 0.36f : 0f;
                            expRocks = Math.Max(expRocks, 0.22f * globalDensity) * (cell.ShoreDistance <= 2.6f ? 1.25f : 0.65f);
                            expDebris = Math.Max(expDebris, 0.30f * globalDensity) * (cell.ShoreDistance <= 3.0f ? 1.55f : 0.65f);
                        }
                        else
                        {
                            expGrass = cell.ShoreDistance <= 1.85f ? expGrass * 0.95f : 0f;
                            expRocks = expRocks * 0.85f;
                            expDebris = Math.Max(expDebris, 0.18f * globalDensity) * 0.85f;
                        }
                    }
                    else if (cell.NearestWaterKind == WaterBodyKind.Sea && cell.ShoreDistance <= 6.2f)
                    {
                        bool palmBiome = cell.ResolvedBiome == BiomeId.Jungle || cell.ResolvedBiome == BiomeId.Desert;
                        expTrees *= palmBiome ? 0.60f : 0.28f;
                        expGrass *= 0.85f;
                    }
                    else if (isShoreline)
                    {
                        expGrass *= adjacentWaterKind == WaterBodyKind.Stream ? 1.28f : 1.42f;
                        expRocks *= adjacentWaterKind == WaterBodyKind.Stream ? 1.32f : 1.18f;

                        bool woodlandOrBog = cell.ResolvedBiome == BiomeId.Forest ||
                                             cell.ResolvedBiome == BiomeId.Taiga ||
                                             cell.ResolvedBiome == BiomeId.Jungle ||
                                             cell.ResolvedBiome == BiomeId.Swamp;
                        if (adjacentWaterKind != WaterBodyKind.Stream)
                            expTrees *= woodlandOrBog ? 0.80f : 0.28f;
                    }
                    else if (cell.ShoreDistance > 1.0f && cell.ShoreDistance <= 2.8f)
                    {
                        expGrass *= 1.18f;
                    }

                    // Smooth Roadside Verge Transition (eliminates bald strips along roads, while respecting sandy beaches!):
                    // - Inner verge (0 < RoadDistance <= 1.65): small pebbles, wildflowers, ferns & low bushes (0 giant trees/boulders).
                    // - Outer blend (1.65 < RoadDistance <= 3.60): smooth feather from low verge flora/shrubs into full biome canopy.
                    bool isNearRoadVerge = !isSandyBeachTile && !isBareGravelOrRockShore &&
                                           !cell.IsRoad && cell.RoadDistance > 0f && cell.RoadDistance <= 3.60f;
                    float roadVergeBlendT = 1f; // 0 = 100% low roadside verge pool, 1 = 100% full biome pool
                    if (isNearRoadVerge)
                    {
                        roadVergeBlendT = cell.RoadDistance <= 1.65f
                            ? 0f
                            : PerlinNoise2D.SmoothStep(1.65f, 3.60f, cell.RoadDistance);

                        float vergeBushes = Math.Max(settings.TreesPerCell * 0.50f, 0.20f) * globalDensity * (0.55f + floraCluster * 0.45f);
                        float vergeFlowers = Math.Max(settings.GrassPerCell * 0.92f, 0.55f * (settings.GrassPerCell > 0.01f ? 1f : 0f)) * globalDensity * grassBiomeMult * (0.65f + floraCluster * 0.45f);
                        float vergePebbles = Math.Max(settings.RocksPerCell * 0.95f, 0.26f * (settings.RocksPerCell > 0.01f ? 1f : 0f)) * globalDensity * (0.60f + rockCluster * 0.45f);
                        float vergeDebris = expDebris * 0.30f;

                        expTrees = vergeBushes + (expTrees - vergeBushes) * roadVergeBlendT;
                        expGrass = vergeFlowers + (expGrass - vergeFlowers) * roadVergeBlendT;
                        expRocks = vergePebbles + (expRocks - vergePebbles) * roadVergeBlendT;
                        expDebris = vergeDebris + (expDebris - vergeDebris) * roadVergeBlendT;
                    }

                    // Apply painted PropPaint boost
                    PropCategory priorityCategory = PropCategory.AllBiome;
                    if (propMask == TerrainPaintOverlay.PropMaskAllBiome)
                    {
                        float boost = 0.55f + paintDensity * 1.65f;
                        expTrees = Math.Max(expTrees, Math.Max(0.25f, settings.TreesPerCell) * treeBiomeMult * boost);
                        expGrass = Math.Max(expGrass, Math.Max(0.60f, settings.GrassPerCell) * grassBiomeMult * boost);
                        expRocks = Math.Max(expRocks, Math.Max(0.25f, settings.RocksPerCell) * rockBiomeMult * boost);
                        expDebris = Math.Max(expDebris, Math.Max(0.20f, settings.DebrisPerCell) * debrisBiomeMult * boost);
                    }
                    else if (propMask >= TerrainPaintOverlay.PropMaskTrees && propMask <= TerrainPaintOverlay.PropMaskDebris)
                    {
                        priorityCategory = (PropCategory)propMask;
                        float strongBoost = 0.85f + paintDensity * 1.90f;
                        switch (priorityCategory)
                        {
                            case PropCategory.Trees:
                                expTrees = Math.Max(expTrees, 0.90f + paintDensity * 1.25f);
                                break;
                            case PropCategory.Grass:
                                expGrass = Math.Max(expGrass, strongBoost);
                                break;
                            case PropCategory.Rocks:
                                expRocks = Math.Max(expRocks, strongBoost);
                                break;
                            case PropCategory.Debris:
                                expDebris = Math.Max(expDebris, strongBoost);
                                break;
                        }
                    }

                    // Enforce PropsAvoidSteepSlopes: skip trees & grass where max 4-neighbor step delta >= 3
                    if (isSteep)
                    {
                        expTrees = 0f;
                        expGrass = 0f;
                    }

                    // Determine category spawn order: painted category first (if specific), then Trees -> Rocks -> Debris -> Grass
                    FillSpawnOrder(priorityCategory, order);

                    for (int oi = 0; oi < 4 && cellPlacedCount < maxPerCell; oi++)
                    {
                        PropCategory cat = order[oi];
                        float expected = cat == PropCategory.Trees ? expTrees
                            : cat == PropCategory.Grass ? expGrass
                            : cat == PropCategory.Rocks ? expRocks
                            : expDebris;

                        if (expected <= 0.001f)
                            continue;

                        int catSalt = 400 + (int)cat * 97;
                        int desired = StochasticCount(expected, settings.Seed, gx, gz, catSalt);

                        // Ensure painted specific category spawns at least 1 item when cell has room & non-zero expected
                        if (priorityCategory == cat && desired == 0 && expected >= 0.75f)
                            desired = 1;

                        if (desired <= 0)
                            continue;

                        var biomePool = isSandyBeachTile
                            ? PropCatalog.GetSandyBeachProps(beachWaterKind, cell.ResolvedBiome, cell.ShoreDistance, cat)
                            : PropCatalog.GetPropsForBiome(cell.ResolvedBiome, cat);
                        var shorePool = (!isSandyBeachTile && (isShoreline || isBareGravelOrRockShore))
                            ? PropCatalog.GetShorelinePropsForWaterKind(cell.ResolvedBiome, beachWaterKind, cat)
                            : null;
                        var vergePool = isNearRoadVerge
                            ? PropCatalog.GetRoadsideVergeProps(cell.ResolvedBiome, cat)
                            : null;

                        if (biomePool.Count == 0 && (shorePool == null || shorePool.Count == 0) && (vergePool == null || vergePool.Count == 0))
                            continue;

                        for (int k = 0; k < desired && cellPlacedCount < maxPerCell; k++)
                        {
                            bool allowLarge = cellLargeCount < maxLargePerCell && !touchesBridge;
                            bool cellAllowWideRocks = allowWideRocks && !touchesBridge;

                            if (isNearRoadVerge && propMask < TerrainPaintOverlay.PropMaskAllBiome)
                            {
                                if (roadVergeBlendT <= 0.01f)
                                {
                                    // 1st tile bordering road: strictly low bushes, flowers, ferns & small pebbles (no tall trees / huge boulders)
                                    allowLarge = false;
                                    cellAllowWideRocks = false;
                                }
                                else
                                {
                                    float largeChance = roadVergeBlendT * roadVergeBlendT;
                                    if (PerlinNoise2D.Hash01(settings.Seed, gx, gz, catSalt + 3 + k * 11) >= largeChance)
                                    {
                                        allowLarge = false;
                                        cellAllowWideRocks = false;
                                    }
                                }
                            }

                            IReadOnlyList<PropDef> pool = biomePool;
                            if (isSandyBeachTile && propMask < TerrainPaintOverlay.PropMaskAllBiome)
                            {
                                // 100% strict sandy beach pool on sand tiles -> 0 mushrooms, 0 pinecones, 0 maple leaves, 0 mossy logs!
                                pool = biomePool;
                            }
                            else if (isBareGravelOrRockShore && shorePool != null && shorePool.Count > 0 && propMask < TerrainPaintOverlay.PropMaskAllBiome)
                            {
                                // Bare river gravel / coastal rock uses shoreline pool without leaking woodland mushrooms
                                pool = shorePool;
                            }
                            else if (vergePool != null && vergePool.Count > 0 && propMask < TerrainPaintOverlay.PropMaskAllBiome)
                            {
                                float vergePref = 1.0f - roadVergeBlendT * 0.92f;
                                if (biomePool.Count == 0 || PerlinNoise2D.Hash01(settings.Seed, gx, gz, catSalt + 19 + k * 13) < vergePref)
                                    pool = vergePool;
                            }
                            else if (shorePool != null && shorePool.Count > 0)
                            {
                                float shorePref = beachWaterKind == WaterBodyKind.Sea ? 0.94f : 0.65f;
                                if (biomePool.Count == 0 || PerlinNoise2D.Hash01(settings.Seed, gx, gz, catSalt + 13 + k * 7) < shorePref)
                                    pool = shorePool;
                            }

                            var chosen = PickWeightedProp(pool, allowLarge, cellAllowWideRocks, settings.Seed, gx, gz, catSalt + 29 + k * 23);
                            if (chosen == null)
                                continue;

                            if (TryPlacePropInCell(
                                chosen, gx, gz, surfaceTopY, settings.Seed, catSalt + 500 + k * 37,
                                placedX, placedZ, placedRadius, ref cellPlacedCount,
                                out PropPlacement placement))
                            {
                                if (chosen.IsLarge)
                                    cellLargeCount++;

                                if (chosen.IsModularTaigaPine)
                                {
                                    EmitModularTaigaPine(
                                        result,
                                        gx,
                                        gz,
                                        placement.RelX,
                                        surfaceTopY,
                                        placement.RelZ,
                                        placement.RotationCode,
                                        settings.Seed,
                                        catSalt + 600 + k * 43,
                                        uniquePropGuids);
                                }
                                else
                                {
                                    result.Props.Add(placement);
                                    uniquePropGuids.Add(placement.AssetId);

                                    switch (placement.Category)
                                    {
                                        case PropCategory.Trees: result.TreePropCount++; break;
                                        case PropCategory.Grass: result.GrassPropCount++; break;
                                        case PropCategory.Rocks: result.RockPropCount++; break;
                                        case PropCategory.Debris: result.DebrisPropCount++; break;
                                    }
                                }

                                dominantPreviewCat = UpdateDominantPreviewCategory(dominantPreviewCat, placement.Category);
                            }
                        }
                    }

                    result.CellPropCount[gx, gz] = (byte)cellPlacedCount;
                    result.CellPropPreviewCategory[gx, gz] = dominantPreviewCat;
                }
            }

            result.TotalPropCount = result.Props.Count;
            result.UniquePropAssetCount = uniquePropGuids.Count;
        }

        /// <summary>
        /// Assembles a procedural multi-piece custom Taiga conifer at (relX, relZ):
        /// 1) Base: Stackable Pine Stump grounded at surfaceTopY.
        /// 2) Trunk: 0..3 Stackable Pine Middle logs (1.24u pitch for 0.06u seamless socket overlap; bare bark below, sprigged bark under crown).
        /// 3) Crown: 1..3 Stackable Pine Top cones nested INTO each other (1.16u..1.36u pitch across 2.42u cones = ~48% overlap, NEVER tip-to-base!)
        ///    with alternating 15-degree whorl rotations for rich organic boreal silhouettes.
        /// </summary>
        private static void EmitModularTaigaPine(
            TerrainGenerationResult result,
            int gx,
            int gz,
            float relX,
            float surfaceTopY,
            float relZ,
            byte baseRotCode,
            int seed,
            int baseSalt,
            HashSet<Guid> uniquePropGuids)
        {
            float archRoll = PerlinNoise2D.Hash01(seed, gx, gz, baseSalt + 3);
            int middleCount;
            int topCount;

            if (archRoll < 0.12f)
            {
                // Compact young spruce on mossy stump: Stump + 0 Middle + 2 nested Tops (~4.7m)
                middleCount = 0;
                topCount = 2;
            }
            else if (archRoll < 0.20f)
            {
                // Slender young pine: Stump + 1 Middle + 1 Top (~4.7m)
                middleCount = 1;
                topCount = 1;
            }
            else if (archRoll < 0.50f)
            {
                // Classic medium Taiga pine: Stump + 1 Middle + 2 nested Tops (~6.0m)
                middleCount = 1;
                topCount = 2;
            }
            else if (archRoll < 0.76f)
            {
                // Lush full-crown Taiga spruce (exact screenshot archetype!): Stump + 1 Middle + 3 nested Tops (~7.2m)
                middleCount = 1;
                topCount = 3;
            }
            else if (archRoll < 0.91f)
            {
                // Tall timber pine: Stump + 2 Middles + 2 nested Tops (~7.2m)
                middleCount = 2;
                topCount = 2;
            }
            else if (archRoll < 0.98f)
            {
                // Old-growth Taiga giant: Stump + 2 Middles + 3 nested Tops (~8.5m)
                middleCount = 2;
                topCount = 3;
            }
            else
            {
                // Ancient boreal monarch: Stump + 3 Middles + 3 nested Tops (~9.7m)
                middleCount = 3;
                topCount = 3;
            }

            // 1. Grounded Stump (Height = 1.30u)
            AddTreePartPlacement(
                result,
                PropCatalog.PineStackStump,
                gx,
                gz,
                relX,
                surfaceTopY + PropCatalog.PineStackStump.EmbedY,
                relZ,
                baseRotCode,
                uniquePropGuids);

            // 2. Varied Middle Trunk Logs (Height = 1.30u, stepped by 1.24u for 0.06u seamless socket into piece below)
            const float TrunkStepY = 1.24f;
            for (int m = 0; m < middleCount; m++)
            {
                bool isTopmostTrunk = (m == middleCount - 1);
                PropDef[] midPool = isTopmostTrunk ? PropCatalog.PineStackUpperTrunks : PropCatalog.PineStackBareTrunks;
                int midIdx = (int)((uint)(PerlinNoise2D.Hash01(seed, gx, gz, baseSalt + 17 + m * 13) * midPool.Length) % (uint)midPool.Length);
                PropDef midDef = midPool[midIdx];

                int rotStep = 5 + (int)((uint)(PerlinNoise2D.Hash01(seed, gx, gz, baseSalt + 29 + m * 19) * 11f) % 11u);
                byte midRot = (byte)((baseRotCode + (m + 1) * rotStep) % 24);
                float midY = surfaceTopY + TrunkStepY * (m + 1);

                AddTreePartPlacement(result, midDef, gx, gz, relX, midY, relZ, midRot, uniquePropGuids);
            }

            // 3. Nested Crown Cones (Stackable Pine Top, Height = 2.42u):
            //    First cone sockets 0.18u onto the top of the trunk; each upper cone steps up by 1.16u..1.36u
            //    so ~48% (1.06u..1.26u) of each 2.42u cone nests INSIDE the cone beneath it (never stacked tip-to-base!).
            float trunkTopY = surfaceTopY + 1.29f + middleCount * TrunkStepY;
            float firstTopY = Math.Max(surfaceTopY + 0.65f, trunkTopY - 0.18f);
            float crownStepY = 1.16f + PerlinNoise2D.Hash01(seed, gx, gz, baseSalt + 71) * 0.20f;

            int crownRot = (baseRotCode + 3) % 24;
            for (int t = 0; t < topCount; t++)
            {
                float topY = firstTopY + t * crownStepY;
                if (t > 0)
                {
                    int twist = 5 + (int)((uint)(PerlinNoise2D.Hash01(seed, gx, gz, baseSalt + 89 + t * 23) * 6f) % 6u);
                    crownRot = (crownRot + twist) % 24;
                }

                AddTreePartPlacement(
                    result,
                    PropCatalog.PineStackTop,
                    gx,
                    gz,
                    relX,
                    topY,
                    relZ,
                    (byte)crownRot,
                    uniquePropGuids);
            }
        }

        private static void AddTreePartPlacement(
            TerrainGenerationResult result,
            PropDef part,
            int gx,
            int gz,
            float x,
            float y,
            float z,
            byte rotCode,
            HashSet<Guid> uniquePropGuids)
        {
            var placement = new PropPlacement
            {
                AssetId = part.AssetId,
                GridX = gx,
                GridZ = gz,
                RelX = x,
                RelY = (float)Math.Round(Math.Max(0f, y) * 100f) / 100f,
                RelZ = z,
                RotationCode = rotCode,
                Category = PropCategory.Trees,
                AssetName = part.AssetName
            };
            result.Props.Add(placement);
            uniquePropGuids.Add(placement.AssetId);
            result.TreePropCount++;
        }

        private static void TryPlaceUnderwaterBedProp(
            TerrainGenerationResult result,
            ref TerrainCell2x2 cell,
            int gx,
            int gz,
            int w,
            int d,
            int seed,
            PerlinNoise2D underwaterNoise,
            Span<float> placedX,
            Span<float> placedZ,
            Span<float> placedRadius,
            ref int placedCount,
            HashSet<Guid> uniquePropGuids)
        {
            var bedPool = PropCatalog.GetUnderwaterBedProps(cell.ResolvedBiome, cell.WaterKind);
            if (bedPool == null || bedPool.Count == 0)
                return;

            // Fixed lightweight probability (completely decoupled from user detail sliders; <= 1 prop per cell)
            float baseChance;
            switch (cell.WaterKind)
            {
                case WaterBodyKind.Stream:
                    baseChance = 0.36f;
                    break;
                case WaterBodyKind.River:
                    baseChance = cell.WaterDepthSteps <= 1 ? 0.42f : 0.36f;
                    break;
                case WaterBodyKind.Lake:
                    baseChance = cell.WaterDepthSteps <= 2 ? 0.36f : 0.24f;
                    break;
                case WaterBodyKind.Sea:
                    // Rich shallow coastal surf & reef zone (inDist <= 6), very sparse deep open ocean for maximum economy
                    baseChance = cell.WaterInwardDistance <= 5.5f ? 0.40f : 0.08f;
                    break;
                case WaterBodyKind.Natural:
                default:
                    // Keep outer open ocean very sparse on large Island maps for maximum GPU/Slab economy
                    baseChance = cell.WaterInwardDistance <= 4.5f ? 0.34f : 0.09f;
                    break;
            }

            float clusterPatch = underwaterNoise.SampleFbm01(gx, gz, 6.5f, 2, 0.5f, 2.0f);
            float chance = PerlinNoise2D.Clamp01(baseChance * (0.48f + clusterPatch * 1.05f));
            if (PerlinNoise2D.Hash01(seed, gx, gz, 733) >= chance)
                return;

            // Check if the underwater bed cell is flat relative to orthogonal neighbors (for wide reef rocks)
            bool flatBed = true;
            for (int dir = 0; dir < 4; dir++)
            {
                int nx = gx + OrthoDx[dir];
                int nz = gz + OrthoDz[dir];
                if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                    continue;
                ref TerrainCell2x2 nb = ref result.Cells[nx, nz];
                int nbFloor = nb.IsWater ? nb.WaterBedStep : nb.ElevationStep;
                if (nbFloor != cell.WaterBedStep)
                {
                    flatBed = false;
                    break;
                }
            }

            // Strictly filter to props that stay 100% submerged beneath the water surface
            float waterColumnUnits = Math.Max(1, cell.ElevationStep - cell.WaterBedStep) * TerrainGenerationResult.TileStepHeightUnits;
            float maxSubmergedHeight = waterColumnUnits - 0.05f;

            float totalWeight = 0f;
            for (int i = 0; i < bedPool.Count; i++)
            {
                var p = bedPool[i];
                if ((p.Height + p.EmbedY) > maxSubmergedHeight)
                    continue;
                if (!flatBed && (p.IsLarge || p.FootprintRadius >= 0.70f))
                    continue;
                totalWeight += Math.Max(0.01f, p.Weight);
            }

            if (totalWeight <= 1e-5f)
                return;

            float pick = PerlinNoise2D.Hash01(seed, gx, gz, 761) * totalWeight;
            float accum = 0f;
            PropDef chosen = null;

            for (int i = 0; i < bedPool.Count; i++)
            {
                var p = bedPool[i];
                if ((p.Height + p.EmbedY) > maxSubmergedHeight)
                    continue;
                if (!flatBed && (p.IsLarge || p.FootprintRadius >= 0.70f))
                    continue;

                chosen = p;
                accum += Math.Max(0.01f, p.Weight);
                if (pick <= accum)
                    break;
            }

            if (chosen == null)
                return;

            float bedTopY = (cell.WaterBedStep + 1) * TerrainGenerationResult.TileStepHeightUnits;
            if (TryPlacePropInCell(
                chosen, gx, gz, bedTopY, seed, 811,
                placedX, placedZ, placedRadius, ref placedCount,
                out PropPlacement bedPlacement))
            {
                result.Props.Add(bedPlacement);
                uniquePropGuids.Add(bedPlacement.AssetId);
                switch (bedPlacement.Category)
                {
                    case PropCategory.Trees: result.TreePropCount++; break;
                    case PropCategory.Grass: result.GrassPropCount++; break;
                    case PropCategory.Rocks: result.RockPropCount++; break;
                    case PropCategory.Debris: result.DebrisPropCount++; break;
                }
            }
        }

        private static void PopulateBridgeStructureForCell(
            TerrainGenerationResult result,
            ref TerrainCell2x2 cell,
            int gx,
            int gz,
            int w,
            int d,
            int seed,
            HashSet<Guid> uniquePropGuids)
        {
            float originX = gx * TerrainGenerationResult.TileFootprintUnits;
            float originZ = gz * TerrainGenerationResult.TileFootprintUnits;
            float cx = originX + 1.0f;
            float cz = originZ + 1.0f;

            float deckBottomY = cell.ElevationStep * TerrainGenerationResult.TileStepHeightUnits;
            float deckTopY = (cell.ElevationStep + 1) * TerrainGenerationResult.TileStepHeightUnits;
            int underStep = cell.IsBridgeOverWater ? cell.WaterBedStep : cell.BridgeUnderGroundStep;
            float bedFloorY = Math.Max(0f, underStep * TerrainGenerationResult.TileStepHeightUnits + 0.02f);
            float bedTopY = (underStep + 1) * TerrainGenerationResult.TileStepHeightUnits;

            bool isStone = cell.IsStoneBridge;
            PropDef railProp = isStone
                ? (cell.ResolvedBiome == BiomeId.AncientRuins ? PropCatalog.BridgeStoneRopeFence2m : PropCatalog.BridgeStoneParapet2m)
                : (cell.NearestWaterKind == WaterBodyKind.Sea ? PropCatalog.BridgeHarborRailing2m : PropCatalog.BridgeWoodRailing2m);

            float railInset = isStone ? 0.26f : 0.15f;
            int openSideMask = 0; // bit 0=N, 1=E, 2=S, 3=W
            int placedInCell = 0;

            // 1. Continuous 2m Side Railings / Parapets along the entire extended bridge span (walkway & road ends stay 100% open!)
            for (int dir = 0; dir < 4; dir++)
            {
                int nx = gx + OrthoDx[dir];
                int nz = gz + OrthoDz[dir];
                if ((uint)nx >= (uint)w || (uint)nz >= (uint)d)
                    continue;

                ref TerrainCell2x2 nb = ref result.Cells[nx, nz];
                if (nb.IsRoad)
                    continue;

                openSideMask |= (1 << dir);

                float rx = cx;
                float rz = cz;
                byte rotCode;

                switch (dir)
                {
                    case 0: // North (+Z)
                        rz = originZ + 2.0f - railInset;
                        rotCode = 0;
                        break;
                    case 1: // East (+X)
                        rx = originX + 2.0f - railInset;
                        rotCode = 6;
                        break;
                    case 2: // South (-Z)
                        rz = originZ + railInset;
                        rotCode = 12;
                        break;
                    default: // West (-X)
                        rx = originX + railInset;
                        rotCode = 18;
                        break;
                }

                AddExactStructuralProp(result, railProp, gx, gz, rx, deckTopY, rz, rotCode, uniquePropGuids);
                placedInCell++;
            }

            // 2. Underwater-to-Deck or Sloped-Bank-to-Deck Support Piles (Wooden) / Stone Piers (Stone)
            //    Placed wherever there is open air under the bridge deck (cell.ElevationStep - underStep >= 2)
            //    and strictly socketed so piles NEVER poke above the bridge deck!
            bool hasAirUnderDeck = (cell.ElevationStep - underStep) >= 2;
            bool shouldPlacePierHere = hasAirUnderDeck && (!isStone || (((gx + gz) & 1) == 0));
            if (shouldPlacePierHere && openSideMask != 0)
            {
                for (int dir = 0; dir < 4; dir++)
                {
                    if ((openSideMask & (1 << dir)) == 0)
                        continue;

                    // On narrow 1-cell spans with opposite N+S or E+W open sides, place symmetric twin piles on both edges;
                    // on wide bridges, each edge cell has 1 open side and gets its own outer pile/pier!
                    float pierInset = isStone ? 0.34f : 0.24f;
                    float px = cx;
                    float pz = cz;
                    switch (dir)
                    {
                        case 0: pz = originZ + 2.0f - pierInset; break;
                        case 1: px = originX + 2.0f - pierInset; break;
                        case 2: pz = originZ + pierInset; break;
                        default: px = originX + pierInset; break;
                    }

                    PlaceBridgePierColumn(
                        result,
                        isStone,
                        gx,
                        gz,
                        px,
                        pz,
                        bedFloorY,
                        bedTopY,
                        deckBottomY,
                        deckTopY,
                        uniquePropGuids,
                        ref placedInCell);
                }
            }

            if (placedInCell > 0)
            {
                result.CellPropCount[gx, gz] = (byte)Math.Min(8, placedInCell);
                result.CellPropPreviewCategory[gx, gz] = (byte)PropCategory.Debris;
            }
        }

        private static void PlaceBridgePierColumn(
            TerrainGenerationResult result,
            bool isStone,
            int gx,
            int gz,
            float px,
            float pz,
            float bedFloorY,
            float bedTopY,
            float deckBottomY,
            float deckTopY,
            HashSet<Guid> uniquePropGuids,
            ref int placedInCell)
        {
            PropDef shortPier = isStone ? PropCatalog.RoadStoneBollard : PropCatalog.BridgeWoodPile1m;     // H ~ 1.00m
            PropDef tallPier = isStone ? PropCatalog.BridgeStonePier2m : PropCatalog.RoadShoringPillar2m; // H = 2.00m

            float gapToDeckBottom = deckBottomY - bedTopY;
            float maxTopAllowed = deckTopY - 0.12f;

            if (gapToDeckBottom <= 1.02f)
            {
                float y = PerlinNoise2D.Clamp(maxTopAllowed - shortPier.Height, bedFloorY, deckBottomY);
                if (y + shortPier.Height <= deckTopY - 0.05f)
                {
                    AddExactStructuralProp(result, shortPier, gx, gz, px, y, pz, 0, uniquePropGuids);
                    placedInCell++;
                }
                return;
            }

            // Stack 2m piers cleanly from bedTopY up into the underside of the bridge deck
            float topSegY = Math.Max(bedFloorY, maxTopAllowed - tallPier.Height);
            if (topSegY + tallPier.Height <= deckTopY - 0.05f)
            {
                AddExactStructuralProp(result, tallPier, gx, gz, px, topSegY, pz, 0, uniquePropGuids);
                placedInCell++;
            }

            float curY = bedTopY;
            int safety = 4;
            while (curY + 0.35f < topSegY && safety-- > 0)
            {
                if (curY + tallPier.Height <= deckTopY - 0.05f)
                {
                    AddExactStructuralProp(result, tallPier, gx, gz, px, curY, pz, 0, uniquePropGuids);
                    placedInCell++;
                }
                curY += 1.85f;
            }
        }

        private static void AddExactStructuralProp(
            TerrainGenerationResult result,
            PropDef prop,
            int gx,
            int gz,
            float x,
            float y,
            float z,
            byte rotCode,
            HashSet<Guid> uniquePropGuids)
        {
            var placement = new PropPlacement
            {
                AssetId = prop.AssetId,
                GridX = gx,
                GridZ = gz,
                RelX = (float)Math.Round(x * 100f) / 100f,
                RelY = (float)Math.Round(Math.Max(0f, y + prop.EmbedY) * 100f) / 100f,
                RelZ = (float)Math.Round(z * 100f) / 100f,
                RotationCode = rotCode,
                Category = prop.Category,
                AssetName = prop.AssetName
            };
            result.Props.Add(placement);
            uniquePropGuids.Add(placement.AssetId);
            result.DebrisPropCount++;
        }

        private static void TryPlaceRoadEarthworkProp(
            TerrainGenerationResult result,
            ref TerrainCell2x2 cell,
            int gx,
            int gz,
            int w,
            int d,
            int seed,
            HashSet<Guid> uniquePropGuids)
        {
            // Bridge Abutment Entrance Bollards / Lanterns right where dry road shoulders meet a 3D bridge!
            if (cell.RoadDistance <= 1.45f)
            {
                bool touchesBridge = false;
                bool stoneBridgeAdj = false;
                for (int dz = -1; dz <= 1; dz++)
                {
                    int nz = gz + dz;
                    if ((uint)nz >= (uint)d) continue;
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = gx + dx;
                        if ((uint)nx >= (uint)w) continue;
                        if (result.Cells[nx, nz].IsBridge)
                        {
                            touchesBridge = true;
                            stoneBridgeAdj = result.Cells[nx, nz].IsStoneBridge;
                            break;
                        }
                    }
                    if (touchesBridge) break;
                }

                if (touchesBridge && PerlinNoise2D.Hash01(seed, gx, gz, 887) < 0.65f)
                {
                    PropDef abutmentProp = stoneBridgeAdj
                        ? PropCatalog.RoadStoneBollard
                        : (PerlinNoise2D.Hash01(seed, gx, gz, 889) < 0.28f
                            ? PropCatalog.BridgeEntryTorch
                            : PropCatalog.RoadRopeGuard);

                    float surfY = (cell.ElevationStep + 1) * TerrainGenerationResult.TileStepHeightUnits;
                    float bx = gx * TerrainGenerationResult.TileFootprintUnits + 1.0f;
                    float bz = gz * TerrainGenerationResult.TileFootprintUnits + 1.0f;
                    AddExactStructuralProp(result, abutmentProp, gx, gz, bx, surfY, bz, 0, uniquePropGuids);
                    result.CellPropCount[gx, gz] = 1;
                    result.CellPropPreviewCategory[gx, gz] = (byte)PropCategory.Debris;
                    return;
                }
            }

            // Place subtle human-built retaining supports ONLY right at the toe of steep hill cuts
            // or guard bollards along the upper shoulder of high valley embankments (strictly <= 1 prop/cell).
            if (cell.RoadDistance > 1.55f)
                return;

            float effCut = Math.Max(cell.RoadCutDepth, cell.NearbyRoadCut * 0.85f);
            float effFill = Math.Max(cell.RoadFillHeight, cell.NearbyRoadFill * 0.85f);

            bool isSteepCutToe = effCut >= 1.75f;
            bool isHighEmbankmentEdge = !isSteepCutToe && effFill >= 1.90f && cell.RoadDistance <= 1.42f;
            if (!isSteepCutToe && !isHighEmbankmentEdge)
                return;

            float chance = isSteepCutToe
                ? (effCut >= 2.8f ? 0.36f : 0.26f)
                : (effFill >= 2.8f ? 0.24f : 0.16f);

            if (PerlinNoise2D.Hash01(seed, gx, gz, 907) >= chance)
                return;

            IReadOnlyList<PropDef> pool = isSteepCutToe
                ? PropCatalog.GetRoadCutRetainingProps(cell.ResolvedBiome, deepCut: effCut >= 2.6f)
                : PropCatalog.GetRoadEmbankmentGuardProps(cell.ResolvedBiome);

            PropDef chosen = PickWeightedProp(pool, allowLarge: false, allowWideRocks: false, seed, gx, gz, 929);
            if (chosen == null)
                return;

            // Detect direction toward adjacent road cell so retaining beams/fences align parallel to the road edge!
            float dirToRoadX = 0f;
            float dirToRoadZ = 0f;
            for (int dz = -1; dz <= 1; dz++)
            {
                int nz = gz + dz;
                if ((uint)nz >= (uint)d) continue;
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dz == 0) continue;
                    int nx = gx + dx;
                    if ((uint)nx >= (uint)w) continue;
                    if (result.Cells[nx, nz].IsRoad)
                    {
                        float wgt = (dx == 0 || dz == 0) ? 1.5f : 0.7f;
                        dirToRoadX += dx * wgt;
                        dirToRoadZ += dz * wgt;
                    }
                }
            }

            float norm = (float)Math.Sqrt(dirToRoadX * dirToRoadX + dirToRoadZ * dirToRoadZ);
            if (norm > 1e-4f)
            {
                dirToRoadX /= norm;
                dirToRoadZ /= norm;
            }

            float cellOriginX = gx * TerrainGenerationResult.TileFootprintUnits;
            float cellOriginZ = gz * TerrainGenerationResult.TileFootprintUnits;
            float nudge = isSteepCutToe ? -0.18f : 0.22f; // cut support sits snugly against cut face; embankment bollard sits near road crest
            float jitterX = (PerlinNoise2D.Hash01(seed, gx, gz, 941) * 2f - 1f) * 0.22f;
            float jitterZ = (PerlinNoise2D.Hash01(seed, gx, gz, 947) * 2f - 1f) * 0.22f;

            float candX = PerlinNoise2D.Clamp(cellOriginX + 1.0f + dirToRoadX * nudge + jitterX, cellOriginX + 0.36f, cellOriginX + 1.64f);
            float candZ = PerlinNoise2D.Clamp(cellOriginZ + 1.0f + dirToRoadZ * nudge + jitterZ, cellOriginZ + 0.36f, cellOriginZ + 1.64f);

            float surfaceTopY = (cell.ElevationStep + 1) * TerrainGenerationResult.TileStepHeightUnits;
            float relX = (float)Math.Round(candX * 100f) / 100f;
            float relZ = (float)Math.Round(candZ * 100f) / 100f;
            float relY = (float)Math.Round(Math.Max(0f, surfaceTopY + chosen.EmbedY) * 100f) / 100f;

            // Align tangent to road edge (24 discrete 15-degree steps around 360 degrees)
            byte rot;
            if (norm > 1e-4f)
            {
                // Road tangent vector (-dirToRoadZ, dirToRoadX)
                float tangAngleDeg = (float)(Math.Atan2(-dirToRoadZ, dirToRoadX) * (180.0 / Math.PI));
                if (tangAngleDeg < 0f)
                    tangAngleDeg += 360f;
                // support beam 1x1 is oriented along Z rather than X -> rotate 90 degrees (+6 steps)
                int baseCode = (int)Math.Round(tangAngleDeg / 15f) % 24;
                if (string.Equals(chosen.AssetName, "support beam 1x1", StringComparison.Ordinal))
                    baseCode = (baseCode + 6) % 24;
                if (PerlinNoise2D.Hash01(seed, gx, gz, 953) < 0.5f)
                    baseCode = (baseCode + 12) % 24;
                rot = (byte)baseCode;
            }
            else
            {
                rot = (byte)((uint)(PerlinNoise2D.Hash01(seed, gx, gz, 953) * 24f) % 24u);
            }

            var placement = new PropPlacement
            {
                AssetId = chosen.AssetId,
                GridX = gx,
                GridZ = gz,
                RelX = relX,
                RelY = relY,
                RelZ = relZ,
                RotationCode = rot,
                Category = chosen.Category,
                AssetName = chosen.AssetName
            };

            result.Props.Add(placement);
            uniquePropGuids.Add(placement.AssetId);
            result.DebrisPropCount++;
            result.CellPropCount[gx, gz] = 1;
            result.CellPropPreviewCategory[gx, gz] = (byte)PropCategory.Debris;
        }

        private static WaterBodyKind PickPrimaryWaterKind(WaterBodyKind current, WaterBodyKind candidate)
        {
            if (candidate == WaterBodyKind.None)
                return current;
            if (current == WaterBodyKind.None)
                return candidate;
            // Priority: Lake > River > Stream > Natural
            return (int)candidate > (int)current ? candidate : current;
        }

        private static bool TryPlacePropInCell(
            PropDef prop,
            int gx,
            int gz,
            float surfaceTopY,
            int seed,
            int baseSalt,
            Span<float> placedX,
            Span<float> placedZ,
            Span<float> placedRadius,
            ref int placedCount,
            out PropPlacement placement)
        {
            placement = default;
            if (placedCount >= 8)
                return false;

            bool isWideRock = prop.Category == PropCategory.Rocks && prop.FootprintRadius >= WideRockFootprintThreshold;
            float maxJitter = isWideRock
                ? WideRockMaxJitter
                : (prop.IsLarge ? LargePropMaxJitter : SmallPropMaxJitter);

            float cellOriginX = gx * TerrainGenerationResult.TileFootprintUnits;
            float cellOriginZ = gz * TerrainGenerationResult.TileFootprintUnits;
            float minWorldX = cellOriginX + CellMinInset;
            float maxWorldX = cellOriginX + CellMaxInset;
            float minWorldZ = cellOriginZ + CellMinInset;
            float maxWorldZ = cellOriginZ + CellMaxInset;

            float radius = Math.Clamp(prop.FootprintRadius, 0.16f, 0.85f);
            const int MaxRetries = 6;

            for (int attempt = 0; attempt < MaxRetries; attempt++)
            {
                int salt = baseSalt + attempt * 11;
                float jx = (PerlinNoise2D.Hash01(seed, gx, gz, salt) * 2f - 1f) * maxJitter;
                float jz = (PerlinNoise2D.Hash01(seed, gx, gz, salt + 3) * 2f - 1f) * maxJitter;

                float candX = PerlinNoise2D.Clamp(cellOriginX + 1.0f + jx, minWorldX, maxWorldX);
                float candZ = PerlinNoise2D.Clamp(cellOriginZ + 1.0f + jz, minWorldZ, maxWorldZ);

                bool overlaps = false;
                for (int i = 0; i < placedCount; i++)
                {
                    float dx = candX - placedX[i];
                    float dz = candZ - placedZ[i];
                    float minSep = Math.Clamp((radius + placedRadius[i]) * 0.55f, 0.34f, 0.82f);
                    if (dx * dx + dz * dz < minSep * minSep)
                    {
                        overlaps = true;
                        break;
                    }
                }

                if (overlaps)
                    continue;

                // Snap to 0.01u grid matching TaleSpire's Pos54Bits10 prop precision
                float relX = (float)Math.Round(candX * 100f) / 100f;
                float relZ = (float)Math.Round(candZ * 100f) / 100f;
                float relY = (float)Math.Round(Math.Max(0f, surfaceTopY + prop.EmbedY) * 100f) / 100f;
                byte rot = (byte)((uint)(PerlinNoise2D.Hash01(seed, gx, gz, salt + 7) * 24f) % 24u);

                placedX[placedCount] = relX;
                placedZ[placedCount] = relZ;
                placedRadius[placedCount] = radius;
                placedCount++;

                placement = new PropPlacement
                {
                    AssetId = prop.AssetId,
                    GridX = gx,
                    GridZ = gz,
                    RelX = relX,
                    RelY = relY,
                    RelZ = relZ,
                    RotationCode = rot,
                    Category = prop.Category,
                    AssetName = prop.AssetName
                };
                return true;
            }

            return false;
        }

        private static PropDef PickWeightedProp(
            IReadOnlyList<PropDef> pool,
            bool allowLarge,
            bool allowWideRocks,
            int seed,
            int gx,
            int gz,
            int salt)
        {
            if (pool == null || pool.Count == 0)
                return null;

            float totalWeight = 0f;
            for (int i = 0; i < pool.Count; i++)
            {
                var p = pool[i];
                if (!allowLarge && p.IsLarge)
                    continue;
                if (!allowWideRocks && p.Category == PropCategory.Rocks && p.FootprintRadius >= WideRockFootprintThreshold)
                    continue;
                totalWeight += Math.Max(0.01f, p.Weight);
            }

            if (totalWeight <= 1e-5f)
                return null;

            float pick = PerlinNoise2D.Hash01(seed, gx, gz, salt) * totalWeight;
            float accum = 0f;
            PropDef lastEligible = null;

            for (int i = 0; i < pool.Count; i++)
            {
                var p = pool[i];
                if (!allowLarge && p.IsLarge)
                    continue;
                if (!allowWideRocks && p.Category == PropCategory.Rocks && p.FootprintRadius >= WideRockFootprintThreshold)
                    continue;

                lastEligible = p;
                accum += Math.Max(0.01f, p.Weight);
                if (pick <= accum)
                    return p;
            }

            return lastEligible;
        }

        private static int StochasticCount(float expected, int seed, int gx, int gz, int salt)
        {
            if (expected <= 0f)
                return 0;

            int whole = (int)Math.Floor(expected);
            float frac = expected - whole;
            if (frac > 1e-4f && PerlinNoise2D.Hash01(seed, gx, gz, salt) < frac)
                whole++;
            return whole;
        }

        private static void FillSpawnOrder(PropCategory priority, Span<PropCategory> order)
        {
            if (priority == PropCategory.AllBiome)
            {
                order[0] = PropCategory.Trees;
                order[1] = PropCategory.Rocks;
                order[2] = PropCategory.Debris;
                order[3] = PropCategory.Grass;
                return;
            }

            order[0] = priority;
            int idx = 1;
            PropCategory[] defaults = { PropCategory.Trees, PropCategory.Rocks, PropCategory.Debris, PropCategory.Grass };
            for (int i = 0; i < 4; i++)
            {
                if (defaults[i] != priority)
                    order[idx++] = defaults[i];
            }
        }

        private static byte UpdateDominantPreviewCategory(byte current, PropCategory candidate)
        {
            byte cand = (byte)candidate;
            if (current == 0)
                return cand;

            int curPrio = CategoryPreviewPriority(current);
            int candPrio = CategoryPreviewPriority(cand);
            return candPrio > curPrio ? cand : current;
        }

        private static int CategoryPreviewPriority(byte cat)
        {
            switch ((PropCategory)cat)
            {
                case PropCategory.Trees: return 4;
                case PropCategory.Rocks: return 3;
                case PropCategory.Debris: return 2;
                case PropCategory.Grass: return 1;
                default: return 0;
            }
        }

        private static void GetBiomeCategoryMultipliers(
            BiomeId biome,
            out float trees,
            out float grass,
            out float rocks,
            out float debris)
        {
            switch (biome)
            {
                case BiomeId.Grassland:
                    // Open sunny meadow: flowers/ferns/bushes and only rare solitary trees
                    trees = 0.25f; grass = 1.20f; rocks = 0.45f; debris = 0.55f;
                    break;
                case BiomeId.Forest:
                    // Dense lush woodland: abundant trees, mushrooms, pinecones, logs & stumps
                    trees = 1.65f; grass = 1.35f; rocks = 0.50f; debris = 1.25f;
                    break;
                case BiomeId.Taiga:
                    // Boreal conifer Taiga: noticeably denser standing trees than Forest while keeping breathable glades
                    trees = 2.35f; grass = 1.00f; rocks = 0.70f; debris = 1.15f;
                    break;
                case BiomeId.Jungle:
                    trees = 1.65f; grass = 1.55f; rocks = 0.60f; debris = 1.10f;
                    break;
                case BiomeId.Swamp:
                    // Calmer, eerie, de-cluttered swamp (~0.72x overall)
                    trees = 0.72f; grass = 0.75f; rocks = 0.50f; debris = 0.72f;
                    break;
                case BiomeId.Desert:
                    trees = 0.45f; grass = 0.45f; rocks = 1.05f; debris = 0.90f;
                    break;
                case BiomeId.Snow:
                    trees = 0.75f; grass = 0.35f; rocks = 1.10f; debris = 0.65f;
                    break;
                case BiomeId.RockyHighlands:
                    trees = 0.40f; grass = 0.35f; rocks = 1.75f; debris = 1.00f;
                    break;
                case BiomeId.Volcanic:
                    trees = 0.35f; grass = 0.45f; rocks = 1.65f; debris = 1.15f;
                    break;
                case BiomeId.AncientRuins:
                    trees = 0.70f; grass = 0.85f; rocks = 0.85f; debris = 1.85f;
                    break;
                case BiomeId.Aberration:
                    trees = 0.90f; grass = 1.30f; rocks = 1.35f; debris = 1.25f;
                    break;
                default:
                    trees = 1.0f; grass = 1.0f; rocks = 1.0f; debris = 1.0f;
                    break;
            }
        }
    }
}
