using System;

namespace TSTerrainGenerator.Core
{
    public enum ReliefProfile
    {
        RollingHills = 0,
        Plains = 1,
        MountainRidges = 2,
        TerracedPlateau = 3,
        ValleyCanyon = 4,
        Island = 5
    }

    public enum BiomeBlendMode
    {
        SingleBiome = 0,
        DualPerlinPatches = 1,
        DualElevation = 2,
        DualGradient = 3,
        DualRadial = 4,
        MultiBiomeClimate = 5
    }

    public enum PreviewRenderMode
    {
        BiomeAndRelief = 0,
        Heightmap = 1,
        BiomeMask = 2
    }

    public enum AutoWaterPreset
    {
        None = 0,
        ThroughRiver = 1,
        RiverAndTributaries = 2,
        Lakeland = 3,
        GreatLake = 4,
        SeaCoast = 5
    }

    public enum RiverFlowDirection
    {
        AutoByRelief = 0,
        TopToBottom = 1,
        Horizontal = 2
    }

    public enum BridgeStyle
    {
        AutoByRoad = 0,
        Wooden = 1,
        Stone = 2
    }

    /// <summary>
    /// Complete configuration for 2x2 Perlin-noise procedural terrain generation (up to 256x256 2x2 cells = 512x512 1x1 tiles).
    /// </summary>
    [Serializable]
    public sealed class TerrainGenSettings
    {
        public const int MinGridSize2x2 = 4;
        public const int MaxGridSize2x2 = 256; // 256x256 2x2 tiles = 512x512 standard 1x1 tiles (512x512 world units)
        public const int RecommendedMaxPropsPerCell = 3;

        // Default Multi-Biome mask: Grassland, Forest, Taiga, Jungle, Desert, Snow, Swamp, RockyHighlands
        public const uint DefaultMultiBiomeMask =
            (1u << (int)BiomeId.Grassland) |
            (1u << (int)BiomeId.Forest) |
            (1u << (int)BiomeId.Taiga) |
            (1u << (int)BiomeId.Jungle) |
            (1u << (int)BiomeId.Desert) |
            (1u << (int)BiomeId.Snow) |
            (1u << (int)BiomeId.Swamp) |
            (1u << (int)BiomeId.RockyHighlands);

        // UI language (English by default)
        public UiLanguage Language = UiLanguage.English;

        // Grid dimensions in 2x2 tiles (each 2x2 tile is 2.0 x 2.0 TaleSpire units)
        public int GridWidth2x2 = 32;
        public int GridDepth2x2 = 32;
        public int Seed = 1337;

        // Relief & Perlin Noise parameters
        public ReliefProfile Profile = ReliefProfile.RollingHills;
        public float NoiseScale = 20f;
        public int Octaves = 4;
        public float Persistence = 0.50f;
        public float Lacunarity = 2.00f;
        public float DomainWarpStrength = 0.35f;

        // Vertical shaping (1 step = 0.5 world units = thickness of one 2x2 surface floor tile)
        public int MaxElevationSteps = 10;
        public float ElevationCurvePower = 1.15f;
        public int TerraceSteps = 0;

        // Gap sealing: places supporting 2x2 slabs underneath any cell where elevation transitions by >= 1 slab
        public bool FillVerticalGaps = true;
        public int UnderSlabOverlapLayers = 1;
        public int MaxColumnStackCap = 12;

        // Procedural hydrology, realistic valley carving & shoreline blending
        public AutoWaterPreset WaterPreset = AutoWaterPreset.RiverAndTributaries;
        public RiverFlowDirection RiverDirection = RiverFlowDirection.AutoByRelief;
        public int RiverWidthCells = 2;          // 1..4 cells of 2x2 (= 2..8 TaleSpire units)
        public int ShoreBlendCells = 5;          // 1..10 cells of smooth valley/beach grading
        public bool BlendShorelineTiles = true;  // auto-blend sand, gravel, wet earth/marsh shoreline 2x2 tiles

        // Water level in lowlands (floodplains / Island sea level)
        public bool EnableWaterLevel = false;
        public int WaterLevelStep = 1;

        // Tile orientation randomization
        public bool RandomizeTileRotation = true;

        // Biome selection & blending
        public BiomeBlendMode BlendMode = BiomeBlendMode.DualPerlinPatches;
        public BiomeId PrimaryBiome = BiomeId.Grassland;
        public BiomeId SecondaryBiome = BiomeId.RockyHighlands;
        public float BiomeNoiseScale = 18f;
        public float BiomeMixBalance = 0.42f;
        public float BiomeTransitionSharpness = 0.35f;
        public float GradientAngleDegrees = 45f;
        public uint MultiBiomeEnabledMask = DefaultMultiBiomeMask;

