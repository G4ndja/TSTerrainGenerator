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
    /// <summary>
    /// Compact vertical side-panel UI for the 2x2 Perlin-noise procedural terrain generator.
    /// Designed with a tall portrait aspect ratio so it sits neatly on the side of the screen
    /// without obstructing the 3D board preview.
    /// </summary>
    public sealed class TerrainGeneratorPanelView : MonoBehaviour
    {
        private enum SettingsTab
        {
            ReliefAndNoise = 0,
            BiomesAndBlending = 1,
            PlacementAndLayers = 2
        }

        private TerrainGenSettings _settings;
        private ManualLogSource _logger;
        private Action _onCloseRequested;
        private Action _onSaveSettings;

        private TerrainGenerationResult _currentResult;
        private PreviewRenderMode _previewMode = PreviewRenderMode.BiomeAndRelief;
        private SettingsTab _activeTab = SettingsTab.ReliefAndNoise;
        private bool _suppressCallbacks;
        private bool _previewDirty;
        private float _nextPreviewRebuildTime;

        // Top Dashboard: Preview Texture & Actions
        private Texture2D _previewTexture;
        private RawImage _previewRawImage;
        private StyledButton _prevModeReliefBtn;
        private StyledButton _prevModeHeightBtn;
        private StyledButton _prevModeBiomeBtn;
        private TextMeshProUGUI _statsSummaryLabel;
        private TextMeshProUGUI _biomeBreakdownLabel;
        private TextMeshProUGUI _statusBannerLabel;

        // Compact Tab Switcher (26px height)
        private StyledButton _tabReliefBtn;
        private StyledButton _tabBiomesBtn;
        private StyledButton _tabPlacementBtn;
        private GameObject _tabReliefContainer;
        private GameObject _tabBiomesContainer;
        private GameObject _tabPlacementContainer;

        // Tab 1: Relief, Size (up to 128x128 2x2 = 256x256 1x1) & Perlin Noise controls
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

        // Tab 3: Gap-Sealing Layers, Water, Rotation & Placement Origin
        private StyledButton _fillGapsToggleBtn;
        private LabeledSliderControl _overlapLayersSlider;
        private LabeledSliderControl _maxStackCapSlider;
        private StyledButton _waterToggleBtn;
        private LabeledSliderControl _waterLevelSlider;
        private StyledButton _randomRotToggleBtn;
        private StyledButton _placeAtCameraBtn;
        private StyledButton _placeAtCustomBtn;
        private GameObject _customCoordsRow;
        private TMP_InputField _coordXInput;
        private TMP_InputField _coordYInput;
        private TMP_InputField _coordZInput;
        private StyledButton _clearBeforePlaceToggleBtn;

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

            TaleSpireTerrainBridge.OnChunkProgressMessage = msg =>
            {
                SetStatus(msg, UiTheme.Teal);
            };

            BuildUi();
            SyncControlsFromSettings();
            RebuildTerrainAndPreviewImmediate();
        }

        public void OnWindowOpened()
        {
            SyncControlsFromSettings();
            if (_currentResult == null)
                RebuildTerrainAndPreviewImmediate();
            UpdateBoardStatusIfIdle();
        }

        private void Update()
        {
            if (_previewDirty && Time.unscaledTime >= _nextPreviewRebuildTime)
            {
                _previewDirty = false;
                RebuildTerrainAndPreviewImmediate();
            }
        }

        private void OnDestroy()
        {
            if (TaleSpireTerrainBridge.OnChunkProgressMessage != null)
                TaleSpireTerrainBridge.OnChunkProgressMessage = null;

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

            // CRITICAL: expandHeight = false so TitleBar, Dashboard, and TabBar are NEVER stretched vertically!
            UiFactory.AddVerticalLayout(gameObject, 5f, new RectOffset(6, 6, 6, 6), TextAnchor.UpperLeft, true, false);

            BuildTitleBar(rootRt);
            BuildCompactTopDashboard(rootRt);
            BuildCompactTabBar(rootRt);
            BuildScrollableSettingsArea(rootRt);
            BuildResizeCorner(rootRt);
        }

        private void BuildTitleBar(RectTransform parent)
        {
            var barRt = UiFactory.CreateRect("TitleBar", parent);
            UiFactory.AddBackground(barRt.gameObject, UiTheme.TitleBarBg, true);
            UiFactory.AddBorder(barRt.gameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.FixHeight(barRt.gameObject, 32f);
            UiFactory.AddHorizontalLayout(barRt.gameObject, 6f, new RectOffset(8, 6, 3, 3), TextAnchor.MiddleLeft, false, false);

            var drag = barRt.gameObject.AddComponent<WindowDragHandle>();
            drag.TargetWindow = GetComponent<RectTransform>();

            var badge = UiFactory.CreateRect("Badge", barRt);
            UiFactory.AddBackground(badge.gameObject, UiTheme.GoldBg, false);
            UiFactory.AddBorder(badge.gameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixSize(badge.gameObject, 38f, 22f);
            var badgeLbl = UiFactory.CreateLabel(badge, "2×2", 11f, UiTheme.Gold, true, TextAlignmentOptions.Center, false);
            UiFactory.Stretch(badgeLbl.rectTransform);

            var titleLbl = UiFactory.CreateLabel(
                barRt,
                "ГЕНЕРАТОР ЛАНДШАФТА (ПЕРЛИН)",
                12.5f,
                UiTheme.TextPrimary,
                true,
                TextAlignmentOptions.MidlineLeft,
                false,
                "WindowTitle");
            UiFactory.SetLayout(titleLbl.gameObject, flexibleWidth: 1f, minHeight: 22f);

            var seedQuickBtn = UiFactory.CreateButton(
                barRt,
                "🎲 Seed",
                UiTheme.BtnDefault,
                UiTheme.Gold,
                11f,
                RollRandomSeed,
                true,
                TextAlignmentOptions.Center,
                "QuickRandomSeedBtn");
            UiFactory.FixSize(seedQuickBtn.GameObject, 68f, 24f);

            var closeBtn = UiFactory.CreateButton(
                barRt,
                "✕",
                UiTheme.BtnDanger,
                UiTheme.TextPrimary,
                13f,
                () => _onCloseRequested?.Invoke(),
                true,
                TextAlignmentOptions.Center,
                "CloseButton");
            UiFactory.FixSize(closeBtn.GameObject, 26f, 24f);
        }

        private void BuildCompactTopDashboard(RectTransform parent)
        {
            var dashCard = UiFactory.CreateRect("TopDashboardCard", parent);
            UiFactory.AddBackground(dashCard.gameObject, UiTheme.SidebarBg, false);
            UiFactory.AddBorder(dashCard.gameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.FixHeight(dashCard.gameObject, 152f);
            UiFactory.AddHorizontalLayout(dashCard.gameObject, 7f, new RectOffset(7, 7, 6, 6), TextAnchor.UpperLeft, false, false);

            // Left: Square 116x116 Preview + compact 20px mode buttons underneath
            var leftCol = UiFactory.CreateRect("PreviewCol", dashCard);
            UiFactory.FixSize(leftCol.gameObject, 122f, 140f);
            UiFactory.AddVerticalLayout(leftCol.gameObject, 4f, null, TextAnchor.UpperCenter, true, false);

            var previewFrame = UiFactory.CreateRect("PreviewFrame", leftCol);
            UiFactory.AddBackground(previewFrame.gameObject, new Color(0.04f, 0.05f, 0.07f, 1f), false);
            UiFactory.AddBorder(previewFrame.gameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixSize(previewFrame.gameObject, 122f, 116f);

            var rawGo = UiFactory.CreateRect("PreviewRawImage", previewFrame);
            UiFactory.Stretch(rawGo, 2f, 2f, 2f, 2f);
            _previewRawImage = rawGo.gameObject.AddComponent<RawImage>();
            _previewRawImage.raycastTarget = false;

            var modeRow = UiFactory.CreateRect("PreviewModeRow", leftCol);
            UiFactory.AddHorizontalLayout(modeRow.gameObject, 2f, null, TextAnchor.MiddleCenter, true, false);
            UiFactory.FixHeight(modeRow.gameObject, 20f);

            _prevModeReliefBtn = UiFactory.CreateButton(
                modeRow,
                "Рельеф",
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                9.5f,
                () => SetPreviewMode(PreviewRenderMode.BiomeAndRelief),
                true);
            UiFactory.SetLayout(_prevModeReliefBtn.GameObject, flexibleWidth: 1f, minHeight: 20f, preferredHeight: 20f, flexibleHeight: 0f);

            _prevModeHeightBtn = UiFactory.CreateButton(
                modeRow,
                "Выс.",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                9.5f,
                () => SetPreviewMode(PreviewRenderMode.Heightmap),
                false);
            UiFactory.SetLayout(_prevModeHeightBtn.GameObject, flexibleWidth: 0.8f, minHeight: 20f, preferredHeight: 20f, flexibleHeight: 0f);

            _prevModeBiomeBtn = UiFactory.CreateButton(
                modeRow,
                "Биом",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                9.5f,
                () => SetPreviewMode(PreviewRenderMode.BiomeMask),
                false);
            UiFactory.SetLayout(_prevModeBiomeBtn.GameObject, flexibleWidth: 0.8f, minHeight: 20f, preferredHeight: 20f, flexibleHeight: 0f);

            // Right: Stats summary + Generate buttons + Status line
            var rightCol = UiFactory.CreateRect("ActionsCol", dashCard);
            UiFactory.SetLayout(rightCol.gameObject, flexibleWidth: 1f, minHeight: 140f, preferredHeight: 140f, flexibleHeight: 0f);
            UiFactory.AddVerticalLayout(rightCol.gameObject, 4f, null, TextAnchor.UpperLeft, true, false);

            _statsSummaryLabel = UiFactory.CreateLabel(
                rightCol,
                "Сетка: 32×32 (2×2) = 64×64 ед.",
                11f,
                UiTheme.TextPrimary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "StatsSummary");
            UiFactory.FixHeight(_statsSummaryLabel.gameObject, 30f);

            _biomeBreakdownLabel = UiFactory.CreateLabel(
                rightCol,
                "Состав: Луга 100%",
                10.5f,
                UiTheme.Gold,
                false,
                TextAlignmentOptions.MidlineLeft,
                false,
                "BiomeBreakdown");
            UiFactory.FixHeight(_biomeBreakdownLabel.gameObject, 16f);

            var generateOnBoardBtn = UiFactory.CreateButton(
                rightCol,
                "⚡ СГЕНЕРИРОВАТЬ НА СТОЛ",
                UiTheme.BtnPrimaryGreen,
                UiTheme.TextPrimary,
                12f,
                HandleGenerateOnBoardClicked,
                true);
            UiFactory.AddBorder(generateOnBoardBtn.GameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixHeight(generateOnBoardBtn.GameObject, 28f);

            var toolRow = UiFactory.CreateRect("ToolButtonsRow", rightCol);
            UiFactory.AddHorizontalLayout(toolRow.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(toolRow.gameObject, 23f);

            var handBtn = UiFactory.CreateButton(
                toolRow,
                "✋ Курсор",
                UiTheme.BtnPrimaryTeal,
                UiTheme.TextPrimary,
                10.5f,
                HandleSpawnToHandClicked,
                true);
            UiFactory.SetLayout(handBtn.GameObject, flexibleWidth: 1.05f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);

            var copyBtn = UiFactory.CreateButton(
                toolRow,
                "📋 Код",
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                10.5f,
                HandleCopySlabClicked,
                false);
            UiFactory.SetLayout(copyBtn.GameObject, flexibleWidth: 0.85f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);

            var undoBtn = UiFactory.CreateButton(
                toolRow,
                "↩ Undo",
                UiTheme.BtnDefault,
                UiTheme.TextSecondary,
                10.5f,
                HandleUndoClicked,
                false);
            UiFactory.SetLayout(undoBtn.GameObject, flexibleWidth: 0.9f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);

            var clearBtn = UiFactory.CreateButton(
                toolRow,
                "🗑 Сброс",
                UiTheme.BtnDanger,
                UiTheme.TextPrimary,
                10.5f,
                HandleClearLastAreaClicked,
                false);
            UiFactory.SetLayout(clearBtn.GameObject, flexibleWidth: 0.95f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);

            _statusBannerLabel = UiFactory.CreateLabel(
                rightCol,
                "Готово к генерации.",
                10.5f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "StatusLabel");
            UiFactory.FixHeight(_statusBannerLabel.gameObject, 28f);
        }

        private void BuildCompactTabBar(RectTransform parent)
        {
            var tabBar = UiFactory.CreateRect("CompactTabBar", parent);
            UiFactory.AddHorizontalLayout(tabBar.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(tabBar.gameObject, 26f);

            _tabReliefBtn = UiFactory.CreateButton(
                tabBar,
                "⛰ Рельеф и Шум",
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                11.5f,
                () => SwitchTab(SettingsTab.ReliefAndNoise),
                true);
            UiFactory.AddBorder(_tabReliefBtn.GameObject, UiTheme.BorderGold, 1f);
            UiFactory.SetLayout(_tabReliefBtn.GameObject, flexibleWidth: 1f, minHeight: 26f, preferredHeight: 26f, flexibleHeight: 0f);

            _tabBiomesBtn = UiFactory.CreateButton(
                tabBar,
                "🌿 Биомы (9)",
                UiTheme.BtnDefault,
                UiTheme.TextSecondary,
                11.5f,
                () => SwitchTab(SettingsTab.BiomesAndBlending),
                true);
            UiFactory.AddBorder(_tabBiomesBtn.GameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.SetLayout(_tabBiomesBtn.GameObject, flexibleWidth: 1f, minHeight: 26f, preferredHeight: 26f, flexibleHeight: 0f);

            _tabPlacementBtn = UiFactory.CreateButton(
                tabBar,
                "📐 Слои и Спавн",
                UiTheme.BtnDefault,
                UiTheme.TextSecondary,
                11.5f,
                () => SwitchTab(SettingsTab.PlacementAndLayers),
                true);
            UiFactory.AddBorder(_tabPlacementBtn.GameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.SetLayout(_tabPlacementBtn.GameObject, flexibleWidth: 1f, minHeight: 26f, preferredHeight: 26f, flexibleHeight: 0f);
        }

        private void BuildScrollableSettingsArea(RectTransform parent)
        {
            var scrollHost = UiFactory.CreateRect("ScrollHost", parent);
            UiFactory.AddBackground(scrollHost.gameObject, UiTheme.SidebarBg, false);
            UiFactory.AddBorder(scrollHost.gameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.SetLayout(scrollHost.gameObject, flexibleWidth: 1f, flexibleHeight: 1f, minHeight: 260f);

            var scroll = UiFactory.CreateVerticalScrollView(scrollHost, out var contentRt, "SettingsScroll");
            UiFactory.Stretch(scroll.GetComponent<RectTransform>(), 3f, 3f, 3f, 3f);

            var reliefRt = UiFactory.CreateRect("TabReliefContainer", contentRt);
            UiFactory.AddVerticalLayout(reliefRt.gameObject, 5f, new RectOffset(2, 2, 2, 4), TextAnchor.UpperLeft, true, false);
            _tabReliefContainer = reliefRt.gameObject;

            var biomesRt = UiFactory.CreateRect("TabBiomesContainer", contentRt);
            UiFactory.AddVerticalLayout(biomesRt.gameObject, 5f, new RectOffset(2, 2, 2, 4), TextAnchor.UpperLeft, true, false);
            _tabBiomesContainer = biomesRt.gameObject;

            var placeRt = UiFactory.CreateRect("TabPlacementContainer", contentRt);
            UiFactory.AddVerticalLayout(placeRt.gameObject, 5f, new RectOffset(2, 2, 2, 4), TextAnchor.UpperLeft, true, false);
            _tabPlacementContainer = placeRt.gameObject;

            BuildReliefTabContent(reliefRt);
            BuildBiomesTabContent(biomesRt);
            BuildPlacementAndLayersTabContent(placeRt);

            SwitchTab(SettingsTab.ReliefAndNoise);
        }

        private void BuildReliefTabContent(RectTransform parent)
        {
            // Card 1: Seed & Grid Size (up to 128x128 2x2 = 256x256 1x1 tiles)
            var sizeCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "SizeAndSeedCard");

            var seedRow = UiFactory.CreateRect("SeedRow", sizeCard);
            UiFactory.AddHorizontalLayout(seedRow.gameObject, 5f, null, TextAnchor.MiddleLeft, false, false);
            UiFactory.FixHeight(seedRow.gameObject, 24f);

            var seedLbl = UiFactory.CreateLabel(seedRow, "Зерно (Seed):", 11.5f, UiTheme.Gold, true);
            UiFactory.FixSize(seedLbl.gameObject, 84f, 24f);

            _seedInput = UiFactory.CreateInputField(seedRow, "1337", 11.5f, false, 11, "SeedInput");
            UiFactory.SetLayout(_seedInput.gameObject, flexibleWidth: 1f, minWidth: 90f, minHeight: 24f, preferredHeight: 24f, flexibleHeight: 0f);
            _seedInput.onEndEdit.AddListener(raw =>
            {
                if (_suppressCallbacks) return;
                if (int.TryParse(raw.Trim(), out int parsed))
                    _settings.Seed = parsed;
                else
                    _settings.Seed = Math.Abs(raw.GetHashCode());
                OnSettingsMutated(immediate: true);
            });

            var randSeedBtn = UiFactory.CreateButton(
                seedRow,
                "🎲 Случайный",
                UiTheme.BtnDefault,
                UiTheme.Gold,
                11f,
                RollRandomSeed,
                true);
            UiFactory.FixSize(randSeedBtn.GameObject, 102f, 24f);

            // Quick size presets up to 128x128 (256x256 1x1)
            var sizePresetsRow = UiFactory.CreateRect("SizePresetsRow", sizeCard);
            UiFactory.AddHorizontalLayout(sizePresetsRow.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(sizePresetsRow.gameObject, 22f);

            int[] presetSizes = { 16, 32, 64, 96, 128 };
            for (int i = 0; i < presetSizes.Length; i++)
            {
                int sz = presetSizes[i];
                var btn = UiFactory.CreateButton(
                    sizePresetsRow,
                    $"{sz * 2}×{sz * 2}",
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    10.5f,
                    () =>
                    {
                        _settings.GridWidth2x2 = sz;
                        _settings.GridDepth2x2 = sz;
                        SyncControlsFromSettings();
                        OnSettingsMutated(immediate: true);
                    });
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);
                _sizePresetButtons[sz] = btn;
            }

            _widthSlider = UiFactory.CreateLabeledSlider(
                sizeCard,
                "Ширина X (ячеек 2×2 / тайлов 1×1)",
                TerrainGenSettings.MinGridSize2x2,
                TerrainGenSettings.MaxGridSize2x2,
                _settings.GridWidth2x2,
                true,
                v => $"{Mathf.RoundToInt(v)} ({Mathf.RoundToInt(v) * 2} тайл.)",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.GridWidth2x2 = Mathf.RoundToInt(v);
                    UpdateSizePresetHighlights();
                    OnSettingsMutated();
                },
                stepSize: 2f);

            _depthSlider = UiFactory.CreateLabeledSlider(
                sizeCard,
                "Глубина Z (ячеек 2×2 / тайлов 1×1)",
                TerrainGenSettings.MinGridSize2x2,
                TerrainGenSettings.MaxGridSize2x2,
                _settings.GridDepth2x2,
                true,
                v => $"{Mathf.RoundToInt(v)} ({Mathf.RoundToInt(v) * 2} тайл.)",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.GridDepth2x2 = Mathf.RoundToInt(v);
                    UpdateSizePresetHighlights();
                    OnSettingsMutated();
                },
                stepSize: 2f);

            // Card 2: Relief Profile Presets (compact 2x3 grid of 23px buttons)
            var profileCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "ProfileCard");
            var profTitle = UiFactory.CreateLabel(profileCard, "ФОРМА РЕЛЬЕФА (ПРЕСЕТЫ)", 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(profTitle.gameObject, 15f);

            var profRow1 = UiFactory.CreateRect("ProfileRow1", profileCard);
            UiFactory.AddHorizontalLayout(profRow1.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(profRow1.gameObject, 23f);

            var profRow2 = UiFactory.CreateRect("ProfileRow2", profileCard);
            UiFactory.AddHorizontalLayout(profRow2.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(profRow2.gameObject, 23f);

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
                    10.5f,
                    () =>
                    {
                        _settings.ApplyReliefPreset(p);
                        SyncControlsFromSettings();
                        OnSettingsMutated(immediate: true);
                    },
                    true);
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);
                _profileButtons[p] = btn;
            }

            // Card 3: All 8 Perlin Noise & Elevation Sliders
            var noiseCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "NoiseSlidersCard");
            var noiseTitle = UiFactory.CreateLabel(noiseCard, "НАСТРОЙКА ВЫСОТЫ И ШУМА ПЕРЛИНА", 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(noiseTitle.gameObject, 15f);

            _maxElevationSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Амплитуда рельефа (Макс. высота)",
                0f,
                32f,
                _settings.MaxElevationSteps,
                true,
                v =>
                {
                    int steps = Mathf.RoundToInt(v);
                    return steps == 0 ? "0 (Плоско)" : $"{steps} сл. ({steps * 0.5f:0.0} ед.)";
                },
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.MaxElevationSteps = Mathf.RoundToInt(v);
                    if (_settings.WaterLevelStep > _settings.MaxElevationSteps)
                        _settings.WaterLevelStep = _settings.MaxElevationSteps;
                    OnSettingsMutated();
                },
                stepSize: 1f);

            _noiseScaleSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Масштаб волн шума (Scale)",
                3f,
                128f,
                _settings.NoiseScale,
                false,
                v => $"{v:0.0}",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.NoiseScale = v;
                    OnSettingsMutated();
                },
                stepSize: 1f);

            _octavesSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Октавы детализации (Octaves)",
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
                },
                stepSize: 1f);

            _persistenceSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Персистентность (Persistence)",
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
                },
                stepSize: 0.05f);

            _lacunaritySlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Лакунарность (Lacunarity)",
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
                },
                stepSize: 0.05f);

            _warpSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Искривление линий (Domain Warp)",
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
                },
                stepSize: 0.05f);

            _curvePowerSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Профиль склонов (<1 плато, >1 пики)",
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
                },
                stepSize: 0.05f);

            _terraceSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                "Ступени террас (0 = плавный склон)",
                0f,
                12f,
                _settings.TerraceSteps,
                true,
                v => Mathf.RoundToInt(v) == 0 ? "Выкл" : $"{Mathf.RoundToInt(v)} ступ.",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.TerraceSteps = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                },
                stepSize: 1f);
        }

        private void BuildBiomesTabContent(RectTransform parent)
        {
            // Card 1: Biome Blending Mode (compact 2x3 grid of 23px buttons)
            var modeCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "BlendModeCard");
            var modeTitle = UiFactory.CreateLabel(modeCard, "РЕЖИМ ВЫБОРА И СМЕШИВАНИЯ БИОМОВ", 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(modeTitle.gameObject, 15f);

            var modeRow1 = UiFactory.CreateRect("ModeRow1", modeCard);
            UiFactory.AddHorizontalLayout(modeRow1.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(modeRow1.gameObject, 23f);

            var modeRow2 = UiFactory.CreateRect("ModeRow2", modeCard);
            UiFactory.AddHorizontalLayout(modeRow2.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(modeRow2.gameObject, 23f);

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
                    10.5f,
                    () =>
                    {
                        _settings.BlendMode = m;
                        SyncControlsFromSettings();
                        OnSettingsMutated(immediate: true);
                    },
                    true);
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);
                _blendModeButtons[m] = btn;
            }

            // Card 2: Blending Parameters (placed right below mode selector for instant slider access!)
            var blendSlidersRt = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "BlendSlidersCard");
            _blendSlidersCard = blendSlidersRt.gameObject;
            var blendTitle = UiFactory.CreateLabel(blendSlidersRt, "ПАРАМЕТРЫ СМЕШИВАНИЯ И ГРАНИЦ", 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(blendTitle.gameObject, 15f);

            _biomeBalanceSlider = UiFactory.CreateLabeledSlider(
                blendSlidersRt,
                "Баланс биомов (А ↔ Б)",
                0f,
                1f,
                _settings.BiomeMixBalance,
                false,
                v =>
                {
                    int pctB = Mathf.RoundToInt(v * 100f);
                    return $"А:{100 - pctB}% / Б:{pctB}%";
                },
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.BiomeMixBalance = v;
                    OnSettingsMutated();
                },
                stepSize: 0.05f);

            _biomeScaleSlider = UiFactory.CreateLabeledSlider(
                blendSlidersRt,
                "Масштаб пятен биомов (Biome Scale)",
                3f,
                128f,
                _settings.BiomeNoiseScale,
                false,
                v => $"{v:0.0}",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.BiomeNoiseScale = v;
                    OnSettingsMutated();
                },
                stepSize: 1f);

            _biomeSharpnessSlider = UiFactory.CreateLabeledSlider(
                blendSlidersRt,
                "Резкость границы (0% мягко .. 100% чётко)",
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
                },
                stepSize: 0.05f);

            var gradBlockRt = UiFactory.CreateRect("GradientAngleBlock", blendSlidersRt);
            _gradientAngleBlock = gradBlockRt.gameObject;
            UiFactory.AddVerticalLayout(_gradientAngleBlock, 3f, null, TextAnchor.UpperLeft, true, false);

            _gradientAngleSlider = UiFactory.CreateLabeledSlider(
                gradBlockRt,
                "Угол фронта (Биом А → Биом Б)",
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
                },
                stepSize: 15f);

            // Card 3: Primary Biome (Biome A)
            var primaryCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "PrimaryBiomeCard");
            var primTitle = UiFactory.CreateLabel(primaryCard, "ОСНОВНОЙ БИОМ (БИОМ А — ТАЙЛЫ 2×2)", 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(primTitle.gameObject, 15f);

            BuildBiomeGridSelector(
                primaryCard,
                _primaryBiomeButtons,
                selected =>
                {
                    _settings.PrimaryBiome = selected;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                });

            _primaryBiomeDescLabel = UiFactory.CreateLabel(
                primaryCard,
                "",
                10.5f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "PrimaryBiomeDesc");
            UiFactory.FixHeight(_primaryBiomeDescLabel.gameObject, 28f);

            // Card 4: Secondary Biome (Biome B)
            var secondaryRt = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "SecondaryBiomeCard");
            _secondaryBiomeCard = secondaryRt.gameObject;

            var secHeaderRow = UiFactory.CreateRect("SecHeaderRow", secondaryRt);
            UiFactory.AddHorizontalLayout(secHeaderRow.gameObject, 4f, null, TextAnchor.MiddleLeft, false, false);
            UiFactory.FixHeight(secHeaderRow.gameObject, 20f);

            var secTitle = UiFactory.CreateLabel(secHeaderRow, "ВТОРИЧНЫЙ БИОМ (БИОМ Б)", 11f, UiTheme.Gold, true);
            UiFactory.SetLayout(secTitle.gameObject, flexibleWidth: 1f, minHeight: 20f);

            var swapBiomesBtn = UiFactory.CreateButton(
                secHeaderRow,
                "⇄ Поменять А/Б",
                UiTheme.BtnDefault,
                UiTheme.Gold,
                10f,
                () =>
                {
                    BiomeId tmp = _settings.PrimaryBiome;
                    _settings.PrimaryBiome = _settings.SecondaryBiome;
                    _settings.SecondaryBiome = tmp;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                },
                true);
            UiFactory.FixSize(swapBiomesBtn.GameObject, 108f, 20f);

            BuildBiomeGridSelector(
                secondaryRt,
                _secondaryBiomeButtons,
                selected =>
                {
                    _settings.SecondaryBiome = selected;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                });

            _secondaryBiomeDescLabel = UiFactory.CreateLabel(
                secondaryRt,
                "",
                10.5f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "SecondaryBiomeDesc");
            UiFactory.FixHeight(_secondaryBiomeDescLabel.gameObject, 28f);

            // Card 5: Multi-Biome Climate Toggles
            var multiRt = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "MultiBiomeCard");
            _multiBiomeCard = multiRt.gameObject;
            var multiTitle = UiFactory.CreateLabel(multiRt, "АКТИВНЫЕ БИОМЫ КЛИМАТА", 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(multiTitle.gameObject, 15f);

            var multiPresetsRow = UiFactory.CreateRect("MultiPresetsRow", multiRt);
            UiFactory.AddHorizontalLayout(multiPresetsRow.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(multiPresetsRow.gameObject, 22f);

            CreateMultiBiomePresetButton(multiPresetsRow, "Стандарт", TerrainGenSettings.DefaultMultiBiomeMask);
            CreateMultiBiomePresetButton(
                multiPresetsRow,
                "Север",
                (1u << (int)BiomeId.Snow) | (1u << (int)BiomeId.RockyHighlands) | (1u << (int)BiomeId.Grassland));
            CreateMultiBiomePresetButton(
                multiPresetsRow,
                "Тропики",
                (1u << (int)BiomeId.Jungle) | (1u << (int)BiomeId.Swamp) | (1u << (int)BiomeId.AncientRuins) | (1u << (int)BiomeId.Grassland));
            CreateMultiBiomePresetButton(
                multiPresetsRow,
                "Тьма",
                (1u << (int)BiomeId.Volcanic) | (1u << (int)BiomeId.Aberration) | (1u << (int)BiomeId.Swamp) | (1u << (int)BiomeId.AncientRuins));

            BuildBiomeGridSelector(
                multiRt,
                _multiBiomeToggleButtons,
                toggled =>
                {
                    bool currentlyOn = _settings.IsBiomeEnabledInMultiMode(toggled);
                    _settings.SetBiomeEnabledInMultiMode(toggled, !currentlyOn);
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                });
        }

        private void BuildPlacementAndLayersTabContent(RectTransform parent)
        {
            // Card 1: Under-Slab Gap Sealing & Water
            var optCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 5f, new RectOffset(8, 8, 6, 6), "SurfaceOptCard");
            var optTitle = UiFactory.CreateLabel(optCard, "ЗАКРЫТИЕ ПРОСВЕТОВ (ПОДПОРКИ 2×2) И ВОДА", 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(optTitle.gameObject, 15f);

            _fillGapsToggleBtn = UiFactory.CreateButton(
                optCard,
                "[✓] Ставить подпорные слабы 2×2 под перепадами высот (без дыр)",
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                11f,
                () =>
                {
                    _settings.FillVerticalGaps = !_settings.FillVerticalGaps;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                },
                false,
                TextAlignmentOptions.MidlineLeft);
            UiFactory.FixHeight(_fillGapsToggleBtn.GameObject, 24f);

            _overlapLayersSlider = UiFactory.CreateLabeledSlider(
                optCard,
                "Слоёв подпорки под перепадом в 1 слаб (Overlap)",
                1f,
                4f,
                _settings.UnderSlabOverlapLayers,
                true,
                v => $"{Mathf.RoundToInt(v)} сл.",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.UnderSlabOverlapLayers = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                },
                stepSize: 1f);

            _maxStackCapSlider = UiFactory.CreateLabeledSlider(
                optCard,
                "Макс. высота стопки колонны на крутых скалах",
                2f,
                32f,
                _settings.MaxColumnStackCap,
                true,
                v => $"{Mathf.RoundToInt(v)} сл.",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.MaxColumnStackCap = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                },
                stepSize: 1f);

            _waterToggleBtn = UiFactory.CreateButton(
                optCard,
                "[ ] Заполнять низины тайлами воды 2×2 (Water Level)",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                11f,
                () =>
                {
                    _settings.EnableWaterLevel = !_settings.EnableWaterLevel;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                },
                false,
                TextAlignmentOptions.MidlineLeft);
            UiFactory.FixHeight(_waterToggleBtn.GameObject, 24f);

            _waterLevelSlider = UiFactory.CreateLabeledSlider(
                optCard,
                "Уровень воды (в слоях по 0.5 ед.)",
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
                },
                stepSize: 1f);

            _randomRotToggleBtn = UiFactory.CreateButton(
                optCard,
                "[✓] Случайный поворот тайлов 2×2 (0° / 90° / 180° / 270°)",
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                11f,
                () =>
                {
                    _settings.RandomizeTileRotation = !_settings.RandomizeTileRotation;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                },
                false,
                TextAlignmentOptions.MidlineLeft);
            UiFactory.FixHeight(_randomRotToggleBtn.GameObject, 24f);

            // Card 2: Placement Origin & Auto-Clear
            var originCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 5f, new RectOffset(8, 8, 6, 6), "OriginCard");
            var origTitle = UiFactory.CreateLabel(originCard, "ТОЧКА СПАВНА НА ДОСКЕ TALESPIRE", 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(origTitle.gameObject, 15f);

            var originModeRow = UiFactory.CreateRect("OriginModeRow", originCard);
            UiFactory.AddHorizontalLayout(originModeRow.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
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
            UiFactory.SetLayout(_placeAtCameraBtn.GameObject, flexibleWidth: 1f, minHeight: 24f, preferredHeight: 24f, flexibleHeight: 0f);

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
            UiFactory.SetLayout(_placeAtCustomBtn.GameObject, flexibleWidth: 1f, minHeight: 24f, preferredHeight: 24f, flexibleHeight: 0f);

            var coordsRowRt = UiFactory.CreateRect("CustomCoordsRow", originCard);
            _customCoordsRow = coordsRowRt.gameObject;
            UiFactory.AddHorizontalLayout(_customCoordsRow, 4f, null, TextAnchor.MiddleLeft, false, false);
            UiFactory.FixHeight(_customCoordsRow, 24f);

            _coordXInput = CreateCoordInput(coordsRowRt, "X", v => _settings.CustomOriginX = v);
            _coordYInput = CreateCoordInput(coordsRowRt, "Y", v => _settings.CustomOriginY = v);
            _coordZInput = CreateCoordInput(coordsRowRt, "Z", v => _settings.CustomOriginZ = v);

            var snapCamBtn = UiFactory.CreateButton(
                coordsRowRt,
                "📍 Из камеры",
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                10.5f,
                CaptureCameraCoordsIntoCustom,
                false);
            UiFactory.FixSize(snapCamBtn.GameObject, 84f, 24f);

            _clearBeforePlaceToggleBtn = UiFactory.CreateButton(
                originCard,
                "[ ] Очищать целевую область перед постройкой",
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
        }

        private TMP_InputField CreateCoordInput(Transform parent, string axisLabel, Action<float> onParsed)
        {
            var input = UiFactory.CreateInputField(parent, axisLabel, 11f, false, 8, $"Coord_{axisLabel}");
            UiFactory.SetLayout(input.gameObject, flexibleWidth: 1f, minWidth: 52f, minHeight: 24f, preferredHeight: 24f, flexibleHeight: 0f);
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

        private void CreateMultiBiomePresetButton(Transform parent, string label, uint mask)
        {
            var btn = UiFactory.CreateButton(
                parent,
                label,
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                10f,
                () =>
                {
                    _settings.MultiBiomeEnabledMask = mask;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                });
            UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);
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
                    UiFactory.AddHorizontalLayout(currentRow.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
                    UiFactory.FixHeight(currentRow.gameObject, 24f);
                }

                BiomeDefinition def = allBiomes[i];
                BiomeId id = def.Id;
                var btn = UiFactory.CreateButton(
                    currentRow,
                    def.ShortNameRu,
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    10.5f,
                    () => onBiomeClicked?.Invoke(id),
                    true,
                    TextAlignmentOptions.MidlineLeft,
                    $"BiomeBtn_{id}");
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 24f, preferredHeight: 24f, flexibleHeight: 0f);

                var swatchRt = UiFactory.CreateRect("ColorSwatch", btn.GameObject.transform);
                swatchRt.anchorMin = new Vector2(0f, 0f);
                swatchRt.anchorMax = new Vector2(0f, 1f);
                swatchRt.pivot = new Vector2(0f, 0.5f);
                swatchRt.anchoredPosition = new Vector2(3f, 0f);
                swatchRt.sizeDelta = new Vector2(4f, -6f);
                UiFactory.AddBackground(
                    swatchRt.gameObject,
                    new Color(def.AccentColor.R / 255f, def.AccentColor.G / 255f, def.AccentColor.B / 255f, 1f),
                    false);

                btn.Label.rectTransform.offsetMin = new Vector2(11f, 1f);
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
            cornerRt.sizeDelta = new Vector2(16f, 16f);

            UiFactory.AddBackground(cornerRt.gameObject, new Color(0.85f, 0.65f, 0.28f, 0.22f), true);
            var lbl = UiFactory.CreateLabel(cornerRt, "◢", 10f, UiTheme.Gold, false, TextAlignmentOptions.BottomRight, false);
            UiFactory.Stretch(lbl.rectTransform, 0f, 0f, 2f, 0f);

            var resize = cornerRt.gameObject.AddComponent<WindowResizeHandle>();
            resize.TargetWindow = rootRt;
        }

        private void SwitchTab(SettingsTab tab)
        {
            _activeTab = tab;

            if (_tabReliefContainer != null)
                _tabReliefContainer.SetActive(tab == SettingsTab.ReliefAndNoise);
            if (_tabBiomesContainer != null)
                _tabBiomesContainer.SetActive(tab == SettingsTab.BiomesAndBlending);
            if (_tabPlacementContainer != null)
                _tabPlacementContainer.SetActive(tab == SettingsTab.PlacementAndLayers);

            HighlightTabBtn(_tabReliefBtn, tab == SettingsTab.ReliefAndNoise);
            HighlightTabBtn(_tabBiomesBtn, tab == SettingsTab.BiomesAndBlending);
            HighlightTabBtn(_tabPlacementBtn, tab == SettingsTab.PlacementAndLayers);
        }

        private static void HighlightTabBtn(StyledButton btn, bool active)
        {
            if (btn == null) return;
            UiFactory.ApplyButtonColor(btn.Button, active ? UiTheme.BtnActiveTab : UiTheme.BtnDefault);
            btn.Label.color = active ? UiTheme.Gold : UiTheme.TextSecondary;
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
            OnSettingsMutated(immediate: true);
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
            SetStatus($"Координаты камеры: ({cam.x:0}, {cam.y:0.#}, {cam.z:0}).", UiTheme.Teal);
        }

        private void SyncControlsFromSettings()
        {
            _suppressCallbacks = true;
            try
            {
                _settings.ClampAndValidate();

                if (_seedInput != null)
                    _seedInput.SetTextWithoutNotify(_settings.Seed.ToString(CultureInfo.InvariantCulture));

                SetSlider(_widthSlider, _settings.GridWidth2x2, $"{_settings.GridWidth2x2} ({_settings.GridWidth2x2 * 2} тайл.)");
                SetSlider(_depthSlider, _settings.GridDepth2x2, $"{_settings.GridDepth2x2} ({_settings.GridDepth2x2 * 2} тайл.)");
                UpdateSizePresetHighlights();

                foreach (var kv in _profileButtons)
                    HighlightToggleBtn(kv.Value, kv.Key == _settings.Profile);

                SetSlider(
                    _maxElevationSlider,
                    _settings.MaxElevationSteps,
                    _settings.MaxElevationSteps == 0
                        ? "0 (Плоско)"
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
                    _settings.TerraceSteps == 0 ? "Выкл" : $"{_settings.TerraceSteps} ступ.");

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
                    kv.Value.Label.text = enabled ? $"✓ {bDef.ShortNameRu}" : bDef.ShortNameRu;
                    HighlightToggleBtn(kv.Value, enabled);
                }

                if (_biomeBalanceSlider != null)
                {
                    _biomeBalanceSlider.Root.SetActive(isDual);
                    int pctB = Mathf.RoundToInt(_settings.BiomeMixBalance * 100f);
                    SetSlider(_biomeBalanceSlider, _settings.BiomeMixBalance, $"А:{100 - pctB}% / Б:{pctB}%");
                }

                SetSlider(_biomeScaleSlider, _settings.BiomeNoiseScale, $"{_settings.BiomeNoiseScale:0.0}");
                SetSlider(_biomeSharpnessSlider, _settings.BiomeTransitionSharpness, $"{Mathf.RoundToInt(_settings.BiomeTransitionSharpness * 100f)}%");

                if (_gradientAngleBlock != null)
                {
                    _gradientAngleBlock.SetActive(_settings.BlendMode == BiomeBlendMode.DualGradient);
                    SetSlider(_gradientAngleSlider, _settings.GradientAngleDegrees, $"{Mathf.RoundToInt(_settings.GradientAngleDegrees)}°");
                }

                // Tab 3: Layers & Placement
                if (_fillGapsToggleBtn != null)
                {
                    _fillGapsToggleBtn.Label.text = _settings.FillVerticalGaps
                        ? "[✓] Ставить подпорные слабы 2×2 под перепадами высот (без дыр)"
                        : "[ ] Только 1 верхний тайл 2×2 на колонку (без подпорок)";
                    HighlightToggleBtn(_fillGapsToggleBtn, _settings.FillVerticalGaps);
                }
                if (_overlapLayersSlider != null)
                {
                    _overlapLayersSlider.Root.SetActive(_settings.FillVerticalGaps);
                    SetSlider(_overlapLayersSlider, _settings.UnderSlabOverlapLayers, $"{_settings.UnderSlabOverlapLayers} сл.");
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
                    ? "[✓] Очищать целевую область перед постройкой"
                    : "[ ] Не очищать область перед постройкой";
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
            sb.Append(def.NameRu).Append(": ");
            for (int i = 0; i < def.Tiles.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(def.Tiles[i].DisplayNameRu);
            }
            return sb.ToString();
        }

        private void OnSettingsMutated(bool immediate = false)
        {
            _onSaveSettings?.Invoke();
            if (immediate || (_settings.GridWidth2x2 * _settings.GridDepth2x2 <= 2304))
            {
                _previewDirty = false;
                RebuildTerrainAndPreviewImmediate();
            }
            else
            {
                _previewDirty = true;
                _nextPreviewRebuildTime = Time.unscaledTime + 0.04f;
            }
        }

        private void RebuildTerrainAndPreviewImmediate()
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
                    $"Сетка: <b>{r.Width2x2}×{r.Depth2x2}</b> (2×2) = <b>{r.WorldWidthUnits:0}×{r.WorldDepthUnits:0}</b> тайлов 1×1\n" +
                    $"Слабов 2×2: <b>{r.TotalPlacedTileCount}</b> шт. | Высота: <b>{minH:0.0}..{maxH:0.0}</b> ед.";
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

                var sb = new StringBuilder();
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
            if (_currentResult == null || _previewDirty)
            {
                _previewDirty = false;
                RebuildTerrainAndPreviewImmediate();
            }

            if (TaleSpireTerrainBridge.TryPlaceTerrainOnBoard(_currentResult, _settings, _logger, out string msg))
                SetStatus(msg, UiTheme.Emerald);
            else
                SetStatus(msg, UiTheme.Amber);
        }

        private void HandleSpawnToHandClicked()
        {
            if (_currentResult == null || _previewDirty)
            {
                _previewDirty = false;
                RebuildTerrainAndPreviewImmediate();
            }

            if (TaleSpireTerrainBridge.TrySpawnTerrainToHand(_currentResult, _logger, out string msg))
                SetStatus(msg, UiTheme.Teal);
            else
                SetStatus(msg, UiTheme.Amber);
        }

        private void HandleCopySlabClicked()
        {
            if (_currentResult == null || _previewDirty)
            {
                _previewDirty = false;
                RebuildTerrainAndPreviewImmediate();
            }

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
