using System;
using System.Collections.Generic;

namespace TSTerrainGenerator.Core
{
    public enum PropCategory
    {
        AllBiome = 0,
        Trees = 1,
        Grass = 2,
        Rocks = 3,
        Debris = 4
    }

    /// <summary>
    /// Represents a verified non-deprecated built-in Medieval Fantasy Prop from TaleSpire's
    /// Medieval Fantasy content pack (d71427a1-5535-4fa7-82d7-4ca1e75edbfd).
    /// All props in PropCatalog have grounded bottom origins (|m_Center.y - m_Extent.y| <= 0.04).
    /// </summary>
    public sealed class PropDef
    {
        public string Guid { get; }
        public Guid AssetId { get; }
        public string AssetName { get; }
        public string DisplayNameRu { get; }
        public PropCategory Category { get; }
        public float FootprintRadius { get; }
        public float Height { get; }
        public float EmbedY { get; }
        public float Weight { get; }
        public bool IsLarge { get; }
        public bool AllowOnWater { get; }
        public bool ShorelineOnly { get; }
        public bool IsModularTaigaPine { get; }

        public PropDef(
            string guid,
            string assetName,
            string displayNameRu,
            PropCategory category,
            float footprintRadius,
            float height,
            float embedY,
            float weight,
            bool isLarge = false,
            bool allowOnWater = false,
            bool shorelineOnly = false,
            bool isModularTaigaPine = false)
        {
            Guid = guid;
            AssetId = System.Guid.Parse(guid);
            AssetName = assetName;
            DisplayNameRu = displayNameRu;
            Category = category;
            FootprintRadius = footprintRadius;
            Height = height;
            EmbedY = embedY;
            Weight = weight;
            IsLarge = isLarge;
            AllowOnWater = allowOnWater;
            ShorelineOnly = shorelineOnly;
            IsModularTaigaPine = isModularTaigaPine;
        }
    }

    /// <summary>
    /// Curated catalog of verified non-deprecated Medieval Fantasy props across all 10 biomes + Water/Shorelines
    /// and all 4 concrete categories (Trees, Grass, Rocks, Debris).
    /// Strictly excludes Cyberpunk/Sci-Fi, holiday items, Wheat Bunch, rock_large001, and standalone giant mushroom caps.
    /// Uses standalone 1-piece trees so 1 tree = 1 single prop object.
    /// </summary>
    public static class PropCatalog
    {
        // --- A. Standalone Trees & Bushes ---
        private static readonly PropDef TreeOak01 = new PropDef("28b95682-24d4-48c1-ae40-c5f02404c9b1", "Tree 01", "Дуб", PropCategory.Trees, 0.72f, 2.72f, 0f, 1.55f, isLarge: true);
        private static readonly PropDef TreeOakSolitary = new PropDef("28b95682-24d4-48c1-ae40-c5f02404c9b1", "Tree 01", "Одинокий дуб", PropCategory.Trees, 0.72f, 2.72f, 0f, 0.32f, isLarge: true);
        private static readonly PropDef TreeCypress01 = new PropDef("63b75cb6-2493-4364-8acb-9343304adaf6", "cypress_tree_01", "Кипарис", PropCategory.Trees, 0.38f, 3.91f, 0f, 0.90f, isLarge: true);
        private static readonly PropDef TreeCherry01 = new PropDef("e2dee7d0-6ca3-4369-925e-318dc6ab92fd", "cherry_blossom_01", "Сакура (малая)", PropCategory.Trees, 0.62f, 1.72f, 0f, 0.18f, isLarge: true);
        private static readonly PropDef TreeCherry05 = new PropDef("8d04358c-460b-4ef9-961b-1e9545a82a02", "cherry_blossom_05", "Сакура (средняя)", PropCategory.Trees, 0.66f, 2.30f, 0f, 0.14f, isLarge: true);
        private static readonly PropDef TreePineGreen = new PropDef("3f883945-6d03-4a4b-a1bb-511213c3b9da", "Stackable Pine Top", "Ель зелёная", PropCategory.Trees, 0.74f, 2.42f, 0f, 1.50f, isLarge: true);
        private static readonly PropDef TreePineSnow = new PropDef("2d376ad1-ceb0-4014-b46f-20805d0dcf78", "Stackable Pine Top (Snow)", "Ель заснеженная", PropCategory.Trees, 0.74f, 2.42f, 0f, 1.65f, isLarge: true);
        private static readonly PropDef TreeDead01 = new PropDef("ecac8c32-c044-4e97-8d8f-157a83968956", "Dead Tree 01", "Сухое дерево (большое)", PropCategory.Trees, 0.78f, 4.17f, 0f, 0.12f, isLarge: true);
        private static readonly PropDef TreeDead01Snow = new PropDef("24f43e36-e8a4-4ea9-80b3-be32045eb75c", "Dead Tree 01 (Snow)", "Заснеженное сухое дерево", PropCategory.Trees, 0.78f, 4.17f, 0f, 0.14f, isLarge: true);
        private static readonly PropDef TreeMapleAutumn = new PropDef("96cf5f92-9d99-47f1-a0e2-dc1da1c9be4a", "Dead Tree 01 falling Maple leaves", "Осенний клён", PropCategory.Trees, 0.78f, 4.17f, 0f, 0.10f, isLarge: true);
        private static readonly PropDef TreeDead02 = new PropDef("afc09e2f-3673-4f91-b8b1-5b9df1537da6", "Dead Tree 02", "Сухое дерево (среднее)", PropCategory.Trees, 0.48f, 2.51f, 0f, 0.14f, isLarge: true);
        private static readonly PropDef TreeDead03 = new PropDef("431d6291-4b36-4c52-89da-db337a0c6073", "Dead Tree 03", "Корявое сухое дерево", PropCategory.Trees, 0.72f, 3.29f, 0f, 0.12f, isLarge: true);
        private static readonly PropDef TreeHellCrisp = new PropDef("42b019d8-6973-48f6-92e7-26d35621dab1", "hell_tree_crisp", "Обугленное дерево", PropCategory.Trees, 0.42f, 2.44f, 0f, 1.35f, isLarge: true);
        private static readonly PropDef TreePalm01 = new PropDef("4d2eb6a6-781f-4e5d-805f-1bb591579365", "Palm Tree 01", "Пальма 1", PropCategory.Trees, 0.56f, 2.74f, 0f, 0.85f, isLarge: true);
        private static readonly PropDef TreePalm02 = new PropDef("3ecafe71-bba7-4580-b7c4-694b47303b2f", "Palm Tree 02", "Пальма 2", PropCategory.Trees, 0.64f, 3.48f, 0f, 0.80f, isLarge: true);
        private static readonly PropDef TreeJungle01 = new PropDef("c0a9dd10-96b7-46fe-8ff3-9d46184f106f", "Jungle tree top 01", "Дерево джунглей 1", PropCategory.Trees, 0.76f, 3.01f, 0f, 1.30f, isLarge: true);
        private static readonly PropDef TreeJungle02 = new PropDef("143c029c-34d6-4821-a5d3-76437114b7e0", "Jungle tree top 02", "Дерево джунглей 2", PropCategory.Trees, 0.80f, 3.02f, 0f, 1.15f, isLarge: true);
        private static readonly PropDef TreeJungle03 = new PropDef("e2ed469f-6bce-4da0-823a-76dc049d8cbf", "Jungle tree top 03", "Дерево джунглей 3", PropCategory.Trees, 0.82f, 3.39f, 0f, 1.00f, isLarge: true);
        private static readonly PropDef TreeSwampTop = new PropDef("efa2e065-77ef-4a1c-b43b-f43f1b9eaf66", "Swamp tree top", "Болотное дерево", PropCategory.Trees, 0.74f, 2.05f, 0f, 1.25f, isLarge: true);

        private static readonly PropDef BushMedium = new PropDef("6665514a-cf77-4cab-ad3c-457a924a68d9", "Bush - Medium", "Куст (средний)", PropCategory.Trees, 0.54f, 0.90f, 0f, 1.05f, isLarge: false);
        private static readonly PropDef BushReg01 = new PropDef("481673ea-29a8-43e6-a0f4-83e455506137", "bush_reg_01", "Лиственный куст", PropCategory.Trees, 0.52f, 0.70f, 0f, 1.15f, isLarge: false);
        private static readonly PropDef BushWild01 = new PropDef("5953e149-ebe9-48af-8dbd-114775080a86", "bush_wild_01", "Дикий куст", PropCategory.Trees, 0.58f, 1.16f, 0f, 1.00f, isLarge: false);
        private static readonly PropDef BushBerry01 = new PropDef("01ec8a0f-2971-4ddb-9612-98ce6c2d315e", "bush_berry_01", "Ягодный куст", PropCategory.Trees, 0.35f, 0.60f, 0f, 0.85f, isLarge: false);
        private static readonly PropDef BushBoxwood01 = new PropDef("102b7dd6-26db-4584-96e9-bb2b3acffcac", "boxwood_wild_01", "Самшитовый куст", PropCategory.Trees, 0.48f, 1.00f, 0f, 0.75f, isLarge: false);
        private static readonly PropDef BushHedge01 = new PropDef("4e48eef6-f74a-41c2-a58f-348ec01f114e", "hedge_piece_01", "Живая изгородь", PropCategory.Trees, 0.62f, 1.00f, 0f, 0.45f, isLarge: false);
        private static readonly PropDef BushDead01 = new PropDef("c3aa7f07-217c-4f99-81c6-6137637692c7", "Dead Bush 01", "Сухой куст (малый)", PropCategory.Trees, 0.42f, 0.75f, 0f, 1.05f, isLarge: false);
        private static readonly PropDef BushDead02 = new PropDef("5b6166d1-98c7-46d3-83e6-040ad6231621", "Dead Bush 02", "Сухой куст (большой)", PropCategory.Trees, 0.58f, 1.51f, 0f, 0.80f, isLarge: false);
        private static readonly PropDef CactusStanding01 = new PropDef("58c490aa-ccd3-4008-87f3-13935b8a4f1c", "Cactus standing 01", "Кактус высокий 1", PropCategory.Trees, 0.34f, 1.52f, 0f, 1.25f, isLarge: false);
        private static readonly PropDef CactusStanding02 = new PropDef("a40f8e11-9143-45b6-b81d-2d78b81b917d", "Cactus standing 02", "Кактус высокий 2", PropCategory.Trees, 0.38f, 1.99f, 0f, 1.10f, isLarge: false);
        private static readonly PropDef HellSpearV2 = new PropDef("f025e20f-32f0-4af0-a29b-639f90e9362a", "hell_plant_spear_v2", "Обсидиановый побег (высокий)", PropCategory.Trees, 0.24f, 3.31f, 0f, 0.90f, isLarge: false);

