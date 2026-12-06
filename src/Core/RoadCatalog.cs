using System;
using System.Collections.Generic;

namespace TSTerrainGenerator.Core
{
    public enum RoadType
    {
        Trail = 0,
        CountryRoad = 1,
        IntercityHighway = 2
    }

    public enum RoadMaterial
    {
        GrassyTrail = 0,
        GravelDirt = 1,
        SandstoneTrack = 2,
        Cobblestone = 3,
        MedievalFlagstone = 4,
        AncientPaved = 5
    }

    public enum AutoRoadLayout
    {
        Disabled = 0,
        SingleThroughRoad = 1,
        Crossroads = 2,
        ForkThreeWay = 3,
        WindingValleyPath = 4
    }

    public enum RoadTilePieceKind
    {
        Surface = 0,
        Straight = 1,
        Corner = 2,
        TJunction = 3,
        Crossroad = 4,
        Edge = 5,
        Foundation = 6
    }

    /// <summary>
    /// Represents a verified built-in 2x2 Medieval Fantasy road/floor tile from TaleSpire's Medieval Fantasy pack.
    /// </summary>
    public sealed class RoadTileDef
    {
        private readonly string _displayNameRu;

        public string Guid { get; }
        public string AssetName { get; }
        public string DisplayNameEn { get; }
        public string DisplayNameRu => Loc.Tr(DisplayNameEn, _displayNameRu);
        public RoadTilePieceKind PieceKind { get; }
        public float Weight { get; }
        public bool IsHalfThickness { get; }
        public float ExpectedExtY { get; }
        public RgbColor PreviewColor { get; }

        /// <summary>
        /// Cached SurfaceTile2x2Def view so road cells interoperate cleanly with TerrainCell2x2.TopTile consumers.
        /// </summary>
        public SurfaceTile2x2Def AsSurfaceTileDef { get; }

        public RoadTileDef(
            string guid,
            string assetName,
            string displayNameRu,
            RoadTilePieceKind pieceKind,
            float weight,
            RgbColor previewColor,
            bool isHalfThickness = false)
        {
            Guid = guid;
            AssetName = assetName;
            DisplayNameEn = $"{assetName.Trim()} (2x2)";
            _displayNameRu = displayNameRu;
            PieceKind = pieceKind;
            Weight = weight;
            IsHalfThickness = isHalfThickness;
            ExpectedExtY = isHalfThickness ? 0.125f : 0.25f;
            PreviewColor = previewColor;
            AsSurfaceTileDef = new SurfaceTile2x2Def(
                guid,
                assetName,
                DisplayNameEn,
                displayNameRu,
                BiomeId.AncientRuins,
                weight,
                0f,
                1f,
                previewColor,
                isWaterTile: false);
        }
    }

    /// <summary>
    /// Describes one medieval road surface material and its verified 2x2 TaleSpire tiles.
    /// </summary>
    public sealed class RoadMaterialDef
    {
        private readonly string _nameRu;
        private readonly string _shortNameRu;
        private readonly string _descriptionRu;
        private readonly string _tilesSummaryRu;

        public RoadMaterial Id { get; }
        public string NameEn { get; }
        public string ShortNameEn { get; }
        public string DescriptionEn { get; }
        public string TilesSummaryEn { get; }
        public string NameRu => Loc.Tr(NameEn, _nameRu);
        public string ShortNameRu => Loc.Tr(ShortNameEn, _shortNameRu);
        public string DescriptionRu => Loc.Tr(DescriptionEn, _descriptionRu);
        public string TilesSummaryRu => Loc.Tr(TilesSummaryEn, _tilesSummaryRu);
        public RgbColor PreviewColor { get; }
        public RgbColor BorderColor { get; }
        public bool IsHalfThickness { get; }
        public bool UsesDirectionalPieces { get; }
        public string FoundationGuid { get; }
        public RoadTileDef FoundationTile { get; }
        public IReadOnlyList<RoadTileDef> Tiles { get; }

        public RoadTileDef StraightTile { get; }
        public RoadTileDef CornerTile { get; }
        public RoadTileDef TJunctionTile { get; }
        public RoadTileDef CrossroadTile { get; }
        public RoadTileDef EdgeTile { get; }
        public RoadTileDef PrimarySurfaceTile { get; }

