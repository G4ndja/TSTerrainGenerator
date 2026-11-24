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
        Forest = 9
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
        public string Guid { get; }
        public string AssetName { get; }
        public string DisplayNameRu { get; }
        public BiomeId Biome { get; }
        public float Weight { get; }
        public float MinElevationNorm { get; }
        public float MaxElevationNorm { get; }
        public RgbColor PreviewColor { get; }
        public bool IsWaterTile { get; }

        public SurfaceTile2x2Def(
            string guid,
            string assetName,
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
            DisplayNameRu = displayNameRu;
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
        public BiomeId Id { get; }
        public string NameRu { get; }
        public string ShortNameRu { get; }
        public string DescriptionRu { get; }
        public RgbColor AccentColor { get; }
        public float IdealTemperature { get; }
        public float IdealMoisture { get; }
        public float IdealElevation { get; }
        public IReadOnlyList<SurfaceTile2x2Def> Tiles { get; }

        public BiomeDefinition(
            BiomeId id,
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
            NameRu = nameRu;
            ShortNameRu = shortNameRu;
            DescriptionRu = descriptionRu;
            AccentColor = accentColor;
            IdealTemperature = idealTemperature;
            IdealMoisture = idealMoisture;
            IdealElevation = idealElevation;
            Tiles = tiles;
        }
    }

    /// <summary>
    /// Catalog of verified built-in 2x2 surface tiles from TaleSpire's content packs, grouped into 10 biomes.
    /// Every tile in this catalog has a 2x2 footprint (m_Extent.x = 1.0, m_Extent.z = 1.0) and flat floor thickness (0.5u).
    /// </summary>
    public static class BiomeCatalog
    {
        public const int BiomeCount = 10;

        public static bool IsValidBiomeId(int rawId) => rawId >= 0 && rawId < BiomeCount;

        public static readonly SurfaceTile2x2Def WaterTile2x2 = new SurfaceTile2x2Def(
            "798bcc88-cb34-49e6-8a9a-ee98c5721467",
            "tempWater2x2",
            "Вода (2x2)",
            BiomeId.Swamp,
            1.0f,
            0.0f,
            1.0f,
            new RgbColor(52, 128, 198),
            isWaterTile: true);

        private static readonly BiomeDefinition[] AllBiomeDefs =
        {
            new BiomeDefinition(
                BiomeId.Grassland,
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
                        "Густая трава (2x2)",
                        BiomeId.Grassland,
                        weight: 0.56f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.85f,
                        new RgbColor(78, 164, 76)),
                    new SurfaceTile2x2Def(
                        "3911d10d-142b-4f33-9fea-5d3a10c53781",
                        "Grass - Sparse",
                        "Редкая трава (2x2)",
                        BiomeId.Grassland,
                        weight: 0.32f,
                        minElevationNorm: 0.20f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(112, 162, 78)),
                    new SurfaceTile2x2Def(
                        "d52cfe32-67b6-4717-a2cf-e59a44822f17",
                        "Tilled Earth",
                        "Рыхлая земля (2x2)",
                        BiomeId.Grassland,
                        weight: 0.12f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.70f,
                        new RgbColor(124, 98, 66))
                }),

            new BiomeDefinition(
                BiomeId.Forest,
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
                        "Лесная трава (2x2)",
                        BiomeId.Forest,
                        weight: 0.64f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(48, 118, 56)),
                    new SurfaceTile2x2Def(
                        "2a50b735-3621-4880-9e88-11a6fff656c2",
                        "Jungle floor 2x2 01",
                        "Лесная подстилка (2x2)",
                        BiomeId.Forest,
                        weight: 0.20f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(36, 102, 52)),
                    new SurfaceTile2x2Def(
                        "126e3c30-8188-4bd0-9288-493ea00679c3",
                        "Swamp floor 2x2",
                        "Влажный мшистый грунт (2x2)",
                        BiomeId.Forest,
                        weight: 0.08f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.45f,
                        new RgbColor(56, 86, 52)),
                    new SurfaceTile2x2Def(
                        "d52cfe32-67b6-4717-a2cf-e59a44822f17",
                        "Tilled Earth",
                        "Лесная земля (2x2)",
                        BiomeId.Forest,
                        weight: 0.08f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.55f,
                        new RgbColor(102, 80, 54))
                }),

            new BiomeDefinition(
                BiomeId.Jungle,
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
                        "Джунгли: листва 1 (2x2)",
                        BiomeId.Jungle,
                        weight: 0.36f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(40, 130, 64)),
                    new SurfaceTile2x2Def(
                        "5463a50a-4b72-48f4-af5e-ebe46b60e260",
                        "Jungle floor 2x2 02",
                        "Джунгли: листва 2 (2x2)",
                        BiomeId.Jungle,
                        weight: 0.34f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(52, 142, 74)),
                    new SurfaceTile2x2Def(
                        "231d8abb-9fa5-4e49-92e1-bd38f0bcf9b5",
                        "Jungle floor 2x2 03",
                        "Джунгли: листва 3 (2x2)",
                        BiomeId.Jungle,
                        weight: 0.22f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(36, 118, 56)),
                    new SurfaceTile2x2Def(
                        "d6377daf-7ece-406d-80be-676bc626577c",
                        "Jungle floor 2x2 (Temple)",
                        "Заросший камень джунглей (2x2)",
                        BiomeId.Jungle,
                        weight: 0.08f,
                        minElevationNorm: 0.45f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(74, 128, 78))
                }),

            new BiomeDefinition(
                BiomeId.Desert,
                "Пустыня и Барханы",
                "Пустыня",
                "Песчаные дюны, потрескавшаяся сухая земля и выветренный песчаник (2x2).",
                new RgbColor(216, 174, 96),
                idealTemperature: 0.90f,
                idealMoisture: 0.12f,
                idealElevation: 0.35f,
                new[]
                {
                    new SurfaceTile2x2Def(
                        "4bfbdf17-8c93-48b2-adf8-f2ab39135e0b",
                        "Desert Ground 01",
                        "Песок пустыни (2x2)",
                        BiomeId.Desert,
                        weight: 0.48f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(222, 182, 102)),
                    new SurfaceTile2x2Def(
                        "f4fbf14e-df4d-4442-9dc6-c230e83ca495",
                        "Desert Ground Dry 01",
                        "Сухая пустынная почва (2x2)",
                        BiomeId.Desert,
                        weight: 0.32f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.90f,
                        new RgbColor(204, 158, 86)),
                    new SurfaceTile2x2Def(
                        "9536a8fb-ab44-4b73-a430-6d17fd6316d4",
                        "Desert floor 02",
                        "Плотный песчаник (2x2)",
                        BiomeId.Desert,
                        weight: 0.12f,
                        minElevationNorm: 0.35f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(192, 146, 80)),
                    new SurfaceTile2x2Def(
                        "ed6a96ab-857f-4ea2-ae2c-490f0da92533",
                        "Desert stone floor 02",
                        "Каменистый песчаник (2x2)",
                        BiomeId.Desert,
                        weight: 0.08f,
                        minElevationNorm: 0.55f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(178, 134, 76))
                }),

            new BiomeDefinition(
                BiomeId.Snow,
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
                        "Снежный покров (2x2)",
                        BiomeId.Snow,
                        weight: 0.82f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(226, 236, 248)),
                    new SurfaceTile2x2Def(
                        "b83392b1-8833-43c9-a97f-2ac3df659e66",
                        "Cave Floor - Rock 01",
                        "Морозная скала (2x2)",
                        BiomeId.Snow,
                        weight: 0.18f,
                        minElevationNorm: 0.62f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(156, 168, 184))
                }),

            new BiomeDefinition(
                BiomeId.Swamp,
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
                        "Болотная почва (2x2)",
                        BiomeId.Swamp,
                        weight: 0.46f,
                        minElevationNorm: 0.15f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(82, 112, 74)),
                    new SurfaceTile2x2Def(
                        "cc35e061-a0ff-49be-a512-abcf0148aec2",
                        "Swamp floor 2x2 puddle",
                        "Болото с лужей (2x2)",
                        BiomeId.Swamp,
                        weight: 0.30f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.70f,
                        new RgbColor(68, 104, 82)),
                    new SurfaceTile2x2Def(
                        "4b6a7bf2-d68d-420f-b4f5-5d548a6c98d8",
                        "Swamp floor 2x2 puddles",
                        "Топь с водой (2x2)",
                        BiomeId.Swamp,
                        weight: 0.24f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.48f,
                        new RgbColor(58, 98, 92))
                }),

            new BiomeDefinition(
                BiomeId.RockyHighlands,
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
                        "Скальная порода (2x2)",
                        BiomeId.RockyHighlands,
                        weight: 0.44f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(134, 140, 150)),
                    new SurfaceTile2x2Def(
                        "0fc0a09b-35fa-4d8f-9397-3639f4404b8a",
                        "bg_floor_2x2_01",
                        "Тёмный сланец 1 (2x2)",
                        BiomeId.RockyHighlands,
                        weight: 0.24f,
                        minElevationNorm: 0.20f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(112, 118, 130)),
                    new SurfaceTile2x2Def(
                        "354701ef-e436-4494-812c-2efd268f057f",
                        "bg_floor_2x2_02",
                        "Тёмный сланец 2 (2x2)",
                        BiomeId.RockyHighlands,
                        weight: 0.18f,
                        minElevationNorm: 0.25f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(102, 108, 122)),
                    new SurfaceTile2x2Def(
                        "34596a94-234d-4348-8cd1-dc6e468c190f",
                        "burrow_floor_2x2_01",
                        "Каменистый грунт (2x2)",
                        BiomeId.RockyHighlands,
                        weight: 0.14f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.65f,
                        new RgbColor(142, 126, 104))
                }),

            new BiomeDefinition(
                BiomeId.Volcanic,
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
                        "Вулканический пепел (2x2)",
                        BiomeId.Volcanic,
                        weight: 0.62f,
                        minElevationNorm: 0.12f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(76, 72, 78)),
                    new SurfaceTile2x2Def(
                        "2714a101-a137-4b40-b897-7ecd7878725d",
                        "Lava floor 2x2 hot",
                        "Раскалённая лава (2x2)",
                        BiomeId.Volcanic,
                        weight: 0.24f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.45f,
                        new RgbColor(228, 92, 36)),
                    new SurfaceTile2x2Def(
                        "0fc0a09b-35fa-4d8f-9397-3639f4404b8a",
                        "bg_floor_2x2_01",
                        "Чёрный базальт (2x2)",
                        BiomeId.Volcanic,
                        weight: 0.14f,
                        minElevationNorm: 0.40f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(62, 60, 68))
                }),

            new BiomeDefinition(
                BiomeId.AncientRuins,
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
                        "Камень руин 1 (2x2)",
                        BiomeId.AncientRuins,
                        weight: 0.34f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(152, 146, 132)),
                    new SurfaceTile2x2Def(
                        "074f33e5-bf55-47cc-802a-11542f510e5e",
                        "Castle Ruins floor stone 2x2",
                        "Камень руин 2 (2x2)",
                        BiomeId.AncientRuins,
                        weight: 0.30f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(138, 134, 122)),
                    new SurfaceTile2x2Def(
                        "bdd9483a-3d7c-4f06-bfdd-145765045c0d",
                        "Dungeon Floor 02",
                        "Мшистая плита (2x2)",
                        BiomeId.AncientRuins,
                        weight: 0.20f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.75f,
                        new RgbColor(124, 128, 108)),
                    new SurfaceTile2x2Def(
                        "4c65150a-2e46-41cf-99ef-191d31d968e0",
                        "Dungeon Floor - Cracked",
                        "Треснувшая плита (2x2)",
                        BiomeId.AncientRuins,
                        weight: 0.16f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(116, 114, 104))
                }),

            new BiomeDefinition(
                BiomeId.Aberration,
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
                        "Искажённый камень (2x2)",
                        BiomeId.Aberration,
                        weight: 0.50f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 1.0f,
                        new RgbColor(118, 72, 148)),
                    new SurfaceTile2x2Def(
                        "b21b9c79-9e15-49b5-aa04-fffe6148909d",
                        "Aberration Floor 2x2 (Tentacles A)",
                        "Искажение: биомасса А (2x2)",
                        BiomeId.Aberration,
                        weight: 0.26f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.85f,
                        new RgbColor(144, 82, 174)),
                    new SurfaceTile2x2Def(
                        "6841fe84-efcf-41fc-96d8-742b4e2f7c81",
                        "Aberration Floor 2x2 (Tentacles B)",
                        "Искажение: биомасса Б (2x2)",
                        BiomeId.Aberration,
                        weight: 0.24f,
                        minElevationNorm: 0.0f,
                        maxElevationNorm: 0.85f,
                        new RgbColor(156, 88, 184))
                })
        };

        private static readonly Dictionary<BiomeId, BiomeDefinition> ById;

        static BiomeCatalog()
        {
            ById = new Dictionary<BiomeId, BiomeDefinition>(AllBiomeDefs.Length);
            for (int i = 0; i < AllBiomeDefs.Length; i++)
                ById[AllBiomeDefs[i].Id] = AllBiomeDefs[i];
        }

        public static IReadOnlyList<BiomeDefinition> AllBiomes => AllBiomeDefs;

        public static BiomeDefinition GetBiome(BiomeId id)
        {
            return ById.TryGetValue(id, out var def) ? def : AllBiomeDefs[0];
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
            float[] effectiveWeights = new float[tiles.Count];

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
    }
}
