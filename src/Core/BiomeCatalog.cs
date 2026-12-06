using System;
using System.Collections.Generic;

namespace TSTerrainGenerator.Core
{
    public enum BiomeId
    {
        Grassland = 0,
        Jungle = 1,
        Desert = 2,
        Snow = 3,
        Swamp = 4,
        RockyHighlands = 5,
        Volcanic = 6,
        AncientRuins = 7,
        Aberration = 8,
        Forest = 9,
        Taiga = 10
    }

    public readonly struct RgbColor
    {
        public readonly byte R;
        public readonly byte G;
        public readonly byte B;

        public RgbColor(byte r, byte g, byte b)
        {
            R = r;
            G = g;
            B = b;
        }

        public static RgbColor Lerp(RgbColor a, RgbColor b, float t)
        {
            t = PerlinNoise2D.Clamp01(t);
            return new RgbColor(
                (byte)Math.Clamp((int)Math.Round(a.R + (b.R - a.R) * t), 0, 255),
                (byte)Math.Clamp((int)Math.Round(a.G + (b.G - a.G) * t), 0, 255),
                (byte)Math.Clamp((int)Math.Round(a.B + (b.B - a.B) * t), 0, 255));
        }

        public RgbColor Scale(float factor)
        {
            return new RgbColor(
                (byte)Math.Clamp((int)Math.Round(R * factor), 0, 255),
                (byte)Math.Clamp((int)Math.Round(G * factor), 0, 255),
                (byte)Math.Clamp((int)Math.Round(B * factor), 0, 255));
        }
    }

    /// <summary>
    /// Represents a verified built-in 2x2 surface tile (2.0 x 2.0 footprint, 0.5 height) from TaleSpire's Medieval Fantasy pack.
    /// </summary>
    public sealed class SurfaceTile2x2Def
    {
        private readonly string _displayNameRu;

        public string Guid { get; }
        public string AssetName { get; }
        public string DisplayNameEn { get; }
        public string DisplayNameRu => Loc.Tr(DisplayNameEn, _displayNameRu);
        public BiomeId Biome { get; }
        public float Weight { get; }
        public float MinElevationNorm { get; }
        public float MaxElevationNorm { get; }
        public RgbColor PreviewColor { get; }
        public bool IsWaterTile { get; }

        public SurfaceTile2x2Def(
            string guid,
            string assetName,
            string displayNameEn,
            string displayNameRu,
            BiomeId biome,
            float weight,
            float minElevationNorm,
            float maxElevationNorm,
            RgbColor previewColor,
            bool isWaterTile = false)
        {
            Guid = guid;
            AssetName = assetName;
            DisplayNameEn = displayNameEn;
            _displayNameRu = displayNameRu;
            Biome = biome;
            Weight = weight;
            MinElevationNorm = minElevationNorm;
            MaxElevationNorm = maxElevationNorm;
            PreviewColor = previewColor;
            IsWaterTile = isWaterTile;
        }
    }

    public sealed class BiomeDefinition
    {
        private readonly string _nameRu;
        private readonly string _shortNameRu;
        private readonly string _descriptionRu;

        public BiomeId Id { get; }
        public string NameEn { get; }
        public string ShortNameEn { get; }
        public string DescriptionEn { get; }
        public string NameRu => Loc.Tr(NameEn, _nameRu);
        public string ShortNameRu => Loc.Tr(ShortNameEn, _shortNameRu);
        public string DescriptionRu => Loc.Tr(DescriptionEn, _descriptionRu);
        public RgbColor AccentColor { get; }
        public float IdealTemperature { get; }
        public float IdealMoisture { get; }
        public float IdealElevation { get; }
        public IReadOnlyList<SurfaceTile2x2Def> Tiles { get; }

        public BiomeDefinition(
            BiomeId id,
            string nameEn,
            string shortNameEn,
            string descriptionEn,
            string nameRu,
            string shortNameRu,
            string descriptionRu,
            RgbColor accentColor,
            float idealTemperature,
            float idealMoisture,
            float idealElevation,
            IReadOnlyList<SurfaceTile2x2Def> tiles)
        {
            Id = id;
            NameEn = nameEn;
            ShortNameEn = shortNameEn;
            DescriptionEn = descriptionEn;
            _nameRu = nameRu;
            _shortNameRu = shortNameRu;
            _descriptionRu = descriptionRu;
            AccentColor = accentColor;
            IdealTemperature = idealTemperature;
            IdealMoisture = idealMoisture;
            IdealElevation = idealElevation;
            Tiles = tiles;
        }
    }

    /// <summary>
    /// Catalog of verified built-in 2x2 surface tiles from TaleSpire's content packs, grouped into 11 biomes.
    /// Every tile in this catalog has a 2x2 footprint (m_Extent.x = 1.0, m_Extent.z = 1.0) and flat floor thickness (0.5u).
    /// </summary>
    public static class BiomeCatalog
    {
        public const int BiomeCount = 11;

        public static bool IsValidBiomeId(int rawId) => rawId >= 0 && rawId < BiomeCount;

        public static readonly SurfaceTile2x2Def WaterTile2x2 = new SurfaceTile2x2Def(
            "798bcc88-cb34-49e6-8a9a-ee98c5721467",
            "tempWater2x2",
            "Water (2x2)",
            "Вода (2x2)",
            BiomeId.Swamp,
            1.0f,
            0.0f,
            1.0f,
            new RgbColor(52, 128, 198),
            isWaterTile: true);

        // Verified 2x2 shoreline & riparian transition tiles (exact 2.0x0.5x2.0 collider bounds, non-deprecated)
        public static readonly SurfaceTile2x2Def ShoreSandSoft = new SurfaceTile2x2Def(
            "4bfbdf17-8c93-48b2-adf8-f2ab39135e0b",
            "Desert Ground 01",
            "Coastal Sand (2x2)",
            "Прибрежный песок (2x2)",
            BiomeId.Desert,
            1.0f, 0.0f, 1.0f,
            new RgbColor(214, 182, 114));

        public static readonly SurfaceTile2x2Def ShoreSandDamp = new SurfaceTile2x2Def(
            "f4fbf14e-df4d-4442-9dc6-c230e83ca495",
            "Desert Ground Dry 01",
            "Damp River Sand (2x2)",
            "Влажный речной песок (2x2)",
            BiomeId.Desert,
            1.0f, 0.0f, 1.0f,
            new RgbColor(192, 154, 92));

        public static readonly SurfaceTile2x2Def ShoreGravelPebble = new SurfaceTile2x2Def(
            "34596a94-234d-4348-8cd1-dc6e468c190f",
            "burrow_floor_2x2_01",
            "River Gravel & Soil (2x2)",
            "Речная галька и грунт (2x2)",
            BiomeId.RockyHighlands,
            1.0f, 0.0f, 1.0f,
            new RgbColor(146, 128, 102));

        public static readonly SurfaceTile2x2Def ShoreDampEarth = new SurfaceTile2x2Def(
            "d52cfe32-67b6-4717-a2cf-e59a44822f17",
            "Tilled Earth",
            "Shoreline Soil (2x2)",
            "Прибрежная земля (2x2)",
            BiomeId.Grassland,
            1.0f, 0.0f, 1.0f,
            new RgbColor(120, 94, 64));

        public static readonly SurfaceTile2x2Def ShoreSparseGrass = new SurfaceTile2x2Def(
            "3911d10d-142b-4f33-9fea-5d3a10c53781",
            "Grass - Sparse",
            "Shoreline Grass (2x2)",
            "Прибрежная трава (2x2)",
            BiomeId.Grassland,
            1.0f, 0.0f, 1.0f,
            new RgbColor(114, 160, 80));