        public RoadMaterialDef(
            RoadMaterial id,
            string nameEn,
            string shortNameEn,
            string descriptionEn,
            string tilesSummaryEn,
            string nameRu,
            string shortNameRu,
            string descriptionRu,
            string tilesSummaryRu,
            RgbColor previewColor,
            RgbColor borderColor,
            bool isHalfThickness,
            bool usesDirectionalPieces,
            RoadTileDef foundationTile,
            IReadOnlyList<RoadTileDef> tiles)
        {
            Id = id;
            NameEn = nameEn;
            ShortNameEn = shortNameEn;
            DescriptionEn = descriptionEn;
            TilesSummaryEn = tilesSummaryEn;
            _nameRu = nameRu;
            _shortNameRu = shortNameRu;
            _descriptionRu = descriptionRu;
            _tilesSummaryRu = tilesSummaryRu;
            PreviewColor = previewColor;
            BorderColor = borderColor;
            IsHalfThickness = isHalfThickness;
            UsesDirectionalPieces = usesDirectionalPieces;
            FoundationTile = foundationTile;
            FoundationGuid = foundationTile?.Guid;
            Tiles = tiles;

            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                switch (t.PieceKind)
                {
                    case RoadTilePieceKind.Straight:
                        if (StraightTile == null) StraightTile = t;
                        break;
                    case RoadTilePieceKind.Corner:
                        if (CornerTile == null) CornerTile = t;
                        break;
                    case RoadTilePieceKind.TJunction:
                        if (TJunctionTile == null) TJunctionTile = t;
                        break;
                    case RoadTilePieceKind.Crossroad:
                        if (CrossroadTile == null) CrossroadTile = t;
                        break;
                    case RoadTilePieceKind.Edge:
                        if (EdgeTile == null) EdgeTile = t;
                        break;
                    case RoadTilePieceKind.Surface:
                        if (PrimarySurfaceTile == null) PrimarySurfaceTile = t;
                        break;
                }
            }