        // Medieval road generation (pure built-in Medieval Fantasy 2x2 tiles)
        public bool EnableRoads = true;
        public AutoRoadLayout AutoRoadLayout = AutoRoadLayout.Disabled;
        public RoadType RoadType = RoadType.CountryRoad;
        public RoadMaterial RoadMaterial = RoadMaterial.GravelDirt;
        public int RoadWidthCells = 2;              // 1..3 cells of 2x2 (= 2..6 TaleSpire units)
        public int RoadElevationOffsetSteps = 0;    // -4..+4 steps (-2.0u cut .. 0 flush .. +2.0u embankment)
        public int RoadShoulderBlendCells = 2;      // 0..5 cells smooth bank/shoulder grading
        public float RoadSlopeAvoidance = 0.72f;    // 0..1 slope penalty weight for A* pathfinding
        public float RoadMeanderStrength = 0.35f;   // 0..1 organic curvature noise weight
        public bool RoadSmoothProfile = true;
        public bool RoadAllowBridgesOverWater = true;
        public BridgeStyle RoadBridgeStyle = BridgeStyle.AutoByRoad;

        // Procedural & painted medieval props (pure Medieval Fantasy pack)
        public bool EnableProps = true;
        public int MaxPropsPerCell = RecommendedMaxPropsPerCell; // 0..8, default 3 (e.g. 1 tree + 2 flora/rocks)
        public float PropGlobalDensity = 0.42f;                  // 0..1 (calmer default ~10-15k props at 256x256)
        public float TreesPerCell = 0.30f;                       // 0..4
        public float GrassPerCell = 0.85f;                       // 0..4
        public float RocksPerCell = 0.25f;                       // 0..4
        public float DebrisPerCell = 0.15f;                      // 0..4
        public bool PropsAvoidRoads = true;
        public bool PropsAvoidSteepSlopes = true;
        public bool ShowPropsOnPreview = true;

        // Placement coordinates
        public bool PlaceAtCameraCenter = true;
        public float CustomOriginX = 0f;
        public float CustomOriginY = 0f;
        public float CustomOriginZ = 0f;
        public bool ClearTargetAreaBeforePlace = true;

        public int WorldWidthUnits => GridWidth2x2 * 2;
        public int WorldDepthUnits => GridDepth2x2 * 2;
        public float MaxWorldHeightUnits => MaxElevationSteps * 0.5f;