        public static readonly SurfaceTile2x2Def ShoreWetMudMoss = new SurfaceTile2x2Def(
            "126e3c30-8188-4bd0-9288-493ea00679c3",
            "Swamp floor 2x2",
            "Wet Muddy Bank (2x2)",
            "Влажный илистый берег (2x2)",
            BiomeId.Swamp,
            1.0f, 0.0f, 1.0f,
            new RgbColor(78, 108, 72));

        public static readonly SurfaceTile2x2Def ShorePuddleEdge = new SurfaceTile2x2Def(
            "cc35e061-a0ff-49be-a512-abcf0148aec2",
            "Swamp floor 2x2 puddle",
            "Puddled Shallows (2x2)",
            "Отмель с лужей (2x2)",
            BiomeId.Swamp,
            1.0f, 0.0f, 1.0f,
            new RgbColor(66, 104, 84));

        public static readonly SurfaceTile2x2Def ShoreMarshPuddles = new SurfaceTile2x2Def(
            "4b6a7bf2-d68d-420f-b4f5-5d548a6c98d8",
            "Swamp floor 2x2 puddles",
            "Flooded Marsh Bank (2x2)",
            "Затопленная отмель (2x2)",
            BiomeId.Swamp,
            1.0f, 0.0f, 1.0f,
            new RgbColor(56, 98, 94));

        public static readonly SurfaceTile2x2Def ShoreRiverRock = new SurfaceTile2x2Def(
            "b83392b1-8833-43c9-a97f-2ac3df659e66",
            "Cave Floor - Rock 01",
            "Coastal Bedrock (2x2)",
            "Береговая скала (2x2)",
            BiomeId.RockyHighlands,
            1.0f, 0.0f, 1.0f,
            new RgbColor(132, 138, 148));

        public static readonly SurfaceTile2x2Def ShoreDarkSlate = new SurfaceTile2x2Def(
            "0fc0a09b-35fa-4d8f-9397-3639f4404b8a",
            "bg_floor_2x2_01",
            "River Slate (2x2)",
            "Речной сланец (2x2)",
            BiomeId.RockyHighlands,
            1.0f, 0.0f, 1.0f,
            new RgbColor(108, 114, 126));

        public static readonly SurfaceTile2x2Def ShoreMossyStone = new SurfaceTile2x2Def(
            "bdd9483a-3d7c-4f06-bfdd-145765045c0d",
            "Dungeon Floor 02",
            "Mossy Shore Stone (2x2)",
            "Мшистый береговой камень (2x2)",
            BiomeId.AncientRuins,
            1.0f, 0.0f, 1.0f,
            new RgbColor(120, 128, 108));

        public static readonly SurfaceTile2x2Def ShoreVolcanicAsh = new SurfaceTile2x2Def(
            "2543019f-5c19-48d4-8c09-add6703e801e",
            "Lava floor 2x2 ashes",
            "Ash Shore (2x2)",
            "Пепельный берег (2x2)",
            BiomeId.Volcanic,
            1.0f, 0.0f, 1.0f,
            new RgbColor(74, 70, 76));

        public static readonly SurfaceTile2x2Def ShoreAberrationStone = new SurfaceTile2x2Def(
            "83d57322-6c7f-49d6-8e5e-7ab4a63ef096",
            "Aberration Floor 2x2 (Stone)",
            "Corrupted Shore (2x2)",
            "Искажённый берег (2x2)",
            BiomeId.Aberration,
            1.0f, 0.0f, 1.0f,
            new RgbColor(114, 70, 144));

        // Verified 2x2 engineered road cut-slope & embankment revetment tiles (dry-stone masonry & dressed stone)
        public static readonly SurfaceTile2x2Def RoadSlopeMasonryStone = new SurfaceTile2x2Def(
            "074f33e5-bf55-47cc-802a-11542f510e5e",
            "Castle Ruins floor stone 2x2",
            "Stone Slope Revetment (2x2)",
            "Каменное укрепление откоса (2x2)",
            BiomeId.AncientRuins,
            1.0f, 0.0f, 1.0f,
            new RgbColor(148, 142, 126));

        public static readonly SurfaceTile2x2Def RoadSlopeAshlarStone = new SurfaceTile2x2Def(
            "6f3d2d32-f1bb-429b-b50b-2dc8d235f2d8",
            "Moorgoth Medieval Floor 01",
            "Dressed Slope Masonry (2x2)",
            "Подпорная кладка откоса (2x2)",
            BiomeId.RockyHighlands,
            1.0f, 0.0f, 1.0f,
            new RgbColor(138, 142, 150));

        public static readonly SurfaceTile2x2Def RoadSlopeSandstone = new SurfaceTile2x2Def(
            "ed6a96ab-857f-4ea2-ae2c-490f0da92533",
            "Desert stone floor 02",
            "Sandstone Slope Revetment (2x2)",
            "Укрепление откоса песчаником (2x2)",
            BiomeId.Desert,
            1.0f, 0.0f, 1.0f,
            new RgbColor(182, 140, 82));