        // --- B. Grass, Ferns, Flowers, Reeds, Lily Pads & Mushrooms ---
        private static readonly PropDef Fern01 = new PropDef("6b9e66b5-2b8c-4ccf-a4e0-53acb0d8a273", "Fern 01", "Папоротник (малый)", PropCategory.Grass, 0.24f, 0.23f, 0f, 1.45f);
        private static readonly PropDef Fern02 = new PropDef("e7ad17da-7bd9-47d1-be33-46b0c1bc637f", "Fern 02", "Папоротник (раскидистый)", PropCategory.Grass, 0.55f, 0.58f, 0f, 0.95f);
        private static readonly PropDef JunglePlant01 = new PropDef("4de18886-e851-41db-a907-42bef532f1f5", "Jungle plant 01", "Тропический кустик 1", PropCategory.Grass, 0.38f, 0.52f, 0f, 1.35f);
        private static readonly PropDef JunglePlant02 = new PropDef("9634779e-6d8f-4101-b552-af178d551b5f", "Jungle plant 02", "Тропический кустик 2", PropCategory.Grass, 0.56f, 1.00f, 0f, 0.90f);
        private static readonly PropDef JunglePhilodendron = new PropDef("46ad1cbe-0854-4a36-a238-adad7b408ceb", "Jungle plant, Philodendron single", "Филодендрон", PropCategory.Grass, 0.33f, 0.76f, 0f, 1.05f);
        private static readonly PropDef PitcherPlant = new PropDef("40d23a3b-aad4-4725-ab94-4e71c37b2a32", "Pitcher plant", "Кувшиночник", PropCategory.Grass, 0.24f, 1.04f, 0f, 0.65f);
        private static readonly PropDef PlumeriaFlower = new PropDef("c04bb850-c0fb-4621-9980-53cb3935f72f", "plumeria flower", "Полевые цветы", PropCategory.Grass, 0.42f, 0.50f, 0f, 1.20f);
        private static readonly PropDef BrushRose01 = new PropDef("6cbbf084-41fb-42be-a5a0-ba3988bbd345", "brush_rose_01", "Дикие розы", PropCategory.Grass, 0.44f, 0.53f, 0f, 1.05f);
        private static readonly PropDef CherryPetals01 = new PropDef("628ad431-e66e-4551-a8ed-ba0ce115b141", "cherryblossom_flowers_01", "Опавшие лепестки", PropCategory.Grass, 0.48f, 0.25f, 0f, 0.45f);
        private static readonly PropDef MapleLeaves01 = new PropDef("e391e24f-6d92-4e9d-9500-1289d739554e", "Maple leaves pile 01", "Опавшая листва 1", PropCategory.Grass, 0.50f, 0.37f, 0f, 0.10f);
        private static readonly PropDef MapleLeaves02 = new PropDef("a5eb26fd-6d44-4101-8d48-38ae3358045a", "Maple leaves pile 02", "Опавшая листва 2", PropCategory.Grass, 0.48f, 0.08f, 0f, 0.45f);
        private static readonly PropDef ForestPinecones = new PropDef("2b7c37c4-8dff-4095-873e-592031892dec", "pine 01", "Хвоя и шишки", PropCategory.Grass, 0.48f, 0.20f, 0f, 1.55f);
        private static readonly PropDef CactusRoundGroup = new PropDef("d1376c81-4b7e-4fe8-b4a1-20b3379caed0", "Cactus round group", "Шаровидные кактусы", PropCategory.Grass, 0.36f, 0.25f, 0f, 1.15f);
        private static readonly PropDef CactusRoundSingle = new PropDef("6d5f9341-398c-4ae4-847b-2a59f88bcb4e", "Cactus round single 01", "Малый кактус", PropCategory.Grass, 0.24f, 0.28f, 0f, 1.30f);
        private static readonly PropDef HellSpearV1 = new PropDef("b19d1f37-fe11-443e-ad2a-f277e5b75246", "hell_plant_spear_v1", "Огненный шип-побег", PropCategory.Grass, 0.20f, 2.19f, 0f, 1.20f);
        private static readonly PropDef VineFloor01 = new PropDef("f32d3808-8956-4123-b359-11d68f972fc0", "Vine strand floor 01", "Ползучие лианы 1", PropCategory.Grass, 0.48f, 0.35f, 0f, 0.90f);
        private static readonly PropDef VineFloor02 = new PropDef("2f38f8c4-796a-4be8-a507-ebf761baa4a6", "Vine strand floor 02", "Ползучие лианы 2", PropCategory.Grass, 0.42f, 0.30f, 0f, 0.80f);
        private static readonly PropDef VinesThornsH01 = new PropDef("b30ef496-801a-4e53-8038-130bbfa23573", "vines_thorns_h_01", "Колючие плети", PropCategory.Grass, 0.58f, 0.44f, 0f, 0.75f);
        private static readonly PropDef SwampReed01 = new PropDef("63650e1d-6b11-4807-afd1-17aaf3330a68", "swamp reed 01", "Камыш 1", PropCategory.Grass, 0.45f, 1.60f, 0f, 1.35f);
        private static readonly PropDef SwampReed02 = new PropDef("a2d4ea14-e21c-43d2-a884-0037f6ac4c25", "swamp reed 02", "Камыш 2", PropCategory.Grass, 0.34f, 1.59f, 0f, 1.30f);
        private static readonly PropDef LilyPad01 = new PropDef("277edf44-e481-45a6-8a67-f91579e22778", "swamp lily pad 01", "Кувшинка 1", PropCategory.Grass, 0.42f, 0.07f, 0f, 1.40f, allowOnWater: true);
        private static readonly PropDef LilyPad02 = new PropDef("90e6eb4a-36ce-47db-b9dc-8ad6d69b12af", "swamp lily pad 02", "Кувшинка 2", PropCategory.Grass, 0.25f, 0.04f, 0f, 1.35f, allowOnWater: true);
        private static readonly PropDef LilyPad03 = new PropDef("9a38a18c-44fd-4dcf-9957-c30e234d8845", "swamp lily pad 03", "Кувшинка цветущая", PropCategory.Grass, 0.25f, 0.26f, 0f, 1.05f, allowOnWater: true);
        private static readonly PropDef LilyFlower = new PropDef("2fa04957-41fa-480b-9099-8939dd25956d", "swamp lily flower", "Водяная лилия", PropCategory.Grass, 0.24f, 0.27f, 0f, 0.90f, allowOnWater: true);
        private static readonly PropDef SeaweedSmall = new PropDef("9b346719-a894-429f-926b-5b4a3ac3a346", "Seaweed v1 small", "Прибрежные водоросли", PropCategory.Grass, 0.25f, 1.17f, -0.02f, 0.90f, shorelineOnly: true);
        private static readonly PropDef CoralSmall01 = new PropDef("8526aef4-481d-488e-a191-aa8958e705ec", "Coral v1 small", "Малый коралл 1", PropCategory.Grass, 0.18f, 0.38f, -0.01f, 0.75f, shorelineOnly: true);
        private static readonly PropDef CoralSmall02 = new PropDef("5e8b4822-a4e3-407d-9736-62381bb83fe4", "Coral v2 small", "Малый коралл 2", PropCategory.Grass, 0.33f, 0.19f, -0.01f, 0.85f, shorelineOnly: true);
        private static readonly PropDef MushroomPatch01 = new PropDef("c5c65fd7-190d-4b9d-8c57-b7f9a2378ee5", "Mushroom Patch (Forest) 01", "Лесные грибы 1", PropCategory.Grass, 0.44f, 0.28f, 0f, 1.10f);
        private static readonly PropDef MushroomPatch02 = new PropDef("3dab9ecb-f25d-43ed-aec1-719d3e5a8928", "Mushroom Patch (Forest) 02", "Лесные грибы 2", PropCategory.Grass, 0.44f, 0.26f, 0f, 1.05f);
        private static readonly PropDef MushroomPatch03 = new PropDef("6f1904bf-6a03-4c3a-a710-2722d23d6397", "Mushroom Patch (Forest) 03", "Лесные грибы 3", PropCategory.Grass, 0.42f, 0.28f, 0f, 0.95f);
        private static readonly PropDef ShroomBulbs01 = new PropDef("c62cb4b4-e037-4065-9253-a9ec481b20fa", "bg_prop_shroombulbs_01", "Красные спорогрибы", PropCategory.Grass, 0.26f, 0.62f, 0f, 1.05f);
        private static readonly PropDef ShroomFlaired01 = new PropDef("4a8e23c7-b71e-4663-96bd-7377bcb5b64f", "bg_prop_shroomflaired_01", "Лиловые грибы", PropCategory.Grass, 0.36f, 1.26f, 0f, 0.95f);
        private static readonly PropDef ShroomHat01 = new PropDef("7a377720-5ede-4951-98ab-d56bb563b787", "bg_prop_shroomhat_01", "Светящиеся грибы", PropCategory.Grass, 0.24f, 0.70f, 0f, 1.15f);
        private static readonly PropDef Polips01 = new PropDef("34c69006-fdeb-44aa-aba7-f51f6e2a03a7", "bg_prop_polips_01", "Светящиеся полипы", PropCategory.Grass, 0.46f, 0.76f, 0f, 1.05f);
        private static readonly PropDef FungusBulb01 = new PropDef("26481f50-8d71-40ca-81ed-af839a4fedb8", "bg_prop_fungusbulb_01", "Иномирный гриб", PropCategory.Grass, 0.40f, 0.85f, 0f, 0.90f);
        private static readonly PropDef AberrationGrass = new PropDef("d6c15207-5af2-4ad6-8532-814c160154a0", "nosy grass aberration", "Искажённая трава", PropCategory.Grass, 0.22f, 0.77f, 0f, 1.35f);
        private static readonly PropDef AberrationGrassSingle = new PropDef("810ec31a-b36c-4c65-b4e4-d870ba10327e", "nosy grass aberration single", "Стебель искажения", PropCategory.Grass, 0.14f, 0.86f, 0f, 1.10f);