        public void ClampAndValidate()
        {
            if (!Enum.IsDefined(typeof(UiLanguage), Language))
                Language = UiLanguage.English;

            GridWidth2x2 = Math.Clamp(GridWidth2x2, MinGridSize2x2, MaxGridSize2x2);
            GridDepth2x2 = Math.Clamp(GridDepth2x2, MinGridSize2x2, MaxGridSize2x2);

            NoiseScale = PerlinNoise2D.Clamp(NoiseScale, 3f, 160f);
            Octaves = Math.Clamp(Octaves, 1, 6);
            Persistence = PerlinNoise2D.Clamp(Persistence, 0.15f, 0.85f);
            Lacunarity = PerlinNoise2D.Clamp(Lacunarity, 1.25f, 3.50f);
            DomainWarpStrength = PerlinNoise2D.Clamp(DomainWarpStrength, 0f, 1.50f);

            MaxElevationSteps = Math.Clamp(MaxElevationSteps, 0, 32);
            ElevationCurvePower = PerlinNoise2D.Clamp(ElevationCurvePower, 0.35f, 3.00f);
            TerraceSteps = Math.Clamp(TerraceSteps, 0, 16);
            UnderSlabOverlapLayers = Math.Clamp(UnderSlabOverlapLayers, 1, 4);
            MaxColumnStackCap = Math.Clamp(MaxColumnStackCap, 2, 32);

            WaterLevelStep = Math.Clamp(WaterLevelStep, 0, Math.Max(0, MaxElevationSteps));
            RiverWidthCells = Math.Clamp(RiverWidthCells, 1, 4);
            ShoreBlendCells = Math.Clamp(ShoreBlendCells, 1, 14);

            if (!Enum.IsDefined(typeof(AutoWaterPreset), WaterPreset))
                WaterPreset = AutoWaterPreset.RiverAndTributaries;
            if (!Enum.IsDefined(typeof(RiverFlowDirection), RiverDirection))
                RiverDirection = RiverFlowDirection.AutoByRelief;
            if (!Enum.IsDefined(typeof(BridgeStyle), RoadBridgeStyle))
                RoadBridgeStyle = BridgeStyle.AutoByRoad;

            BiomeNoiseScale = PerlinNoise2D.Clamp(BiomeNoiseScale, 3f, 160f);
            BiomeMixBalance = PerlinNoise2D.Clamp01(BiomeMixBalance);
            BiomeTransitionSharpness = PerlinNoise2D.Clamp01(BiomeTransitionSharpness);
            if (float.IsNaN(GradientAngleDegrees) || float.IsInfinity(GradientAngleDegrees))
                GradientAngleDegrees = 45f;
            else
                GradientAngleDegrees = ((GradientAngleDegrees % 360f) + 360f) % 360f;

            uint allValidBiomesMask = (1u << BiomeCatalog.BiomeCount) - 1u;
            MultiBiomeEnabledMask &= allValidBiomesMask;
            if (MultiBiomeEnabledMask == 0u)
                MultiBiomeEnabledMask = DefaultMultiBiomeMask;

            if (!Enum.IsDefined(typeof(BiomeId), PrimaryBiome))
                PrimaryBiome = BiomeId.Grassland;
            if (!Enum.IsDefined(typeof(BiomeId), SecondaryBiome))
                SecondaryBiome = BiomeId.RockyHighlands;

            RoadWidthCells = Math.Clamp(RoadWidthCells, 1, 3);
            RoadElevationOffsetSteps = Math.Clamp(RoadElevationOffsetSteps, -4, 4);
            RoadShoulderBlendCells = Math.Clamp(RoadShoulderBlendCells, 0, 5);
            RoadSlopeAvoidance = PerlinNoise2D.Clamp01(RoadSlopeAvoidance);
            RoadMeanderStrength = PerlinNoise2D.Clamp01(RoadMeanderStrength);

            if (!Enum.IsDefined(typeof(AutoRoadLayout), AutoRoadLayout))
                AutoRoadLayout = AutoRoadLayout.Disabled;
            if (!Enum.IsDefined(typeof(RoadType), RoadType))
                RoadType = RoadType.CountryRoad;
            if (!Enum.IsDefined(typeof(RoadMaterial), RoadMaterial))
                RoadMaterial = RoadMaterial.GravelDirt;

            MaxPropsPerCell = Math.Clamp(MaxPropsPerCell, 0, 8);
            PropGlobalDensity = PerlinNoise2D.Clamp01(PropGlobalDensity);
            TreesPerCell = PerlinNoise2D.Clamp(TreesPerCell, 0f, 4f);
            GrassPerCell = PerlinNoise2D.Clamp(GrassPerCell, 0f, 4f);
            RocksPerCell = PerlinNoise2D.Clamp(RocksPerCell, 0f, 4f);
            DebrisPerCell = PerlinNoise2D.Clamp(DebrisPerCell, 0f, 4f);
        }

        public bool IsBiomeEnabledInMultiMode(BiomeId id)
        {
            return (MultiBiomeEnabledMask & (1u << (int)id)) != 0u;
        }

        public void SetBiomeEnabledInMultiMode(BiomeId id, bool enabled)
        {
            uint bit = 1u << (int)id;
            if (enabled)
            {
                MultiBiomeEnabledMask |= bit;
            }
            else
            {
                uint next = MultiBiomeEnabledMask & ~bit;
                if (next != 0u)
                    MultiBiomeEnabledMask = next;
            }
        }