        private static readonly BiomeDefinition[] AllBiomeDefs =
        {
            new BiomeDefinition(
                BiomeId.Grassland,
                "Meadows & Plains",
                "Meadows",
                "Lush and sparse meadow grass with patches of loose earth (2x2).",
                "Луга и Равнины",
                "Луга",
                "Сочная и редкая трава с проплешинами рыхлой земли (2x2).",
                new RgbColor(86, 168, 82),
                idealTemperature: 0.55f,
                idealMoisture: 0.52f,
                idealElevation: 0.35f,
                new[]
                {
                    new SurfaceTile2x2Def(
                        "01c3a210-94fb-449f-8c47-993eda3e7126",
                        "Grass - Lush",
                        "Lush Grass (2x2)",
                        "Густая трава (2x2)",
                        BiomeId.Grassland,
                        weight: 0.56f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.85f,
                        new RgbColor(78, 164, 76)),
                    new SurfaceTile2x2Def(
                        "3911d10d-142b-4f33-9fea-5d3a10c53781",
                        "Grass - Sparse",
                        "Sparse Grass (2x2)",
                        "Редкая трава (2x2)",
                        BiomeId.Grassland,
                        weight: 0.32f,
                        minElevationNorm: 0.20f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(112, 162, 78)),
                    new SurfaceTile2x2Def(
                        "d52cfe32-67b6-4717-a2cf-e59a44822f17",
                        "Tilled Earth",
                        "Loose Earth (2x2)",
                        "Рыхлая земля (2x2)",
                        BiomeId.Grassland,
                        weight: 0.12f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.70f,
                        new RgbColor(124, 98, 66))
                }),

            new BiomeDefinition(
                BiomeId.Forest,
                "Woodland Forest",
                "Forest",
                "Woodland turf, forest floor litter, damp moss, and earth clearings (2x2).",
                "Лес",
                "Лес",
                "Тёмная лесная подстилка, густой травяной покров, влажный мох и земляные проталины (2x2).",
                new RgbColor(34, 98, 52),
                idealTemperature: 0.44f,
                idealMoisture: 0.68f,
                idealElevation: 0.46f,
                new[]
                {
                    new SurfaceTile2x2Def(
                        "01c3a210-94fb-449f-8c47-993eda3e7126",
                        "Grass - Lush",
                        "Forest Turf (2x2)",
                        "Лесная трава (2x2)",
                        BiomeId.Forest,
                        weight: 0.64f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(48, 118, 56)),
                    new SurfaceTile2x2Def(
                        "2a50b735-3621-4880-9e88-11a6fff656c2",
                        "Jungle floor 2x2 01",
                        "Forest Litter (2x2)",
                        "Лесная подстилка (2x2)",
                        BiomeId.Forest,
                        weight: 0.20f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(36, 102, 52)),
                    new SurfaceTile2x2Def(
                        "126e3c30-8188-4bd0-9288-493ea00679c3",
                        "Swamp floor 2x2",
                        "Damp Mossy Soil (2x2)",
                        "Влажный мшистый грунт (2x2)",
                        BiomeId.Forest,
                        weight: 0.08f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.45f,
                        new RgbColor(56, 86, 52)),
                    new SurfaceTile2x2Def(
                        "d52cfe32-67b6-4717-a2cf-e59a44822f17",
                        "Tilled Earth",
                        "Forest Soil (2x2)",
                        "Лесная земля (2x2)",
                        BiomeId.Forest,
                        weight: 0.08f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.55f,
                        new RgbColor(102, 80, 54))
                }),

            new BiomeDefinition(
                BiomeId.Taiga,
                "Boreal Taiga",
                "Taiga",
                "Dense dark conifer forest with tall modular pines, mossy soil, needles, and northern slate (2x2).",
                "Хвойная Тайга",
                "Тайга",
                "Густой тёмный хвойный бор: высокие модульные ели и сосны, тёмный мшистый грунт, хвоя и сланец (2x2).",
                new RgbColor(20, 68, 52),
                idealTemperature: 0.26f,
                idealMoisture: 0.66f,
                idealElevation: 0.56f,
                new[]
                {
                    new SurfaceTile2x2Def(
                        "126e3c30-8188-4bd0-9288-493ea00679c3",
                        "Swamp floor 2x2",
                        "Dark Mossy Ground (2x2)",
                        "Тёмный мшистый грунт (2x2)",
                        BiomeId.Taiga,
                        weight: 0.40f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(28, 58, 44)),
                    new SurfaceTile2x2Def(
                        "231d8abb-9fa5-4e49-92e1-bd38f0bcf9b5",
                        "Jungle floor 2x2 03",
                        "Conifer Needle Bed (2x2)",
                        "Хвойная подстилка (2x2)",
                        BiomeId.Taiga,
                        weight: 0.28f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.92f,
                        new RgbColor(22, 66, 48)),
                    new SurfaceTile2x2Def(
                        "d52cfe32-67b6-4717-a2cf-e59a44822f17",
                        "Tilled Earth",
                        "Dark Taiga Soil (2x2)",
                        "Тёмная таёжная почва (2x2)",
                        BiomeId.Taiga,
                        weight: 0.16f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.85f,
                        new RgbColor(68, 52, 38)),
                    new SurfaceTile2x2Def(
                        "0fc0a09b-35fa-4d8f-9397-3639f4404b8a",
                        "bg_floor_2x2_01",
                        "Northern Slate (2x2)",
                        "Северный тёмный сланец (2x2)",
                        BiomeId.Taiga,
                        weight: 0.11f,
                        minElevationNorm: 0.48f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(66, 72, 82)),
                    new SurfaceTile2x2Def(
                        "cc35e061-a0ff-49be-a512-abcf0148aec2",
                        "Swamp floor 2x2 puddle",
                        "Mossy Hollow (2x2)",
                        "Таёжная мшистая низина (2x2)",
                        BiomeId.Taiga,
                        weight: 0.05f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.32f,
                        new RgbColor(34, 64, 58))
                }),

            new BiomeDefinition(
                BiomeId.Jungle,
                "Tropical Jungle",
                "Jungle",
                "Lush tropical foliage, mossy rainforest floor, and overgrown temple stone (2x2).",
                "Джунгли и Лес",
                "Джунгли",
                "Густая тропическая листва, мшистая лесная подстилка и заросшие плиты (2x2).",
                new RgbColor(44, 134, 68),
                idealTemperature: 0.78f,
                idealMoisture: 0.85f,
                idealElevation: 0.38f,
                new[]
                {
                    new SurfaceTile2x2Def(
                        "2a50b735-3621-4880-9e88-11a6fff656c2",
                        "Jungle floor 2x2 01",
                        "Jungle Foliage 1 (2x2)",
                        "Джунгли: листва 1 (2x2)",
                        BiomeId.Jungle,
                        weight: 0.36f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(40, 130, 64)),
                    new SurfaceTile2x2Def(
                        "5463a50a-4b72-48f4-af5e-ebe46b60e260",
                        "Jungle floor 2x2 02",
                        "Jungle Foliage 2 (2x2)",
                        "Джунгли: листва 2 (2x2)",
                        BiomeId.Jungle,
                        weight: 0.34f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(52, 142, 74)),
                    new SurfaceTile2x2Def(
                        "231d8abb-9fa5-4e49-92e1-bd38f0bcf9b5",
                        "Jungle floor 2x2 03",
                        "Jungle Foliage 3 (2x2)",
                        "Джунгли: листва 3 (2x2)",
                        BiomeId.Jungle,
                        weight: 0.22f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(36, 118, 56)),
                    new SurfaceTile2x2Def(
                        "d6377daf-7ece-406d-80be-676bc626577c",
                        "Jungle floor 2x2 (Temple)",
                        "Overgrown Temple Stone (2x2)",
                        "Заросший камень джунглей (2x2)",
                        BiomeId.Jungle,
                        weight: 0.08f,
                        minElevationNorm: 0.45f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(74, 128, 78))
                }),

            new BiomeDefinition(
                BiomeId.Desert,
                "Desert & Dunes",
                "Desert",
                "Vast wind-swept golden sand dunes with rare dry-earth hardpan pockets and high sandstone crests (2x2).",
                "Пустыня и Барханы",
                "Пустыня",
                "Бескрайние золотые песчаные барханы, редкие островки потрескавшейся сухой земли и песчаник на вершинах (2x2).",
                new RgbColor(216, 174, 96),
                idealTemperature: 0.90f,
                idealMoisture: 0.12f,
                idealElevation: 0.35f,
                new[]
                {
                    new SurfaceTile2x2Def(
                        "4bfbdf17-8c93-48b2-adf8-f2ab39135e0b",
                        "Desert Ground 01",
                        "Desert Sand (2x2)",
                        "Песок пустыни (2x2)",
                        BiomeId.Desert,
                        weight: 0.84f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(222, 182, 102)),
                    new SurfaceTile2x2Def(
                        "f4fbf14e-df4d-4442-9dc6-c230e83ca495",
                        "Desert Ground Dry 01",
                        "Dry Desert Hardpan (2x2)",
                        "Островки сухой земли (2x2)",
                        BiomeId.Desert,
                        weight: 0.12f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.72f,
                        new RgbColor(204, 158, 86)),
                    new SurfaceTile2x2Def(
                        "ed6a96ab-857f-4ea2-ae2c-490f0da92533",
                        "Desert stone floor 02",
                        "Rocky Sandstone (2x2)",
                        "Каменистый песчаник (2x2)",
                        BiomeId.Desert,
                        weight: 0.04f,
                        minElevationNorm: 0.72f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(178, 134, 76))
                }),

            new BiomeDefinition(
                BiomeId.Snow,
                "Snowy Tundra",
                "Snow",
                "Snow-covered tundra plains and frozen rocky outcrops along high peaks (2x2).",
                "Снежная Тундра",
                "Снег",
                "Заснеженные равнины и промёрзшие скальные выступы на вершинах (2x2).",
                new RgbColor(220, 232, 246),
                idealTemperature: 0.12f,
                idealMoisture: 0.55f,
                idealElevation: 0.75f,
                new[]
                {
                    new SurfaceTile2x2Def(
                        "4b31606e-f19b-4923-8aea-306826b7e13b",
                        "Snow Ground 02",
                        "Snowpack (2x2)",
                        "Снежный покров (2x2)",
                        BiomeId.Snow,
                        weight: 0.82f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(226, 236, 248)),
                    new SurfaceTile2x2Def(
                        "b83392b1-8833-43c9-a97f-2ac3df659e66",
                        "Cave Floor - Rock 01",
                        "Frost Rock (2x2)",
                        "Морозная скала (2x2)",
                        BiomeId.Snow,
                        weight: 0.18f,
                        minElevationNorm: 0.62f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(156, 168, 184))
                }),

            new BiomeDefinition(
                BiomeId.Swamp,
                "Swamp & Mire",
                "Swamp",
                "Sodden bog soil, mossy mud, and shallow marsh puddles in lowlands (2x2).",
                "Болото и Топь",
                "Болото",
                "Вязкая трясина, мшистая грязь и болотные лужи в низинах (2x2).",
                new RgbColor(74, 108, 72),
                idealTemperature: 0.62f,
                idealMoisture: 0.92f,
                idealElevation: 0.18f,
                new[]
                {
                    new SurfaceTile2x2Def(
                        "126e3c30-8188-4bd0-9288-493ea00679c3",
                        "Swamp floor 2x2",
                        "Swamp Soil (2x2)",
                        "Болотная почва (2x2)",
                        BiomeId.Swamp,
                        weight: 0.46f,
                        minElevationNorm: 0.15f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(82, 112, 74)),
                    new SurfaceTile2x2Def(
                        "cc35e061-a0ff-49be-a512-abcf0148aec2",
                        "Swamp floor 2x2 puddle",
                        "Swamp Puddle (2x2)",
                        "Болото с лужей (2x2)",
                        BiomeId.Swamp,
                        weight: 0.30f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.70f,
                        new RgbColor(68, 104, 82)),
                    new SurfaceTile2x2Def(
                        "4b6a7bf2-d68d-420f-b4f5-5d548a6c98d8",
                        "Swamp floor 2x2 puddles",
                        "Waterlogged Mire (2x2)",
                        "Топь с водой (2x2)",
                        BiomeId.Swamp,
                        weight: 0.24f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.48f,
                        new RgbColor(58, 98, 92))
                }),

            new BiomeDefinition(
                BiomeId.RockyHighlands,
                "Rocky Highlands",
                "Highlands",
                "Craggy bedrock, mountain slate slabs, and stony highland soil (2x2).",
                "Скалы и Нагорье",
                "Скалы",
                "Каменистая порода, горный сланец, подземные плиты и грунт (2x2).",
                new RgbColor(128, 134, 144),
                idealTemperature: 0.35f,
                idealMoisture: 0.35f,
                idealElevation: 0.82f,
                new[]
                {
                    new SurfaceTile2x2Def(
                        "b83392b1-8833-43c9-a97f-2ac3df659e66",
                        "Cave Floor - Rock 01",
                        "Bedrock (2x2)",
                        "Скальная порода (2x2)",
                        BiomeId.RockyHighlands,
                        weight: 0.44f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(134, 140, 150)),
                    new SurfaceTile2x2Def(
                        "0fc0a09b-35fa-4d8f-9397-3639f4404b8a",
                        "bg_floor_2x2_01",
                        "Dark Slate 1 (2x2)",
                        "Тёмный сланец 1 (2x2)",
                        BiomeId.RockyHighlands,
                        weight: 0.24f,
                        minElevationNorm: 0.20f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(112, 118, 130)),
                    new SurfaceTile2x2Def(
                        "354701ef-e436-4494-812c-2efd268f057f",
                        "bg_floor_2x2_02",
                        "Dark Slate 2 (2x2)",
                        "Тёмный сланец 2 (2x2)",
                        BiomeId.RockyHighlands,
                        weight: 0.18f,
                        minElevationNorm: 0.25f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(102, 108, 122)),
                    new SurfaceTile2x2Def(
                        "34596a94-234d-4348-8cd1-dc6e468c190f",
                        "burrow_floor_2x2_01",
                        "Stony Soil (2x2)",
                        "Каменистый грунт (2x2)",
                        BiomeId.RockyHighlands,
                        weight: 0.14f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.65f,
                        new RgbColor(142, 126, 104))
                }),

            new BiomeDefinition(
                BiomeId.Volcanic,
                "Volcanic & Lava",
                "Volcanic",
                "Volcanic ash, black basalt, and glowing molten lava fissures in low basins (2x2).",
                "Вулкан и Лава",
                "Вулкан",
                "Вулканический пепел, базальт и раскалённые лавовые разломы в низинах (2x2).",
                new RgbColor(196, 78, 44),
                idealTemperature: 0.96f,
                idealMoisture: 0.05f,
                idealElevation: 0.68f,
                new[]
                {
                    new SurfaceTile2x2Def(
                        "2543019f-5c19-48d4-8c09-add6703e801e",
                        "Lava floor 2x2 ashes",
                        "Volcanic Ash (2x2)",
                        "Вулканический пепел (2x2)",
                        BiomeId.Volcanic,
                        weight: 0.62f,
                        minElevationNorm: 0.12f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(76, 72, 78)),
                    new SurfaceTile2x2Def(
                        "2714a101-a137-4b40-b897-7ecd7878725d",
                        "Lava floor 2x2 hot",
                        "Molten Lava (2x2)",
                        "Раскалённая лава (2x2)",
                        BiomeId.Volcanic,
                        weight: 0.24f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.45f,
                        new RgbColor(228, 92, 36)),
                    new SurfaceTile2x2Def(
                        "0fc0a09b-35fa-4d8f-9397-3639f4404b8a",
                        "bg_floor_2x2_01",
                        "Black Basalt (2x2)",
                        "Чёрный базальт (2x2)",
                        BiomeId.Volcanic,
                        weight: 0.14f,
                        minElevationNorm: 0.40f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(62, 60, 68))
                }),

            new BiomeDefinition(
                BiomeId.AncientRuins,
                "Ancient Ruins",
                "Ruins",
                "Weathered castle masonry, cracked flagstones, and moss-grown dungeon stone (2x2).",
                "Древние Руины",
                "Руины",
                "Разрушенная каменная кладка замков, потрескавшиеся плиты и мшистый камень (2x2).",
                new RgbColor(148, 142, 126),
                idealTemperature: 0.50f,
                idealMoisture: 0.45f,
                idealElevation: 0.50f,
                new[]
                {
                    new SurfaceTile2x2Def(
                        "8c1eaebe-c5a5-44d6-86bd-154ce9dd811d",
                        "Castle Ruins Floor 01",
                        "Ruins Stone 1 (2x2)",
                        "Камень руин 1 (2x2)",
                        BiomeId.AncientRuins,
                        weight: 0.34f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(152, 146, 132)),
                    new SurfaceTile2x2Def(
                        "074f33e5-bf55-47cc-802a-11542f510e5e",
                        "Castle Ruins floor stone 2x2",
                        "Ruins Stone 2 (2x2)",
                        "Камень руин 2 (2x2)",
                        BiomeId.AncientRuins,
                        weight: 0.30f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(138, 134, 122)),
                    new SurfaceTile2x2Def(
                        "bdd9483a-3d7c-4f06-bfdd-145765045c0d",
                        "Dungeon Floor 02",
                        "Mossy Flagstone (2x2)",
                        "Мшистая плита (2x2)",
                        BiomeId.AncientRuins,
                        weight: 0.20f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.75f,
                        new RgbColor(124, 128, 108)),
                    new SurfaceTile2x2Def(
                        "4c65150a-2e46-41cf-99ef-191d31d968e0",
                        "Dungeon Floor - Cracked",
                        "Cracked Flagstone (2x2)",
                        "Треснувшая плита (2x2)",
                        BiomeId.AncientRuins,
                        weight: 0.16f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(116, 114, 104))
                }),

            new BiomeDefinition(
                BiomeId.Aberration,
                "Aberrant Lands",
                "Aberration",
                "Eldritch dark stone and organic Far Realm tendrils (2x2).",
                "Искажённые Земли",
                "Искажение",
                "Потусторонний тёмный камень и органические щупальца Дальнего Предела (2x2).",
                new RgbColor(136, 78, 168),
                idealTemperature: 0.25f,
                idealMoisture: 0.75f,
                idealElevation: 0.60f,
                new[]
                {
                    new SurfaceTile2x2Def(
                        "83d57322-6c7f-49d6-8e5e-7ab4a63ef096",
                        "Aberration Floor 2x2 (Stone)",
                        "Aberrant Stone (2x2)",
                        "Искажённый камень (2x2)",
                        BiomeId.Aberration,
                        weight: 0.50f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(118, 72, 148)),
                    new SurfaceTile2x2Def(
                        "b21b9c79-9e15-49b5-aa04-fffe6148909d",
                        "Aberration Floor 2x2 (Tentacles A)",
                        "Biomass A (2x2)",
                        "Искажение: биомасса А (2x2)",
                        BiomeId.Aberration,
                        weight: 0.26f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.85f,
                        new RgbColor(144, 82, 174)),
                    new SurfaceTile2x2Def(
                        "6841fe84-efcf-41fc-96d8-742b4e2f7c81",
                        "Aberration Floor 2x2 (Tentacles B)",
                        "Biomass B (2x2)",
                        "Искажение: биомасса Б (2x2)",
                        BiomeId.Aberration,
                        weight: 0.24f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.85f,
                        new RgbColor(156, 88, 184))
                })
        };