        // --- C. Rocks, Boulders, Crags & Crystals (accurate FootprintRadius + grounded EmbedY for wide rocks) ---
        private static readonly PropDef RockSmall = new PropDef("923bc5e3-a845-403f-93dd-035dbd276279", "Rock - Small", "Малый камень", PropCategory.Rocks, 0.26f, 0.34f, -0.02f, 1.50f);
        private static readonly PropDef RockPebbles01 = new PropDef("6ba81f8e-9a9c-4745-990f-2cb27bb29cfc", "Rock pebbles 01", "Россыпь гальки", PropCategory.Rocks, 0.38f, 0.08f, -0.01f, 1.30f);
        private static readonly PropDef BoulderLarge = new PropDef("451e9727-bc73-462c-8c46-512687e6e170", "Boulder - Large", "Большой валун", PropCategory.Rocks, 0.90f, 1.62f, -0.20f, 0.65f, isLarge: true);
        private static readonly PropDef BoulderLargeSnow = new PropDef("7c29ce52-5f82-4889-9579-3d6bd6c280a5", "Boulder - Large (Snow)", "Заснеженный валун", PropCategory.Rocks, 0.90f, 1.62f, -0.20f, 0.90f, isLarge: true);
        private static readonly PropDef MossRock01 = new PropDef("2e255c74-6c6a-463d-a2a2-d8d97c327bfe", "Moss Rock 01", "Мшистый камень", PropCategory.Rocks, 0.56f, 0.50f, -0.04f, 1.25f);
        private static readonly PropDef RockMossyLarge = new PropDef("c570e4c5-0c97-43b1-b22d-dc8e402804c5", "rock_mossy_large001", "Мшистая скала", PropCategory.Rocks, 1.60f, 3.26f, -0.32f, 0.38f, isLarge: true);
        private static readonly PropDef RockLarge02 = new PropDef("3f5088fa-09eb-403c-a395-a131406f046f", "rock_large002", "Горный утёс", PropCategory.Rocks, 1.25f, 2.36f, -0.30f, 0.55f, isLarge: true);
        private static readonly PropDef DesertRockPile = new PropDef("31a706bc-f39a-427b-b66d-80f7d52e80e2", "Desert Cliff04 pile", "Песчаные камни", PropCategory.Rocks, 0.40f, 0.27f, -0.02f, 1.45f);
        private static readonly PropDef DesertCliff03 = new PropDef("f4e9d129-c175-4efb-9462-662793171443", "Desert Cliff 03", "Песчаниковый выступ", PropCategory.Rocks, 0.42f, 1.30f, -0.04f, 1.05f);
        private static readonly PropDef DesertCliff02 = new PropDef("adf63b33-bf80-4176-8d6d-07dcee579684", "Desert Cliff 02", "Песчаный гребень", PropCategory.Rocks, 0.92f, 2.03f, -0.22f, 0.60f, isLarge: true);
        private static readonly PropDef DesertCliff05 = new PropDef("cdfc2068-f4e6-42a0-9672-cd99ff162509", "Desert Cliff 05", "Песчаный валун", PropCategory.Rocks, 0.98f, 1.99f, -0.24f, 0.55f, isLarge: true);
        private static readonly PropDef SnowMound01 = new PropDef("18dae9f1-8935-440d-950c-e6e35eb679b6", "Snowy Mound 01", "Снежный сугроб 1", PropCategory.Rocks, 0.48f, 0.52f, -0.03f, 1.35f);
        private static readonly PropDef SnowMound02 = new PropDef("07172511-8baf-407e-b238-89dfb3183868", "Snowy Mound 02", "Снежный сугроб 2", PropCategory.Rocks, 0.98f, 0.97f, -0.18f, 0.75f, isLarge: true);
        private static readonly PropDef SnowMound03 = new PropDef("9c0c91cc-3445-43e4-8f5c-6c96b29a7e3d", "Snowy Mound 03", "Снежный нанос", PropCategory.Rocks, 0.97f, 0.51f, -0.18f, 0.85f, isLarge: true);
        private static readonly PropDef IcicleBulk = new PropDef("0af3d40e-ce75-4f46-b93e-289f8e6bcdfa", "Icicle bulk v1", "Ледяная глыба", PropCategory.Rocks, 0.85f, 2.09f, -0.18f, 0.65f, isLarge: true);
        private static readonly PropDef IcicleColumn = new PropDef("ba60b010-6ac6-44cd-a710-789fb0b729c7", "Icicle column v3", "Ледяной шпиль", PropCategory.Rocks, 0.28f, 1.01f, -0.02f, 0.95f);
        private static readonly PropDef Crystal01 = new PropDef("716de01b-3a49-43c6-8774-55af744acf30", "Crystal 01", "Синий кристалл 1", PropCategory.Rocks, 0.36f, 1.26f, -0.02f, 0.65f);
        private static readonly PropDef Crystal02 = new PropDef("bd5942e2-37c2-40b1-a958-7c14cba8d64d", "Crystal 02", "Синий кристалл 2", PropCategory.Rocks, 0.44f, 0.77f, -0.02f, 0.70f);
        private static readonly PropDef Crystal03 = new PropDef("5d0c0182-7a5f-425c-a016-3b09ded7ad68", "Crystal 03", "Малый синий кристалл", PropCategory.Rocks, 0.28f, 0.54f, -0.02f, 0.80f);
        private static readonly PropDef Crystal05 = new PropDef("7016f341-dbe7-4f90-9076-ff8f8288be82", "Crystal 05", "Зелёный кристалл", PropCategory.Rocks, 0.36f, 1.26f, -0.02f, 0.70f);
        private static readonly PropDef LavaChunkShort = new PropDef("403fbd7b-7a7e-4ac3-a160-36d8ea32f213", "lava chunk short", "Базальтовая глыба", PropCategory.Rocks, 1.08f, 0.59f, -0.20f, 1.00f, isLarge: true);
        private static readonly PropDef LavaChunkTall = new PropDef("7d809881-0be3-49d5-afa1-1053072c9b04", "lava chunk tall", "Вулканический шпиль", PropCategory.Rocks, 1.04f, 2.58f, -0.26f, 0.65f, isLarge: true);
        private static readonly PropDef LavaPustules = new PropDef("864e49ef-9e74-4440-afe8-d634c89e0bf3", "lava chunk pustules", "Лавовый нарост", PropCategory.Rocks, 0.68f, 0.82f, -0.05f, 0.90f);
        private static readonly PropDef LavaFlowPillar = new PropDef("608615a2-4aa0-49eb-b1a0-a6aae4ee1ea1", "lava chunk short", "Лавовая колонна", PropCategory.Rocks, 0.42f, 2.06f, -0.04f, 0.80f);
        private static readonly PropDef HellSpikeV1 = new PropDef("1b7798bd-4009-49bf-b7fa-d29178d028cd", "hell_spike_crisp_v1", "Чёрный шип 1", PropCategory.Rocks, 0.46f, 0.86f, -0.04f, 1.10f);
        private static readonly PropDef HellSpikeV2 = new PropDef("826de29e-8f08-4f77-b642-fc04fe8d5fb0", "hell_spike_crisp_v2", "Чёрный шип 2", PropCategory.Rocks, 0.34f, 2.07f, -0.04f, 0.85f);
        private static readonly PropDef StalagmiteDark01 = new PropDef("7ff41975-e1b9-4ac2-8659-2e84b69c988c", "bg_prop_stalagmite_01", "Тёмный сталагмит", PropCategory.Rocks, 0.60f, 2.32f, -0.04f, 0.85f);
        private static readonly PropDef StalagmiteFormation = new PropDef("2256896b-0b3f-4d6e-828d-4522d48d5e1e", "bg_prop_stalagmite_formation_01", "Скальная формация", PropCategory.Rocks, 0.89f, 2.98f, -0.22f, 0.55f, isLarge: true);
        private static readonly PropDef Stalagmite02 = new PropDef("b3c6b821-ad57-4242-b408-93d72cd9ec2d", "Stalagmite_02", "Каменный сталагмит", PropCategory.Rocks, 0.30f, 1.84f, -0.04f, 0.90f);
        private static readonly PropDef StalagmiteFlowstone = new PropDef("ef0117fb-c8e2-4465-8571-ee7c5d761dff", "Stalagmite flowstone 02", "Натёчный камень", PropCategory.Rocks, 0.50f, 0.74f, -0.04f, 1.00f);
        private static readonly PropDef CoalHeap = new PropDef("31f47e65-9b70-4701-907b-db49e891fe3b", "Cavern Coal Heap", "Куча шлака и угля", PropCategory.Rocks, 0.56f, 0.46f, -0.04f, 0.95f);
        private static readonly PropDef ReefRockBottom = new PropDef("41aa3bd6-ff73-481e-ae82-311908e66e79", "Reef rock bottom", "Прибрежный риф", PropCategory.Rocks, 1.05f, 1.23f, -0.22f, 0.60f, isLarge: true, shorelineOnly: true);
        private static readonly PropDef ReefRockTop = new PropDef("3cf00ccf-5aa4-4ec7-b2ed-9c491146ab8d", "Reef rock top", "Рифовый камень", PropCategory.Rocks, 0.78f, 0.89f, -0.08f, 0.55f, isLarge: true, shorelineOnly: true);
        private static readonly PropDef AberrationPillarV1 = new PropDef("40f8d09c-4187-4f63-9afe-ca037c9f773b", "piller aberration v1", "Шпиль искажения 1", PropCategory.Rocks, 0.24f, 2.44f, -0.02f, 1.10f);
        private static readonly PropDef AberrationPillarV2 = new PropDef("697f1b7a-43b9-4868-9a22-5075345c7fad", "piller aberration v2", "Шпиль искажения 2", PropCategory.Rocks, 0.22f, 2.14f, -0.02f, 1.00f);

