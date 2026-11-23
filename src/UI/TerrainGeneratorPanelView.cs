using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BepInEx.Logging;
using TMPro;
using TSTerrainGenerator.Core;
using TSTerrainGenerator.TaleSpire;
using UnityEngine;
using UnityEngine.UI;

namespace TSTerrainGenerator.UI
{
    public sealed class TerrainGeneratorPanelView : MonoBehaviour
    {
        private enum SettingsTab
        {
            ReliefAndNoise = 0,
            BiomesAndBlending = 1
        }

        private TerrainGenSettings _settings;
        private ManualLogSource _logger;
        private Action _onCloseRequested;
        private Action _onSaveSettings;

        private TerrainGenerationResult _currentResult;
        private PreviewRenderMode _previewMode = PreviewRenderMode.BiomeAndRelief;
        private SettingsTab _activeTab = SettingsTab.ReliefAndNoise;
        private bool _suppressCallbacks;

        // Preview Texture & UI
        private Texture2D _previewTexture;
        private RawImage _previewRawImage;
        private StyledButton _prevModeReliefBtn;
        private StyledButton _prevModeHeightBtn;
        private StyledButton _prevModeBiomeBtn;
        private TextMeshProUGUI _statsSummaryLabel;
        private TextMeshProUGUI _biomeBreakdownLabel;
        private TextMeshProUGUI _statusBannerLabel;

        // Placement controls
        private StyledButton _placeAtCameraBtn;
        private StyledButton _placeAtCustomBtn;
        private GameObject _customCoordsRow;
        private TMP_InputField _coordXInput;
        private TMP_InputField _coordYInput;
        private TMP_InputField _coordZInput;
        private StyledButton _clearBeforePlaceToggleBtn;

        // Tab buttons & containers
        private StyledButton _tabReliefBtn;
        private StyledButton _tabBiomesBtn;
        private GameObject _tabReliefContainer;
        private GameObject _tabBiomesContainer;

        // Tab 1: Relief & Perlin Noise controls
        private TMP_InputField _seedInput;
        private readonly Dictionary<int, StyledButton> _sizePresetButtons = new Dictionary<int, StyledButton>();
        private LabeledSliderControl _widthSlider;
        private LabeledSliderControl _depthSlider;
        private readonly Dictionary<ReliefProfile, StyledButton> _profileButtons = new Dictionary<ReliefProfile, StyledButton>();
        private LabeledSliderControl _maxElevationSlider;
        private LabeledSliderControl _noiseScaleSlider;
        private LabeledSliderControl _octavesSlider;
        private LabeledSliderControl _persistenceSlider;
        private LabeledSliderControl _lacunaritySlider;
        private LabeledSliderControl _warpSlider;
        private LabeledSliderControl _curvePowerSlider;
        private LabeledSliderControl _terraceSlider;
        private StyledButton _fillGapsToggleBtn;
        private LabeledSliderControl _maxStackCapSlider;
        private StyledButton _waterToggleBtn;
        private LabeledSliderControl _waterLevelSlider;
        private StyledButton _randomRotToggleBtn;

        // Tab 2: Biomes & Blending controls
        private readonly Dictionary<BiomeBlendMode, StyledButton> _blendModeButtons = new Dictionary<BiomeBlendMode, StyledButton>();
        private readonly Dictionary<BiomeId, StyledButton> _primaryBiomeButtons = new Dictionary<BiomeId, StyledButton>();
        private TextMeshProUGUI _primaryBiomeDescLabel;
        private GameObject _secondaryBiomeCard;
        private readonly Dictionary<BiomeId, StyledButton> _secondaryBiomeButtons = new Dictionary<BiomeId, StyledButton>();
        private TextMeshProUGUI _secondaryBiomeDescLabel;
        private GameObject _multiBiomeCard;
        private readonly Dictionary<BiomeId, StyledButton> _multiBiomeToggleButtons = new Dictionary<BiomeId, StyledButton>();
        private GameObject _blendSlidersCard;
        private LabeledSliderControl _biomeBalanceSlider;
        private LabeledSliderControl _biomeScaleSlider;
        private LabeledSliderControl _biomeSharpnessSlider;
        private GameObject _gradientAngleBlock;
        private LabeledSliderControl _gradientAngleSlider;

        public void Initialize(
            TerrainGenSettings settings,
            ManualLogSource logger,
            Action onCloseRequested,
            Action onSaveSettings)
        {
            _settings = settings ?? new TerrainGenSettings();
            _settings.ClampAndValidate();
            _logger = logger;
            _onCloseRequested = onCloseRequested;
            _onSaveSettings = onSaveSettings;

            BuildUi();
            SyncControlsFromSettings();
            RebuildTerrainAndPreview();
        }

        public void OnWindowOpened()
        {
            SyncControlsFromSettings();
            if (_currentResult == null)
                RebuildTerrainAndPreview();
            UpdateBoardStatusIfIdle();
        }

        private void OnDestroy()
        {
            if (_previewTexture != null)
            {
                Destroy(_previewTexture);
                _previewTexture = null;
            }
        }

        private void BuildUi()
        {
            var rootRt = GetComponent<RectTransform>();
            UiFactory.AddBackground(gameObject, UiTheme.WindowBg, true);
            UiFactory.AddBorder(gameObject, UiTheme.BorderGold, 1.5f);
            UiFactory.AddVerticalLayout(gameObject, 0f, new RectOffset(0, 0, 0, 0), TextAnchor.UpperLeft, true, true);

            BuildTitleBar(rootRt);
            UiFactory.CreateDivider(rootRt, 1f);

            var bodyRt = UiFactory.CreateRect("Body", rootRt);
            UiFactory.SetLayout(bodyRt.gameObject, flexibleWidth: 1f, flexibleHeight: 1f);
            UiFactory.AddHorizontalLayout(bodyRt.gameObject, 8f, new RectOffset(8, 8, 8, 8), TextAnchor.UpperLeft, false, true);

            BuildLeftPreviewAndActionColumn(bodyRt);
            BuildRightSettingsColumn(bodyRt);

            BuildResizeCorner(rootRt);
        }