        private static readonly BiomeDefinition[] ByIdArray;

        static BiomeCatalog()
        {
            ByIdArray = new BiomeDefinition[BiomeCount];
            for (int i = 0; i < AllBiomeDefs.Length; i++)
            {
                int idx = (int)AllBiomeDefs[i].Id;
                if ((uint)idx < (uint)ByIdArray.Length)
                    ByIdArray[idx] = AllBiomeDefs[i];
            }
        }

        public static IReadOnlyList<BiomeDefinition> AllBiomes => AllBiomeDefs;

        public static BiomeDefinition GetBiome(BiomeId id)
        {
            int idx = (int)id;
            return (uint)idx < (uint)ByIdArray.Length && ByIdArray[idx] != null
                ? ByIdArray[idx]
                : AllBiomeDefs[0];
        }

        /// <summary>
        /// Selects a 2x2 surface tile specifically for Desert using a smooth low-frequency patch field
        /// so golden sand dominates (~85-90%) and cracked dry earth appears ONLY as cohesive islands/pans,
        /// never speckled into sand!
        /// </summary>
        public static SurfaceTile2x2Def SelectDesertTile(float elevationNorm01, float dryPatchField01)
        {
            var desert = GetBiome(BiomeId.Desert);
            var tiles = desert.Tiles;
            SurfaceTile2x2Def sandTile = tiles[0]; // Desert Ground 01
            SurfaceTile2x2Def dryEarthTile = tiles.Count > 1 ? tiles[1] : sandTile; // Desert Ground Dry 01
            SurfaceTile2x2Def sandstoneTile = tiles.Count > 2 ? tiles[2] : sandTile; // Desert stone floor 02

            float e = PerlinNoise2D.Clamp01(elevationNorm01);

            // Rare cohesive weathered sandstone caps on the highest desert mesa ridges
            if (e >= 0.78f && dryPatchField01 <= 0.32f)
                return sandstoneTile;

            // Cohesive low-to-mid-elevation dry cracked earth pans/islands (never speckled into dunes)
            float dryThreshold = 0.655f + e * 0.085f;
            if (e <= 0.72f && dryPatchField01 >= dryThreshold)
                return dryEarthTile;

            return sandTile;
        }