        public void ApplyReliefPreset(ReliefProfile profile)
        {
            Profile = profile;
            switch (profile)
            {
                case ReliefProfile.Plains:
                    NoiseScale = 24f;
                    Octaves = 3;
                    Persistence = 0.42f;
                    Lacunarity = 2.0f;
                    DomainWarpStrength = 0.20f;
                    MaxElevationSteps = 4;
                    ElevationCurvePower = 1.35f;
                    TerraceSteps = 0;
                    EnableWaterLevel = false;
                    break;

                case ReliefProfile.RollingHills:
                    NoiseScale = 18f;
                    Octaves = 4;
                    Persistence = 0.50f;
                    Lacunarity = 2.0f;
                    DomainWarpStrength = 0.35f;
                    MaxElevationSteps = 10;
                    ElevationCurvePower = 1.15f;
                    TerraceSteps = 0;
                    EnableWaterLevel = false;
                    break;

                case ReliefProfile.MountainRidges:
                    NoiseScale = 22f;
                    Octaves = 5;
                    Persistence = 0.55f;
                    Lacunarity = 2.15f;
                    DomainWarpStrength = 0.45f;
                    MaxElevationSteps = 20;
                    ElevationCurvePower = 1.30f;
                    TerraceSteps = 0;
                    EnableWaterLevel = false;
                    break;

                case ReliefProfile.TerracedPlateau:
                    NoiseScale = 22f;
                    Octaves = 3;
                    Persistence = 0.45f;
                    Lacunarity = 2.0f;
                    DomainWarpStrength = 0.30f;
                    MaxElevationSteps = 14;
                    ElevationCurvePower = 0.80f;
                    TerraceSteps = 5;
                    EnableWaterLevel = false;
                    break;

                case ReliefProfile.ValleyCanyon:
                    NoiseScale = 20f;
                    Octaves = 4;
                    Persistence = 0.50f;
                    Lacunarity = 2.0f;
                    DomainWarpStrength = 0.40f;
                    MaxElevationSteps = 16;
                    ElevationCurvePower = 1.10f;
                    TerraceSteps = 0;
                    EnableWaterLevel = false;
                    break;

                case ReliefProfile.Island:
                    NoiseScale = 18f;
                    Octaves = 4;
                    Persistence = 0.52f;
                    Lacunarity = 2.05f;
                    DomainWarpStrength = 0.35f;
                    MaxElevationSteps = 12;
                    ElevationCurvePower = 1.10f;
                    TerraceSteps = 0;
                    EnableWaterLevel = true;
                    WaterLevelStep = 1;
                    break;
            }
            ClampAndValidate();
        }

        public void ApplyRoadTypePreset(RoadType roadType)
        {
            var preset = RoadCatalog.GetRoadType(roadType);
            RoadType = preset.Id;
            RoadWidthCells = preset.DefaultWidthCells;
            RoadShoulderBlendCells = preset.DefaultShoulderBlendCells;
            RoadSlopeAvoidance = preset.DefaultSlopeAvoidance;
            RoadMeanderStrength = preset.DefaultMeanderStrength;
            RoadMaterial = preset.DefaultMaterial;
            RoadSmoothProfile = true;
            ClampAndValidate();
        }

        public void ApplyPropDensityPreset(int presetId)
        {
            switch (presetId)
            {
                case 0: // Лёгкий / Эко
                    EnableProps = true;
                    MaxPropsPerCell = 2;
                    PropGlobalDensity = 0.35f;
                    TreesPerCell = 0.18f;
                    GrassPerCell = 0.50f;
                    RocksPerCell = 0.18f;
                    DebrisPerCell = 0.08f;
                    break;

                case 1: // Стандарт <= 3
                    EnableProps = true;
                    MaxPropsPerCell = RecommendedMaxPropsPerCell;
                    PropGlobalDensity = 0.42f;
                    TreesPerCell = 0.30f;
                    GrassPerCell = 0.85f;
                    RocksPerCell = 0.25f;
                    DebrisPerCell = 0.15f;
                    break;

                case 2: // Густой лес <= 3 (уменьшен на треть для комфортной читаемости карты)
                    EnableProps = true;
                    MaxPropsPerCell = RecommendedMaxPropsPerCell;
                    PropGlobalDensity = 0.68f;
                    TreesPerCell = 0.58f;
                    GrassPerCell = 1.20f;
                    RocksPerCell = 0.29f;
                    DebrisPerCell = 0.21f;
                    break;

                case 3: // Пусто
                    EnableProps = false;
                    PropGlobalDensity = 0f;
                    TreesPerCell = 0f;
                    GrassPerCell = 0f;
                    RocksPerCell = 0f;
                    DebrisPerCell = 0f;
                    break;
            }
            ClampAndValidate();
        }

        public static string GetPropDensityPresetNameRu(int presetId)
        {
            switch (presetId)
            {
                case 0: return Loc.Tr("Eco (≤2)", "Эко (≤2)");
                case 1: return Loc.Tr("Standard (≤3)", "Стандарт (≤3)");
                case 2: return Loc.Tr("Dense (≤3)", "Густой (≤3)");
                case 3: return Loc.Tr("None", "Пусто");
                default: return Loc.Tr("Standard (≤3)", "Стандарт (≤3)");
            }
        }