        private void BuildTitleBar(RectTransform parent)
        {
            var barRt = UiFactory.CreateRect("TitleBar", parent);
            UiFactory.AddBackground(barRt.gameObject, UiTheme.TitleBarBg, true);
            UiFactory.FixHeight(barRt.gameObject, 38f);
            UiFactory.AddHorizontalLayout(barRt.gameObject, 8f, new RectOffset(12, 8, 4, 4), TextAnchor.MiddleLeft, false, true);

            var drag = barRt.gameObject.AddComponent<WindowDragHandle>();
            drag.TargetWindow = GetComponent<RectTransform>();

            var badge = UiFactory.CreateRect("Badge", barRt);
            UiFactory.AddBackground(badge.gameObject, UiTheme.GoldBg, false);
            UiFactory.AddBorder(badge.gameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixSize(badge.gameObject, 46f, 24f);
            var badgeLbl = UiFactory.CreateLabel(badge, "2×2", 12f, UiTheme.Gold, true, TextAlignmentOptions.Center, false);
            UiFactory.Stretch(badgeLbl.rectTransform);

            var titleLbl = UiFactory.CreateLabel(
                barRt,
                "ПРОЦЕДУРНЫЙ ГЕНЕРАТОР ЛАНДШАФТА (ШУМ ПЕРЛИНА)",
                14f,
                UiTheme.TextPrimary,
                true,
                TextAlignmentOptions.MidlineLeft,
                false,
                "WindowTitle");
            UiFactory.SetLayout(titleLbl.gameObject, flexibleWidth: 1f);

            var seedQuickBtn = UiFactory.CreateButton(
                barRt,
                "🎲 Новый Seed",
                UiTheme.BtnDefault,
                UiTheme.Gold,
                12f,
                RollRandomSeed,
                true,
                TextAlignmentOptions.Center,
                "QuickRandomSeedBtn");
            UiFactory.FixSize(seedQuickBtn.GameObject, 118f, 28f);

            var closeBtn = UiFactory.CreateButton(
                barRt,
                "✕",
                UiTheme.BtnDanger,
                UiTheme.TextPrimary,
                14f,
                () => _onCloseRequested?.Invoke(),
                true,
                TextAlignmentOptions.Center,
                "CloseButton");
            UiFactory.FixSize(closeBtn.GameObject, 30f, 28f);
        }

        private void BuildLeftPreviewAndActionColumn(RectTransform bodyRt)
        {
            var leftRt = UiFactory.CreateRect("LeftColumn", bodyRt);
            UiFactory.AddBackground(leftRt.gameObject, UiTheme.SidebarBg, false);
            UiFactory.AddBorder(leftRt.gameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.SetLayout(leftRt.gameObject, minWidth: 344f, preferredWidth: 344f, flexibleWidth: 0f, flexibleHeight: 1f);
            UiFactory.AddVerticalLayout(leftRt.gameObject, 6f, new RectOffset(8, 8, 8, 8), TextAnchor.UpperLeft, true, false);

            // 1. Preview Header & Mode Switcher
            var prevHeaderRow = UiFactory.CreateRect("PreviewHeader", leftRt);
            UiFactory.AddHorizontalLayout(prevHeaderRow.gameObject, 4f, null, TextAnchor.MiddleLeft, true, true);
            UiFactory.FixHeight(prevHeaderRow.gameObject, 24f);

            _prevModeReliefBtn = UiFactory.CreateButton(
                prevHeaderRow,
                "Рельеф + Биомы",
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                11f,
                () => SetPreviewMode(PreviewRenderMode.BiomeAndRelief),
                true);
            UiFactory.SetLayout(_prevModeReliefBtn.GameObject, flexibleWidth: 1.25f, minHeight: 24f);

            _prevModeHeightBtn = UiFactory.CreateButton(
                prevHeaderRow,
                "Высоты",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                11f,
                () => SetPreviewMode(PreviewRenderMode.Heightmap),
                false);
            UiFactory.SetLayout(_prevModeHeightBtn.GameObject, flexibleWidth: 0.85f, minHeight: 24f);

            _prevModeBiomeBtn = UiFactory.CreateButton(
                prevHeaderRow,
                "Биомы",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                11f,
                () => SetPreviewMode(PreviewRenderMode.BiomeMask),
                false);
            UiFactory.SetLayout(_prevModeBiomeBtn.GameObject, flexibleWidth: 0.85f, minHeight: 24f);

            // 2. 2D Map Preview Frame
            var previewFrame = UiFactory.CreateRect("PreviewFrame", leftRt);
            UiFactory.AddBackground(previewFrame.gameObject, new Color(0.04f, 0.05f, 0.07f, 1f), false);
            UiFactory.AddBorder(previewFrame.gameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixHeight(previewFrame.gameObject, 212f);

            var rawGo = UiFactory.CreateRect("PreviewRawImage", previewFrame);
            UiFactory.Stretch(rawGo, 4f, 4f, 4f, 4f);
            _previewRawImage = rawGo.gameObject.AddComponent<RawImage>();
            _previewRawImage.raycastTarget = false;

            // 3. Stats & Biome Breakdown Card
            var statsCard = UiFactory.CreateCard(leftRt, UiTheme.CardBg, 3f, new RectOffset(8, 8, 6, 6), "StatsCard");
            _statsSummaryLabel = UiFactory.CreateLabel(
                statsCard,
                "Сетка: 24×24 (2x2) = 48×48 ед.",
                11.5f,
                UiTheme.TextPrimary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "StatsSummary");
            UiFactory.FixHeight(_statsSummaryLabel.gameObject, 34f);

            _biomeBreakdownLabel = UiFactory.CreateLabel(
                statsCard,
                "Биомы: Луга 100%",
                11f,
                UiTheme.Gold,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "BiomeBreakdown");
            UiFactory.FixHeight(_biomeBreakdownLabel.gameObject, 32f);

            // 4. Placement Origin Card
            var originCard = UiFactory.CreateCard(leftRt, UiTheme.CardBgAlt, 4f, new RectOffset(8, 8, 6, 6), "OriginCard");
            var originModeRow = UiFactory.CreateRect("OriginModeRow", originCard);
            UiFactory.AddHorizontalLayout(originModeRow.gameObject, 4f, null, TextAnchor.MiddleLeft, true, true);
            UiFactory.FixHeight(originModeRow.gameObject, 24f);

            _placeAtCameraBtn = UiFactory.CreateButton(
                originModeRow,
                "🎯 По центру камеры",
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                11f,
                () =>
                {
                    _settings.PlaceAtCameraCenter = true;
                    SyncPlacementControls();
                },
                true);
            UiFactory.SetLayout(_placeAtCameraBtn.GameObject, flexibleWidth: 1f, minHeight: 24f);

            _placeAtCustomBtn = UiFactory.CreateButton(
                originModeRow,
                "📐 Координаты X/Y/Z",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                11f,
                () =>
                {
                    _settings.PlaceAtCameraCenter = false;
                    SyncPlacementControls();
                },
                false);
            UiFactory.SetLayout(_placeAtCustomBtn.GameObject, flexibleWidth: 1f, minHeight: 24f);

            var coordsRowRt = UiFactory.CreateRect("CustomCoordsRow", originCard);
            _customCoordsRow = coordsRowRt.gameObject;
            UiFactory.AddHorizontalLayout(_customCoordsRow, 4f, null, TextAnchor.MiddleLeft, false, true);
            UiFactory.FixHeight(_customCoordsRow, 24f);

            _coordXInput = CreateCoordInput(coordsRowRt, "X", v => _settings.CustomOriginX = v);
            _coordYInput = CreateCoordInput(coordsRowRt, "Y", v => _settings.CustomOriginY = v);
            _coordZInput = CreateCoordInput(coordsRowRt, "Z", v => _settings.CustomOriginZ = v);

            var snapCamBtn = UiFactory.CreateButton(
                coordsRowRt,
                "📍 Камера",
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                10.5f,
                CaptureCameraCoordsIntoCustom,
                false);
            UiFactory.FixSize(snapCamBtn.GameObject, 66f, 24f);

            _clearBeforePlaceToggleBtn = UiFactory.CreateButton(
                originCard,
                "[ ] Очищать область перед генерацией",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                11f,
                () =>
                {
                    _settings.ClearTargetAreaBeforePlace = !_settings.ClearTargetAreaBeforePlace;
                    SyncPlacementControls();
                },
                false,
                TextAlignmentOptions.MidlineLeft);
            UiFactory.FixHeight(_clearBeforePlaceToggleBtn.GameObject, 24f);

            // 5. Action Buttons
            var generateOnBoardBtn = UiFactory.CreateButton(
                leftRt,
                "⚡ СГЕНЕРИРОВАТЬ НА СТОЛ (2×2)",
                UiTheme.BtnPrimaryGreen,
                UiTheme.TextPrimary,
                13f,
                HandleGenerateOnBoardClicked,
                true);
            UiFactory.AddBorder(generateOnBoardBtn.GameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixHeight(generateOnBoardBtn.GameObject, 36f);

            var secondaryActionsRow = UiFactory.CreateRect("SecondaryActionsRow", leftRt);
            UiFactory.AddHorizontalLayout(secondaryActionsRow.gameObject, 5f, null, TextAnchor.MiddleLeft, true, true);
            UiFactory.FixHeight(secondaryActionsRow.gameObject, 28f);

            var handBtn = UiFactory.CreateButton(
                secondaryActionsRow,
                "✋ На курсор (Slab)",
                UiTheme.BtnPrimaryTeal,
                UiTheme.TextPrimary,
                11.5f,
                HandleSpawnToHandClicked,
                true);
            UiFactory.SetLayout(handBtn.GameObject, flexibleWidth: 1f, minHeight: 28f);

            var copyBtn = UiFactory.CreateButton(
                secondaryActionsRow,
                "📋 Код Slab",
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                11.5f,
                HandleCopySlabClicked,
                false);
            UiFactory.SetLayout(copyBtn.GameObject, flexibleWidth: 0.85f, minHeight: 28f);

            var undoClearRow = UiFactory.CreateRect("UndoClearRow", leftRt);
            UiFactory.AddHorizontalLayout(undoClearRow.gameObject, 5f, null, TextAnchor.MiddleLeft, true, true);
            UiFactory.FixHeight(undoClearRow.gameObject, 26f);

            var undoBtn = UiFactory.CreateButton(
                undoClearRow,
                "↩ Отменить (Undo)",
                UiTheme.BtnDefault,
                UiTheme.TextSecondary,
                11f,
                HandleUndoClicked,
                false);
            UiFactory.SetLayout(undoBtn.GameObject, flexibleWidth: 1f, minHeight: 26f);

            var clearAreaBtn = UiFactory.CreateButton(
                undoClearRow,
                "🗑 Очистить область",
                UiTheme.BtnDanger,
                UiTheme.TextPrimary,
                11f,
                HandleClearLastAreaClicked,
                false);
            UiFactory.SetLayout(clearAreaBtn.GameObject, flexibleWidth: 1f, minHeight: 26f);

            // 6. Status Banner
            var statusCard = UiFactory.CreateCard(leftRt, UiTheme.InputBg, 2f, new RectOffset(7, 7, 5, 5), "StatusCard");
            UiFactory.SetLayout(statusCard.gameObject, flexibleHeight: 1f, minHeight: 38f);
            _statusBannerLabel = UiFactory.CreateLabel(
                statusCard,
                "Готово. Настройте рельеф и биомы и нажмите «Сгенерировать на стол».",
                11f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "StatusLabel");
            UiFactory.SetLayout(_statusBannerLabel.gameObject, flexibleHeight: 1f, minHeight: 30f);
        }

        private TMP_InputField CreateCoordInput(Transform parent, string axisLabel, Action<float> onParsed)
        {
            var input = UiFactory.CreateInputField(parent, axisLabel, 11f, false, 8, $"Coord_{axisLabel}");
            UiFactory.SetLayout(input.gameObject, flexibleWidth: 1f, minWidth: 52f, minHeight: 24f);
            input.onEndEdit.AddListener(raw =>
            {
                if (_suppressCallbacks) return;
                if (float.TryParse(raw.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out float val))
                {
                    onParsed?.Invoke(val);
                    _onSaveSettings?.Invoke();
                }
                SyncPlacementControls();
            });
            return input;
        }

        private void BuildRightSettingsColumn(RectTransform bodyRt)
        {
            var rightRt = UiFactory.CreateRect("RightColumn", bodyRt);
            UiFactory.SetLayout(rightRt.gameObject, flexibleWidth: 1f, flexibleHeight: 1f);
            UiFactory.AddVerticalLayout(rightRt.gameObject, 6f, new RectOffset(0, 0, 0, 0), TextAnchor.UpperLeft, true, true);

            // Top tab bar
            var tabBar = UiFactory.CreateRect("TabBar", rightRt);
            UiFactory.AddHorizontalLayout(tabBar.gameObject, 6f, null, TextAnchor.MiddleLeft, true, true);
            UiFactory.FixHeight(tabBar.gameObject, 32f);

            _tabReliefBtn = UiFactory.CreateButton(
                tabBar,
                "⛰ 1. РЕЛЬЕФ, РАЗМЕР И ШУМ ПЕРЛИНА",
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                12.5f,
                () => SwitchTab(SettingsTab.ReliefAndNoise),
                true);
            UiFactory.AddBorder(_tabReliefBtn.GameObject, UiTheme.BorderGold, 1f);
            UiFactory.SetLayout(_tabReliefBtn.GameObject, flexibleWidth: 1f, minHeight: 32f);

            _tabBiomesBtn = UiFactory.CreateButton(
                tabBar,
                "🌿 2. ВЫБОР И СМЕШИВАНИЕ БИОМОВ (2×2)",
                UiTheme.BtnDefault,
                UiTheme.TextSecondary,
                12.5f,
                () => SwitchTab(SettingsTab.BiomesAndBlending),
                true);
            UiFactory.AddBorder(_tabBiomesBtn.GameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.SetLayout(_tabBiomesBtn.GameObject, flexibleWidth: 1f, minHeight: 32f);

            // Scrollable content area
            var scrollHost = UiFactory.CreateRect("ScrollHost", rightRt);
            UiFactory.AddBackground(scrollHost.gameObject, UiTheme.SidebarBg, false);
            UiFactory.AddBorder(scrollHost.gameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.SetLayout(scrollHost.gameObject, flexibleWidth: 1f, flexibleHeight: 1f);

            var scroll = UiFactory.CreateVerticalScrollView(scrollHost, out var contentRt, "SettingsScroll");
            UiFactory.Stretch(scroll.GetComponent<RectTransform>(), 4f, 4f, 4f, 4f);

            var reliefRt = UiFactory.CreateRect("TabReliefContainer", contentRt);
            UiFactory.AddVerticalLayout(reliefRt.gameObject, 7f, new RectOffset(2, 2, 2, 4), TextAnchor.UpperLeft, true, false);
            _tabReliefContainer = reliefRt.gameObject;

            var biomesRt = UiFactory.CreateRect("TabBiomesContainer", contentRt);
            UiFactory.AddVerticalLayout(biomesRt.gameObject, 7f, new RectOffset(2, 2, 2, 4), TextAnchor.UpperLeft, true, false);
            _tabBiomesContainer = biomesRt.gameObject;

            BuildReliefTabContent(reliefRt);
            BuildBiomesTabContent(biomesRt);

            SwitchTab(SettingsTab.ReliefAndNoise);
        }

        private void BuildReliefTabContent(RectTransform parent)
        {
            // Card 1: Seed & Grid Size (2x2 tiles)
            var sizeCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 5f, new RectOffset(10, 10, 8, 8), "SizeAndSeedCard");
            UiFactory.CreateLabel(sizeCard, "ЗЕРНО ГЕНЕРАЦИИ (SEED) И РАЗМЕР СЕТКИ (ТАЙЛЫ 2×2)", 12f, UiTheme.Gold, true);

            var seedRow = UiFactory.CreateRect("SeedRow", sizeCard);
            UiFactory.AddHorizontalLayout(seedRow.gameObject, 6f, null, TextAnchor.MiddleLeft, false, true);
            UiFactory.FixHeight(seedRow.gameObject, 26f);

            var seedLbl = UiFactory.CreateLabel(seedRow, "Seed:", 12f, UiTheme.TextSecondary, false);
            UiFactory.FixWidth(seedLbl.gameObject, 42f);

            _seedInput = UiFactory.CreateInputField(seedRow, "1337", 12f, false, 11, "SeedInput");
            UiFactory.SetLayout(_seedInput.gameObject, minWidth: 120f, preferredWidth: 140f, flexibleWidth: 0f, minHeight: 26f);
            _seedInput.onEndEdit.AddListener(raw =>
            {
                if (_suppressCallbacks) return;
                if (int.TryParse(raw.Trim(), out int parsed))
                    _settings.Seed = parsed;
                else
                    _settings.Seed = Math.Abs(raw.GetHashCode());
                OnSettingsMutated();
            });

            var randSeedBtn = UiFactory.CreateButton(
                seedRow,
                "🎲 Случайный Seed",
                UiTheme.BtnDefault,
                UiTheme.Gold,
                11.5f,
                RollRandomSeed,
                true);
            UiFactory.FixSize(randSeedBtn.GameObject, 136f, 26f);

            var presetLbl = UiFactory.CreateLabel(
                sizeCard,
                "Быстрый размер области (в ячейках 2×2 / в стандартных тайлах 1×1):",
                11.5f,
                UiTheme.TextSecondary);
            UiFactory.FixHeight(presetLbl.gameObject, 18f);

            var sizePresetsRow = UiFactory.CreateRect("SizePresetsRow", sizeCard);
            UiFactory.AddHorizontalLayout(sizePresetsRow.gameObject, 5f, null, TextAnchor.MiddleLeft, true, true);
            UiFactory.FixHeight(sizePresetsRow.gameObject, 26f);

            int[] presetSizes = { 12, 18, 24, 36, 48 };
            for (int i = 0; i < presetSizes.Length; i++)
            {
                int sz = presetSizes[i];
                var btn = UiFactory.CreateButton(
                    sizePresetsRow,
                    $"{sz}×{sz} ({sz * 2}×{sz * 2})",
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    11f,
                    () =>
                    {
                        _settings.GridWidth2x2 = sz;
                        _settings.GridDepth2x2 = sz;
                        SyncControlsFromSettings();
                        OnSettingsMutated();
                    });
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 26f);
                _sizePresetButtons[sz] = btn;
            }

            _widthSlider = UiFactory.CreateLabeledSlider(
                sizeCard,
                "Ширина области (X, тайлов 2×2)",
                4f,
                64f,
                _settings.GridWidth2x2,
                true,
                v => $"{Mathf.RoundToInt(v)} яч. ({Mathf.RoundToInt(v) * 2} ед.)",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.GridWidth2x2 = Mathf.RoundToInt(v);
                    UpdateSizePresetHighlights();
                    OnSettingsMutated();
                });

            _depthSlider = UiFactory.CreateLabeledSlider(
                sizeCard,
                "Глубина области (Z, тайлов 2×2)",
                4f,
                64f,
                _settings.GridDepth2x2,
                true,
                v => $"{Mathf.RoundToInt(v)} яч. ({Mathf.RoundToInt(v) * 2} ед.)",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.GridDepth2x2 = Mathf.RoundToInt(v);
                    UpdateSizePresetHighlights();
                    OnSettingsMutated();
                });

            // Card 2: Relief Profile Presets
            var profileCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 5f, new RectOffset(10, 10, 8, 8), "ProfileCard");
            UiFactory.CreateLabel(profileCard, "ПРОФИЛЬ ФОРМЫ РЕЛЬЕФА (ПРЕСЕТЫ)", 12f, UiTheme.Gold, true);

            var profRow1 = UiFactory.CreateRect("ProfileRow1", profileCard);
            UiFactory.AddHorizontalLayout(profRow1.gameObject, 5f, null, TextAnchor.MiddleLeft, true, true);
            UiFactory.FixHeight(profRow1.gameObject, 28f);

            var profRow2 = UiFactory.CreateRect("ProfileRow2", profileCard);
            UiFactory.AddHorizontalLayout(profRow2.gameObject, 5f, null, TextAnchor.MiddleLeft, true, true);
            UiFactory.FixHeight(profRow2.gameObject, 28f);

            ReliefProfile[] profiles =
            {
                ReliefProfile.RollingHills,
                ReliefProfile.Plains,
                ReliefProfile.MountainRidges,
                ReliefProfile.TerracedPlateau,
                ReliefProfile.ValleyCanyon,
                ReliefProfile.Island
            };

            for (int i = 0; i < profiles.Length; i++)
            {
                ReliefProfile p = profiles[i];
                Transform rowParent = i < 3 ? profRow1 : profRow2;
                var btn = UiFactory.CreateButton(
                    rowParent,
                    TerrainGenSettings.GetReliefProfileNameRu(p),
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    11.5f,
                    () =>
                    {
                        _settings.ApplyReliefPreset(p);
                        SyncControlsFromSettings();
                        OnSettingsMutated();
                    },
                    true);
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 28f);
                _profileButtons[p] = btn;
            }

            // Card 3: Perlin Noise & Elevation Shaping Sliders
            var noiseCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 5f, new RectOffset(10, 10, 8, 8), "NoiseSlidersCard");
            UiFactory.CreateLabel(noiseCard, "НАСТРОЙКА ВЫСОТЫ И ШУМА ПЕРЛИНА (fBm / RIDGED / WARP)", 12f, UiTheme.Gold, true);