        // --- D. Debris, Logs, Ruins, Bones & Camp Clutter ---
        private static readonly PropDef LogWithMoss = new PropDef("3ef32c7a-ddab-41c1-aac4-4b59abad193e", "log with moss", "Мшистое бревно", PropCategory.Debris, 0.58f, 0.51f, -0.01f, 1.20f);
        private static readonly PropDef PineChopped = new PropDef("0bc16682-4aa9-4b5d-984e-2756817044a5", "Stackable Pine chopped", "Поваленная сосна", PropCategory.Debris, 0.46f, 0.46f, -0.01f, 1.05f);
        private static readonly PropDef TreeMushroomChopped = new PropDef("393f6447-e2ae-4a5d-9781-39adb5c6fbfb", "Tree w mushrooms Chopped", "Бревно с грибами", PropCategory.Debris, 0.44f, 0.24f, -0.01f, 1.15f);
        private static readonly PropDef PineStump = new PropDef("e5a66bdc-37cc-4317-b4c6-a1b88c3392e9", "Stackable Pine Stump", "Пень", PropCategory.Debris, 0.50f, 1.30f, -0.01f, 0.95f);
        private static readonly PropDef Root01 = new PropDef("b0383828-cf1e-465c-962f-46d29a58e4de", "Root 01", "Корни 1", PropCategory.Debris, 0.54f, 0.16f, -0.01f, 1.10f);
        private static readonly PropDef Root02 = new PropDef("2aebb836-9255-499e-ac9d-dfd8f1381c97", "Root 02", "Корни 2", PropCategory.Debris, 0.42f, 0.10f, -0.01f, 1.15f);
        private static readonly PropDef Root03 = new PropDef("9da254b5-0e7c-47ad-9a34-d2017984b155", "Root 03", "Корни 3", PropCategory.Debris, 0.62f, 0.19f, -0.01f, 0.95f);
        private static readonly PropDef RuinsRockpile = new PropDef("a990c316-75dd-45dc-9cc3-cfb8bde0a9ff", "Castle Ruins Rockpile", "Обломки кладки", PropCategory.Debris, 0.42f, 0.49f, -0.01f, 1.30f);
        private static readonly PropDef Rubble = new PropDef("510604be-2661-4da8-a440-da370f746fcc", "Rubble", "Каменный завал", PropCategory.Debris, 0.60f, 0.25f, -0.01f, 1.25f);
        private static readonly PropDef RubblePebbles = new PropDef("ac288dec-372b-4c7a-b70f-3a48115920ab", "Rubble pebbles spread out", "Щебень и осколки", PropCategory.Debris, 0.64f, 0.11f, -0.01f, 1.20f);
        private static readonly PropDef RubbleRocksPile = new PropDef("829e84f1-b425-4ff5-ac34-824ecea3d859", "Rubble Rocks pile", "Груда обломков", PropCategory.Debris, 0.56f, 0.27f, -0.01f, 1.15f);
        private static readonly PropDef LavaDebris = new PropDef("550b7275-d28f-48e1-a56d-cf454edf3a18", "lava chunk break out", "Осколок лавовой корки", PropCategory.Debris, 0.46f, 0.55f, -0.01f, 1.40f);
        private static readonly PropDef WoodPile = new PropDef("71edc3f6-ffd9-4971-be7b-c5002e984053", "Wood Pile", "Хворост и щепки", PropCategory.Debris, 0.54f, 0.11f, 0f, 1.00f);
        private static readonly PropDef LogPile = new PropDef("65e28f8c-9e8e-48fd-abbf-88dfb5d4385e", "Log Pile", "Поленница", PropCategory.Debris, 0.36f, 0.51f, 0f, 0.75f);
        private static readonly PropDef DirtPile = new PropDef("18a14b3e-1713-4453-869d-4c41abd353e7", "Dirt Pile", "Земляная насыпь", PropCategory.Debris, 0.44f, 0.28f, -0.01f, 0.85f);
        private static readonly PropDef BonePile01 = new PropDef("863ba7a4-742b-4a35-b451-bc384621ce83", "Bone Pile 01", "Груда костей", PropCategory.Debris, 0.42f, 0.16f, 0f, 1.00f);
        private static readonly PropDef AnimalBone01 = new PropDef("b6652d9a-09ac-4dd0-8d6f-32e27da28083", "Animal Bone 01", "Кости зверя", PropCategory.Debris, 0.46f, 0.46f, 0f, 0.95f);
        private static readonly PropDef AnimalSkull = new PropDef("587da238-dda5-4fa1-b816-b41ac4dfe098", "Animal Skull", "Череп зверя", PropCategory.Debris, 0.36f, 0.51f, 0f, 0.90f);
        private static readonly PropDef SkullPile = new PropDef("3515d28e-927e-49f5-bdac-f0845e5db22b", "Skull Pile", "Груда черепов", PropCategory.Debris, 0.26f, 0.47f, 0f, 0.85f);
        private static readonly PropDef Skeleton01 = new PropDef("737d0f69-857d-481f-949a-e8b4930b11ac", "Skeleton 01", "Скелет павшего", PropCategory.Debris, 0.44f, 0.17f, 0f, 0.55f);
        private static readonly PropDef Gravestone02 = new PropDef("0ec92df2-c6c9-4be4-85f9-ca340e102201", "Gravestone 02", "Надгробие", PropCategory.Debris, 0.26f, 1.06f, 0f, 0.70f);
        private static readonly PropDef StoneMonument01 = new PropDef("33a69f83-2ced-42cd-a2a2-1aabe366f7db", "stoneMoniment01", "Древний обелиск", PropCategory.Debris, 0.32f, 0.82f, 0f, 0.65f);
        private static readonly PropDef RuinStatue03 = new PropDef("bab76375-3286-4eec-a9b1-b41558166773", "Statue 003", "Разбитая статуя", PropCategory.Debris, 0.30f, 1.21f, 0f, 0.55f);
        private static readonly PropDef JunglePillar01 = new PropDef("23aaa1bc-4e2c-4872-b644-c9b0c3912b01", "jungle pillar 01", "Колонна джунглей", PropCategory.Debris, 0.36f, 1.96f, 0f, 0.55f);
        private static readonly PropDef AberrationDecor03 = new PropDef("18fc679b-2b9d-4909-ac69-3ba7b85de9f0", "Aberration Decor03", "Щупальца на земле", PropCategory.Debris, 0.58f, 0.17f, 0f, 1.25f);
        private static readonly PropDef AberrationDecor01 = new PropDef("2b3c72e3-654b-4a6c-8280-f735feb5ea61", "Aberration Decor01", "Нарост искажения", PropCategory.Debris, 0.44f, 0.61f, 0f, 1.15f);
        private static readonly PropDef AberrationMound = new PropDef("79bf4f91-8c2a-4b0f-9fbb-20086c256e9d", "Aberration Pillar", "Органика искажения", PropCategory.Debris, 0.38f, 0.53f, 0f, 1.05f);
        private static readonly PropDef Campfire = new PropDef("6e22a681-4902-4cc4-a5f2-2284fb3c53b6", "Campfire", "Костёр", PropCategory.Debris, 0.38f, 0.68f, 0f, 0.30f);
        private static readonly PropDef CampSupplies = new PropDef("5161b3d7-09ac-4e3f-9c54-1685e5ac404e", "camp supplies", "Походные припасы", PropCategory.Debris, 0.30f, 0.29f, 0f, 0.35f);
        private static readonly PropDef Barrel = new PropDef("6b834055-c529-4c15-a3e1-eaf72d7aef4b", "Barrel", "Бочка", PropCategory.Debris, 0.32f, 0.76f, 0f, 0.35f);
        private static readonly PropDef BrokenBarrel = new PropDef("24313f42-23ee-412d-8469-9fd7179202a1", "Broken Dark Barrel 01", "Разбитая бочка", PropCategory.Debris, 0.38f, 0.88f, 0f, 0.45f);
        private static readonly PropDef StackedCrates = new PropDef("2ed62f17-ca95-4705-a69d-6ee25930261a", "Stacked Crates", "Ящики", PropCategory.Debris, 0.44f, 0.75f, 0f, 0.30f);
        private static readonly PropDef Sacks = new PropDef("43a45ce0-9cc6-4b17-afaf-8ce392731565", "Sacks", "Мешки", PropCategory.Debris, 0.56f, 0.57f, 0f, 0.30f);
        private static readonly PropDef DesertPottery = new PropDef("59cc29d4-a9bc-45e4-b673-013ee49abb3f", "Desert pottery 01", "Глиняные кувшины", PropCategory.Debris, 0.48f, 1.24f, 0f, 0.55f);
        private static readonly PropDef WagonWheel = new PropDef("3ca6cc0f-97b5-49ee-9cc8-52acf64aa330", "wagon_wheel_01", "Колесо телеги", PropCategory.Debris, 0.50f, 0.31f, 0f, 0.40f);
        private static readonly PropDef RoadSign = new PropDef("84e1b0a1-8554-4b06-983d-1aabd07ed245", "Sign (Road) 01", "Дорожный указатель", PropCategory.Debris, 0.32f, 1.77f, 0f, 0.25f);
        private static readonly PropDef Barnacles01 = new PropDef("f6e51d9f-ae54-48ba-b128-60a01ddb3fad", "Barnacles01", "Ракушки-балянусы", PropCategory.Debris, 0.46f, 0.43f, -0.02f, 0.90f, shorelineOnly: true);
        private static readonly PropDef ShellsSet03 = new PropDef("39c41cb8-bf5a-4b7b-8268-09de48bcef92", "shells set 03", "Россыпь раковин", PropCategory.Debris, 0.24f, 0.17f, 0f, 1.05f, shorelineOnly: true);
        private static readonly PropDef ClamMedium = new PropDef("ecb4cd7d-f59f-4763-b930-64922a77ad82", "clam medium", "Речная раковина", PropCategory.Debris, 0.18f, 0.20f, 0f, 0.85f, shorelineOnly: true);
        private static readonly PropDef BlueShell02 = new PropDef("152ef8ef-5575-43e8-b1e6-fc02943c41d9", "blue shell 02", "Ракушка", PropCategory.Debris, 0.18f, 0.15f, 0f, 0.80f, shorelineOnly: true);
        private static readonly PropDef StarfishSmall = new PropDef("b74ae302-b7ea-4218-b13c-1729ddfa8862", "fish star deco 01", "Морская звезда", PropCategory.Debris, 0.16f, 0.11f, 0f, 0.55f, shorelineOnly: true);
        private static readonly PropDef SunkenAnchorSmall = new PropDef("d8ffef1f-8795-4dae-9368-dfee17965456", "Harbor Decor Ancor01", "Затонувший якорь", PropCategory.Debris, 0.41f, 0.33f, -0.02f, 0.08f, shorelineOnly: true);
        private static readonly PropDef SunkenClamChest = new PropDef("3f887c93-6887-4393-bfe9-0ecca64d5113", "Clam Chest", "Жемчужная раковина", PropCategory.Debris, 0.44f, 0.49f, -0.04f, 0.05f, shorelineOnly: true);

        // --- D2. Dedicated Marine / Sea Coastline Foreshore, Tidewrack & Surf Props ---
        private static readonly PropDef SeaStarfishDecor = new PropDef("5bb65bb9-a8c0-41da-8ca4-dcbd2292127e", "HarborDecor starfish 01", "Морские звёзды на песке", PropCategory.Debris, 0.42f, 0.14f, 0f, 1.25f, shorelineOnly: true);
        private static readonly PropDef Barnacles02 = new PropDef("a799ee0a-a40b-42e9-92ee-b7a5301a57d2", "Barnacles02", "Колония морских желудей", PropCategory.Debris, 0.54f, 0.69f, -0.02f, 0.90f, shorelineOnly: true);
        private static readonly PropDef BlueShell03 = new PropDef("a3ab8851-a361-499b-bbbf-501e420c9a0e", "blue shell 03", "Морская раковина", PropCategory.Debris, 0.30f, 0.23f, 0f, 1.05f, shorelineOnly: true);
        private static readonly PropDef SeaweedMedium = new PropDef("a79142d4-2ea0-420c-ab1c-0ee5a4b70d7d", "Seaweed v1 medium", "Морские водоросли (средние)", PropCategory.Grass, 0.30f, 1.64f, -0.02f, 0.85f, shorelineOnly: true);
        private static readonly PropDef SeaweedLarge = new PropDef("a3b8e798-b8f8-4d0a-a1b5-a63ba79dc73c", "Seaweed v1 large", "Морская ламинария", PropCategory.Grass, 0.36f, 2.00f, -0.02f, 0.75f, shorelineOnly: true);
        private static readonly PropDef CoastalDriftPlank = new PropDef("1c642424-5791-44d4-9fb0-93e20a88f8cc", "ship plank walk the", "Обломок корабельной доски", PropCategory.Debris, 0.62f, 0.23f, -0.01f, 0.65f, shorelineOnly: true);
        private static readonly PropDef CoastalShipAnchor = new PropDef("e71fdad9-8cd6-4ebe-a279-50f5c584e5d3", "anchor_ship_01", "Старый корабельный якорь", PropCategory.Debris, 0.52f, 1.35f, 0f, 0.14f, shorelineOnly: true);
        private static readonly PropDef CoastalBeachedBoatBow = new PropDef("86b03238-2ce1-4de1-8c32-2e66231347a6", "boat small v1 front", "Остов лодки на пляже", PropCategory.Debris, 0.85f, 1.44f, -0.04f, 0.05f, isLarge: true, shorelineOnly: true);

        // --- E. Engineered Road Cut-Slope Shoring, Embankment Guard & 3D Bridge Structural Props ---
        private static readonly PropDef RoadTimberSupport = new PropDef("5365825c-f0fb-412f-aba3-0c42982a59fc", "Palisade bridge 01 support", "Деревянная подпорка откоса", PropCategory.Debris, 0.46f, 0.97f, -0.01f, 1.35f);
        public static readonly PropDef RoadShoringPillar2m = new PropDef("e1328389-dd42-4dfd-8dfa-7080f1b6d37f", "support beam 2x2 pillar", "Опорный брус (2м)", PropCategory.Debris, 0.20f, 2.00f, 0f, 0.95f);
        private static readonly PropDef RoadShoringStake1m = new PropDef("b345d974-c166-4894-a4ed-f676d75896bb", "ship beam 1m", "Упорная свая откоса (1м)", PropCategory.Debris, 0.20f, 1.00f, 0f, 1.15f);
        private static readonly PropDef RoadCribBeam1x1 = new PropDef("888de99c-97d2-4363-9b77-6327d32dcc2c", "support beam 1x1", "Подпорное бревно", PropCategory.Debris, 0.38f, 0.25f, 0f, 1.10f);
        public static readonly PropDef RoadStoneBollard = new PropDef("235b8068-24c7-4848-9fed-18ebc604e2ed", "Stone fence 01", "Каменная тумба", PropCategory.Debris, 0.28f, 1.02f, 0f, 1.25f);
        public static readonly PropDef RoadRopeGuard = new PropDef("fd4a70b2-71e3-4919-9610-ef3cb8500f29", "Harbor Fence 02", "Канатное ограждение", PropCategory.Debris, 0.42f, 0.48f, 0f, 0.90f);