        /// <summary>
        /// Selects a 2x2 surface tile from a biome based on local normalized elevation and micro-variation noise.
        /// </summary>
        public static SurfaceTile2x2Def SelectTileForBiome(
            BiomeId biomeId,
            float elevationNorm01,
            float microNoise01)
        {
            var biome = GetBiome(biomeId);
            var tiles = biome.Tiles;
            if (tiles == null || tiles.Count == 0)
                return AllBiomeDefs[0].Tiles[0];
            if (tiles.Count == 1)
                return tiles[0];

            float e = PerlinNoise2D.Clamp01(elevationNorm01);
            float totalWeight = 0f;
            Span<float> effectiveWeights = tiles.Count <= 16
                ? stackalloc float[tiles.Count]
                : new float[tiles.Count];

            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                float w = t.Weight;

                // Softly attenuate weight when elevation is outside the tile's preferred range
                if (e < t.MinElevationNorm)
                {
                    float dist = (t.MinElevationNorm - e) / 0.20f;
                    w *= Math.Max(0.08f, 1f - PerlinNoise2D.Clamp01(dist));
                }
                else if (e > t.MaxElevationNorm)
                {
                    float dist = (e - t.MaxElevationNorm) / 0.20f;
                    w *= Math.Max(0.08f, 1f - PerlinNoise2D.Clamp01(dist));
                }

                effectiveWeights[i] = w;
                totalWeight += w;
            }

            if (totalWeight <= 1e-5f)
                return tiles[0];

            float pick = PerlinNoise2D.Clamp01(microNoise01) * totalWeight;
            float accum = 0f;
            for (int i = 0; i < tiles.Count; i++)
            {
                accum += effectiveWeights[i];
                if (pick <= accum || i == tiles.Count - 1)
                    return tiles[i];
            }

            return tiles[0];
        }