            _maxElevationSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Амплитуда рельефа (Макс. высота в слоях плитки по 0.5 ед.)",
                0f,
                32f,
                _settings.MaxElevationSteps,
                true,
                v =>
                {
                    int steps = Mathf.RoundToInt(v);
                    return steps == 0 ? "0 (Плоский стол)" : $"{steps} сл. ({steps * 0.5f:0.0} ед.)";
                },
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.MaxElevationSteps = Mathf.RoundToInt(v);
                    if (_settings.WaterLevelStep > _settings.MaxElevationSteps)
                        _settings.WaterLevelStep = _settings.MaxElevationSteps;
                    OnSettingsMutated();
                });

            _noiseScaleSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Масштаб волн шума Перлина (Scale — размер холмов/хребтов)",
                3f,
                64f,
                _settings.NoiseScale,
                false,
                v => $"{v:0.0}",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.NoiseScale = v;
                    OnSettingsMutated();
                });

            _octavesSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Октавы шума (Octaves — количество слоёв мелких деталей)",
                1f,
                6f,
                _settings.Octaves,
                true,
                v => $"{Mathf.RoundToInt(v)}",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.Octaves = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                });

            _persistenceSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Персистентность (Persistence — вклад мелких неровностей)",
                0.15f,
                0.85f,
                _settings.Persistence,
                false,
                v => $"{v:0.00}",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.Persistence = v;
                    OnSettingsMutated();
                });

            _lacunaritySlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Лакунарность (Lacunarity — шаг частоты октав)",
                1.25f,
                3.20f,
                _settings.Lacunarity,
                false,
                v => $"{v:0.00}",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.Lacunarity = v;
                    OnSettingsMutated();
                });

            _warpSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Искривление пространства (Domain Warp — извилистость склонов)",
                0f,
                1.50f,
                _settings.DomainWarpStrength,
                false,
                v => $"{v:0.00}",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.DomainWarpStrength = v;
                    OnSettingsMutated();
                });

            _curvePowerSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Профиль склонов (Экспонента: <1 плато, >1 широкие долины и пики)",
                0.40f,
                2.60f,
                _settings.ElevationCurvePower,
                false,
                v => $"{v:0.00}",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.ElevationCurvePower = v;
                    OnSettingsMutated();
                });

            _terraceSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Террасирование (Ступенчатые плато: 0 = плавный склон)",
                0f,
                12f,
                _settings.TerraceSteps,
                true,
                v => Mathf.RoundToInt(v) == 0 ? "Выкл (Плавно)" : $"{Mathf.RoundToInt(v)} ступ.",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.TerraceSteps = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                });

            // Card 4: Surface Optimization, Cliff Gap Filling & Water Level
            var optCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 5f, new RectOffset(10, 10, 8, 8), "SurfaceOptCard");
            UiFactory.CreateLabel(optCard, "ОПТИМИЗАЦИЯ ПОВЕРХНОСТИ 2×2, СТУПЕНИ СКЛОНОВ И ВОДА", 12f, UiTheme.Gold, true);

            _fillGapsToggleBtn = UiFactory.CreateButton(
                optCard,
                "[✓] Заполнять вертикальные просветы на крутых склонах (без дыр между уровнями)",
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                11.5f,
                () =>
                {
                    _settings.FillVerticalGaps = !_settings.FillVerticalGaps;
                    SyncControlsFromSettings();
                    OnSettingsMutated();
                },
                false,
                TextAlignmentOptions.MidlineLeft);
            UiFactory.FixHeight(_fillGapsToggleBtn.GameObject, 26f);

            _maxStackCapSlider = UiFactory.CreateLabeledSlider(
                optCard,
                "Макс. глубина подпорки крутого склона (тайлов 2×2 в колонке)",
                1f,
                12f,
                _settings.MaxColumnStackCap,
                true,
                v => $"{Mathf.RoundToInt(v)} сл.",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.MaxColumnStackCap = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                });

            _waterToggleBtn = UiFactory.CreateButton(
                optCard,
                "[ ] Заполнять низины тайлами воды 2×2 (Water Level)",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                11.5f,
                () =>
                {
                    _settings.EnableWaterLevel = !_settings.EnableWaterLevel;
                    SyncControlsFromSettings();
                    OnSettingsMutated();
                },
                false,
                TextAlignmentOptions.MidlineLeft);
            UiFactory.FixHeight(_waterToggleBtn.GameObject, 26f);

            _waterLevelSlider = UiFactory.CreateLabeledSlider(
                optCard,
                "Уровень воды (в слоях высоты по 0.5 ед.)",
                0f,
                16f,
                _settings.WaterLevelStep,
                true,
                v => $"{Mathf.RoundToInt(v)} сл. ({Mathf.RoundToInt(v) * 0.5f:0.0} ед.)",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.WaterLevelStep = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                });

            _randomRotToggleBtn = UiFactory.CreateButton(
                optCard,
                "[✓] Случайный поворот тайлов 2×2 (0° / 90° / 180° / 270°) против эффекта сетки",
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                11.5f,
                () =>
                {
                    _settings.RandomizeTileRotation = !_settings.RandomizeTileRotation;
                    SyncControlsFromSettings();
                    OnSettingsMutated();
                },
                false,
                TextAlignmentOptions.MidlineLeft);
            UiFactory.FixHeight(_randomRotToggleBtn.GameObject, 26f);
        }

        private void BuildBiomesTabContent(RectTransform parent)
        {
            // Card 1: Biome Blending Mode
            var modeCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 5f, new RectOffset(10, 10, 8, 8), "BlendModeCard");
            UiFactory.CreateLabel(modeCard, "РЕЖИМ ВЫБОРА И СМЕШИВАНИЯ БИОМОВ", 12f, UiTheme.Gold, true);

            var modeRow1 = UiFactory.CreateRect("ModeRow1", modeCard);
            UiFactory.AddHorizontalLayout(modeRow1.gameObject, 5f, null, TextAnchor.MiddleLeft, true, true);
            UiFactory.FixHeight(modeRow1.gameObject, 28f);

            var modeRow2 = UiFactory.CreateRect("ModeRow2", modeCard);
            UiFactory.AddHorizontalLayout(modeRow2.gameObject, 5f, null, TextAnchor.MiddleLeft, true, true);
            UiFactory.FixHeight(modeRow2.gameObject, 28f);

            BiomeBlendMode[] modes =
            {
                BiomeBlendMode.SingleBiome,
                BiomeBlendMode.DualPerlinPatches,
                BiomeBlendMode.DualElevation,
                BiomeBlendMode.DualGradient,
                BiomeBlendMode.DualRadial,
                BiomeBlendMode.MultiBiomeClimate
            };

            for (int i = 0; i < modes.Length; i++)
            {
                BiomeBlendMode m = modes[i];
                Transform rowParent = i < 3 ? modeRow1 : modeRow2;
                var btn = UiFactory.CreateButton(
                    rowParent,
                    TerrainGenSettings.GetBlendModeNameRu(m),
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    11f,
                    () =>
                    {
                        _settings.BlendMode = m;
                        SyncControlsFromSettings();
                        OnSettingsMutated();
                    },
                    true);
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 28f);
                _blendModeButtons[m] = btn;
            }

            // Card 2: Primary Biome (Biome A)
            var primaryCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 5f, new RectOffset(10, 10, 8, 8), "PrimaryBiomeCard");
            UiFactory.CreateLabel(primaryCard, "ОСНОВНОЙ БИОМ (БИОМ А — ТАЙЛЫ ПОВЕРХНОСТИ 2×2)", 12f, UiTheme.Gold, true);

            BuildBiomeGridSelector(
                primaryCard,
                _primaryBiomeButtons,
                selected =>
                {
                    _settings.PrimaryBiome = selected;
                    SyncControlsFromSettings();
                    OnSettingsMutated();
                });

            _primaryBiomeDescLabel = UiFactory.CreateLabel(
                primaryCard,
                "",
                11f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "PrimaryBiomeDesc");
            UiFactory.FixHeight(_primaryBiomeDescLabel.gameObject, 32f);

            // Card 3: Secondary Biome (Biome B) for Dual* modes
            var secondaryRt = UiFactory.CreateCard(parent, UiTheme.CardBg, 5f, new RectOffset(10, 10, 8, 8), "SecondaryBiomeCard");
            _secondaryBiomeCard = secondaryRt.gameObject;

            var secHeaderRow = UiFactory.CreateRect("SecHeaderRow", secondaryRt);
            UiFactory.AddHorizontalLayout(secHeaderRow.gameObject, 6f, null, TextAnchor.MiddleLeft, false, true);
            UiFactory.FixHeight(secHeaderRow.gameObject, 24f);

            var secTitle = UiFactory.CreateLabel(secHeaderRow, "ВТОРИЧНЫЙ БИОМ (БИОМ Б — ДЛЯ СМЕШИВАНИЯ)", 12f, UiTheme.Gold, true);
            UiFactory.SetLayout(secTitle.gameObject, flexibleWidth: 1f);

            var swapBiomesBtn = UiFactory.CreateButton(
                secHeaderRow,
                "⇄ Поменять А и Б",
                UiTheme.BtnDefault,
                UiTheme.Gold,
                11f,
                () =>
                {
                    BiomeId tmp = _settings.PrimaryBiome;
                    _settings.PrimaryBiome = _settings.SecondaryBiome;
                    _settings.SecondaryBiome = tmp;
                    SyncControlsFromSettings();
                    OnSettingsMutated();
                },
                true);
            UiFactory.FixSize(swapBiomesBtn.GameObject, 134f, 24f);

            BuildBiomeGridSelector(
                secondaryRt,
                _secondaryBiomeButtons,
                selected =>
                {
                    _settings.SecondaryBiome = selected;
                    SyncControlsFromSettings();
                    OnSettingsMutated();
                });

            _secondaryBiomeDescLabel = UiFactory.CreateLabel(
                secondaryRt,
                "",
                11f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "SecondaryBiomeDesc");
            UiFactory.FixHeight(_secondaryBiomeDescLabel.gameObject, 32f);

            // Card 4: Multi-Biome Climate Toggles (shown when BlendMode == MultiBiomeClimate)
            var multiRt = UiFactory.CreateCard(parent, UiTheme.CardBg, 5f, new RectOffset(10, 10, 8, 8), "MultiBiomeCard");
            _multiBiomeCard = multiRt.gameObject;
            UiFactory.CreateLabel(multiRt, "АКТИВНЫЕ БИОМЫ КЛИМАТИЧЕСКОЙ КАРТЫ (ТЕМПЕРАТУРА + ВЛАЖНОСТЬ + ВЫСОТА)", 12f, UiTheme.Gold, true);

            var multiPresetsRow = UiFactory.CreateRect("MultiPresetsRow", multiRt);
            UiFactory.AddHorizontalLayout(multiPresetsRow.gameObject, 5f, null, TextAnchor.MiddleLeft, true, true);
            UiFactory.FixHeight(multiPresetsRow.gameObject, 25f);

            CreateMultiBiomePresetButton(multiPresetsRow, "Стандартный мир", TerrainGenSettings.DefaultMultiBiomeMask);
            CreateMultiBiomePresetButton(
                multiPresetsRow,
                "Север и Горы",
                (1u << (int)BiomeId.Snow) | (1u << (int)BiomeId.RockyHighlands) | (1u << (int)BiomeId.Grassland));
            CreateMultiBiomePresetButton(
                multiPresetsRow,
                "Тропики и Руины",
                (1u << (int)BiomeId.Jungle) | (1u << (int)BiomeId.Swamp) | (1u << (int)BiomeId.AncientRuins) | (1u << (int)BiomeId.Grassland));
            CreateMultiBiomePresetButton(
                multiPresetsRow,
                "Тёмное фэнтези",
                (1u << (int)BiomeId.Volcanic) | (1u << (int)BiomeId.Aberration) | (1u << (int)BiomeId.Swamp) | (1u << (int)BiomeId.AncientRuins));

            BuildBiomeGridSelector(
                multiRt,
                _multiBiomeToggleButtons,
                toggled =>
                {
                    bool currentlyOn = _settings.IsBiomeEnabledInMultiMode(toggled);
                    _settings.SetBiomeEnabledInMultiMode(toggled, !currentlyOn);
                    SyncControlsFromSettings();
                    OnSettingsMutated();
                });

            // Card 5: Blending Parameters (Balance, Scale, Transition Feather, Gradient Angle)
            var blendSlidersRt = UiFactory.CreateCard(parent, UiTheme.CardBg, 5f, new RectOffset(10, 10, 8, 8), "BlendSlidersCard");
            _blendSlidersCard = blendSlidersRt.gameObject;
            UiFactory.CreateLabel(blendSlidersRt, "ПАРАМЕТРЫ СМЕШИВАНИЯ И ГРАНИЦ БИОМОВ", 12f, UiTheme.Gold, true);

            _biomeBalanceSlider = UiFactory.CreateLabeledSlider(
                blendSlidersRt,
                "Баланс биомов (0% = только Биом А, 50% = поровну, 100% = только Биом Б)",
                0f,
                1f,
                _settings.BiomeMixBalance,
                false,
                v =>
                {
                    int pctB = Mathf.RoundToInt(v * 100f);
                    return $"А: {100 - pctB}% / Б: {pctB}%";
                },
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.BiomeMixBalance = v;
                    OnSettingsMutated();
                });

            _biomeScaleSlider = UiFactory.CreateLabeledSlider(
                blendSlidersRt,
                "Масштаб пятен биомов Перлина (Biome Scale — размер климатических зон)",
                3f,
                64f,
                _settings.BiomeNoiseScale,
                false,
                v => $"{v:0.0}",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.BiomeNoiseScale = v;
                    OnSettingsMutated();
                });

            _biomeSharpnessSlider = UiFactory.CreateLabeledSlider(
                blendSlidersRt,
                "Резкость границы (0% = широкое плавное перемешивание тайлов, 100% = чёткий стык)",
                0f,
                1f,
                _settings.BiomeTransitionSharpness,
                false,
                v => $"{Mathf.RoundToInt(v * 100f)}%",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.BiomeTransitionSharpness = v;
                    OnSettingsMutated();
                });

            var gradBlockRt = UiFactory.CreateRect("GradientAngleBlock", blendSlidersRt);
            _gradientAngleBlock = gradBlockRt.gameObject;
            UiFactory.AddVerticalLayout(_gradientAngleBlock, 4f, null, TextAnchor.UpperLeft, true, false);

            _gradientAngleSlider = UiFactory.CreateLabeledSlider(
                gradBlockRt,
                "Направление фронта смешивания (Угол градиента Биом А → Биом Б)",
                0f,
                360f,
                _settings.GradientAngleDegrees,
                true,
                v => $"{Mathf.RoundToInt(v)}°",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.GradientAngleDegrees = v;
                    OnSettingsMutated();
                });

            var quickAnglesRow = UiFactory.CreateRect("QuickAnglesRow", gradBlockRt);
            UiFactory.AddHorizontalLayout(quickAnglesRow.gameObject, 4f, null, TextAnchor.MiddleLeft, true, true);
            UiFactory.FixHeight(quickAnglesRow.gameObject, 24f);

            int[] quickAngles = { 0, 45, 90, 135, 180, 270 };
            for (int i = 0; i < quickAngles.Length; i++)
            {
                int ang = quickAngles[i];
                var abtn = UiFactory.CreateButton(
                    quickAnglesRow,
                    $"{ang}°",
                    UiTheme.BtnSubtle,
                    UiTheme.TextSecondary,
                    11f,
                    () =>
                    {
                        _settings.GradientAngleDegrees = ang;
                        SyncControlsFromSettings();
                        OnSettingsMutated();
                    });
                UiFactory.SetLayout(abtn.GameObject, flexibleWidth: 1f, minHeight: 24f);
            }
        }

        private void CreateMultiBiomePresetButton(Transform parent, string label, uint mask)
        {
            var btn = UiFactory.CreateButton(
                parent,
                label,
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                10.5f,
                () =>
                {
                    _settings.MultiBiomeEnabledMask = mask;
                    SyncControlsFromSettings();
                    OnSettingsMutated();
                });
            UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 25f);
        }

        private static void BuildBiomeGridSelector(
            Transform parent,
            Dictionary<BiomeId, StyledButton> buttonMap,
            Action<BiomeId> onBiomeClicked)
        {
            var allBiomes = BiomeCatalog.AllBiomes;
            RectTransform currentRow = null;

            for (int i = 0; i < allBiomes.Count; i++)
            {
                if (i % 3 == 0)
                {
                    currentRow = UiFactory.CreateRect($"BiomeRow_{i / 3}", parent);
                    UiFactory.AddHorizontalLayout(currentRow.gameObject, 5f, null, TextAnchor.MiddleLeft, true, true);
                    UiFactory.FixHeight(currentRow.gameObject, 28f);
                }

                BiomeDefinition def = allBiomes[i];
                BiomeId id = def.Id;
                var btn = UiFactory.CreateButton(
                    currentRow,
                    def.NameRu,
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    11f,
                    () => onBiomeClicked?.Invoke(id),
                    true,
                    TextAlignmentOptions.MidlineLeft,
                    $"BiomeBtn_{id}");
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 28f);

                // Left color swatch bar inside the biome button
                var swatchRt = UiFactory.CreateRect("ColorSwatch", btn.GameObject.transform);
                swatchRt.anchorMin = new Vector2(0f, 0f);
                swatchRt.anchorMax = new Vector2(0f, 1f);
                swatchRt.pivot = new Vector2(0f, 0.5f);
                swatchRt.anchoredPosition = new Vector2(3f, 0f);
                swatchRt.sizeDelta = new Vector2(5f, -6f);
                UiFactory.AddBackground(
                    swatchRt.gameObject,
                    new Color(def.AccentColor.R / 255f, def.AccentColor.G / 255f, def.AccentColor.B / 255f, 1f),
                    false);

                btn.Label.rectTransform.offsetMin = new Vector2(13f, 2f);
                buttonMap[id] = btn;
            }
        }

        private void BuildResizeCorner(RectTransform rootRt)
        {
            var cornerRt = UiFactory.CreateRect("ResizeGrip", rootRt);
            var le = cornerRt.gameObject.AddComponent<LayoutElement>();
            le.ignoreLayout = true;

            cornerRt.anchorMin = new Vector2(1f, 0f);
            cornerRt.anchorMax = new Vector2(1f, 0f);
            cornerRt.pivot = new Vector2(1f, 0f);
            cornerRt.anchoredPosition = new Vector2(-2f, 2f);
            cornerRt.sizeDelta = new Vector2(18f, 18f);

            UiFactory.AddBackground(cornerRt.gameObject, new Color(0.85f, 0.65f, 0.28f, 0.22f), true);
            var lbl = UiFactory.CreateLabel(cornerRt, "◢", 11f, UiTheme.Gold, false, TextAlignmentOptions.BottomRight, false);
            UiFactory.Stretch(lbl.rectTransform, 0f, 0f, 2f, 0f);

            var resize = cornerRt.gameObject.AddComponent<WindowResizeHandle>();
            resize.TargetWindow = rootRt;
        }

        private void SwitchTab(SettingsTab tab)
        {
            _activeTab = tab;
            bool isRelief = tab == SettingsTab.ReliefAndNoise;

            if (_tabReliefContainer != null)
                _tabReliefContainer.SetActive(isRelief);
            if (_tabBiomesContainer != null)
                _tabBiomesContainer.SetActive(!isRelief);

            if (_tabReliefBtn != null)
            {
                UiFactory.ApplyButtonColor(_tabReliefBtn.Button, isRelief ? UiTheme.BtnActiveTab : UiTheme.BtnDefault);
                _tabReliefBtn.Label.color = isRelief ? UiTheme.Gold : UiTheme.TextSecondary;
            }
            if (_tabBiomesBtn != null)
            {
                UiFactory.ApplyButtonColor(_tabBiomesBtn.Button, !isRelief ? UiTheme.BtnActiveTab : UiTheme.BtnDefault);
                _tabBiomesBtn.Label.color = !isRelief ? UiTheme.Gold : UiTheme.TextSecondary;
            }
        }

        private void SetPreviewMode(PreviewRenderMode mode)
        {
            _previewMode = mode;
            UpdatePreviewModeButtonHighlights();
            RefreshPreviewTexture();
        }

        private void UpdatePreviewModeButtonHighlights()
        {
            HighlightToggleBtn(_prevModeReliefBtn, _previewMode == PreviewRenderMode.BiomeAndRelief);
            HighlightToggleBtn(_prevModeHeightBtn, _previewMode == PreviewRenderMode.Heightmap);
            HighlightToggleBtn(_prevModeBiomeBtn, _previewMode == PreviewRenderMode.BiomeMask);
        }

        private static void HighlightToggleBtn(StyledButton btn, bool active)
        {
            if (btn == null) return;
            UiFactory.ApplyButtonColor(btn.Button, active ? UiTheme.BtnActiveTab : UiTheme.BtnSubtle);
            btn.Label.color = active ? UiTheme.Gold : UiTheme.TextSecondary;
        }

        private void RollRandomSeed()
        {
            _settings.Seed = UnityEngine.Random.Range(1000, 9999999);
            SyncControlsFromSettings();
            OnSettingsMutated();
        }

        private void CaptureCameraCoordsIntoCustom()
        {
            Vector3 cam = TaleSpireTerrainBridge.GetCameraFocusGridAligned();
            _settings.CustomOriginX = cam.x;
            _settings.CustomOriginY = cam.y;
            _settings.CustomOriginZ = cam.z;
            _settings.PlaceAtCameraCenter = false;
            SyncPlacementControls();
            _onSaveSettings?.Invoke();
            SetStatus($"Координаты взяты из камеры: ({cam.x:0}, {cam.y:0.#}, {cam.z:0}).", UiTheme.Teal);
        }

        private void SyncControlsFromSettings()
        {
            _suppressCallbacks = true;
            try
            {
                _settings.ClampAndValidate();

                if (_seedInput != null)
                    _seedInput.SetTextWithoutNotify(_settings.Seed.ToString(CultureInfo.InvariantCulture));

                SetSlider(_widthSlider, _settings.GridWidth2x2, $"{_settings.GridWidth2x2} яч. ({_settings.GridWidth2x2 * 2} ед.)");
                SetSlider(_depthSlider, _settings.GridDepth2x2, $"{_settings.GridDepth2x2} яч. ({_settings.GridDepth2x2 * 2} ед.)");
                UpdateSizePresetHighlights();

                foreach (var kv in _profileButtons)
                    HighlightToggleBtn(kv.Value, kv.Key == _settings.Profile);

                SetSlider(
                    _maxElevationSlider,
                    _settings.MaxElevationSteps,
                    _settings.MaxElevationSteps == 0
                        ? "0 (Плоский стол)"
                        : $"{_settings.MaxElevationSteps} сл. ({_settings.MaxElevationSteps * 0.5f:0.0} ед.)");
                SetSlider(_noiseScaleSlider, _settings.NoiseScale, $"{_settings.NoiseScale:0.0}");
                SetSlider(_octavesSlider, _settings.Octaves, $"{_settings.Octaves}");
                SetSlider(_persistenceSlider, _settings.Persistence, $"{_settings.Persistence:0.00}");
                SetSlider(_lacunaritySlider, _settings.Lacunarity, $"{_settings.Lacunarity:0.00}");
                SetSlider(_warpSlider, _settings.DomainWarpStrength, $"{_settings.DomainWarpStrength:0.00}");
                SetSlider(_curvePowerSlider, _settings.ElevationCurvePower, $"{_settings.ElevationCurvePower:0.00}");
                SetSlider(
                    _terraceSlider,
                    _settings.TerraceSteps,
                    _settings.TerraceSteps == 0 ? "Выкл (Плавно)" : $"{_settings.TerraceSteps} ступ.");

                if (_fillGapsToggleBtn != null)
                {
                    _fillGapsToggleBtn.Label.text = _settings.FillVerticalGaps
                        ? "[✓] Заполнять вертикальные просветы на крутых склонах (без дыр)"
                        : "[ ] Только 1 верхний тайл 2×2 на колонку (макс. экономия тайлов)";
                    HighlightToggleBtn(_fillGapsToggleBtn, _settings.FillVerticalGaps);
                }
                if (_maxStackCapSlider != null)
                {
                    _maxStackCapSlider.Root.SetActive(_settings.FillVerticalGaps);
                    SetSlider(_maxStackCapSlider, _settings.MaxColumnStackCap, $"{_settings.MaxColumnStackCap} сл.");
                }

                if (_waterToggleBtn != null)
                {
                    _waterToggleBtn.Label.text = _settings.EnableWaterLevel
                        ? "[✓] Заполнять низины тайлами воды 2×2 (Water Level)"
                        : "[ ] Заполнять низины тайлами воды 2×2 (Выкл)";
                    HighlightToggleBtn(_waterToggleBtn, _settings.EnableWaterLevel);
                }
                if (_waterLevelSlider != null)
                {
                    _waterLevelSlider.Root.SetActive(_settings.EnableWaterLevel);
                    SetSlider(_waterLevelSlider, _settings.WaterLevelStep, $"{_settings.WaterLevelStep} сл. ({_settings.WaterLevelStep * 0.5f:0.0} ед.)");
                }

                if (_randomRotToggleBtn != null)
                {
                    _randomRotToggleBtn.Label.text = _settings.RandomizeTileRotation
                        ? "[✓] Случайный поворот тайлов 2×2 (0° / 90° / 180° / 270°)"
                        : "[ ] Фиксированный поворот тайлов 2×2 (0°)";
                    HighlightToggleBtn(_randomRotToggleBtn, _settings.RandomizeTileRotation);
                }

                // Tab 2: Biomes & Blending
                foreach (var kv in _blendModeButtons)
                    HighlightToggleBtn(kv.Value, kv.Key == _settings.BlendMode);

                foreach (var kv in _primaryBiomeButtons)
                    HighlightToggleBtn(kv.Value, kv.Key == _settings.PrimaryBiome);

                var primaryDef = BiomeCatalog.GetBiome(_settings.PrimaryBiome);
                if (_primaryBiomeDescLabel != null)
                    _primaryBiomeDescLabel.text = FormatBiomeDetailsText(primaryDef);

                bool isDual = _settings.BlendMode != BiomeBlendMode.SingleBiome &&
                              _settings.BlendMode != BiomeBlendMode.MultiBiomeClimate;
                bool isMulti = _settings.BlendMode == BiomeBlendMode.MultiBiomeClimate;

                if (_secondaryBiomeCard != null)
                    _secondaryBiomeCard.SetActive(isDual);
                if (_multiBiomeCard != null)
                    _multiBiomeCard.SetActive(isMulti);
                if (_blendSlidersCard != null)
                    _blendSlidersCard.SetActive(_settings.BlendMode != BiomeBlendMode.SingleBiome);

                foreach (var kv in _secondaryBiomeButtons)
                    HighlightToggleBtn(kv.Value, kv.Key == _settings.SecondaryBiome);

                var secondaryDef = BiomeCatalog.GetBiome(_settings.SecondaryBiome);
                if (_secondaryBiomeDescLabel != null)
                    _secondaryBiomeDescLabel.text = FormatBiomeDetailsText(secondaryDef);

                foreach (var kv in _multiBiomeToggleButtons)
                {
                    bool enabled = _settings.IsBiomeEnabledInMultiMode(kv.Key);
                    var bDef = BiomeCatalog.GetBiome(kv.Key);
                    kv.Value.Label.text = enabled ? $"✓ {bDef.NameRu}" : bDef.NameRu;
                    HighlightToggleBtn(kv.Value, enabled);
                }

                if (_biomeBalanceSlider != null)
                {
                    _biomeBalanceSlider.Root.SetActive(isDual);
                    int pctB = Mathf.RoundToInt(_settings.BiomeMixBalance * 100f);
                    SetSlider(_biomeBalanceSlider, _settings.BiomeMixBalance, $"А: {100 - pctB}% / Б: {pctB}%");
                }

                SetSlider(_biomeScaleSlider, _settings.BiomeNoiseScale, $"{_settings.BiomeNoiseScale:0.0}");
                SetSlider(_biomeSharpnessSlider, _settings.BiomeTransitionSharpness, $"{Mathf.RoundToInt(_settings.BiomeTransitionSharpness * 100f)}%");

                if (_gradientAngleBlock != null)
                {
                    _gradientAngleBlock.SetActive(_settings.BlendMode == BiomeBlendMode.DualGradient);
                    SetSlider(_gradientAngleSlider, _settings.GradientAngleDegrees, $"{Mathf.RoundToInt(_settings.GradientAngleDegrees)}°");
                }

                SyncPlacementControls();
                UpdatePreviewModeButtonHighlights();
            }
            finally
            {
                _suppressCallbacks = false;
            }
        }

        private void SyncPlacementControls()
        {
            HighlightToggleBtn(_placeAtCameraBtn, _settings.PlaceAtCameraCenter);
            HighlightToggleBtn(_placeAtCustomBtn, !_settings.PlaceAtCameraCenter);

            if (_customCoordsRow != null)
                _customCoordsRow.SetActive(!_settings.PlaceAtCameraCenter);

            if (_coordXInput != null)
                _coordXInput.SetTextWithoutNotify(_settings.CustomOriginX.ToString("0.#", CultureInfo.InvariantCulture));
            if (_coordYInput != null)
                _coordYInput.SetTextWithoutNotify(_settings.CustomOriginY.ToString("0.#", CultureInfo.InvariantCulture));
            if (_coordZInput != null)
                _coordZInput.SetTextWithoutNotify(_settings.CustomOriginZ.ToString("0.#", CultureInfo.InvariantCulture));

            if (_clearBeforePlaceToggleBtn != null)
            {
                _clearBeforePlaceToggleBtn.Label.text = _settings.ClearTargetAreaBeforePlace
                    ? "[✓] Очищать область перед генерацией"
                    : "[ ] Не очищать область перед генерацией";
                HighlightToggleBtn(_clearBeforePlaceToggleBtn, _settings.ClearTargetAreaBeforePlace);
            }
        }

        private void UpdateSizePresetHighlights()
        {
            foreach (var kv in _sizePresetButtons)
            {
                bool match = _settings.GridWidth2x2 == kv.Key && _settings.GridDepth2x2 == kv.Key;
                HighlightToggleBtn(kv.Value, match);
            }
        }

        private static void SetSlider(LabeledSliderControl ctrl, float value, string formatted)
        {
            if (ctrl == null) return;
            ctrl.Slider.SetValueWithoutNotify(value);
            ctrl.ValueLabel.text = formatted;
        }

        private static string FormatBiomeDetailsText(BiomeDefinition def)
        {
            if (def == null)
                return string.Empty;

            var sb = new StringBuilder();
            sb.Append(def.DescriptionRu).Append(" Тайлы: ");
            for (int i = 0; i < def.Tiles.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(def.Tiles[i].DisplayNameRu);
            }
            return sb.ToString();
        }

        private void OnSettingsMutated()
        {
            RebuildTerrainAndPreview();
            _onSaveSettings?.Invoke();
        }

        private void RebuildTerrainAndPreview()
        {
            try
            {
                _currentResult = TerrainGeneratorEngine.Generate(_settings);
                RefreshPreviewTexture();
                RefreshStatsLabels();
            }
            catch (Exception ex)
            {
                _logger?.LogError($"Terrain generation failed: {ex}");
                SetStatus($"Ошибка генерации: {ex.Message}", UiTheme.Amber);
            }
        }

        private void RefreshPreviewTexture()
        {
            if (_currentResult == null || _previewRawImage == null)
                return;

            int w = _currentResult.Width2x2;
            int d = _currentResult.Depth2x2;

            if (_previewTexture == null || _previewTexture.width != w || _previewTexture.height != d)
            {
                if (_previewTexture != null)
                    Destroy(_previewTexture);

                _previewTexture = new Texture2D(w, d, TextureFormat.RGBA32, false)
                {
                    name = "TSTerrainGenerator_PreviewTex",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontUnloadUnusedAsset
                };
                _previewRawImage.texture = _previewTexture;
            }

            RgbColor[] rgb = _currentResult.RenderPreviewPixels(_previewMode);
            var cols = new Color32[rgb.Length];
            for (int i = 0; i < rgb.Length; i++)
            {
                RgbColor c = rgb[i];
                cols[i] = new Color32(c.R, c.G, c.B, 255);
            }

            _previewTexture.SetPixels32(cols);
            _previewTexture.Apply(false, false);
        }

        private void RefreshStatsLabels()
        {
            if (_currentResult == null)
                return;

            var r = _currentResult;
            if (_statsSummaryLabel != null)
            {
                float minH = r.MinElevationStep * 0.5f;
                float maxH = r.MaxElevationStep * 0.5f;
                _statsSummaryLabel.text =
                    $"Сетка 2×2: <b>{r.Width2x2}×{r.Depth2x2}</b> ({r.WorldWidthUnits:0}×{r.WorldDepthUnits:0} ед. 1×1)\n" +
                    $"Тайлов 2×2: <b>{r.TotalPlacedTileCount}</b> шт. | Высота: <b>{minH:0.0}..{maxH:0.0}</b> ед. | Видов: {r.UniqueTileAssetCount}";
            }

            if (_biomeBreakdownLabel != null)
            {
                int totalCells = Math.Max(1, r.SurfaceCellCount);
                var entries = new List<(string name, int count)>();
                foreach (var kv in r.BiomeCellCounts)
                {
                    if (kv.Value > 0)
                        entries.Add((BiomeCatalog.GetBiome(kv.Key).ShortNameRu, kv.Value));
                }
                entries.Sort((a, b) => b.count.CompareTo(a.count));

                var sb = new StringBuilder("Состав: ");
                for (int i = 0; i < entries.Count; i++)
                {
                    if (i > 0) sb.Append(" • ");
                    int pct = Mathf.Max(1, Mathf.RoundToInt(entries[i].count * 100f / totalCells));
                    sb.Append(entries[i].name).Append(' ').Append(pct).Append('%');
                }
                if (r.WaterCellCount > 0)
                {
                    int wpct = Mathf.Max(1, Mathf.RoundToInt(r.WaterCellCount * 100f / totalCells));
                    if (entries.Count > 0) sb.Append(" • ");
                    sb.Append("Вода ").Append(wpct).Append('%');
                }

                _biomeBreakdownLabel.text = sb.ToString();
            }
        }

        private void UpdateBoardStatusIfIdle()
        {
            if (TaleSpireTerrainBridge.IsInBoardAndGm(out string msg))
                SetStatus(msg, UiTheme.TextSecondary);
            else
                SetStatus(msg, UiTheme.Amber);
        }

        private void SetStatus(string text, Color color)
        {
            if (_statusBannerLabel == null)
                return;
            _statusBannerLabel.text = text ?? string.Empty;
            _statusBannerLabel.color = color;
        }

        private void HandleGenerateOnBoardClicked()
        {
            if (_currentResult == null)
                RebuildTerrainAndPreview();

            if (TaleSpireTerrainBridge.TryPlaceTerrainOnBoard(_currentResult, _settings, _logger, out string msg))
                SetStatus(msg, UiTheme.Emerald);
            else
                SetStatus(msg, UiTheme.Amber);
        }

        private void HandleSpawnToHandClicked()
        {
            if (_currentResult == null)
                RebuildTerrainAndPreview();

            if (TaleSpireTerrainBridge.TrySpawnTerrainToHand(_currentResult, _logger, out string msg))
                SetStatus(msg, UiTheme.Teal);
            else
                SetStatus(msg, UiTheme.Amber);
        }

        private void HandleCopySlabClicked()
        {
            if (_currentResult == null)
                RebuildTerrainAndPreview();

            if (TaleSpireTerrainBridge.TryCopySlabCodeToClipboard(_currentResult, _logger, out string msg))
                SetStatus(msg, UiTheme.Gold);
            else
                SetStatus(msg, UiTheme.Amber);
        }

        private void HandleUndoClicked()
        {
            if (TaleSpireTerrainBridge.TryUndo(_logger, out string msg))
                SetStatus(msg, UiTheme.TextPrimary);
            else
                SetStatus(msg, UiTheme.Amber);
        }

        private void HandleClearLastAreaClicked()
        {
            if (TaleSpireTerrainBridge.TryClearLastGeneratedArea(_logger, out string msg))
                SetStatus(msg, UiTheme.Gold);
            else
                SetStatus(msg, UiTheme.Amber);
        }
    }
}