        // Verified 2m straight bridge railings & underwater-to-deck bridge piers (grounded Bot ~ 0.000)
        public static readonly PropDef BridgeWoodRailing2m = new PropDef("b86102fa-7c63-461b-a1e9-6529e3495eec", "Wooden Fence", "Деревянные перила моста (2м)", PropCategory.Debris, 0.24f, 0.68f, 0f, 1.0f);
        public static readonly PropDef BridgeHarborRailing2m = new PropDef("96ed61ff-c38a-41be-8aab-c2333a670aaf", "Harbor Fence 01", "Причальные перила моста (2м)", PropCategory.Debris, 0.24f, 1.01f, 0f, 1.0f);
        public static readonly PropDef BridgeStoneParapet2m = new PropDef("538f748b-19ba-496e-87df-10618a931874", "Moorgoth Railing Straight", "Каменный парапет моста (2м)", PropCategory.Debris, 0.30f, 0.99f, 0f, 1.0f);
        public static readonly PropDef BridgeStoneRopeFence2m = new PropDef("b45932bc-e98b-4a15-b4ad-882b062be804", "Stone fence 02", "Каменное ограждение моста (2м)", PropCategory.Debris, 0.30f, 0.99f, 0f, 1.0f);
        public static readonly PropDef BridgeWoodPile1m = new PropDef("30c7a9a8-433a-4d63-a6a5-8cd3e4dc60aa", "Harbor Leg 01", "Деревянная свая моста (1м)", PropCategory.Debris, 0.20f, 1.00f, 0f, 1.0f);
        public static readonly PropDef BridgeStonePier2m = new PropDef("3e3b2d05-baf8-4140-88f1-88b13c6e35b4", "castle pillar", "Каменный бык моста (2м)", PropCategory.Debris, 0.32f, 2.00f, 0f, 1.0f);
        public static readonly PropDef BridgeEntryTorch = new PropDef("b2186aee-55e9-4001-b454-264e2c55a8e0", "Harbor beach torch 01", "Факел у входа на мост", PropCategory.Debris, 0.22f, 1.53f, 0f, 0.45f);

        // --- F. Stackable Modular Conifer Parts for Custom Taiga Trees (Stump + 0..3 Middle Logs + 1..3 Nested Tops) ---
        public static readonly PropDef PineStackStump = new PropDef("e5a66bdc-37cc-4317-b4c6-a1b88c3392e9", "Stackable Pine Stump", "Основание таёжной сосны", PropCategory.Trees, 0.52f, 1.30f, -0.01f, 1.0f, isLarge: true);
        public static readonly PropDef PineStackMid01 = new PropDef("bb8472c0-6690-4879-9afc-147ee7741b43", "Stackable Pine Middle 01", "Ствол сосны 1", PropCategory.Trees, 0.31f, 1.30f, 0f, 1.0f, isLarge: true);
        public static readonly PropDef PineStackMid02 = new PropDef("11d81942-7c92-437a-841b-a6760d5e907e", "Stackable Pine Middle 02", "Ствол сосны 2 (с сучком)", PropCategory.Trees, 0.38f, 1.30f, 0f, 1.0f, isLarge: true);
        public static readonly PropDef PineStackMid03 = new PropDef("14cf49de-999e-41cb-a617-7b0b9c10b1a4", "Stackable Pine Middle 03", "Ствол сосны 3", PropCategory.Trees, 0.30f, 1.30f, 0f, 1.0f, isLarge: true);
        public static readonly PropDef PineStackMid04 = new PropDef("ee63836f-b03a-428b-8fb9-9848595124a4", "Stackable Pine Middle 04", "Ствол сосны 4 (с лапами)", PropCategory.Trees, 0.55f, 1.30f, 0f, 1.0f, isLarge: true);
        public static readonly PropDef PineStackMid05 = new PropDef("4b4ffc04-4534-4924-84d4-9f3b9e438d81", "Stackable Pine Middle 05", "Ствол сосны 5 (с ветвями)", PropCategory.Trees, 0.43f, 1.30f, 0f, 1.0f, isLarge: true);
        public static readonly PropDef PineStackTop = new PropDef("3f883945-6d03-4a4b-a1bb-511213c3b9da", "Stackable Pine Top", "Ярус кроны ели", PropCategory.Trees, 0.74f, 2.42f, 0f, 1.0f, isLarge: true);

        public static readonly PropDef[] PineStackBareTrunks = { PineStackMid01, PineStackMid02, PineStackMid03 };
        public static readonly PropDef[] PineStackUpperTrunks = { PineStackMid05, PineStackMid04, PineStackMid05, PineStackMid01, PineStackMid02 };

        private static readonly PropDef[] AllStackablePineParts =
        {
            PineStackStump, PineStackMid01, PineStackMid02, PineStackMid03, PineStackMid04, PineStackMid05, PineStackTop
        };

        // Dedicated Taiga conifer & dark undergrowth entries (weighted so >85% of Taiga tree spawns are tall conifers!)
        public static readonly PropDef ModularTaigaPine = new PropDef("3f883945-6d03-4a4b-a1bb-511213c3b9da", "Stackable Pine Top", "Модульная таёжная ель/сосна", PropCategory.Trees, 0.56f, 6.20f, 0f, 4.60f, isLarge: true, isModularTaigaPine: true);
        private static readonly PropDef TaigaPineSapling = new PropDef("3f883945-6d03-4a4b-a1bb-511213c3b9da", "Stackable Pine Top", "Молодая таёжная ёлка", PropCategory.Trees, 0.56f, 2.42f, 0f, 0.65f, isLarge: true);
        private static readonly PropDef TaigaDarkCypress = new PropDef("63b75cb6-2493-4364-8acb-9343304adaf6", "cypress_tree_01", "Узкая пихта", PropCategory.Trees, 0.38f, 3.91f, 0f, 0.42f, isLarge: true);
        private static readonly PropDef TaigaDeadSnag = new PropDef("afc09e2f-3673-4f91-b8b1-5b9df1537da6", "Dead Tree 02", "Тёмный сухостой", PropCategory.Trees, 0.48f, 2.51f, 0f, 0.07f, isLarge: true);
        private static readonly PropDef TaigaBushBoxwood = new PropDef("102b7dd6-26db-4584-96e9-bb2b3acffcac", "boxwood_wild_01", "Тёмный кустарник", PropCategory.Trees, 0.48f, 1.00f, 0f, 0.28f, isLarge: false);
        private static readonly PropDef TaigaBushWild = new PropDef("5953e149-ebe9-48af-8dbd-114775080a86", "bush_wild_01", "Таёжный куст", PropCategory.Trees, 0.58f, 1.16f, 0f, 0.24f, isLarge: false);
        private static readonly PropDef TaigaBushBerry = new PropDef("01ec8a0f-2971-4ddb-9612-98ce6c2d315e", "bush_berry_01", "Таёжный ягодник", PropCategory.Trees, 0.35f, 0.60f, 0f, 0.20f, isLarge: false);
        private static readonly PropDef TaigaBushDead = new PropDef("c3aa7f07-217c-4f99-81c6-6137637692c7", "Dead Bush 01", "Сухой валежник", PropCategory.Trees, 0.42f, 0.75f, 0f, 0.14f, isLarge: false);

        private static readonly PropDef[] AllBridgeStructuralProps =
        {
            BridgeWoodRailing2m, BridgeHarborRailing2m, BridgeStoneParapet2m, BridgeStoneRopeFence2m,
            BridgeWoodPile1m, RoadShoringPillar2m, BridgeStonePier2m, RoadStoneBollard, RoadRopeGuard, BridgeEntryTorch
        };

        private static readonly PropDef[] RoadCutModeratePool =
        {
            RoadTimberSupport, RoadShoringStake1m, RoadCribBeam1x1, RoadStoneBollard, RuinsRockpile, RubbleRocksPile
        };

        private static readonly PropDef[] RoadCutDeepPool =
        {
            RoadTimberSupport, RoadShoringPillar2m, RoadShoringStake1m, RoadCribBeam1x1, RoadStoneBollard, RuinsRockpile, Rubble
        };

        private static readonly PropDef[] RoadCutAridPool =
        {
            RoadStoneBollard, RuinsRockpile, DesertRockPile, RubbleRocksPile, RoadCribBeam1x1
        };

        private static readonly PropDef[] RoadEmbankmentPool =
        {
            RoadStoneBollard, RoadRopeGuard, RuinsRockpile, RoadShoringStake1m
        };

        private static readonly PropDef[] RoadEmbankmentStoneOnlyPool =
        {
            RoadStoneBollard, RuinsRockpile, LavaDebris
        };

        private const int PropCategoryCount = 5;
        private const int WaterBodyKindCount = 6;

        private static readonly PropDef[] EmptyProps = Array.Empty<PropDef>();
        private static readonly PropDef[] AllUniqueProps;
        private static readonly PropDef[,][] BiomePoolsArray = new PropDef[BiomeCatalog.BiomeCount, PropCategoryCount][];
        private static readonly PropDef[,][] RoadsideVergePoolsArray = new PropDef[BiomeCatalog.BiomeCount, PropCategoryCount][];
        private static readonly PropDef[][] WaterPoolsArray = new PropDef[PropCategoryCount][];
        private static readonly PropDef[,][] ShorelinePoolsArray = new PropDef[BiomeCatalog.BiomeCount, PropCategoryCount][];
        private static readonly PropDef[,][] WaterKindShorelinePoolsArray = new PropDef[WaterBodyKindCount, PropCategoryCount][];
        private static readonly PropDef[,][] UnderwaterBedPoolsArray = new PropDef[BiomeCatalog.BiomeCount, WaterBodyKindCount][];