        public static string GetRoadTypeNameRu(RoadType roadType) => RoadCatalog.GetRoadTypeNameRu(roadType);
        public static string GetRoadMaterialNameRu(RoadMaterial material) => RoadCatalog.GetRoadMaterialNameRu(material);
        public static string GetAutoRoadLayoutNameRu(AutoRoadLayout layout) => RoadCatalog.GetAutoRoadLayoutNameRu(layout);

        public static string GetWaterPresetNameRu(AutoWaterPreset preset)
        {
            switch (preset)
            {
                case AutoWaterPreset.None: return Loc.Tr("No Water", "Без воды");
                case AutoWaterPreset.ThroughRiver: return Loc.Tr("River", "Река");
                case AutoWaterPreset.RiverAndTributaries: return Loc.Tr("River & Forks", "Река и притоки");
                case AutoWaterPreset.Lakeland: return Loc.Tr("Lakeland", "Озёрный край");
                case AutoWaterPreset.GreatLake: return Loc.Tr("Great Lake", "Большое озеро");
                case AutoWaterPreset.SeaCoast: return Loc.Tr("Sea Coast", "Морской берег");
                default: return preset.ToString();
            }
        }

        public static string GetBridgeStyleNameRu(BridgeStyle style)
        {
            switch (style)
            {
                case BridgeStyle.AutoByRoad: return Loc.Tr("Auto (by Road)", "Авто (по дороге)");
                case BridgeStyle.Wooden: return Loc.Tr("Wooden", "Деревянный");
                case BridgeStyle.Stone: return Loc.Tr("Stone", "Каменный");
                default: return style.ToString();
            }
        }

        public static string GetRiverDirectionNameRu(RiverFlowDirection dir)
        {
            switch (dir)
            {
                case RiverFlowDirection.AutoByRelief: return Loc.Tr("Auto (Slope)", "Авто (по уклону)");
                case RiverFlowDirection.TopToBottom: return Loc.Tr("North → South", "Сверху вниз");
                case RiverFlowDirection.Horizontal: return Loc.Tr("Horizontal", "По горизонтали");
                default: return dir.ToString();
            }
        }

        public static string FormatRoadElevationOffsetRu(int offsetSteps)
        {
            int clamped = Math.Clamp(offsetSteps, -4, 4);
            if (clamped == 0)
                return Loc.Tr("0 (Flush)", "0 (Вровень)");

            float units = Math.Abs(clamped) * 0.5f;
            string unitsStr = units.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            if (clamped < 0)
                return Loc.Tr($"{clamped} sl. (Cut −{unitsStr} u.)", $"{clamped} сл. (Выемка −{unitsStr} ед.)");
            return Loc.Tr($"+{clamped} sl. (Fill +{unitsStr} u.)", $"+{clamped} сл. (Насыпь +{unitsStr} ед.)");
        }

        public static string GetReliefProfileNameRu(ReliefProfile profile)
        {
            switch (profile)
            {
                case ReliefProfile.Plains: return Loc.Tr("Plains", "Равнина");
                case ReliefProfile.RollingHills: return Loc.Tr("Rolling Hills", "Холмы");
                case ReliefProfile.MountainRidges: return Loc.Tr("Mountains", "Горы и Хребты");
                case ReliefProfile.TerracedPlateau: return Loc.Tr("Plateau & Steps", "Плато и Террасы");
                case ReliefProfile.ValleyCanyon: return Loc.Tr("Valley / Canyon", "Долина / Каньон");
                case ReliefProfile.Island: return Loc.Tr("Island", "Остров");
                default: return profile.ToString();
            }
        }

        public static string GetBlendModeNameRu(BiomeBlendMode mode)
        {
            switch (mode)
            {
                case BiomeBlendMode.SingleBiome: return Loc.Tr("Single Biome", "Один биом");
                case BiomeBlendMode.DualPerlinPatches: return Loc.Tr("2 Biomes: Patches", "2 биома: Пятна");
                case BiomeBlendMode.DualElevation: return Loc.Tr("2 Biomes: Height", "2 биома: Высота");
                case BiomeBlendMode.DualGradient: return Loc.Tr("2 Biomes: Front", "2 биома: Фронт");
                case BiomeBlendMode.DualRadial: return Loc.Tr("2 Biomes: Oasis", "2 биома: Оазис");
                case BiomeBlendMode.MultiBiomeClimate: return Loc.Tr("Multi-Climate", "Мульти-климат");
                default: return mode.ToString();
            }
        }
    }
}