        /// <summary>
        /// Selects a biome-appropriate shoreline / beach / gravel-bar / marsh transition 2x2 tile
        /// for dry land cells bordering water, or returns null when the standard biome tile should be kept.
        /// </summary>
        public static SurfaceTile2x2Def TrySelectShorelineTile(
            BiomeId biomeId,
            WaterBodyKind waterKind,
            float shoreDistance,
            int stepsAboveWater,
            int shoreBlendCells,
            float patchNoise01,
            float microNoise01,
            float dither01)
        {
            if (waterKind == WaterBodyKind.None || shoreDistance <= 0f || shoreBlendCells <= 0)
                return null;

            float blendScale = Math.Clamp(shoreBlendCells, 1, 14);
            float maxBand;
            switch (waterKind)
            {
                case WaterBodyKind.Sea:
                    // Wide multi-zone sea beach & coastal dunes (wet foreshore -> wide golden sand beach -> dune scrub)
                    maxBand = 2.80f + blendScale * 0.56f * (0.68f + patchNoise01 * 0.58f);
                    break;
                case WaterBodyKind.Lake:
                case WaterBodyKind.Natural:
                    maxBand = 1.40f + blendScale * 0.30f * (0.65f + patchNoise01 * 0.65f);
                    break;
                case WaterBodyKind.River:
                    maxBand = 1.10f + blendScale * 0.17f * (0.55f + patchNoise01 * 0.75f);
                    break;
                case WaterBodyKind.Stream:
                default:
                    maxBand = 1.05f + blendScale * 0.07f * (0.50f + patchNoise01 * 0.60f);
                    break;
            }

            if (shoreDistance > maxBand)
                return null;

            // Dedicated multi-zone Sea Coastline beach & dune tile blending (wet surf sand -> wide dry golden sand -> dune transition)
            if (waterKind == WaterBodyKind.Sea)
            {
                if (stepsAboveWater >= 3)
                {
                    if (shoreDistance > 2.2f || dither01 > 0.72f)
                        return null;
                    switch (biomeId)
                    {
                        case BiomeId.Volcanic: return ShoreDarkSlate;
                        case BiomeId.Aberration: return ShoreAberrationStone;
                        case BiomeId.Desert: return RoadSlopeSandstone;
                        default: return microNoise01 < 0.62f ? ShoreRiverRock : ShoreDarkSlate;
                    }
                }

                float seaProgress = PerlinNoise2D.Clamp01((shoreDistance - 1.0f) / Math.Max(0.5f, maxBand - 1.0f));
                float seaProb = seaProgress < 0.58f
                    ? 0.96f
                    : (1f - (seaProgress - 0.58f) / 0.42f) * (0.48f + 0.48f * patchNoise01);

                if (dither01 > seaProb)
                    return null;

                if (biomeId == BiomeId.Volcanic)
                    return seaProgress < 0.35f ? ShoreDarkSlate : ShoreVolcanicAsh;
                if (biomeId == BiomeId.Aberration)
                    return seaProgress < 0.25f && microNoise01 < 0.35f ? ShorePuddleEdge : ShoreAberrationStone;
                if (biomeId == BiomeId.Swamp)
                    return seaProgress < 0.32f ? ShoreMarshPuddles : (microNoise01 < 0.55f ? ShoreSandDamp : ShoreWetMudMoss);
                if (biomeId == BiomeId.Snow)
                {
                    if (seaProgress < 0.42f)
                        return microNoise01 < 0.52f ? ShoreGravelPebble : (microNoise01 < 0.84f ? ShoreRiverRock : ShoreDarkSlate);
                    return ShoreGravelPebble;
                }
                if (biomeId == BiomeId.Taiga)
                {
                    if (seaProgress < 0.36f)
                        return microNoise01 < 0.46f ? ShoreDarkSlate : (microNoise01 < 0.80f ? ShoreGravelPebble : ShoreRiverRock);
                    if (seaProgress < 0.75f)
                        return microNoise01 < 0.58f ? ShoreGravelPebble : (microNoise01 < 0.84f ? ShoreDarkSlate : ShoreWetMudMoss);
                    return microNoise01 < 0.62f ? ShoreWetMudMoss : ShoreGravelPebble;
                }
                if (biomeId == BiomeId.RockyHighlands)
                {
                    if (patchNoise01 > 0.48f && seaProgress < 0.55f)
                        return microNoise01 < 0.58f ? ShoreSandDamp : ShoreGravelPebble;
                    return microNoise01 < 0.50f ? ShoreGravelPebble : (microNoise01 < 0.82f ? ShoreRiverRock : ShoreDarkSlate);
                }

                // Temperate / Tropical / Arid Sea Beach:
                // 1) Wet swash & foreshore (seaProgress < 0.24): damp sand & pebbles (Desert stays mostly clean sand)
                if (seaProgress < 0.24f)
                {
                    if (biomeId == BiomeId.Desert)
                        return patchNoise01 > 0.68f ? ShoreSandDamp : ShoreSandSoft;
                    return microNoise01 < 0.68f ? ShoreSandDamp : (microNoise01 < 0.88f ? ShoreSandSoft : ShoreGravelPebble);
                }

                // 2) Wide dry sandy beach (0.24 .. 0.72): bright soft sand (pure sand on Desert coast!)
                if (seaProgress < 0.72f)
                {
                    if (biomeId == BiomeId.Desert)
                        return ShoreSandSoft;
                    return microNoise01 < 0.82f ? ShoreSandSoft : ShoreSandDamp;
                }

                // 3) Backshore coastal dunes (0.72 .. 1.0): sand transitioning into sparse dune grass
                if (biomeId == BiomeId.Desert)
                    return ShoreSandSoft;
                return microNoise01 < 0.45f ? ShoreSandSoft : (microNoise01 < 0.78f ? ShoreSparseGrass : ShoreSandDamp);
            }

            // Steep elevated banks (> 1 step above water) only get rocky/earthy trim right on the water edge
            if (stepsAboveWater >= 2)
            {
                if (shoreDistance > 1.15f || dither01 > 0.55f)
                    return null;

                switch (biomeId)
                {
                    case BiomeId.Volcanic: return ShoreVolcanicAsh;
                    case BiomeId.Aberration: return ShoreAberrationStone;
                    case BiomeId.AncientRuins: return ShoreMossyStone;
                    case BiomeId.Desert: return ShoreSandDamp;
                    default: return microNoise01 < 0.55f ? ShoreRiverRock : ShoreGravelPebble;
                }
            }

            bool isImmediateEdge = shoreDistance <= 1.12f;
            bool isFlushLittoral = stepsAboveWater <= 0;

            float bandProgress = maxBand > 1.05f
                ? PerlinNoise2D.Clamp01((shoreDistance - 1.0f) / Math.Max(0.25f, maxBand - 1.0f))
                : 0f;

            float prob;
            if (waterKind == WaterBodyKind.Stream)
            {
                prob = isImmediateEdge
                    ? (isFlushLittoral ? 0.68f : 0.42f)
                    : (1f - bandProgress) * 0.32f * patchNoise01;
            }
            else if (waterKind == WaterBodyKind.River)
            {
                prob = isImmediateEdge
                    ? (isFlushLittoral ? 0.88f : 0.62f)
                    : (1f - bandProgress) * (0.32f + 0.52f * patchNoise01);
            }
            else
            {
                // Lake & Natural coast: rich beaches / marshes
                prob = isImmediateEdge
                    ? (isFlushLittoral ? 0.94f : 0.70f)
                    : (1f - bandProgress) * (0.40f + 0.52f * patchNoise01);
            }

            if (stepsAboveWater == 1 && !isImmediateEdge)
                prob *= 0.55f;

            if (dither01 > prob)
                return null;

            bool outerFringe = !isImmediateEdge && bandProgress > 0.45f;

            switch (biomeId)
            {
                case BiomeId.Grassland:
                    if (waterKind == WaterBodyKind.Stream)
                        return microNoise01 < 0.42f ? ShoreGravelPebble : (microNoise01 < 0.74f ? ShoreDampEarth : ShoreSparseGrass);
                    if (outerFringe)
                        return microNoise01 < 0.58f ? ShoreSparseGrass : (microNoise01 < 0.82f ? ShoreSandDamp : ShoreDampEarth);
                    if (waterKind == WaterBodyKind.Lake || waterKind == WaterBodyKind.Natural)
                    {
                        if (patchNoise01 > 0.34f)
                            return microNoise01 < 0.62f ? ShoreSandSoft : (microNoise01 < 0.88f ? ShoreSandDamp : ShoreGravelPebble);
                        return microNoise01 < 0.55f ? ShoreGravelPebble : ShoreSparseGrass;
                    }
                    // River point-bars & banks
                    if (patchNoise01 > 0.48f)
                        return microNoise01 < 0.45f ? ShoreSandDamp : (microNoise01 < 0.82f ? ShoreGravelPebble : ShoreSandSoft);
                    return microNoise01 < 0.52f ? ShoreGravelPebble : (microNoise01 < 0.80f ? ShoreDampEarth : ShoreSparseGrass);

                case BiomeId.Forest:
                    if (outerFringe)
                        return microNoise01 < 0.52f ? ShoreSparseGrass : ShoreDampEarth;
                    if (isFlushLittoral && waterKind == WaterBodyKind.Lake && microNoise01 < 0.28f)
                        return ShorePuddleEdge;
                    if (patchNoise01 > 0.58f && waterKind != WaterBodyKind.Stream)
                        return microNoise01 < 0.65f ? ShoreGravelPebble : ShoreSandDamp;
                    return microNoise01 < 0.46f ? ShoreWetMudMoss : (microNoise01 < 0.78f ? ShoreGravelPebble : ShoreDampEarth);

                case BiomeId.Taiga:
                    if (outerFringe)
                        return microNoise01 < 0.58f ? ShoreWetMudMoss : ShoreDampEarth;
                    if (isFlushLittoral && waterKind == WaterBodyKind.Lake && microNoise01 < 0.30f)
                        return ShorePuddleEdge;
                    if (patchNoise01 > 0.52f)
                        return microNoise01 < 0.55f ? ShoreDarkSlate : ShoreGravelPebble;
                    return microNoise01 < 0.48f ? ShoreWetMudMoss : (microNoise01 < 0.80f ? ShoreGravelPebble : ShoreDarkSlate);

                case BiomeId.Jungle:
                    if (waterKind == WaterBodyKind.Lake || waterKind == WaterBodyKind.Natural)
                    {
                        if (patchNoise01 > 0.45f)
                            return microNoise01 < 0.64f ? ShoreSandSoft : ShoreSandDamp;
                        return isFlushLittoral && microNoise01 < 0.40f ? ShorePuddleEdge : ShoreWetMudMoss;
                    }
                    return microNoise01 < 0.48f ? ShoreWetMudMoss : (microNoise01 < 0.80f ? ShoreGravelPebble : ShorePuddleEdge);

                case BiomeId.Swamp:
                    if (isFlushLittoral && isImmediateEdge)
                        return microNoise01 < 0.56f ? ShoreMarshPuddles : ShorePuddleEdge;
                    return microNoise01 < 0.55f ? ShorePuddleEdge : ShoreWetMudMoss;

                case BiomeId.Desert:
                    // Oasis rim right along water, transitioning immediately into clean golden desert sand
                    if (isImmediateEdge && isFlushLittoral)
                        return microNoise01 < 0.34f ? ShoreWetMudMoss : (microNoise01 < 0.68f ? ShoreDampEarth : ShoreSandSoft);
                    return patchNoise01 > 0.74f ? ShoreSandDamp : ShoreSandSoft;

                case BiomeId.Snow:
                    if (isImmediateEdge)
                        return microNoise01 < 0.52f ? ShoreRiverRock : (microNoise01 < 0.82f ? ShoreGravelPebble : ShoreDarkSlate);
                    return ShoreGravelPebble;

                case BiomeId.RockyHighlands:
                    return microNoise01 < 0.48f ? ShoreGravelPebble : (microNoise01 < 0.80f ? ShoreRiverRock : ShoreDarkSlate);

                case BiomeId.Volcanic:
                    return microNoise01 < 0.72f ? ShoreVolcanicAsh : ShoreDarkSlate;

                case BiomeId.AncientRuins:
                    return microNoise01 < 0.48f ? ShoreMossyStone : (microNoise01 < 0.80f ? ShoreGravelPebble : ShoreWetMudMoss);

                case BiomeId.Aberration:
                    return isFlushLittoral && microNoise01 < 0.30f ? ShorePuddleEdge : ShoreAberrationStone;

                default:
                    return ShoreGravelPebble;
            }
        }