        static PropCatalog()
        {

            // Grassland (Луга): open sunny meadow — flowers, ferns, bushes, rare solitary trees, small field stones
            RegisterBiome(BiomeId.Grassland,
                trees: new[] { BushMedium, BushReg01, BushWild01, BushBerry01, BushBoxwood01, TreeOakSolitary, TreeCherry01, TreeCherry05 },
                grass: new[] { Fern01, BrushRose01, PlumeriaFlower, MapleLeaves02, CherryPetals01, Fern02 },
                rocks: new[] { RockSmall, RockPebbles01, MossRock01, BoulderLarge },
                debris: new[] { Root02, DirtPile, Campfire, CampSupplies, Barrel, StackedCrates, Sacks, WagonWheel, RoadSign });

            // Forest (Лес): lush woodland — abundant oaks/pines/cypress/maples, mushrooms, pinecones, fallen leaves, logs & stumps
            RegisterBiome(BiomeId.Forest,
                trees: new[] { TreeOak01, TreePineGreen, TreeCypress01, TreeMapleAutumn, BushMedium, BushReg01, BushWild01, BushBerry01 },
                grass: new[] { ForestPinecones, MushroomPatch01, MushroomPatch02, MushroomPatch03, MapleLeaves01, MapleLeaves02, Fern01, Fern02 },
                rocks: new[] { MossRock01, RockSmall, RockPebbles01, BoulderLarge },
                debris: new[] { LogWithMoss, PineStump, PineChopped, TreeMushroomChopped, Root01, Root02, WoodPile, LogPile, DirtPile });

            // Taiga (Тайга): dense dark boreal conifer forest — towering custom modular stacked pines/spruces,
            // dark pinecones, ferns, brown forest mushrooms, mossy boulders & dark fallen conifer trunks (0 bright flowers/maple leaves/thorns/horsetail!)
            RegisterBiome(BiomeId.Taiga,
                trees: new[] { ModularTaigaPine, TaigaPineSapling, TaigaDarkCypress, TaigaDeadSnag, TaigaBushBoxwood, TaigaBushWild, TaigaBushBerry, TaigaBushDead },
                grass: new[] { ForestPinecones, Fern01, Fern02, MushroomPatch02, MushroomPatch03, VinesThornsH01 },
                rocks: new[] { MossRock01, RockPebbles01, RockSmall, BoulderLarge, RockMossyLarge, RockLarge02 },
                debris: new[] { PineChopped, PineStump, TreeMushroomChopped, Root01, Root02, Root03, WoodPile, LogPile, DirtPile, AnimalBone01 });

            // Jungle (Джунгли): untouched lush tropical biome
            RegisterBiome(BiomeId.Jungle,
                trees: new[] { TreeJungle01, TreeJungle02, TreeJungle03, TreeOak01, TreePalm01, TreePalm02, BushWild01, BushReg01, BushMedium, BushBerry01 },
                grass: new[] { Fern01, Fern02, JunglePlant01, JunglePlant02, JunglePhilodendron, PitcherPlant, PlumeriaFlower, VineFloor01, VineFloor02, MushroomPatch01, MushroomPatch02, MushroomPatch03 },
                rocks: new[] { MossRock01, RockSmall, RockMossyLarge },
                debris: new[] { LogWithMoss, TreeMushroomChopped, Root01, Root02, Root03, WoodPile, RuinStatue03, JunglePillar01 });

            // Desert (Пустыня): Wheat Bunch purged; palms, cacti, dry bushes, sandstone cliffs & bleached bones kept
            RegisterBiome(BiomeId.Desert,
                trees: new[] { CactusStanding01, CactusStanding02, BushDead01, BushDead02, TreeDead02, TreePalm01 },
                grass: new[] { CactusRoundSingle, CactusRoundGroup },
                rocks: new[] { DesertRockPile, DesertCliff03, DesertCliff02, DesertCliff05, Stalagmite02, StalagmiteFlowstone },
                debris: new[] { BonePile01, AnimalBone01, AnimalSkull, Skeleton01, DesertPottery, RubblePebbles, Campfire, CampSupplies, StackedCrates, Sacks, WagonWheel });

            // Snow (Зимний лес / Снег): untouched winter palette
            RegisterBiome(BiomeId.Snow,
                trees: new[] { TreePineSnow, TreeDead01Snow, BushDead01 },
                grass: new[] { ForestPinecones, Fern01 },
                rocks: new[] { BoulderLargeSnow, SnowMound01, SnowMound02, SnowMound03, IcicleBulk, IcicleColumn, Crystal01, Crystal02, Crystal03 },
                debris: new[] { PineChopped, PineStump, LogPile, AnimalBone01, Campfire, CampSupplies, RoadSign });

            // Swamp (Болото): de-cluttered authentic bog — swamp/dead trees, reeds, ferns, vines, forest mushrooms, mossy rocks, roots & mossy logs
            RegisterBiome(BiomeId.Swamp,
                trees: new[] { TreeSwampTop, TreeDead01, TreeDead02, TreeDead03, BushWild01, BushDead01, BushDead02 },
                grass: new[] { SwampReed01, SwampReed02, Fern01, Fern02, JunglePlant01, PitcherPlant, VineFloor01, VinesThornsH01, MushroomPatch01, MushroomPatch02, MushroomPatch03 },
                rocks: new[] { MossRock01, RockMossyLarge },
                debris: new[] { LogWithMoss, TreeMushroomChopped, Root01, Root02, Root03, WoodPile, DirtPile, BonePile01, AnimalSkull, Skeleton01 });

            // RockyHighlands (Скалы): Wheat Bunch & rock_large001 purged
            RegisterBiome(BiomeId.RockyHighlands,
                trees: new[] { TreePineGreen, TreeCypress01, TreeDead01, TreeDead02, TreeDead03, BushBoxwood01, BushDead01, BushDead02 },
                grass: new[] { ForestPinecones, Fern01 },
                rocks: new[] { RockSmall, RockPebbles01, BoulderLarge, RockLarge02, StalagmiteDark01, StalagmiteFormation, Stalagmite02, StalagmiteFlowstone, CoalHeap, Crystal01, Crystal05 },
                debris: new[] { PineChopped, PineStump, RuinsRockpile, Rubble, RubblePebbles, RubbleRocksPile, LogPile, DirtPile, AnimalBone01, AnimalSkull, Campfire, CampSupplies });

            // Volcanic (Вулкан): untouched
            RegisterBiome(BiomeId.Volcanic,
                trees: new[] { TreeHellCrisp, TreeDead01, TreeDead02, BushDead01, BushDead02, HellSpearV2 },
                grass: new[] { HellSpearV1, VinesThornsH01, ShroomBulbs01 },
                rocks: new[] { LavaChunkShort, LavaChunkTall, LavaPustules, LavaFlowPillar, HellSpikeV1, HellSpikeV2, StalagmiteDark01, CoalHeap, RockPebbles01 },
                debris: new[] { LavaDebris, RuinsRockpile, BonePile01, AnimalBone01, AnimalSkull, SkullPile, Skeleton01 });

            // AncientRuins (Руины): untouched
            RegisterBiome(BiomeId.AncientRuins,
                trees: new[] { TreeOak01, TreeCypress01, TreeMapleAutumn, TreeDead01, TreeDead02, TreeDead03, BushMedium, BushReg01, BushWild01, BushBoxwood01, BushHedge01 },
                grass: new[] { Fern01, Fern02, BrushRose01, MapleLeaves01, VineFloor01, VineFloor02, VinesThornsH01, MushroomPatch03 },
                rocks: new[] { RockSmall, BoulderLarge, MossRock01 },
                debris: new[] { RuinsRockpile, Rubble, RubblePebbles, RubbleRocksPile, Gravestone02, StoneMonument01, RuinStatue03, JunglePillar01, LogWithMoss, Root01, WoodPile, BonePile01, SkullPile, Skeleton01, Campfire, Barrel, BrokenBarrel, StackedCrates, Sacks, DesertPottery, WagonWheel, RoadSign });

            // Aberration (Искажение): giant mushroom caps purged; glowing small shrooms, crystals, aberration decor, dead/hell trees & pillars kept
            RegisterBiome(BiomeId.Aberration,
                trees: new[] { TreeDead01, TreeDead03, TreeHellCrisp, BushDead01, HellSpearV2 },
                grass: new[] { AberrationGrass, AberrationGrassSingle, ShroomBulbs01, ShroomFlaired01, ShroomHat01, Polips01, FungusBulb01, VinesThornsH01 },
                rocks: new[] { AberrationPillarV1, AberrationPillarV2, Crystal01, Crystal02, Crystal03, Crystal05, HellSpikeV1, HellSpikeV2, StalagmiteDark01, StalagmiteFormation },
                debris: new[] { AberrationDecor03, AberrationDecor01, AberrationMound, BonePile01, SkullPile });

            // Water surface floating props (strictly used ONLY on calm Lakes / Swamp-Natural water; NEVER on Rivers/Streams)
            var waterGrass = new[] { LilyPad01, LilyPad02, LilyPad03, LilyFlower };
            WaterPoolsArray[(int)PropCategory.Grass] = waterGrass;
            WaterPoolsArray[(int)PropCategory.AllBiome] = waterGrass;
            WaterPoolsArray[(int)PropCategory.Trees] = EmptyProps;
            WaterPoolsArray[(int)PropCategory.Rocks] = EmptyProps;
            WaterPoolsArray[(int)PropCategory.Debris] = EmptyProps;

            // WaterBodyKind-specific shoreline accents (Stream: pebbles/ferns/moss rocks; River: reeds/pebbles/rocks; Lake: reeds/moss rocks/ferns)
            WaterKindShorelinePoolsArray[(int)WaterBodyKind.Stream, (int)PropCategory.Grass] = new[] { Fern01, Fern02 };
            WaterKindShorelinePoolsArray[(int)WaterBodyKind.Stream, (int)PropCategory.Rocks] = new[] { RockPebbles01, RockSmall, MossRock01 };
            WaterKindShorelinePoolsArray[(int)WaterBodyKind.River, (int)PropCategory.Grass] = new[] { SwampReed01, SwampReed02, Fern01 };
            WaterKindShorelinePoolsArray[(int)WaterBodyKind.River, (int)PropCategory.Rocks] = new[] { RockPebbles01, RockSmall, MossRock01 };
            WaterKindShorelinePoolsArray[(int)WaterBodyKind.Lake, (int)PropCategory.Grass] = new[] { SwampReed01, SwampReed02, Fern01, Fern02 };
            WaterKindShorelinePoolsArray[(int)WaterBodyKind.Lake, (int)PropCategory.Rocks] = new[] { MossRock01, RockSmall, RockPebbles01 };

            // Sea Coastline beach pools: washed-up kelp/seaweed, tidepool reefs & sandy pebbles, shells, starfish, barnacles, driftwood & rare shipwrecks!
            // Strictly excludes woodland mushrooms, pinecones, maple leaves, mossy rocks, and mossy forest logs!
            WaterKindShorelinePoolsArray[(int)WaterBodyKind.Sea, (int)PropCategory.Grass] = new[] { SeaweedSmall, CoralSmall01, CoralSmall02 };
            WaterKindShorelinePoolsArray[(int)WaterBodyKind.Sea, (int)PropCategory.Rocks] = new[] { RockPebbles01, DesertRockPile, RockSmall, ReefRockBottom, ReefRockTop };
            WaterKindShorelinePoolsArray[(int)WaterBodyKind.Sea, (int)PropCategory.Debris] = new[]
            {
                ShellsSet03, SeaStarfishDecor, BlueShell02, BlueShell03, ClamMedium, StarfishSmall,
                Barnacles01, Barnacles02, Root02, WoodPile, CoastalDriftPlank,
                BrokenBarrel, SunkenAnchorSmall, CoastalShipAnchor, CoastalBeachedBoatBow
            };
            WaterKindShorelinePoolsArray[(int)WaterBodyKind.Sea, (int)PropCategory.Trees] = new[] { BushDead01, TreePalm01, TreePalm02 };

            // Shoreline pools per biome
            foreach (BiomeId biome in Enum.GetValues(typeof(BiomeId)))
            {
                PropDef[] shoreTrees = biome == BiomeId.Desert || biome == BiomeId.Jungle
                    ? new[] { TreePalm01, TreePalm02 }
                    : biome == BiomeId.Swamp
                        ? new[] { TreeSwampTop, TreeDead02 }
                        : biome == BiomeId.Snow
                            ? new[] { TreePineSnow, BushDead01 }
                            : biome == BiomeId.Taiga
                                ? new[] { ModularTaigaPine, TaigaPineSapling, TaigaBushBoxwood }
                                : biome == BiomeId.Forest
                                    ? new[] { TreeOak01, TreePineGreen, BushWild01 }
                                    : new[] { BushWild01, TreeSwampTop };

                PropDef[] shoreGrass = biome == BiomeId.Volcanic
                    ? new[] { HellSpearV1, VinesThornsH01 }
                    : biome == BiomeId.Aberration
                        ? new[] { ShroomHat01, Polips01, AberrationGrass }
                        : new[] { SwampReed01, SwampReed02, Fern01, Fern02, SeaweedSmall };

                PropDef[] shoreRocks = biome == BiomeId.Desert
                    ? new[] { DesertRockPile, RockPebbles01, ReefRockBottom }
                    : biome == BiomeId.Snow
                        ? new[] { SnowMound01, IcicleColumn, BoulderLargeSnow }
                        : biome == BiomeId.Volcanic
                            ? new[] { LavaChunkShort, CoalHeap, RockPebbles01 }
                            : new[] { MossRock01, RockSmall, RockPebbles01, ReefRockBottom };

                PropDef[] shoreDebris = biome == BiomeId.Desert
                    ? new[] { ShellsSet03, Barnacles01, DesertPottery, Barrel }
                    : biome == BiomeId.Swamp
                        ? new[] { LogWithMoss, Root01, Root02, WoodPile }
                        : biome == BiomeId.Taiga
                            ? new[] { PineChopped, PineStump, Root01, Root02, WoodPile }
                            : new[] { Barnacles01, ShellsSet03, LogWithMoss, Barrel, BrokenBarrel };

                RegisterShoreline(biome, shoreTrees, shoreGrass, shoreRocks, shoreDebris);
            }

            // Collect every unique PropDef for validation and enumeration
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unique = new List<PropDef>(128);
            void Collect(IEnumerable<PropDef> list)
            {
                if (list == null)
                    return;
                foreach (var p in list)
                    if (seen.Add(p.Guid))
                        unique.Add(p);
            }

            void Collect2D(PropDef[,][] table)
            {
                int d0 = table.GetLength(0);
                int d1 = table.GetLength(1);
                for (int i = 0; i < d0; i++)
                    for (int j = 0; j < d1; j++)
                        Collect(table[i, j]);
            }

            Collect2D(BiomePoolsArray);
            for (int i = 0; i < WaterPoolsArray.Length; i++) Collect(WaterPoolsArray[i]);
            Collect2D(ShorelinePoolsArray);
            Collect2D(WaterKindShorelinePoolsArray);

            // Curated underwater riverbed / lakebed / seabed pools (pebbles, weeds, seaweed, shells, sunken roots/logs, rare relics)
            BuildUnderwaterBedPools();
            Collect2D(UnderwaterBedPoolsArray);

            BuildRoadsideVergePools();
            Collect2D(RoadsideVergePoolsArray);

            Collect(AllBridgeStructuralProps);
            Collect(AllStackablePineParts);

            AllUniqueProps = unique.ToArray();
        }