            if (PrimarySurfaceTile == null && tiles.Count > 0)
                PrimarySurfaceTile = tiles[0];
        }
    }

    public sealed class RoadTypeDef
    {
        private readonly string _nameRu;
        private readonly string _shortNameRu;
        private readonly string _descriptionRu;

        public RoadType Id { get; }
        public string NameEn { get; }
        public string ShortNameEn { get; }
        public string DescriptionEn { get; }
        public string NameRu => Loc.Tr(NameEn, _nameRu);
        public string ShortNameRu => Loc.Tr(ShortNameEn, _shortNameRu);
        public string DescriptionRu => Loc.Tr(DescriptionEn, _descriptionRu);
        public RgbColor PreviewColor { get; }
        public int DefaultWidthCells { get; }
        public int DefaultShoulderBlendCells { get; }
        public float DefaultSlopeAvoidance { get; }
        public float DefaultMeanderStrength { get; }
        public RoadMaterial DefaultMaterial { get; }

        public RoadTypeDef(
            RoadType id,
            string nameEn,
            string shortNameEn,
            string descriptionEn,
            string nameRu,
            string shortNameRu,
            string descriptionRu,
            RgbColor previewColor,
            int defaultWidthCells,
            int defaultShoulderBlendCells,
            float defaultSlopeAvoidance,
            float defaultMeanderStrength,
            RoadMaterial defaultMaterial)
        {
            Id = id;
            NameEn = nameEn;
            ShortNameEn = shortNameEn;
            DescriptionEn = descriptionEn;
            _nameRu = nameRu;
            _shortNameRu = shortNameRu;
            _descriptionRu = descriptionRu;
            PreviewColor = previewColor;
            DefaultWidthCells = defaultWidthCells;
            DefaultShoulderBlendCells = defaultShoulderBlendCells;
            DefaultSlopeAvoidance = defaultSlopeAvoidance;
            DefaultMeanderStrength = defaultMeanderStrength;
            DefaultMaterial = defaultMaterial;
        }
    }

    /// <summary>
    /// Catalog of verified non-deprecated 2x2 Medieval Fantasy road tiles from TaleSpire's built-in content pack
    /// (d71427a1-5535-4fa7-82d7-4ca1e75edbfd). Contains zero modern/cyberpunk assets.
    /// </summary>
    public static class RoadCatalog
    {
        // 4-neighbor orthogonal connectivity bitmask flags
        public const int DirNorth = 1; // gz + 1
        public const int DirEast  = 2; // gx + 1
        public const int DirSouth = 4; // gz - 1
        public const int DirWest  = 8; // gx - 1

        public const string RockFoundationGuid = "b83392b1-8833-43c9-a97f-2ac3df659e66";
        public const string MasonryFoundationGuid = "074f33e5-bf55-47cc-802a-11542f510e5e";
        public const string SandstoneFoundationGuid = "ed6a96ab-857f-4ea2-ae2c-490f0da92533";
        public const string BasaltFoundationGuid = "0fc0a09b-35fa-4d8f-9397-3639f4404b8a";

        public static readonly RoadTileDef RockFoundationTile = new RoadTileDef(
            RockFoundationGuid,
            "Cave Floor - Rock 01",
            "Каменный фундамент (2x2)",
            RoadTilePieceKind.Foundation,
            1.0f,
            new RgbColor(118, 122, 130),
            isHalfThickness: false);

        public static readonly RoadTileDef MasonryFoundationTile = new RoadTileDef(
            MasonryFoundationGuid,
            "Castle Ruins floor stone 2x2",
            "Опорная каменная кладка (2x2)",
            RoadTilePieceKind.Foundation,
            1.0f,
            new RgbColor(142, 136, 122),
            isHalfThickness: false);

        // Verified 2x2 Wooden Bridge Deck Tiles (exact 2.0x0.50x2.0 footprint, cy=0.25, non-deprecated)
        public static readonly RoadTileDef BridgeWoodHeavyTile = new RoadTileDef(
            "3769a3d0-b979-4a9d-a358-f02554ee5b92",
            "Castle Ruins Wood - Large",
            "Мост: тяжёлый деревянный настил (2x2)",
            RoadTilePieceKind.Surface,
            0.46f,
            new RgbColor(136, 96, 58),
            isHalfThickness: false);

        public static readonly RoadTileDef BridgeWoodPlankTile = new RoadTileDef(
            "6e8cee0f-afe4-4538-b0df-b339ab42bebb",
            "Rural Floor 04",
            "Мост: дощатый настил (2x2)",
            RoadTilePieceKind.Surface,
            0.34f,
            new RgbColor(148, 108, 66),
            isHalfThickness: false);

        public static readonly RoadTileDef BridgeWoodTavernTile = new RoadTileDef(
            "e62c6746-cecf-46bf-8b20-f81738f1d220",
            "Tavern Floor 03",
            "Мост: тёсаный брус (2x2)",
            RoadTilePieceKind.Surface,
            0.20f,
            new RgbColor(128, 88, 54),
            isHalfThickness: false);

        private static readonly RoadTileDef[] WoodenBridgeDeckTiles =
        {
            BridgeWoodHeavyTile,
            BridgeWoodPlankTile,
            BridgeWoodTavernTile
        };

        private static readonly RoadTypeDef[] AllRoadTypeDefs =
        {
            new RoadTypeDef(
                RoadType.Trail,
                "Footpath Trail",
                "Trail",
                "Narrow winding footpath (1 cell = 2 u.) gently skirting steep hills.",
                "Тропинка",
                "Тропа",
                "Узкая извилистая тропа (1 яч. = 2 ед.) с мягким огибанием крутых холмов.",
                new RgbColor(148, 152, 92),
                defaultWidthCells: 1,
                defaultShoulderBlendCells: 1,
                defaultSlopeAvoidance: 0.55f,
                defaultMeanderStrength: 0.55f,
                defaultMaterial: RoadMaterial.GrassyTrail),

            new RoadTypeDef(
                RoadType.CountryRoad,
                "Country Road",
                "Country",
                "Packed rural track (2 cells = 4 u.) with smoothed roadside verges.",
                "Просёлочная дорога",
                "Просёлочная",
                "Укатанная сельская дорога (2 яч. = 4 ед.) со сглаженными обочинами.",
                new RgbColor(168, 132, 90),
                defaultWidthCells: 2,
                defaultShoulderBlendCells: 2,
                defaultSlopeAvoidance: 0.72f,
                defaultMeanderStrength: 0.35f,
                defaultMaterial: RoadMaterial.GravelDirt),

            new RoadTypeDef(
                RoadType.IntercityHighway,
                "King's Highway",
                "Highway",
                "Wide paved highway (3 cells = 6 u.) smoothly avoiding slopes with broad shoulders.",
                "Межгородской тракт",
                "Тракт",
                "Широкий мощёный тракт (3 яч. = 6 ед.), плавно обходящий склоны с широкими откосами.",
                new RgbColor(174, 178, 188),
                defaultWidthCells: 3,
                defaultShoulderBlendCells: 3,
                defaultSlopeAvoidance: 0.90f,
                defaultMeanderStrength: 0.18f,
                defaultMaterial: RoadMaterial.Cobblestone)
        };

        private static readonly RoadMaterialDef[] AllMaterialDefs =
        {
            new RoadMaterialDef(
                RoadMaterial.GrassyTrail,
                "Grassy Trail",
                "Trail",
                "Beaten footpath with grassy edges and auto-fitted corners, T-junctions, and crossroads.",
                "Grassy Road (Straight / Corner / T / Crossroad, 2×2, 0.5 u.)",
                "Тропа по траве",
                "Тропа",
                "Утоптанная тропа с травяными кромками и автостыковкой поворотов, T-развязок и перекрёстков.",
                "Grassy Road (Straight / Corner / T / Crossroad, 2×2, 0.5 ед.)",
                previewColor: new RgbColor(156, 158, 96),
                borderColor: new RgbColor(94, 118, 62),
                isHalfThickness: false,
                usesDirectionalPieces: true,
                foundationTile: null,
                new[]
                {
                    new RoadTileDef(
                        "3d515a3f-0cbd-429b-9d62-a106b789a70b",
                        "Grassy Road ",
                        "Тропа по траве: прямая (2x2)",
                        RoadTilePieceKind.Straight,
                        1.0f,
                        new RgbColor(156, 158, 96)),
                    new RoadTileDef(
                        "dff671dd-f026-4f6a-93b0-4d85710d0fcc",
                        "Grassy Road  Corner",
                        "Тропа по траве: поворот (2x2)",
                        RoadTilePieceKind.Corner,
                        1.0f,
                        new RgbColor(152, 156, 94)),
                    new RoadTileDef(
                        "cc31a318-192c-400b-a179-e604a8fb9ab8",
                        "Grassy Road T",
                        "Тропа по траве: развилка T (2x2)",
                        RoadTilePieceKind.TJunction,
                        1.0f,
                        new RgbColor(158, 158, 98)),
                    new RoadTileDef(
                        "0582fb0c-9fd0-4355-9bf8-821027ecc74d",
                        "Grassy Road Crossroad",
                        "Тропа по траве: перекрёсток (2x2)",
                        RoadTilePieceKind.Crossroad,
                        1.0f,
                        new RgbColor(162, 160, 100))
                }),

            new RoadMaterialDef(
                RoadMaterial.GravelDirt,
                "Gravel / Dirt",
                "Gravel",
                "Packed rural gravel-and-dirt road made of compacted earth and stony soil.",
                "burrow_floor_2x2_01, Tilled Earth, Desert Ground Dry 01 (2×2, 0.5 u.)",
                "Гравий / Грунт",
                "Гравий",
                "Плотный грунтово-гравийный просёлок из укатанной земли и каменистой почвы.",
                "burrow_floor_2x2_01, Tilled Earth, Desert Ground Dry 01 (2×2, 0.5 ед.)",
                previewColor: new RgbColor(154, 120, 82),
                borderColor: new RgbColor(96, 74, 48),
                isHalfThickness: false,
                usesDirectionalPieces: false,
                foundationTile: null,
                new[]
                {
                    new RoadTileDef(
                        "34596a94-234d-4348-8cd1-dc6e468c190f",
                        "burrow_floor_2x2_01",
                        "Гравийный грунт (2x2)",
                        RoadTilePieceKind.Surface,
                        0.45f,
                        new RgbColor(158, 128, 92)),
                    new RoadTileDef(
                        "d52cfe32-67b6-4717-a2cf-e59a44822f17",
                        "Tilled Earth",
                        "Укатанная земля (2x2)",
                        RoadTilePieceKind.Surface,
                        0.35f,
                        new RgbColor(138, 106, 72)),
                    new RoadTileDef(
                        "f4fbf14e-df4d-4442-9dc6-c230e83ca495",
                        "Desert Ground Dry 01",
                        "Сухой гравийный тракт (2x2)",
                        RoadTilePieceKind.Surface,
                        0.20f,
                        new RgbColor(178, 142, 92))
                }),

            new RoadMaterialDef(
                RoadMaterial.SandstoneTrack,
                "Sandstone Track",
                "Sandstone",
                "Desert caravan track and steppe road built from four sandstone road variants.",
                "Desert Ground Road 01..04 (2×2, 0.5 u.)",
                "Песчаный тракт",
                "Песчаник",
                "Караванный песчаный тракт и степная колея из четырёх вариаций дорожных плит.",
                "Desert Ground Road 01..04 (2×2, 0.5 ед.)",
                previewColor: new RgbColor(206, 166, 102),
                borderColor: new RgbColor(142, 108, 60),
                isHalfThickness: false,
                usesDirectionalPieces: false,
                foundationTile: null,
                new[]
                {
                    new RoadTileDef(
                        "5d08821a-41a6-43d1-80a7-69fbd67a51f1",
                        "Desert Ground Road 01",
                        "Песчаный тракт 1 (2x2)",
                        RoadTilePieceKind.Surface,
                        0.28f,
                        new RgbColor(210, 170, 104)),
                    new RoadTileDef(
                        "516b9eb3-97c6-4f5d-b54e-d9ead24e090d",
                        "Desert Ground Road 02",
                        "Песчаный тракт 2 (2x2)",
                        RoadTilePieceKind.Surface,
                        0.26f,
                        new RgbColor(204, 164, 98)),
                    new RoadTileDef(
                        "29a02fe8-1c04-4d43-827c-27bf56bca4fe",
                        "Desert Ground Road 03",
                        "Песчаный тракт 3 (2x2)",
                        RoadTilePieceKind.Surface,
                        0.24f,
                        new RgbColor(198, 158, 96)),
                    new RoadTileDef(
                        "83a65410-f8f7-4b34-81a3-59606c4ba2eb",
                        "Desert Ground Road 04",
                        "Песчаный тракт 4 (2x2)",
                        RoadTilePieceKind.Surface,
                        0.22f,
                        new RgbColor(214, 174, 108))
                }),

            new RoadMaterialDef(
                RoadMaterial.Cobblestone,
                "Cobblestone",
                "Cobble",
                "Town and royal cobblestone road double-stacked (2×0.25 u.) over solid rock foundation.",
                "CobbleStone Floor 01 / Edge / Corner (2×2, 0.25×2 + Rock 01)",
                "Брусчатка",
                "Брусчатка",
                "Городская и королевская брусчатка с двойной укладкой по высоте (2×0.25 ед.) и скальным фундаментом без щелей.",
                "CobbleStone Floor 01 / Edge / Corner (2×2, 0.25×2 + Rock 01)",
                previewColor: new RgbColor(168, 174, 186),
                borderColor: new RgbColor(94, 100, 114),
                isHalfThickness: true,
                usesDirectionalPieces: false,
                foundationTile: RockFoundationTile,
                new[]
                {
                    new RoadTileDef(
                        "6d146ada-02d4-4fab-ad2a-4fbe1a672328",
                        "CobbleStone Floor 01",
                        "Брусчатка: центр (2x2)",
                        RoadTilePieceKind.Surface,
                        0.70f,
                        new RgbColor(172, 178, 190),
                        isHalfThickness: true),
                    new RoadTileDef(
                        "10a2bcc2-8d6c-4ed7-9116-5310eb225fbf",
                        "CobbleStone Floor Edge",
                        "Брусчатка: край (2x2)",
                        RoadTilePieceKind.Edge,
                        0.20f,
                        new RgbColor(160, 166, 178),
                        isHalfThickness: true),
                    new RoadTileDef(
                        "24d7027c-dfef-4b55-833f-2fca795396ae",
                        "CobbleStone Corner 01",
                        "Брусчатка: угол (2x2)",
                        RoadTilePieceKind.Corner,
                        0.10f,
                        new RgbColor(156, 162, 174),
                        isHalfThickness: true)
                }),

            new RoadMaterialDef(
                RoadMaterial.MedievalFlagstone,
                "Flagstone",
                "Flagstone",
                "Heavy dressed flagstones for medieval highways and fortress courtyards (6 variants 2×2).",
                "Moorgoth Medieval Floor 01..05 + shogun_stoneFloor2x2 (2×2, 0.5 u.)",
                "Каменная кладка",
                "Кладка",
                "Тяжёлые тёсаные плиты средневекового тракта и крепостного двора (6 вариантов 2×2).",
                "Moorgoth Medieval Floor 01..05 + shogun_stoneFloor2x2 (2×2, 0.5 ед.)",
                previewColor: new RgbColor(138, 144, 152),
                borderColor: new RgbColor(78, 82, 92),
                isHalfThickness: false,
                usesDirectionalPieces: false,
                foundationTile: null,
                new[]
                {
                    new RoadTileDef(
                        "6f3d2d32-f1bb-429b-b50b-2dc8d235f2d8",
                        "Moorgoth Medieval Floor 01",
                        "Средневековая плита 1 (2x2)",
                        RoadTilePieceKind.Surface,
                        0.20f,
                        new RgbColor(142, 148, 156)),
                    new RoadTileDef(
                        "604ca0e5-07bb-4544-8c09-f541f2203bf1",
                        "Moorgoth Medieval Floor 02",
                        "Средневековая плита 2 (2x2)",
                        RoadTilePieceKind.Surface,
                        0.18f,
                        new RgbColor(136, 142, 150)),
                    new RoadTileDef(
                        "b31d6355-009a-45bd-a2f1-19e162c017b9",
                        "Moorgoth Medieval Floor 03",
                        "Средневековая плита 3 (2x2)",
                        RoadTilePieceKind.Surface,
                        0.17f,
                        new RgbColor(146, 150, 158)),
                    new RoadTileDef(
                        "6373ce3d-54ee-4d89-ba32-bccbac401e1b",
                        "Moorgoth Medieval Floor 04",
                        "Средневековая плита 4 (2x2)",
                        RoadTilePieceKind.Surface,
                        0.16f,
                        new RgbColor(132, 138, 146)),
                    new RoadTileDef(
                        "68e492d3-c9a7-4666-bffc-411ddc69d2ad",
                        "Moorgoth Medieval Floor 05",
                        "Средневековая плита 5 (2x2)",
                        RoadTilePieceKind.Surface,
                        0.15f,
                        new RgbColor(140, 144, 152)),
                    new RoadTileDef(
                        "8f726e87-5bde-4e99-b997-a1651485ec92",
                        "shogun_stoneFloor2x2",
                        "Тёсаный камень тракта (2x2)",
                        RoadTilePieceKind.Surface,
                        0.14f,
                        new RgbColor(150, 154, 160))
                }),

            new RoadMaterialDef(
                RoadMaterial.AncientPaved,
                "Ancient Paved",
                "Ancient",
                "Weathered and cracked imperial flagstones of an ancient abandoned highway.",
                "Castle Ruins floor stone 2x2, Castle Ruins Floor 01, Dungeon Floor - Cracked (2×2)",
                "Древняя мостовая",
                "Древняя",
                "Выветренные и потрескавшиеся имперские плиты древнего заброшенного тракта.",
                "Castle Ruins floor stone 2x2, Castle Ruins Floor 01, Dungeon Floor - Cracked (2×2)",
                previewColor: new RgbColor(158, 146, 124),
                borderColor: new RgbColor(96, 86, 70),
                isHalfThickness: false,
                usesDirectionalPieces: false,
                foundationTile: null,
                new[]
                {
                    new RoadTileDef(
                        "074f33e5-bf55-47cc-802a-11542f510e5e",
                        "Castle Ruins floor stone 2x2",
                        "Древняя кладка 1 (2x2)",
                        RoadTilePieceKind.Surface,
                        0.40f,
                        new RgbColor(162, 150, 128)),
                    new RoadTileDef(
                        "8c1eaebe-c5a5-44d6-86bd-154ce9dd811d",
                        "Castle Ruins Floor 01",
                        "Древняя кладка 2 (2x2)",
                        RoadTilePieceKind.Surface,
                        0.35f,
                        new RgbColor(154, 144, 124)),
                    new RoadTileDef(
                        "4c65150a-2e46-41cf-99ef-191d31d968e0",
                        "Dungeon Floor - Cracked",
                        "Треснувшая мостовая (2x2)",
                        RoadTilePieceKind.Surface,
                        0.25f,
                        new RgbColor(140, 132, 114))
                })
        };

        private static readonly RoadMaterialDef[] MaterialsByIdArray;
        private static readonly RoadTypeDef[] RoadTypesByIdArray;
        private static readonly RoadTileDef[] UniqueTileDefs;

        static RoadCatalog()
        {
            int maxMat = 0;
            for (int i = 0; i < AllMaterialDefs.Length; i++)
                if ((int)AllMaterialDefs[i].Id > maxMat) maxMat = (int)AllMaterialDefs[i].Id;
            MaterialsByIdArray = new RoadMaterialDef[maxMat + 1];
            for (int i = 0; i < AllMaterialDefs.Length; i++)
                MaterialsByIdArray[(int)AllMaterialDefs[i].Id] = AllMaterialDefs[i];

            int maxType = 0;
            for (int i = 0; i < AllRoadTypeDefs.Length; i++)
                if ((int)AllRoadTypeDefs[i].Id > maxType) maxType = (int)AllRoadTypeDefs[i].Id;
            RoadTypesByIdArray = new RoadTypeDef[maxType + 1];
            for (int i = 0; i < AllRoadTypeDefs.Length; i++)
                RoadTypesByIdArray[(int)AllRoadTypeDefs[i].Id] = AllRoadTypeDefs[i];

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var uniqueList = new List<RoadTileDef>(32);
            for (int i = 0; i < AllMaterialDefs.Length; i++)
            {
                var mat = AllMaterialDefs[i];
                for (int j = 0; j < mat.Tiles.Count; j++)
                {
                    var t = mat.Tiles[j];
                    if (seen.Add(t.Guid))
                        uniqueList.Add(t);
                }
                if (mat.FoundationTile != null && seen.Add(mat.FoundationTile.Guid))
                    uniqueList.Add(mat.FoundationTile);
            }
            if (seen.Add(MasonryFoundationTile.Guid))
                uniqueList.Add(MasonryFoundationTile);
            for (int i = 0; i < WoodenBridgeDeckTiles.Length; i++)
            {
                if (seen.Add(WoodenBridgeDeckTiles[i].Guid))
                    uniqueList.Add(WoodenBridgeDeckTiles[i]);
            }
            UniqueTileDefs = uniqueList.ToArray();
        }

        public static bool ResolveBridgeIsStone(BridgeStyle style, RoadType roadType, RoadMaterial material)
        {
            if (style == BridgeStyle.Wooden)
                return false;
            if (style == BridgeStyle.Stone)
                return true;

            // AutoByRoad: paved/highway roads build monumental Stone Bridges; trails & gravel/sand tracks build Wooden Bridges
            return roadType == RoadType.IntercityHighway ||
                   material == RoadMaterial.Cobblestone ||
                   material == RoadMaterial.MedievalFlagstone ||
                   material == RoadMaterial.AncientPaved;
        }

        public static RoadTileDef SelectBridgeDeckTile(
            bool isStoneBridge,
            RoadMaterial roadMaterial,
            int neighborMask4,
            int seed,
            int gx,
            int gz,
            bool randomizeRotation,
            out byte rotationCode)
        {
            if (isStoneBridge)
            {
                RoadMaterial stoneMat =
                    (roadMaterial == RoadMaterial.Cobblestone ||
                     roadMaterial == RoadMaterial.MedievalFlagstone ||
                     roadMaterial == RoadMaterial.AncientPaved)
                        ? roadMaterial
                        : RoadMaterial.MedievalFlagstone;

                return SelectRoadTile(stoneMat, neighborMask4, seed, gx, gz, randomizeRotation, out rotationCode);
            }

            // Wooden plank deck: orient plank grain consistently along the dominant road axis when straight
            int mask = neighborMask4 & 0x0F;
            bool nsAxis = (mask & (DirNorth | DirSouth)) != 0 && (mask & (DirEast | DirWest)) == 0;
            bool ewAxis = (mask & (DirEast | DirWest)) != 0 && (mask & (DirNorth | DirSouth)) == 0;

            if (nsAxis)
                rotationCode = (PerlinNoise2D.Hash01(seed, gx, gz, 97) < 0.5f) ? (byte)0 : (byte)12;
            else if (ewAxis)
                rotationCode = (PerlinNoise2D.Hash01(seed, gx, gz, 97) < 0.5f) ? (byte)6 : (byte)18;
            else
                rotationCode = randomizeRotation ? PerlinNoise2D.HashRotation90Code(seed, gx, gz, 97) : (byte)0;

            return SelectWeightedSurfaceTile(WoodenBridgeDeckTiles, seed, gx, gz);
        }

        /// <summary>
        /// Selects a stone masonry or rock retaining foundation GUID for vertical under-slabs beneath raised road
        /// embankments, bridges, side-hill ledges, and deep excavated road cuts.
        /// </summary>
        public static string SelectRetainingFoundationGuid(
            RoadMaterial material,
            BiomeId biome,
            bool isRoadBed,
            float fillHeight,
            float cutDepth)
        {
            if (biome == BiomeId.Volcanic)
                return BasaltFoundationGuid;
            if (biome == BiomeId.Desert && material == RoadMaterial.SandstoneTrack)
                return SandstoneFoundationGuid;

            if (isRoadBed)
            {
                if (material == RoadMaterial.MedievalFlagstone ||
                    material == RoadMaterial.AncientPaved ||
                    material == RoadMaterial.Cobblestone ||
                    fillHeight >= 1.15f)
                {
                    return MasonryFoundationGuid;
                }
                return RockFoundationGuid;
            }

            // Lateral cut/embankment terrace walls
            if (fillHeight >= 1.4f || cutDepth >= 2.2f)
                return MasonryFoundationGuid;
            return RockFoundationGuid;
        }

        public static IReadOnlyList<RoadMaterialDef> AllMaterials => AllMaterialDefs;
        public static IReadOnlyList<RoadTypeDef> AllRoadTypes => AllRoadTypeDefs;

        /// <summary>
        /// Returns every unique 2x2 RoadTileDef referenced by the catalog (including foundation tiles) for validation.
        /// </summary>
        public static IReadOnlyList<RoadTileDef> GetAllUniqueTileDefs() => UniqueTileDefs;

        public static RoadMaterialDef GetMaterial(RoadMaterial material)
        {
            int idx = (int)material;
            return (uint)idx < (uint)MaterialsByIdArray.Length && MaterialsByIdArray[idx] != null
                ? MaterialsByIdArray[idx]
                : AllMaterialDefs[0];
        }

        public static RoadTypeDef GetRoadType(RoadType roadType)
        {
            int idx = (int)roadType;
            return (uint)idx < (uint)RoadTypesByIdArray.Length && RoadTypesByIdArray[idx] != null
                ? RoadTypesByIdArray[idx]
                : AllRoadTypeDefs[0];
        }

        public static string GetRoadTypeNameRu(RoadType roadType) => GetRoadType(roadType).NameRu;
        public static string GetRoadTypeShortNameRu(RoadType roadType) => GetRoadType(roadType).ShortNameRu;
        public static string GetRoadTypeDescriptionRu(RoadType roadType) => GetRoadType(roadType).DescriptionRu;
        public static RgbColor GetRoadTypePreviewColor(RoadType roadType) => GetRoadType(roadType).PreviewColor;

        public static string GetRoadMaterialNameRu(RoadMaterial material) => GetMaterial(material).NameRu;
        public static string GetRoadMaterialShortNameRu(RoadMaterial material) => GetMaterial(material).ShortNameRu;
        public static string GetRoadMaterialDescriptionRu(RoadMaterial material) => GetMaterial(material).DescriptionRu;
        public static RgbColor GetRoadMaterialPreviewColor(RoadMaterial material) => GetMaterial(material).PreviewColor;

        public static string GetAutoRoadLayoutNameRu(AutoRoadLayout layout)
        {
            switch (layout)
            {
                case AutoRoadLayout.Disabled: return Loc.Tr("Manual Only", "Только ручные");
                case AutoRoadLayout.SingleThroughRoad: return Loc.Tr("Through Road", "Сквозной тракт");
                case AutoRoadLayout.Crossroads: return Loc.Tr("Crossroads", "Перекрёсток");
                case AutoRoadLayout.ForkThreeWay: return Loc.Tr("3-Way Fork", "Развилка (3)");
                case AutoRoadLayout.WindingValleyPath: return Loc.Tr("Switchbacks", "Серпантин");
                default: return layout.ToString();
            }
        }

        /// <summary>
        /// Selects the appropriate 2x2 road tile and 90-degree TaleSpire rotation code (0, 6, 12, or 18)
        /// for a road cell given its 4-neighbor connectivity bitmask (DirNorth=1, DirEast=2, DirSouth=4, DirWest=8).
        /// </summary>
        public static RoadTileDef SelectRoadTile(
            RoadMaterial material,
            int neighborMask4,
            int seed,
            int gx,
            int gz,
            bool randomizeRotation,
            out byte rotationCode)
        {
            var mat = GetMaterial(material);
            int mask = neighborMask4 & 0x0F;

            // Directional piece auto-selection for GrassyTrail (Straight / Corner / T / Crossroad)
            if (mat.UsesDirectionalPieces)
                return SelectDirectionalPiece(mat, mask, seed, gx, gz, out rotationCode);

            // Cobblestone: use Edge / Corner pieces along borders of wider roads, and primary floor for interior/1-wide
            if (material == RoadMaterial.Cobblestone && mat.PrimarySurfaceTile != null)
                return SelectCobblestonePiece(mat, mask, seed, gx, gz, randomizeRotation, out rotationCode);

            // Weighted multi-variant flat road materials (GravelDirt, SandstoneTrack, MedievalFlagstone, AncientPaved)
            rotationCode = randomizeRotation
                ? PerlinNoise2D.HashRotation90Code(seed, gx, gz, 41)
                : (byte)0;

            return SelectWeightedSurfaceTile(mat.Tiles, seed, gx, gz);
        }

        private static RoadTileDef SelectDirectionalPiece(
            RoadMaterialDef mat,
            int mask,
            int seed,
            int gx,
            int gz,
            out byte rotationCode)
        {
            var straight = mat.StraightTile ?? mat.PrimarySurfaceTile;
            var corner = mat.CornerTile ?? straight;
            var tJunction = mat.TJunctionTile ?? straight;
            var crossroad = mat.CrossroadTile ?? straight;

            switch (mask)
            {
                // Isolated road dot
                case 0:
                    rotationCode = PerlinNoise2D.HashRotation90Code(seed, gx, gz, 53);
                    return straight;

                // Dead-ends & Straight segments
                case DirNorth:
                case DirSouth:
                case DirNorth | DirSouth:
                    rotationCode = 0; // N-S orientation
                    return straight;

                case DirEast:
                case DirWest:
                case DirEast | DirWest:
                    rotationCode = 6; // E-W orientation (90 deg)
                    return straight;

                // 90-degree Corners
                case DirNorth | DirEast:
                    rotationCode = 0;
                    return corner;

                case DirEast | DirSouth:
                    rotationCode = 6;
                    return corner;

                case DirSouth | DirWest:
                    rotationCode = 12;
                    return corner;

                case DirWest | DirNorth:
                    rotationCode = 18;
                    return corner;

                // T-Junctions (3 connected neighbors)
                case DirNorth | DirEast | DirSouth: // missing West
                    rotationCode = 0;
                    return tJunction;

                case DirEast | DirSouth | DirWest: // missing North
                    rotationCode = 6;
                    return tJunction;

                case DirSouth | DirWest | DirNorth: // missing East
                    rotationCode = 12;
                    return tJunction;

                case DirWest | DirNorth | DirEast: // missing South
                    rotationCode = 18;
                    return tJunction;

                // 4-way Crossroad
                case DirNorth | DirEast | DirSouth | DirWest:
                default:
                    rotationCode = 0;
                    return crossroad;
            }
        }

        private static RoadTileDef SelectCobblestonePiece(
            RoadMaterialDef mat,
            int mask,
            int seed,
            int gx,
            int gz,
            bool randomizeRotation,
            out byte rotationCode)
        {
            // When 3 neighbors are road (outer straight edge of a 2-wide/3-wide street), frame with CobbleStone Floor Edge
            if (mat.EdgeTile != null)
            {
                switch (mask)
                {
                    case DirNorth | DirEast | DirSouth: // open West edge
                        rotationCode = 18;
                        return mat.EdgeTile;
                    case DirEast | DirSouth | DirWest: // open North edge
                        rotationCode = 0;
                        return mat.EdgeTile;
                    case DirSouth | DirWest | DirNorth: // open East edge
                        rotationCode = 6;
                        return mat.EdgeTile;
                    case DirWest | DirNorth | DirEast: // open South edge
                        rotationCode = 12;
                        return mat.EdgeTile;
                }
            }

            // When 2 orthogonal adjacent neighbors are road (outer corner), frame with CobbleStone Corner 01
            if (mat.CornerTile != null)
            {
                switch (mask)
                {
                    case DirNorth | DirEast:
                        rotationCode = 0;
                        return mat.CornerTile;
                    case DirEast | DirSouth:
                        rotationCode = 6;
                        return mat.CornerTile;
                    case DirSouth | DirWest:
                        rotationCode = 12;
                        return mat.CornerTile;
                    case DirWest | DirNorth:
                        rotationCode = 18;
                        return mat.CornerTile;
                }
            }

            rotationCode = randomizeRotation
                ? PerlinNoise2D.HashRotation90Code(seed, gx, gz, 61)
                : (byte)0;
            return mat.PrimarySurfaceTile;
        }

        private static RoadTileDef SelectWeightedSurfaceTile(
            IReadOnlyList<RoadTileDef> tiles,
            int seed,
            int gx,
            int gz)
        {
            if (tiles == null || tiles.Count == 0)
                return AllMaterialDefs[0].PrimarySurfaceTile;
            if (tiles.Count == 1)
                return tiles[0];

            float totalWeight = 0f;
            for (int i = 0; i < tiles.Count; i++)
                totalWeight += Math.Max(0.001f, tiles[i].Weight);

            float pick = PerlinNoise2D.Hash01(seed, gx, gz, 73) * totalWeight;
            float accum = 0f;
            for (int i = 0; i < tiles.Count; i++)
            {
                accum += Math.Max(0.001f, tiles[i].Weight);
                if (pick <= accum || i == tiles.Count - 1)
                    return tiles[i];
            }

            return tiles[0];
        }
    }
}