        /// <summary>
        /// Selects a 2x2 underwater riverbed / lakebed floor tile based on biome and water depth (1..3 slabs).
        /// Shallow edges (depth 1) favor brighter sand/pebbles visible through translucent water;
        /// deeper channels (depth 2..3) transition to darker gravel, silt, and river slate.
        /// </summary>
        public static SurfaceTile2x2Def SelectUnderwaterBedTile(
            BiomeId biomeId,
            WaterBodyKind waterKind,
            int waterDepthSteps,
            float microNoise01)
        {
            int depth = Math.Clamp(waterDepthSteps, 1, 4);

            switch (biomeId)
            {
                case BiomeId.Volcanic:
                    return depth >= 2 && microNoise01 > 0.45f ? ShoreDarkSlate : ShoreVolcanicAsh;

                case BiomeId.Aberration:
                    return depth >= 2 && microNoise01 < 0.35f ? ShoreDarkSlate : ShoreAberrationStone;

                case BiomeId.Snow:
                    if (depth == 1)
                        return microNoise01 < 0.58f ? ShoreGravelPebble : ShoreRiverRock;
                    return microNoise01 < 0.55f ? ShoreRiverRock : ShoreDarkSlate;

                case BiomeId.RockyHighlands:
                    if (depth == 1)
                        return microNoise01 < 0.62f ? ShoreGravelPebble : ShoreRiverRock;
                    return depth >= 3
                        ? (microNoise01 < 0.65f ? ShoreDarkSlate : ShoreRiverRock)
                        : (microNoise01 < 0.50f ? ShoreRiverRock : ShoreDarkSlate);

                case BiomeId.Swamp:
                    if (depth == 1)
                        return microNoise01 < 0.65f ? ShoreWetMudMoss : ShoreDampEarth;
                    return microNoise01 < 0.72f ? ShoreWetMudMoss : ShoreDarkSlate;

                case BiomeId.Forest:
                    if (depth == 1)
                        return microNoise01 < 0.48f ? ShoreGravelPebble : (microNoise01 < 0.82f ? ShoreDampEarth : ShoreWetMudMoss);
                    if (depth == 2)
                        return microNoise01 < 0.45f ? ShoreGravelPebble : (microNoise01 < 0.80f ? ShoreWetMudMoss : ShoreRiverRock);
                    return microNoise01 < 0.55f ? ShoreWetMudMoss : ShoreDarkSlate;

                case BiomeId.Taiga:
                    if (depth == 1)
                        return microNoise01 < 0.46f ? ShoreGravelPebble : (microNoise01 < 0.80f ? ShoreWetMudMoss : ShoreDarkSlate);
                    if (depth == 2)
                        return microNoise01 < 0.50f ? ShoreDarkSlate : (microNoise01 < 0.82f ? ShoreWetMudMoss : ShoreRiverRock);
                    return microNoise01 < 0.65f ? ShoreDarkSlate : ShoreRiverRock;

                case BiomeId.Jungle:
                    if (depth == 1)
                    {
                        if (waterKind == WaterBodyKind.Sea || waterKind == WaterBodyKind.Lake || waterKind == WaterBodyKind.Natural)
                            return microNoise01 < 0.65f ? ShoreSandSoft : ShoreSandDamp;
                        return microNoise01 < 0.52f ? ShoreWetMudMoss : ShoreGravelPebble;
                    }
                    if (waterKind == WaterBodyKind.Sea)
                        return depth == 2 ? ShoreSandDamp : ShoreGravelPebble;
                    return microNoise01 < 0.58f ? ShoreWetMudMoss : ShoreGravelPebble;

                case BiomeId.Desert:
                    if (depth == 1)
                        return microNoise01 < 0.62f ? ShoreSandSoft : ShoreSandDamp;
                    return microNoise01 < 0.65f ? ShoreSandDamp : ShoreGravelPebble;

                case BiomeId.AncientRuins:
                    if (depth == 1)
                        return microNoise01 < 0.52f ? ShoreMossyStone : ShoreGravelPebble;
                    return microNoise01 < 0.48f ? ShoreMossyStone : ShoreRiverRock;

                case BiomeId.Grassland:
                default:
                    if (waterKind == WaterBodyKind.Sea)
                    {
                        if (depth == 1)
                            return microNoise01 < 0.72f ? ShoreSandSoft : ShoreSandDamp;
                        if (depth == 2)
                            return microNoise01 < 0.62f ? ShoreSandDamp : ShoreGravelPebble;
                        return microNoise01 < 0.52f ? ShoreGravelPebble : ShoreDarkSlate;
                    }
                    if (depth == 1)
                    {
                        if (waterKind == WaterBodyKind.Stream)
                            return microNoise01 < 0.62f ? ShoreGravelPebble : ShoreDampEarth;
                        if (waterKind == WaterBodyKind.Lake || waterKind == WaterBodyKind.Natural)
                            return microNoise01 < 0.54f ? ShoreSandSoft : (microNoise01 < 0.84f ? ShoreSandDamp : ShoreGravelPebble);
                        return microNoise01 < 0.46f ? ShoreSandDamp : (microNoise01 < 0.84f ? ShoreGravelPebble : ShoreSandSoft);
                    }
                    if (depth == 2)
                    {
                        return microNoise01 < 0.52f ? ShoreGravelPebble : (microNoise01 < 0.80f ? ShoreSandDamp : ShoreRiverRock);
                    }
                    return microNoise01 < 0.48f ? ShoreGravelPebble : (microNoise01 < 0.78f ? ShoreRiverRock : ShoreDarkSlate);
            }
        }