        private static void BuildUnderwaterBedPools()
        {
            var riverTemperate = new[]
            {
                RockPebbles01, RockSmall, MossRock01, RubblePebbles,
                Fern01, SeaweedSmall,
                Root01, Root02, LogWithMoss, ClamMedium, ShellsSet03, BonePile01
            };

            var streamTemperate = new[]
            {
                RockPebbles01, RockSmall, MossRock01, Fern01, Root02, ClamMedium
            };

            var lakeTemperate = new[]
            {
                RockPebbles01, RockSmall, MossRock01, Fern01, SeaweedSmall,
                ShellsSet03, ClamMedium, BlueShell02, Barnacles01, LogWithMoss, Root01, Root03,
                BrokenBarrel, SunkenAnchorSmall, BonePile01
            };

            var seaCoastal = new[]
            {
                RockPebbles01, RockSmall, MossRock01, SeaweedSmall, SeaweedMedium, SeaweedLarge,
                CoralSmall01, CoralSmall02, ReefRockTop, ReefRockBottom,
                ShellsSet03, ClamMedium, BlueShell02, BlueShell03, StarfishSmall, SeaStarfishDecor, Barnacles01, Barnacles02,
                SunkenAnchorSmall, SunkenClamChest, BrokenBarrel, Skeleton01
            };

            var seaColdCoastal = new[]
            {
                RockPebbles01, RockSmall, SeaweedSmall, SeaweedMedium,
                ReefRockTop, ReefRockBottom,
                ShellsSet03, ClamMedium, BlueShell02, Barnacles01, Barnacles02,
                SunkenAnchorSmall, BrokenBarrel, PineChopped, BonePile01
            };

            var volcanicBed = new[]
            {
                RockPebbles01, CoalHeap, LavaDebris, RubblePebbles, BonePile01, SkullPile, Skeleton01
            };

            var snowBed = new[]
            {
                RockPebbles01, RockSmall, RubblePebbles, Crystal03, Root02, PineChopped, BonePile01
            };

            var taigaBed = new[]
            {
                RockPebbles01, RockSmall, MossRock01, RubblePebbles, Fern01,
                PineChopped, Root01, Root02, ClamMedium
            };

            var aberrationBed = new[]
            {
                RockPebbles01, Polips01, ShroomHat01, Crystal03, AberrationDecor03, BonePile01, SkullPile
            };

            var swampBed = new[]
            {
                Fern01, SeaweedSmall, MossRock01, RockPebbles01,
                Root01, Root02, Root03, LogWithMoss, BonePile01, AnimalSkull, Skeleton01
            };

            var ruinsBed = new[]
            {
                RockPebbles01, RubblePebbles, Rubble, RuinsRockpile, MossRock01,
                Fern01, SeaweedSmall, ShellsSet03, BrokenBarrel, SunkenAnchorSmall, Skeleton01
            };

            WaterBodyKind[] kinds = { WaterBodyKind.Stream, WaterBodyKind.River, WaterBodyKind.Lake, WaterBodyKind.Natural, WaterBodyKind.Sea };
            foreach (BiomeId biome in Enum.GetValues(typeof(BiomeId)))
            {
                for (int k = 0; k < kinds.Length; k++)
                {
                    WaterBodyKind wk = kinds[k];
                    PropDef[] pool;
                    bool isMarine = wk == WaterBodyKind.Sea || wk == WaterBodyKind.Natural;

                    switch (biome)
                    {
                        case BiomeId.Volcanic:
                            pool = volcanicBed;
                            break;
                        case BiomeId.Snow:
                            pool = isMarine ? seaColdCoastal : snowBed;
                            break;
                        case BiomeId.Taiga:
                            pool = wk == WaterBodyKind.Sea ? seaColdCoastal : taigaBed;
                            break;
                        case BiomeId.RockyHighlands:
                            pool = isMarine ? seaColdCoastal : (wk == WaterBodyKind.Stream ? streamTemperate : wk == WaterBodyKind.River ? riverTemperate : lakeTemperate);
                            break;
                        case BiomeId.Aberration:
                            pool = aberrationBed;
                            break;
                        case BiomeId.Swamp:
                            pool = wk == WaterBodyKind.Sea ? seaCoastal : swampBed;
                            break;
                        case BiomeId.AncientRuins:
                            pool = isMarine ? seaCoastal : ruinsBed;
                            break;
                        default:
                            pool = wk == WaterBodyKind.Stream ? streamTemperate
                                 : wk == WaterBodyKind.River ? riverTemperate
                                 : isMarine ? seaCoastal
                                 : lakeTemperate;
                            break;
                    }

                    UnderwaterBedPoolsArray[(int)biome, (int)wk] = pool;
                }
            }
        }

        private static void RegisterBiome(BiomeId biome, PropDef[] trees, PropDef[] grass, PropDef[] rocks, PropDef[] debris)
        {
            int bi = (int)biome;
            BiomePoolsArray[bi, (int)PropCategory.Trees] = trees;
            BiomePoolsArray[bi, (int)PropCategory.Grass] = grass;
            BiomePoolsArray[bi, (int)PropCategory.Rocks] = rocks;
            BiomePoolsArray[bi, (int)PropCategory.Debris] = debris;

            var all = new List<PropDef>(trees.Length + grass.Length + rocks.Length + debris.Length);
            all.AddRange(trees);
            all.AddRange(grass);
            all.AddRange(rocks);
            all.AddRange(debris);
            BiomePoolsArray[bi, (int)PropCategory.AllBiome] = all.ToArray();
        }

        private static void RegisterShoreline(BiomeId biome, PropDef[] trees, PropDef[] grass, PropDef[] rocks, PropDef[] debris)
        {
            int bi = (int)biome;
            ShorelinePoolsArray[bi, (int)PropCategory.Trees] = trees;
            ShorelinePoolsArray[bi, (int)PropCategory.Grass] = grass;
            ShorelinePoolsArray[bi, (int)PropCategory.Rocks] = rocks;
            ShorelinePoolsArray[bi, (int)PropCategory.Debris] = debris;

            var all = new List<PropDef>(trees.Length + grass.Length + rocks.Length + debris.Length);
            all.AddRange(trees);
            all.AddRange(grass);
            all.AddRange(rocks);
            all.AddRange(debris);
            ShorelinePoolsArray[bi, (int)PropCategory.AllBiome] = all.ToArray();
        }

        public static IReadOnlyList<PropDef> GetAllUniquePropDefs() => AllUniqueProps;

        public static IReadOnlyList<PropDef> GetPropsForBiome(BiomeId biome, PropCategory category)
        {
            int bi = (int)biome;
            int ci = (int)category;
            if ((uint)bi < BiomeCatalog.BiomeCount && (uint)ci < PropCategoryCount)
                return BiomePoolsArray[bi, ci] ?? EmptyProps;
            return EmptyProps;
        }

        public static IReadOnlyList<PropDef> GetWaterProps(PropCategory category = PropCategory.AllBiome)
        {
            int ci = (int)category;
            if ((uint)ci < PropCategoryCount)
                return WaterPoolsArray[ci] ?? EmptyProps;
            return EmptyProps;
        }

        public static IReadOnlyList<PropDef> GetShorelineProps(BiomeId biome, PropCategory category = PropCategory.AllBiome)
        {
            int bi = (int)biome;
            int ci = (int)category;
            if ((uint)bi < BiomeCatalog.BiomeCount && (uint)ci < PropCategoryCount)
                return ShorelinePoolsArray[bi, ci] ?? EmptyProps;
            return EmptyProps;
        }

        public static IReadOnlyList<PropDef> GetShorelinePropsForWaterKind(
            BiomeId biome,
            WaterBodyKind waterKind,
            PropCategory category)
        {
            // Keep Volcanic & Aberration thematic even along streams/rivers/lakes
            if (biome != BiomeId.Volcanic && biome != BiomeId.Aberration)
            {
                // Cold / northern / rocky coasts should NOT spawn tropical palm trees or tropical coral
                bool suppressTropicalMarine =
                    waterKind == WaterBodyKind.Sea &&
                    (category == PropCategory.Trees || category == PropCategory.Grass) &&
                    (biome == BiomeId.Snow || biome == BiomeId.Taiga || biome == BiomeId.RockyHighlands);

                if (!suppressTropicalMarine)
                {
                    int wi = (int)waterKind;
                    int ci = (int)category;
                    if ((uint)wi < WaterBodyKindCount && (uint)ci < PropCategoryCount)
                    {
                        var specific = WaterKindShorelinePoolsArray[wi, ci];
                        if (specific != null)
                            return specific;
                    }
                }
            }
            return GetShorelineProps(biome, category);
        }

        public static IReadOnlyList<PropDef> GetUnderwaterBedProps(BiomeId biome, WaterBodyKind waterKind)
        {
            WaterBodyKind effectiveKind = waterKind == WaterBodyKind.None ? WaterBodyKind.River : waterKind;
            int bi = (int)biome;
            int wi = (int)effectiveKind;
            if ((uint)bi < BiomeCatalog.BiomeCount && (uint)wi < WaterBodyKindCount)
                return UnderwaterBedPoolsArray[bi, wi] ?? EmptyProps;
            return EmptyProps;
        }