        /// <summary>
        /// Selects engineered stone revetment, exposed rock, or crushed gravel/scree 2x2 tiles on excavated road
        /// hill cuts (выемки) and raised valley embankments (насыпи), visually depicting human earthwork.
        /// Returns null on gentle flush verges so natural biome grass/soil remains untouched there.
        /// </summary>
        public static SurfaceTile2x2Def TrySelectRoadEarthworkTile(
            BiomeId biomeId,
            float roadDistance,
            float cutDepth,
            float fillHeight,
            float nearbyRoadCut,
            float nearbyRoadFill,
            int maxOrthoStepDelta,
            float microNoise01,
            float dither01)
        {
            if (roadDistance <= 0f || roadDistance > 9.5f)
                return null;

            float effCut = Math.Max(cutDepth, roadDistance <= 2.4f ? nearbyRoadCut * 0.72f : 0f);
            float effFill = Math.Max(fillHeight, roadDistance <= 2.4f ? nearbyRoadFill * 0.72f : 0f);

            // 1. Excavated Hill Cut Slope (откос выемки: каменное укрепление / скальный срез / щебень)
            if (effCut >= 0.75f || (cutDepth >= 0.45f && maxOrthoStepDelta >= 2 && roadDistance <= 3.2f))
            {
                bool deepRetainingToe = roadDistance <= 2.15f && (effCut >= 1.85f || (effCut >= 1.25f && maxOrthoStepDelta >= 2));
                bool exposedRockCut = effCut >= 1.55f || (effCut >= 1.05f && maxOrthoStepDelta >= 2);

                float prob = deepRetainingToe
                    ? 0.96f
                    : exposedRockCut
                        ? PerlinNoise2D.Clamp01(0.76f + (effCut - 1.0f) * 0.14f - roadDistance * 0.04f)
                        : PerlinNoise2D.Clamp01(0.38f + (effCut - 0.70f) * 0.42f - Math.Max(0f, roadDistance - 1.5f) * 0.08f);

                if (dither01 > prob)
                    return null;

                switch (biomeId)
                {
                    case BiomeId.Desert:
                        if (deepRetainingToe)
                            return microNoise01 < 0.58f ? RoadSlopeSandstone : RoadSlopeMasonryStone;
                        return microNoise01 < 0.65f ? RoadSlopeSandstone : ShoreSandDamp;

                    case BiomeId.Volcanic:
                        return deepRetainingToe || microNoise01 < 0.68f ? ShoreDarkSlate : ShoreVolcanicAsh;

                    case BiomeId.Aberration:
                        return deepRetainingToe && microNoise01 < 0.45f ? ShoreDarkSlate : ShoreAberrationStone;

                    case BiomeId.AncientRuins:
                        if (deepRetainingToe)
                            return microNoise01 < 0.60f ? RoadSlopeMasonryStone : RoadSlopeAshlarStone;
                        return microNoise01 < 0.55f ? ShoreMossyStone : ShoreGravelPebble;

                    case BiomeId.Snow:
                        if (deepRetainingToe)
                            return microNoise01 < 0.52f ? RoadSlopeAshlarStone : ShoreRiverRock;
                        if (exposedRockCut)
                            return microNoise01 < 0.62f ? ShoreRiverRock : ShoreDarkSlate;
                        return ShoreGravelPebble;

                    default:
                        if (deepRetainingToe)
                        {
                            if (microNoise01 < 0.44f) return RoadSlopeMasonryStone;
                            if (microNoise01 < 0.72f) return RoadSlopeAshlarStone;
                            return ShoreRiverRock;
                        }
                        if (exposedRockCut)
                        {
                            if (microNoise01 < 0.48f) return ShoreRiverRock;
                            if (microNoise01 < 0.78f) return ShoreGravelPebble;
                            return ShoreDarkSlate;
                        }
                        return microNoise01 < 0.68f ? ShoreGravelPebble : ShoreDampEarth;
                }
            }

            // 2. Raised Valley Embankment Slope (откос насыпи: каменная отмостка / укатанный гравий и грунт)
            if (effFill >= 0.80f)
            {
                bool highCausewayCrest = roadDistance <= 2.25f && (effFill >= 1.85f || (effFill >= 1.30f && maxOrthoStepDelta >= 2));
                float prob = highCausewayCrest
                    ? 0.90f
                    : PerlinNoise2D.Clamp01(0.36f + (effFill - 0.80f) * 0.40f - Math.Max(0f, roadDistance - 1.5f) * 0.09f);

                if (dither01 > prob)
                    return null;

                switch (biomeId)
                {
                    case BiomeId.Desert:
                        return highCausewayCrest && microNoise01 < 0.55f ? RoadSlopeSandstone : ShoreSandDamp;

                    case BiomeId.Volcanic:
                        return highCausewayCrest ? ShoreDarkSlate : ShoreVolcanicAsh;

                    case BiomeId.Aberration:
                        return ShoreAberrationStone;

                    case BiomeId.Snow:
                        return highCausewayCrest
                            ? (microNoise01 < 0.55f ? RoadSlopeMasonryStone : ShoreRiverRock)
                            : ShoreGravelPebble;

                    default:
                        if (highCausewayCrest)
                        {
                            if (microNoise01 < 0.46f) return RoadSlopeMasonryStone;
                            if (microNoise01 < 0.76f) return ShoreGravelPebble;
                            return ShoreRiverRock;
                        }
                        return microNoise01 < 0.65f ? ShoreGravelPebble : ShoreDampEarth;
                }
            }

            return null;
        }
    }
}