        private static void BuildRoadsideVergePools()
        {
            // Curated low roadside verge pools: small pebbles, wildflowers, ferns, low shrubs & subtle roots
            // for a soft organic transition alongside roads (no bald strips, no giant trunks overhanging pavement).
            foreach (BiomeId biome in Enum.GetValues(typeof(BiomeId)))
            {
                PropDef[] vergeBushes;
                PropDef[] vergeFlora;
                PropDef[] vergePebbles;
                PropDef[] vergeDebris;

                switch (biome)
                {
                    case BiomeId.Desert:
                        vergeBushes = new[] { BushDead01, CactusStanding01 };
                        vergeFlora = new[] { CactusRoundSingle, CactusRoundGroup };
                        vergePebbles = new[] { DesertRockPile, RockPebbles01, RockSmall };
                        vergeDebris = new[] { RubblePebbles, Root02 };
                        break;

                    case BiomeId.Snow:
                        vergeBushes = new[] { BushDead01 };
                        vergeFlora = new[] { Fern01, ForestPinecones };
                        vergePebbles = new[] { SnowMound01, RockSmall, RockPebbles01, Crystal03 };
                        vergeDebris = new[] { Root02, RubblePebbles };
                        break;

                    case BiomeId.RockyHighlands:
                        vergeBushes = new[] { BushDead01, BushBoxwood01 };
                        vergeFlora = new[] { Fern01, BrushRose01, ForestPinecones };
                        vergePebbles = new[] { RockPebbles01, RockSmall, MossRock01 };
                        vergeDebris = new[] { RubblePebbles, Root02 };
                        break;

                    case BiomeId.Volcanic:
                        vergeBushes = new[] { BushDead01 };
                        vergeFlora = new[] { HellSpearV1, ShroomBulbs01, VinesThornsH01 };
                        vergePebbles = new[] { RockPebbles01, CoalHeap };
                        vergeDebris = new[] { LavaDebris, RubblePebbles };
                        break;

                    case BiomeId.Aberration:
                        vergeBushes = new[] { BushDead01 };
                        vergeFlora = new[] { AberrationGrass, AberrationGrassSingle, ShroomHat01, Polips01 };
                        vergePebbles = new[] { RockPebbles01, Crystal03 };
                        vergeDebris = new[] { AberrationDecor03 };
                        break;

                    case BiomeId.Swamp:
                        vergeBushes = new[] { BushWild01, BushDead01 };
                        vergeFlora = new[] { Fern01, Fern02, MushroomPatch01, VineFloor01 };
                        vergePebbles = new[] { MossRock01, RockPebbles01, RockSmall };
                        vergeDebris = new[] { Root02, Root01 };
                        break;

                    case BiomeId.Jungle:
                        vergeBushes = new[] { BushBerry01, BushReg01, BushMedium, BushWild01 };
                        vergeFlora = new[] { PlumeriaFlower, Fern01, Fern02, JunglePlant01, JunglePhilodendron, VineFloor01 };
                        vergePebbles = new[] { RockPebbles01, RockSmall, MossRock01 };
                        vergeDebris = new[] { Root02, Root01 };
                        break;

                    case BiomeId.Forest:
                        vergeBushes = new[] { BushBerry01, BushReg01, BushMedium, BushBoxwood01 };
                        vergeFlora = new[] { PlumeriaFlower, BrushRose01, Fern01, Fern02, MushroomPatch01, MushroomPatch02, ForestPinecones };
                        vergePebbles = new[] { RockPebbles01, RockSmall, MossRock01 };
                        vergeDebris = new[] { Root02, RubblePebbles };
                        break;

                    case BiomeId.Taiga:
                        vergeBushes = new[] { TaigaBushBoxwood, TaigaBushWild, TaigaBushBerry, TaigaBushDead };
                        vergeFlora = new[] { ForestPinecones, Fern01, Fern02, MushroomPatch02, MushroomPatch03 };
                        vergePebbles = new[] { RockPebbles01, MossRock01, RockSmall };
                        vergeDebris = new[] { Root02, RubblePebbles, PineChopped };
                        break;

                    case BiomeId.AncientRuins:
                        vergeBushes = new[] { BushBoxwood01, BushBerry01, BushReg01 };
                        vergeFlora = new[] { BrushRose01, PlumeriaFlower, Fern01, VineFloor01, MushroomPatch03 };
                        vergePebbles = new[] { RockPebbles01, RockSmall, MossRock01 };
                        vergeDebris = new[] { RubblePebbles, Root02 };
                        break;

                    case BiomeId.Grassland:
                    default:
                        vergeBushes = new[] { BushBerry01, BushReg01, BushBoxwood01, BushMedium };
                        vergeFlora = new[] { PlumeriaFlower, BrushRose01, CherryPetals01, Fern01, Fern02 };
                        vergePebbles = new[] { RockPebbles01, RockSmall, MossRock01 };
                        vergeDebris = new[] { Root02, RubblePebbles };
                        break;
                }

                int bi = (int)biome;
                RoadsideVergePoolsArray[bi, (int)PropCategory.Trees] = vergeBushes;
                RoadsideVergePoolsArray[bi, (int)PropCategory.Grass] = vergeFlora;
                RoadsideVergePoolsArray[bi, (int)PropCategory.Rocks] = vergePebbles;
                RoadsideVergePoolsArray[bi, (int)PropCategory.Debris] = vergeDebris;

                var all = new List<PropDef>(vergeBushes.Length + vergeFlora.Length + vergePebbles.Length + vergeDebris.Length);
                all.AddRange(vergeBushes);
                all.AddRange(vergeFlora);
                all.AddRange(vergePebbles);
                all.AddRange(vergeDebris);
                RoadsideVergePoolsArray[bi, (int)PropCategory.AllBiome] = all.ToArray();
            }
        }

        private static readonly PropDef[] SeaSandSurfGrass = { SeaweedSmall, CoralSmall01, CoralSmall02 };
        private static readonly PropDef[] ColdSeaSandSurfGrass = { SeaweedSmall };
        private static readonly PropDef[] SeaSandRocksSurf = { RockPebbles01, DesertRockPile, RockSmall, ReefRockBottom, ReefRockTop };
        private static readonly PropDef[] SeaSandRocksDry = { RockPebbles01, DesertRockPile, RockSmall };
        private static readonly PropDef[] SeaSandDebrisSurf =
        {
            ShellsSet03, SeaStarfishDecor, BlueShell02, BlueShell03, ClamMedium, StarfishSmall,
            Barnacles01, Barnacles02, Root02, WoodPile, CoastalDriftPlank,
            BrokenBarrel, SunkenAnchorSmall, CoastalShipAnchor, CoastalBeachedBoatBow
        };
        private static readonly PropDef[] SeaSandDebrisDry =
        {
            ShellsSet03, SeaStarfishDecor, BlueShell02, BlueShell03, StarfishSmall,
            Root02, WoodPile, CoastalDriftPlank, CoastalShipAnchor, CoastalBeachedBoatBow
        };
        private static readonly PropDef[] FreshSandEdgeGrass = { SwampReed01, SwampReed02, Fern01 };
        private static readonly PropDef[] FreshSandDebris = { ClamMedium, ShellsSet03, Root02, WoodPile };
        private static readonly PropDef[] TropicalBeachTrees = { TreePalm01, TreePalm02, BushDead01 };
        private static readonly PropDef[] TemperateBeachScrub = { BushDead01 };

        /// <summary>
        /// Strict surface-matched prop pool for sandy beach / sandbar 2x2 tiles (ShoreSandSoft & ShoreSandDamp).
        /// Guarantees 0% woodland mushrooms, pinecones, maple leaves, rose bushes, or mossy forest logs on sand!
        /// </summary>
        public static IReadOnlyList<PropDef> GetSandyBeachProps(
            WaterBodyKind waterKind,
            BiomeId biome,
            float shoreDistance,
            PropCategory category)
        {
            bool isMarine = waterKind == WaterBodyKind.Sea;
            bool isTropical = biome == BiomeId.Jungle || biome == BiomeId.Desert;
            bool isColdCoast = biome == BiomeId.Snow || biome == BiomeId.Taiga || biome == BiomeId.RockyHighlands;

            switch (category)
            {
                case PropCategory.Trees:
                    if (shoreDistance < 2.0f)
                        return EmptyProps;
                    return isTropical ? TropicalBeachTrees : TemperateBeachScrub;

                case PropCategory.Grass:
                    if (isMarine)
                        return shoreDistance <= 3.2f ? (isColdCoast ? ColdSeaSandSurfGrass : SeaSandSurfGrass) : EmptyProps;
                    return shoreDistance <= 1.85f ? FreshSandEdgeGrass : EmptyProps;

                case PropCategory.Rocks:
                    if (isMarine && shoreDistance <= 2.6f)
                        return SeaSandRocksSurf;
                    return SeaSandRocksDry;

                case PropCategory.Debris:
                    if (isMarine)
                        return shoreDistance <= 3.0f ? SeaSandDebrisSurf : SeaSandDebrisDry;
                    return FreshSandDebris;

                default:
                    return isMarine ? SeaSandDebrisSurf : FreshSandDebris;
            }
        }

        public static IReadOnlyList<PropDef> GetRoadsideVergeProps(BiomeId biome, PropCategory category)
        {
            int bi = (int)biome;
            int ci = (int)category;
            if ((uint)bi < BiomeCatalog.BiomeCount && (uint)ci < PropCategoryCount)
                return RoadsideVergePoolsArray[bi, ci] ?? EmptyProps;
            return EmptyProps;
        }

        public static IReadOnlyList<PropDef> GetRoadCutRetainingProps(BiomeId biome, bool deepCut)
        {
            if (biome == BiomeId.Volcanic || biome == BiomeId.Aberration)
                return RoadEmbankmentStoneOnlyPool;
            if (biome == BiomeId.Desert)
                return RoadCutAridPool;
            return deepCut ? RoadCutDeepPool : RoadCutModeratePool;
        }

        public static IReadOnlyList<PropDef> GetRoadEmbankmentGuardProps(BiomeId biome)
        {
            if (biome == BiomeId.Volcanic || biome == BiomeId.Aberration)
                return RoadEmbankmentStoneOnlyPool;
            return RoadEmbankmentPool;
        }

        public static string GetCategoryNameRu(PropCategory category)
        {
            switch (category)
            {
                case PropCategory.AllBiome: return Loc.Tr("All Biome Details", "Весь декор биома");
                case PropCategory.Trees: return Loc.Tr("Trees & Bushes", "Деревья и кусты");
                case PropCategory.Grass: return Loc.Tr("Grass & Flora", "Трава и флора");
                case PropCategory.Rocks: return Loc.Tr("Rocks & Boulders", "Камни и валуны");
                case PropCategory.Debris: return Loc.Tr("Logs & Debris", "Коряги и мусор");
                default: return category.ToString();
            }
        }

        public static string GetCategoryShortNameRu(PropCategory category)
        {
            switch (category)
            {
                case PropCategory.AllBiome: return Loc.Tr("Auto", "Авто");
                case PropCategory.Trees: return Loc.Tr("Trees", "Деревья");
                case PropCategory.Grass: return Loc.Tr("Flora", "Флора");
                case PropCategory.Rocks: return Loc.Tr("Rocks", "Камни");
                case PropCategory.Debris: return Loc.Tr("Debris", "Декор");
                default: return category.ToString();
            }
        }

        public static RgbColor GetCategoryPreviewColor(PropCategory category)
        {
            switch (category)
            {
                case PropCategory.Trees: return new RgbColor(26, 98, 42);
                case PropCategory.Grass: return new RgbColor(112, 192, 82);
                case PropCategory.Rocks: return new RgbColor(124, 130, 142);
                case PropCategory.Debris: return new RgbColor(156, 108, 62);
                case PropCategory.AllBiome:
                default: return new RgbColor(74, 152, 88);
            }
        }
    }
}
