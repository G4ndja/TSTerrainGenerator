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
            WaterAndShores = 2,
            Roads = 3,
            Details = 4,
            PlacementAndLayers = 5
        }

        private TerrainGenSettings _settings;
        private TerrainPaintOverlay _paintOverlay;
        private ManualLogSource _logger;
        private Action _onCloseRequested;
        private Action _onSaveSettings;
        private Action<PaintToolMode?> _onOpenExpandedMap;
        private Action<TerrainGenerationResult, Texture2D, PreviewRenderMode> _onTerrainUpdated;
        private Action _onSettingsChangedForModal;
        private Action _onToggleLanguage;

        private TerrainGenerationResult _currentResult;
        private PreviewRenderMode _previewMode = PreviewRenderMode.BiomeAndRelief;
        private SettingsTab _activeTab = SettingsTab.ReliefAndNoise;
        private ScrollRect _settingsScroll;
        private bool _suppressCallbacks;
        private bool _previewDirty;
        private float _nextPreviewRebuildTime;
        private bool _settingsSaveDirty;
        private float _nextSettingsSaveTime;
        private RgbColor[] _previewRgbBuffer;
        private Color32[] _previewColorBuffer;

        public TerrainGenerationResult CurrentResult => _currentResult;
        public Texture2D PreviewTexture => _previewTexture;
        public PreviewRenderMode CurrentPreviewMode => _previewMode;

        // Top Dashboard: Preview Texture, Expanded Map Trigger & Brush Status Badge
        private Texture2D _previewTexture;
        private RectTransform _previewMapBox;
        private RawImage _previewRawImage;
        private StyledButton _prevModeReliefBtn;
        private StyledButton _prevModeHeightBtn;
        private StyledButton _prevModeBiomeBtn;
        private GameObject _brushActiveBadgeGroup;
        private TextMeshProUGUI _brushActiveBadgeLabel;
        private TextMeshProUGUI _statsSummaryLabel;
        private TextMeshProUGUI _biomeBreakdownLabel;
        private TextMeshProUGUI _statusBannerLabel;

        // Compact Tab Switcher (26px height, 6 tabs)
        private StyledButton _tabReliefBtn;
        private StyledButton _tabBiomesBtn;
        private StyledButton _tabWaterBtn;
        private StyledButton _tabRoadsBtn;
        private StyledButton _tabDetailsBtn;
        private StyledButton _tabPlacementBtn;
        private GameObject _tabReliefContainer;
        private GameObject _tabBiomesContainer;
        private GameObject _tabWaterContainer;
        private GameObject _tabRoadsContainer;
        private GameObject _tabDetailsContainer;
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

        // Tab 3: Medieval Roads (2x2 built-in Medieval Fantasy tiles — type/material picker lives in left Map Editor)
        private StyledButton _enableRoadsToggleBtn;
        private Image _roadStyleSwatchImage;
        private TextMeshProUGUI _roadStyleSummaryLabel;
        private readonly Dictionary<AutoRoadLayout, StyledButton> _autoRoadLayoutButtons = new Dictionary<AutoRoadLayout, StyledButton>();
        private LabeledSliderControl _roadWidthSlider;
        private LabeledSliderControl _roadElevationOffsetSlider;
        private LabeledSliderControl _roadShoulderBlendSlider;
        private LabeledSliderControl _roadSlopeAvoidanceSlider;
        private LabeledSliderControl _roadMeanderSlider;
        private StyledButton _roadSmoothProfileToggleBtn;
        private StyledButton _roadBridgesToggleBtn;
        private GameObject _bridgeStyleRowGo;
        private readonly Dictionary<BridgeStyle, StyledButton> _bridgeStyleButtons = new Dictionary<BridgeStyle, StyledButton>();

        // Tab 4: Biome Details / Props (Medieval Fantasy trees, flora, rocks, debris)
        private StyledButton _enablePropsToggleBtn;
        private LabeledSliderControl _maxPropsPerCellSlider;
        private Image _propPerfBannerBg;
        private Outline _propPerfBannerBorder;
        private TextMeshProUGUI _propPerfBannerLabel;
        private LabeledSliderControl _propGlobalDensitySlider;
        private readonly Dictionary<int, StyledButton> _propPresetButtons = new Dictionary<int, StyledButton>();
        private LabeledSliderControl _treesPerCellSlider;
        private LabeledSliderControl _grassPerCellSlider;
        private LabeledSliderControl _rocksPerCellSlider;
        private LabeledSliderControl _debrisPerCellSlider;
        private StyledButton _propsAvoidSteepSlopesToggleBtn;
        private StyledButton _showPropsOnPreviewToggleBtn;
        private Outline _detailsStatsBoxBorder;
        private TextMeshProUGUI _detailsStatsLabel;

        // Tab 3: Water, Rivers, Lakes & Shoreline Blending
        private readonly Dictionary<AutoWaterPreset, StyledButton> _waterPresetButtons = new Dictionary<AutoWaterPreset, StyledButton>();
        private GameObject _riverDirectionGroup;
        private readonly Dictionary<RiverFlowDirection, StyledButton> _riverDirectionButtons = new Dictionary<RiverFlowDirection, StyledButton>();
        private LabeledSliderControl _riverWidthSlider;
        private LabeledSliderControl _shoreBlendSlider;
        private StyledButton _blendShoreTilesToggleBtn;
        private StyledButton _waterToggleBtn;
        private LabeledSliderControl _waterLevelSlider;

        // Tab 6: Gap-Sealing Layers, Rotation & Placement Origin
        private StyledButton _fillGapsToggleBtn;
        private LabeledSliderControl _overlapLayersSlider;
        private LabeledSliderControl _maxStackCapSlider;
        private StyledButton _randomRotToggleBtn;
        private StyledButton _placeAtCameraBtn;
        private StyledButton _placeAtCustomBtn;
        private GameObject _customCoordsRow;
        private TMP_InputField _coordXInput;
        private TMP_InputField _coordYInput;
        private TMP_InputField _coordZInput;
        private StyledButton _clearBeforePlaceToggleBtn;
        private TextMeshProUGUI _liveAssetBudgetLabel;
        private int _lastObservedLiveAssets = -1;
        private bool _wasPendingChunks;

        public void Initialize(
            TerrainGenSettings settings,
            TerrainPaintOverlay paintOverlay,
            ManualLogSource logger,
            Action onCloseRequested,
            Action onSaveSettings,
            Action<PaintToolMode?> onOpenExpandedMap = null,
            Action<TerrainGenerationResult, Texture2D, PreviewRenderMode> onTerrainUpdated = null,
            Action onSettingsChangedForModal = null,
            Action onToggleLanguage = null)
        {
            _settings = settings ?? new TerrainGenSettings();
            _settings.ClampAndValidate();
            _paintOverlay = paintOverlay ?? new TerrainPaintOverlay(_settings.GridWidth2x2, _settings.GridDepth2x2);
            _paintOverlay.EnsureSize(_settings.GridWidth2x2, _settings.GridDepth2x2);
            _logger = logger;
            _onCloseRequested = onCloseRequested;
            _onSaveSettings = onSaveSettings;
            _onOpenExpandedMap = onOpenExpandedMap;
            _onTerrainUpdated = onTerrainUpdated;
            _onSettingsChangedForModal = onSettingsChangedForModal;
            _onToggleLanguage = onToggleLanguage;

            BuildUi();
            SyncControlsFromSettings();
            RebuildTerrainAndPreviewImmediate();
        }

        public void RebuildForLanguageChange()
        {
            var rootRt = GetComponent<RectTransform>();
            if (rootRt == null)
                return;

            SettingsTab savedTab = _activeTab;
            PreviewRenderMode savedMode = _previewMode;
            float savedScroll = _settingsScroll != null ? _settingsScroll.verticalNormalizedPosition : 1f;

            _sizePresetButtons.Clear();
            _profileButtons.Clear();
            _blendModeButtons.Clear();
            _primaryBiomeButtons.Clear();
            _secondaryBiomeButtons.Clear();
            _multiBiomeToggleButtons.Clear();
            _autoRoadLayoutButtons.Clear();
            _bridgeStyleButtons.Clear();
            _propPresetButtons.Clear();
            _waterPresetButtons.Clear();
            _riverDirectionButtons.Clear();

            for (int i = rootRt.childCount - 1; i >= 0; i--)
            {
                var child = rootRt.GetChild(i);
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }

            BuildUi();
            _previewMode = savedMode;
            if (_previewRawImage != null && _previewTexture != null)
                _previewRawImage.texture = _previewTexture;

            SyncControlsFromSettings();
            SwitchTab(savedTab);
            RefreshPreviewTexture();
            RefreshStatsLabels();
            UpdateBoardStatusIfIdle();

            LayoutRebuilder.ForceRebuildLayoutImmediate(rootRt);
            if (_settingsScroll != null)
                _settingsScroll.verticalNormalizedPosition = savedScroll;
        }

        public void OnWindowOpened()
        {
            SyncControlsFromSettings();
            if (_currentResult == null)
                RebuildTerrainAndPreviewImmediate();
            UpdateBoardStatusIfIdle();
        }

        public void SyncFromExternalSettings(bool rebuildPreview)
        {
            _settings.ClampAndValidate();
            ScheduleSettingsSave();
            SyncControlsFromSettings();

            if (rebuildPreview)
            {
                _previewDirty = false;
                RebuildTerrainAndPreviewImmediate();
            }
        }

        public void OnPaintOverlayMutatedFromModal()
        {
            // Brush strokes only mutate TerrainPaintOverlay, not settings JSON — skip disk save & 6-tab UI re-sync!
            _previewDirty = false;
            RebuildTerrainAndPreviewImmediate();
        }

        public void SetPreviewModeFromExternal(PreviewRenderMode mode)
        {
            _previewMode = mode;
            UpdatePreviewModeButtonHighlights();
            RefreshPreviewTexture();
            NotifyTerrainUpdated();
        }

        public void EnsureResultUpToDate()
        {
            if (_currentResult == null || _previewDirty)
            {
                _previewDirty = false;
                RebuildTerrainAndPreviewImmediate();
            }
        }

        public bool GenerateTerrainOnBoard(out string message)
        {
            return GenerateTerrainOnBoard(out message, out _);
        }

        public bool GenerateTerrainOnBoard(out string message, out Color statusColor)
        {
            EnsureResultUpToDate();

            bool ok = TaleSpireTerrainBridge.TryPlaceTerrainOnBoard(_currentResult, _settings, _logger, out message);
            RefreshLiveAssetBudgetLabel();

            if (ok)
            {
                int live = TaleSpireTerrainBridge.EstimatedLiveAssets;
                if (live >= TaleSpireTerrainBridge.HardLiveAssetSafetyLimit)
                {
                    statusColor = new Color(1.0f, 0.44f, 0.36f, 1f);
                    message = Loc.IsEn
                        ? $"{message} ⚠ ~{live:N0} obj. on board — clear old terrain!"
                        : $"{message} ⚠ На доске ~{live:N0} об. — очистите старый ландшафт!";
                }
                else if (live >= TaleSpireTerrainBridge.SoftLiveAssetWarningThreshold)
                {
                    statusColor = UiTheme.Amber;
                    message = Loc.IsEn
                        ? $"{message} ⚠ ~{live:N0} obj. on board — clearing recommended."
                        : $"{message} ⚠ На доске ~{live:N0} об. — рекомендуется очистка.";
                }
                else
                {
                    statusColor = UiTheme.Emerald;
                }
            }
            else
            {
                statusColor = TaleSpireTerrainBridge.EstimatedLiveAssets >= TaleSpireTerrainBridge.HardLiveAssetSafetyLimit
                    ? new Color(1.0f, 0.44f, 0.36f, 1f)
                    : UiTheme.Amber;
            }

            SetStatus(message, statusColor);
            return ok;
        }

        private void ScheduleSettingsSave()
        {
            _settingsSaveDirty = true;
            _nextSettingsSaveTime = Time.unscaledTime + 0.5f;
        }

        private void FlushSettingsSaveIfDirty()
        {
            if (!_settingsSaveDirty)
                return;
            _settingsSaveDirty = false;
            _onSaveSettings?.Invoke();
        }

        private void OnDisable()
        {
            FlushSettingsSaveIfDirty();
        }

        private void Update()
        {
            if (_previewDirty && Time.unscaledTime >= _nextPreviewRebuildTime)
            {
                _previewDirty = false;
                RebuildTerrainAndPreviewImmediate();
            }

            if (_settingsSaveDirty && Time.unscaledTime >= _nextSettingsSaveTime)
            {
                FlushSettingsSaveIfDirty();
            }

            int liveNow = TaleSpireTerrainBridge.EstimatedLiveAssets;
            bool pendingNow = TaleSpireTerrainBridge.HasPendingChunks;
            if (liveNow != _lastObservedLiveAssets || pendingNow != _wasPendingChunks)
            {
                bool finishedPasting = _wasPendingChunks && !pendingNow;
                _lastObservedLiveAssets = liveNow;
                _wasPendingChunks = pendingNow;
                RefreshLiveAssetBudgetLabel();

                if (finishedPasting && liveNow >= TaleSpireTerrainBridge.SoftLiveAssetWarningThreshold)
                {
                    Color warnCol = liveNow >= TaleSpireTerrainBridge.HardLiveAssetSafetyLimit
                        ? new Color(1.0f, 0.44f, 0.36f, 1f)
                        : UiTheme.Amber;
                    SetStatus(
                        Loc.IsEn
                            ? $"⚠ ~{liveNow:N0} obj. on board — clear old terrain (🗑 Clear) before generating again."
                            : $"⚠ На доске ~{liveNow:N0} об. — очистите старый ландшафт (🗑 Сброс) перед новой генерацией.",
                        warnCol);
                }
            }
        }

        private void OnDestroy()
        {
            FlushSettingsSaveIfDirty();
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
            UiFactory.AddHorizontalLayout(barRt.gameObject, 5f, new RectOffset(8, 6, 3, 3), TextAnchor.MiddleLeft, false, false);

            var drag = barRt.gameObject.AddComponent<WindowDragHandle>();
            drag.TargetWindow = GetComponent<RectTransform>();

            var badge = UiFactory.CreateRect("Badge", barRt);
            UiFactory.AddBackground(badge.gameObject, UiTheme.GoldBg, false);
            UiFactory.AddBorder(badge.gameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixSize(badge.gameObject, 34f, 22f);
            var badgeLbl = UiFactory.CreateLabel(badge, "2×2", 11f, UiTheme.Gold, true, TextAlignmentOptions.Center, false);
            UiFactory.Stretch(badgeLbl.rectTransform);

            var titleLbl = UiFactory.CreateLabel(
                barRt,
                Loc.Tr("TERRAIN GENERATOR", "ГЕНЕРАТОР ЛАНДШАФТА"),
                12f,
                UiTheme.TextPrimary,
                true,
                TextAlignmentOptions.MidlineLeft,
                false,
                "WindowTitle");
            UiFactory.SetLayout(titleLbl.gameObject, flexibleWidth: 1f, minHeight: 22f);

            string langBtnText = Loc.IsEn
                ? "🌐 <b><color=#F0C362>EN</color></b> <color=#8A95AA>| RU</color>"
                : "🌐 <color=#8A95AA>EN |</color> <b><color=#F0C362>RU</color></b>";
            var langSwitchBtn = UiFactory.CreateButton(
                barRt,
                langBtnText,
                UiTheme.BtnActiveTab,
                UiTheme.TextPrimary,
                10.5f,
                HandleLanguageToggleClicked,
                false,
                TextAlignmentOptions.Center,
                "LanguageSwitchBtn");
            UiFactory.AddBorder(langSwitchBtn.GameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixSize(langSwitchBtn.GameObject, 72f, 24f);

            var seedQuickBtn = UiFactory.CreateButton(
                barRt,
                Loc.Tr("🎲 Seed", "🎲 Сид"),
                UiTheme.BtnDefault,
                UiTheme.Gold,
                11f,
                RollRandomSeed,
                true,
                TextAlignmentOptions.Center,
                "QuickRandomSeedBtn");
            UiFactory.FixSize(seedQuickBtn.GameObject, 64f, 24f);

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

        private void HandleLanguageToggleClicked()
        {
            if (_onToggleLanguage != null)
            {
                _onToggleLanguage.Invoke();
            }
            else
            {
                Loc.Current = Loc.IsEn ? UiLanguage.Russian : UiLanguage.English;
                if (_settings != null)
                    _settings.Language = Loc.Current;
                _onSaveSettings?.Invoke();
                RebuildForLanguageChange();
            }
        }

        private void BuildCompactTopDashboard(RectTransform parent)
        {
            var dashCard = UiFactory.CreateRect("TopDashboardCard", parent);
            UiFactory.AddBackground(dashCard.gameObject, UiTheme.SidebarBg, false);
            UiFactory.AddBorder(dashCard.gameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.FixHeight(dashCard.gameObject, 198f);
            UiFactory.AddVerticalLayout(dashCard.gameObject, 5f, new RectOffset(7, 7, 6, 6), TextAnchor.UpperLeft, true, false);

            // Top row: mini-map preview column (left) + stats & generation actions column (right)
            var mainRow = UiFactory.CreateRect("DashMainRow", dashCard);
            UiFactory.FixHeight(mainRow.gameObject, 157f);
            UiFactory.AddHorizontalLayout(mainRow.gameObject, 7f, null, TextAnchor.UpperLeft, false, false);

            // Left: Clickable 122x116 Preview + compact 20px mode buttons underneath
            var leftCol = UiFactory.CreateRect("PreviewCol", mainRow);
            UiFactory.FixSize(leftCol.gameObject, 122f, 157f);
            UiFactory.AddVerticalLayout(leftCol.gameObject, 4f, null, TextAnchor.UpperCenter, true, false);

            var previewFrame = UiFactory.CreateRect("PreviewFrame", leftCol);
            var frameBg = UiFactory.AddBackground(previewFrame.gameObject, Color.white, true);
            UiFactory.AddBorder(previewFrame.gameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixSize(previewFrame.gameObject, 122f, 116f);

            var previewClickBtn = previewFrame.gameObject.AddComponent<Button>();
            previewClickBtn.targetGraphic = frameBg;
            previewClickBtn.transition = Selectable.Transition.ColorTint;
            UiFactory.ApplyButtonColor(previewClickBtn, new Color(0.04f, 0.05f, 0.07f, 1f), forceInstant: true);
            var previewNav = previewClickBtn.navigation;
            previewNav.mode = Navigation.Mode.None;
            previewClickBtn.navigation = previewNav;
            previewClickBtn.onClick.AddListener(() => _onOpenExpandedMap?.Invoke(null));

            _previewMapBox = UiFactory.CreateRect("PreviewAspectBox", previewFrame);
            _previewMapBox.anchorMin = new Vector2(0.5f, 0.5f);
            _previewMapBox.anchorMax = new Vector2(0.5f, 0.5f);
            _previewMapBox.pivot = new Vector2(0.5f, 0.5f);
            _previewMapBox.anchoredPosition = Vector2.zero;
            _previewMapBox.sizeDelta = new Vector2(110f, 110f);
            UiFactory.AddBorder(_previewMapBox.gameObject, UiTheme.BorderSubtle, 1f);

            var rawGo = UiFactory.CreateRect("PreviewRawImage", _previewMapBox);
            UiFactory.Stretch(rawGo, 1f, 1f, 1f, 1f);
            _previewRawImage = rawGo.gameObject.AddComponent<RawImage>();
            _previewRawImage.raycastTarget = false;

            var zoomHintRt = UiFactory.CreateRect("PreviewZoomHint", previewFrame);
            zoomHintRt.anchorMin = new Vector2(1f, 0f);
            zoomHintRt.anchorMax = new Vector2(1f, 0f);
            zoomHintRt.pivot = new Vector2(1f, 0f);
            zoomHintRt.anchoredPosition = new Vector2(-3f, 3f);
            zoomHintRt.sizeDelta = new Vector2(18f, 16f);
            UiFactory.AddBackground(zoomHintRt.gameObject, new Color(0.06f, 0.08f, 0.12f, 0.84f), false);
            UiFactory.AddBorder(zoomHintRt.gameObject, UiTheme.BorderGold, 1f);
            var zoomHintLbl = UiFactory.CreateLabel(zoomHintRt, "🔍", 9.5f, UiTheme.Gold, false, TextAlignmentOptions.Center, false, "ZoomHintIcon");
            UiFactory.Stretch(zoomHintLbl.rectTransform);

            // Cardinal North badge ("N" / "С") on preview top edge matching TaleSpire's board Compass
            var northHintRt = UiFactory.CreateRect("PreviewCompassNorthBadge", previewFrame);
            northHintRt.anchorMin = new Vector2(0.5f, 1f);
            northHintRt.anchorMax = new Vector2(0.5f, 1f);
            northHintRt.pivot = new Vector2(0.5f, 1f);
            northHintRt.anchoredPosition = new Vector2(0f, -2f);
            northHintRt.sizeDelta = new Vector2(16f, 13f);
            UiFactory.AddBackground(northHintRt.gameObject, new Color(0.05f, 0.07f, 0.11f, 0.78f), false);
            var northLbl = UiFactory.CreateLabel(northHintRt, Loc.Tr("N", "С"), 8.5f, UiTheme.Gold, true, TextAlignmentOptions.Center, false, "PreviewNorthLbl");
            UiFactory.Stretch(northLbl.rectTransform);

            var modeRow = UiFactory.CreateRect("PreviewModeRow", leftCol);
            UiFactory.AddHorizontalLayout(modeRow.gameObject, 2f, null, TextAnchor.MiddleCenter, true, false);
            UiFactory.FixHeight(modeRow.gameObject, 20f);

            _prevModeReliefBtn = UiFactory.CreateButton(
                modeRow,
                Loc.Tr("Relief", "Рельеф"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                9.5f,
                () => SetPreviewMode(PreviewRenderMode.BiomeAndRelief),
                true);
            UiFactory.SetLayout(_prevModeReliefBtn.GameObject, flexibleWidth: 1f, minHeight: 20f, preferredHeight: 20f, flexibleHeight: 0f);

            _prevModeHeightBtn = UiFactory.CreateButton(
                modeRow,
                Loc.Tr("Hgt", "Выс."),
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                9.5f,
                () => SetPreviewMode(PreviewRenderMode.Heightmap),
                false);
            UiFactory.SetLayout(_prevModeHeightBtn.GameObject, flexibleWidth: 0.8f, minHeight: 20f, preferredHeight: 20f, flexibleHeight: 0f);

            _prevModeBiomeBtn = UiFactory.CreateButton(
                modeRow,
                Loc.Tr("Biome", "Биом"),
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                9.5f,
                () => SetPreviewMode(PreviewRenderMode.BiomeMask),
                false);
            UiFactory.SetLayout(_prevModeBiomeBtn.GameObject, flexibleWidth: 0.8f, minHeight: 20f, preferredHeight: 20f, flexibleHeight: 0f);

            // Right: Stats summary + Generate buttons + Status line
            var rightCol = UiFactory.CreateRect("ActionsCol", mainRow);
            UiFactory.SetLayout(rightCol.gameObject, flexibleWidth: 1f, minHeight: 157f, preferredHeight: 157f, flexibleHeight: 0f);
            UiFactory.AddVerticalLayout(rightCol.gameObject, 4f, null, TextAnchor.UpperLeft, true, false);

            _statsSummaryLabel = UiFactory.CreateLabel(
                rightCol,
                Loc.Tr("Grid: 32×32 (2×2) = 64×64 u.", "Сетка: 32×32 (2×2) = 64×64 ед."),
                11f,
                UiTheme.TextPrimary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "StatsSummary");
            UiFactory.FixHeight(_statsSummaryLabel.gameObject, 30f);

            _biomeBreakdownLabel = UiFactory.CreateLabel(
                rightCol,
                Loc.Tr("Meadows 100%", "Луга 100%"),
                10.5f,
                UiTheme.Gold,
                false,
                TextAlignmentOptions.MidlineLeft,
                false,
                "BiomeBreakdown");
            UiFactory.FixHeight(_biomeBreakdownLabel.gameObject, 16f);

            var generateOnBoardBtn = UiFactory.CreateButton(
                rightCol,
                Loc.Tr("⚡ GENERATE ON BOARD", "⚡ СГЕНЕРИРОВАТЬ НА СТОЛ"),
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
                Loc.Tr("✋ Hand", "✋ Курсор"),
                UiTheme.BtnPrimaryTeal,
                UiTheme.TextPrimary,
                10.5f,
                HandleSpawnToHandClicked,
                true);
            UiFactory.SetLayout(handBtn.GameObject, flexibleWidth: 1.05f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);

            var copyBtn = UiFactory.CreateButton(
                toolRow,
                Loc.Tr("📋 Slab", "📋 Код"),
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                10.5f,
                HandleCopySlabClicked,
                false);
            UiFactory.SetLayout(copyBtn.GameObject, flexibleWidth: 0.85f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);

            var undoBtn = UiFactory.CreateButton(
                toolRow,
                Loc.Tr("↩ Undo", "↩ Откат"),
                UiTheme.BtnDefault,
                UiTheme.TextSecondary,
                10.5f,
                HandleUndoClicked,
                false);
            UiFactory.SetLayout(undoBtn.GameObject, flexibleWidth: 0.9f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);

            var clearBtn = UiFactory.CreateButton(
                toolRow,
                Loc.Tr("🗑 Clear", "🗑 Сброс"),
                UiTheme.BtnDanger,
                UiTheme.TextPrimary,
                10.5f,
                HandleClearLastAreaClicked,
                false);
            UiFactory.SetLayout(clearBtn.GameObject, flexibleWidth: 0.95f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);

            _statusBannerLabel = UiFactory.CreateLabel(
                rightCol,
                Loc.Tr("Ready to generate.", "Готово к генерации."),
                10.0f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "StatusLabel");
            _statusBannerLabel.enableAutoSizing = true;
            _statusBannerLabel.fontSizeMin = 8.0f;
            _statusBannerLabel.fontSizeMax = 10.2f;
            _statusBannerLabel.overflowMode = TextOverflowModes.Overflow;
            UiFactory.FixHeight(_statusBannerLabel.gameObject, 45f);

            // Bottom row: Expanded Map Editor trigger + Quick Water shortcut + Active Brush Edits badge
            var editorRow = UiFactory.CreateRect("MapEditorActionRow", dashCard);
            UiFactory.FixHeight(editorRow.gameObject, 24f);
            UiFactory.AddHorizontalLayout(editorRow.gameObject, 4f, null, TextAnchor.MiddleLeft, false, false);

            var expandMapBtn = UiFactory.CreateButton(
                editorRow,
                Loc.Tr("🔍 Expand / Paint Map", "🔍 Увеличить / Рисовать"),
                UiTheme.BtnPrimaryTeal,
                UiTheme.TextPrimary,
                10.5f,
                () => _onOpenExpandedMap?.Invoke(null),
                true,
                TextAlignmentOptions.Center,
                "OpenExpandedMapBtn");
            UiFactory.AddBorder(expandMapBtn.GameObject, UiTheme.BorderGold, 1f);
            UiFactory.SetLayout(expandMapBtn.GameObject, flexibleWidth: 1f, minHeight: 24f, preferredHeight: 24f, flexibleHeight: 0f);

            var quickWaterBtn = UiFactory.CreateButton(
                editorRow,
                Loc.Tr("🌊 Water", "🌊 Вода"),
                UiTheme.BtnDefault,
                UiTheme.Teal,
                10f,
                () => _onOpenExpandedMap?.Invoke(PaintToolMode.WaterPaint),
                true,
                TextAlignmentOptions.Center,
                "QuickWaterBrushBtn");
            UiFactory.AddBorder(quickWaterBtn.GameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.FixSize(quickWaterBtn.GameObject, 64f, 24f);

            var brushGroupRt = UiFactory.CreateRect("BrushActiveBadgeGroup", editorRow);
            _brushActiveBadgeGroup = brushGroupRt.gameObject;
            UiFactory.AddHorizontalLayout(_brushActiveBadgeGroup, 3f, null, TextAnchor.MiddleRight, false, false);
            UiFactory.FixSize(_brushActiveBadgeGroup, 143f, 24f);

            var badgePillRt = UiFactory.CreateRect("BrushActivePill", brushGroupRt);
            UiFactory.AddBackground(badgePillRt.gameObject, UiTheme.GoldBg, false);
            UiFactory.AddBorder(badgePillRt.gameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixSize(badgePillRt.gameObject, 92f, 24f);
            _brushActiveBadgeLabel = UiFactory.CreateLabel(
                badgePillRt,
                Loc.Tr("Brush: active", "Кисть: активна"),
                9.5f,
                UiTheme.Gold,
                true,
                TextAlignmentOptions.Center,
                false,
                "BrushActiveText");
            UiFactory.Stretch(_brushActiveBadgeLabel.rectTransform, 2f, 0f, 2f, 0f);

            var quickResetBrushBtn = UiFactory.CreateButton(
                brushGroupRt,
                Loc.Tr("✖ Reset", "✖ Сброс"),
                UiTheme.BtnDanger,
                UiTheme.TextPrimary,
                9.5f,
                HandleQuickResetBrushEditsClicked,
                true,
                TextAlignmentOptions.Center,
                "QuickResetBrushBtn");
            UiFactory.FixSize(quickResetBrushBtn.GameObject, 48f, 24f);

            _brushActiveBadgeGroup.SetActive(false);
        }

        private void BuildCompactTabBar(RectTransform parent)
        {
            var tabBar = UiFactory.CreateRect("CompactTabBar", parent);
            UiFactory.AddHorizontalLayout(tabBar.gameObject, 2f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(tabBar.gameObject, 26f);

            _tabReliefBtn = CreateCompactTabButton(tabBar, Loc.Tr("⛰Relief", "⛰Рельеф"), SettingsTab.ReliefAndNoise, active: true, "TabReliefBtn");
            _tabBiomesBtn = CreateCompactTabButton(tabBar, Loc.Tr("🌿Biomes", "🌿Биомы"), SettingsTab.BiomesAndBlending, active: false, "TabBiomesBtn");
            _tabWaterBtn = CreateCompactTabButton(tabBar, Loc.Tr("🌊Water", "🌊Вода"), SettingsTab.WaterAndShores, active: false, "TabWaterBtn");
            _tabRoadsBtn = CreateCompactTabButton(tabBar, Loc.Tr("🛣Roads", "🛣Дороги"), SettingsTab.Roads, active: false, "TabRoadsBtn");
            _tabDetailsBtn = CreateCompactTabButton(tabBar, Loc.Tr("🌲Props", "🌲Детали"), SettingsTab.Details, active: false, "TabDetailsBtn");
            _tabPlacementBtn = CreateCompactTabButton(tabBar, Loc.Tr("📐Layers", "📐Слои"), SettingsTab.PlacementAndLayers, active: false, "TabPlacementBtn");
        }

        private StyledButton CreateCompactTabButton(Transform parent, string label, SettingsTab tab, bool active, string name)
        {
            var btn = UiFactory.CreateButton(
                parent,
                label,
                active ? UiTheme.BtnActiveTab : UiTheme.BtnDefault,
                active ? UiTheme.Gold : UiTheme.TextSecondary,
                9.5f,
                () => SwitchTab(tab),
                true,
                TextAlignmentOptions.Center,
                name);
            UiFactory.AddBorder(btn.GameObject, active ? UiTheme.BorderGold : UiTheme.BorderSubtle, 1f);
            UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 26f, preferredHeight: 26f, flexibleHeight: 0f);
            UiFactory.Stretch(btn.Label.rectTransform, 2f, 1f, 2f, 1f);
            return btn;
        }

        private void BuildScrollableSettingsArea(RectTransform parent)
        {
            var scrollHost = UiFactory.CreateRect("ScrollHost", parent);
            UiFactory.AddBackground(scrollHost.gameObject, UiTheme.SidebarBg, false);
            UiFactory.AddBorder(scrollHost.gameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.SetLayout(scrollHost.gameObject, flexibleWidth: 1f, flexibleHeight: 1f, minHeight: 220f);

            var scroll = UiFactory.CreateVerticalScrollView(scrollHost, out var contentRt, "SettingsScroll");
            _settingsScroll = scroll;
            UiFactory.Stretch(scroll.GetComponent<RectTransform>(), 3f, 3f, 3f, 3f);

            var reliefRt = UiFactory.CreateRect("TabReliefContainer", contentRt);
            UiFactory.AddVerticalLayout(reliefRt.gameObject, 5f, new RectOffset(2, 2, 2, 4), TextAnchor.UpperLeft, true, false);
            _tabReliefContainer = reliefRt.gameObject;

            var biomesRt = UiFactory.CreateRect("TabBiomesContainer", contentRt);
            UiFactory.AddVerticalLayout(biomesRt.gameObject, 5f, new RectOffset(2, 2, 2, 4), TextAnchor.UpperLeft, true, false);
            _tabBiomesContainer = biomesRt.gameObject;

            var waterRt = UiFactory.CreateRect("TabWaterContainer", contentRt);
            UiFactory.AddVerticalLayout(waterRt.gameObject, 5f, new RectOffset(2, 2, 2, 4), TextAnchor.UpperLeft, true, false);
            _tabWaterContainer = waterRt.gameObject;

            var roadsRt = UiFactory.CreateRect("TabRoadsContainer", contentRt);
            UiFactory.AddVerticalLayout(roadsRt.gameObject, 5f, new RectOffset(2, 2, 2, 4), TextAnchor.UpperLeft, true, false);
            _tabRoadsContainer = roadsRt.gameObject;

            var detailsRt = UiFactory.CreateRect("TabDetailsContainer", contentRt);
            UiFactory.AddVerticalLayout(detailsRt.gameObject, 5f, new RectOffset(2, 2, 2, 4), TextAnchor.UpperLeft, true, false);
            _tabDetailsContainer = detailsRt.gameObject;

            var placeRt = UiFactory.CreateRect("TabPlacementContainer", contentRt);
            UiFactory.AddVerticalLayout(placeRt.gameObject, 5f, new RectOffset(2, 2, 2, 4), TextAnchor.UpperLeft, true, false);
            _tabPlacementContainer = placeRt.gameObject;

            BuildReliefTabContent(reliefRt);
            BuildBiomesTabContent(biomesRt);
            BuildWaterTabContent(waterRt);
            BuildRoadsTabContent(roadsRt);
            BuildDetailsTabContent(detailsRt);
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

            var seedLbl = UiFactory.CreateLabel(seedRow, Loc.Tr("Seed:", "Зерно (Seed):"), 11.5f, UiTheme.Gold, true);
            UiFactory.FixSize(seedLbl.gameObject, 84f, 24f);

            _seedInput = UiFactory.CreateInputField(seedRow, "1337", 11.5f, false, 11, "SeedInput");
            UiFactory.SetLayout(_seedInput.gameObject, flexibleWidth: 1f, minWidth: 90f, minHeight: 24f, preferredHeight: 24f, flexibleHeight: 0f);
            _seedInput.onEndEdit.AddListener(raw =>
            {
                if (_suppressCallbacks) return;
                string trimmed = raw != null ? raw.Trim() : string.Empty;
                if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                    _settings.Seed = parsed;
                else
                    _settings.Seed = ComputeDeterministicSeedHash(trimmed);
                _seedInput.SetTextWithoutNotify(_settings.Seed.ToString(CultureInfo.InvariantCulture));
                OnSettingsMutated(immediate: true);
            });

            var randSeedBtn = UiFactory.CreateButton(
                seedRow,
                Loc.Tr("🎲 Random", "🎲 Случайный"),
                UiTheme.BtnDefault,
                UiTheme.Gold,
                11f,
                RollRandomSeed,
                true);
            UiFactory.FixSize(randSeedBtn.GameObject, 102f, 24f);

            // Quick size presets up to 256x256 2x2 cells (= 512x512 standard 1x1 tiles!)
            var sizePresetsRow = UiFactory.CreateRect("SizePresetsRow", sizeCard);
            UiFactory.AddHorizontalLayout(sizePresetsRow.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(sizePresetsRow.gameObject, 22f);

            int[] presetSizes = { 32, 64, 128, 192, 256 };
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
                Loc.Tr("Width X (2×2 cells / 1×1 tiles)", "Ширина X (ячеек 2×2 / тайлов 1×1)"),
                TerrainGenSettings.MinGridSize2x2,
                TerrainGenSettings.MaxGridSize2x2,
                _settings.GridWidth2x2,
                true,
                v => Loc.Tr($"{Mathf.RoundToInt(v)} ({Mathf.RoundToInt(v) * 2} tiles)", $"{Mathf.RoundToInt(v)} ({Mathf.RoundToInt(v) * 2} тайл.)"),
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
                Loc.Tr("Depth Z (2×2 cells / 1×1 tiles)", "Глубина Z (ячеек 2×2 / тайлов 1×1)"),
                TerrainGenSettings.MinGridSize2x2,
                TerrainGenSettings.MaxGridSize2x2,
                _settings.GridDepth2x2,
                true,
                v => Loc.Tr($"{Mathf.RoundToInt(v)} ({Mathf.RoundToInt(v) * 2} tiles)", $"{Mathf.RoundToInt(v)} ({Mathf.RoundToInt(v) * 2} тайл.)"),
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
            var profTitle = UiFactory.CreateLabel(profileCard, Loc.Tr("RELIEF SHAPE (PRESETS)", "ФОРМА РЕЛЬЕФА (ПРЕСЕТЫ)"), 11f, UiTheme.Gold, true);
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
            var noiseTitle = UiFactory.CreateLabel(noiseCard, Loc.Tr("ELEVATION & PERLIN NOISE", "НАСТРОЙКА ВЫСОТЫ И ШУМА ПЕРЛИНА"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(noiseTitle.gameObject, 15f);

            _maxElevationSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                Loc.Tr("Relief Amplitude (Max Height)", "Амплитуда рельефа (Макс. высота)"),
                0f,
                32f,
                _settings.MaxElevationSteps,
                true,
                v =>
                {
                    int steps = Mathf.RoundToInt(v);
                    return steps == 0
                        ? Loc.Tr("0 (Flat)", "0 (Плоско)")
                        : Loc.Tr($"{steps} sl. ({steps * 0.5f:0.0} u.)", $"{steps} сл. ({steps * 0.5f:0.0} ед.)");
                },
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.MaxElevationSteps = Mathf.RoundToInt(v);
                    if (_settings.WaterLevelStep > _settings.MaxElevationSteps)
                    {
                        _settings.WaterLevelStep = _settings.MaxElevationSteps;
                        _suppressCallbacks = true;
                        try { SyncWaterControls(); } finally { _suppressCallbacks = false; }
                    }
                    OnSettingsMutated();
                },
                stepSize: 1f);

            _noiseScaleSlider = UiFactory.CreateLabeledSlider(
                noiseCard,
                Loc.Tr("Noise Scale (Wave Size)", "Масштаб волн шума (Scale)"),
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
                Loc.Tr("Detail Octaves", "Октавы детализации (Octaves)"),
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
                Loc.Tr("Persistence (Roughness)", "Персистентность (Persistence)"),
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
                Loc.Tr("Lacunarity", "Лакунарность (Lacunarity)"),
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
                Loc.Tr("Domain Warp (Curvature)", "Искривление линий (Domain Warp)"),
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
                Loc.Tr("Slope Profile (<1 plateau, >1 peaks)", "Профиль склонов (<1 плато, >1 пики)"),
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
                Loc.Tr("Terrace Steps (0 = smooth slope)", "Ступени террас (0 = плавный склон)"),
                0f,
                12f,
                _settings.TerraceSteps,
                true,
                v => Mathf.RoundToInt(v) == 0 ? Loc.Tr("Off", "Выкл") : Loc.Tr($"{Mathf.RoundToInt(v)} steps", $"{Mathf.RoundToInt(v)} ступ."),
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
            var modeTitle = UiFactory.CreateLabel(modeCard, Loc.Tr("BIOME SELECTION & BLENDING MODE", "РЕЖИМ ВЫБОРА И СМЕШИВАНИЯ БИОМОВ"), 11f, UiTheme.Gold, true);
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
            var blendTitle = UiFactory.CreateLabel(blendSlidersRt, Loc.Tr("BLENDING & BORDER PARAMETERS", "ПАРАМЕТРЫ СМЕШИВАНИЯ И ГРАНИЦ"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(blendTitle.gameObject, 15f);

            _biomeBalanceSlider = UiFactory.CreateLabeledSlider(
                blendSlidersRt,
                Loc.Tr("Biome Balance (A ↔ B)", "Баланс биомов (А ↔ Б)"),
                0f,
                1f,
                _settings.BiomeMixBalance,
                false,
                v =>
                {
                    int pctB = Mathf.RoundToInt(v * 100f);
                    return Loc.Tr($"A:{100 - pctB}% / B:{pctB}%", $"А:{100 - pctB}% / Б:{pctB}%");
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
                Loc.Tr("Biome Patch Scale", "Масштаб пятен биомов (Biome Scale)"),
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
                Loc.Tr("Border Sharpness (0% soft .. 100% crisp)", "Резкость границы (0% мягко .. 100% чётко)"),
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
                Loc.Tr("Front Angle (Biome A → Biome B)", "Угол фронта (Биом А → Биом Б)"),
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
            var primTitle = UiFactory.CreateLabel(primaryCard, Loc.Tr("PRIMARY BIOME (BIOME A — 2×2 TILES)", "ОСНОВНОЙ БИОМ (БИОМ А — ТАЙЛЫ 2×2)"), 11f, UiTheme.Gold, true);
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

            var secTitle = UiFactory.CreateLabel(secHeaderRow, Loc.Tr("SECONDARY BIOME (BIOME B)", "ВТОРИЧНЫЙ БИОМ (БИОМ Б)"), 11f, UiTheme.Gold, true);
            UiFactory.SetLayout(secTitle.gameObject, flexibleWidth: 1f, minHeight: 20f);

            var swapBiomesBtn = UiFactory.CreateButton(
                secHeaderRow,
                Loc.Tr("⇄ Swap A/B", "⇄ Поменять А/Б"),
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
            var multiTitle = UiFactory.CreateLabel(multiRt, Loc.Tr("ACTIVE CLIMATE BIOMES", "АКТИВНЫЕ БИОМЫ КЛИМАТА"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(multiTitle.gameObject, 15f);

            var multiPresetsRow = UiFactory.CreateRect("MultiPresetsRow", multiRt);
            UiFactory.AddHorizontalLayout(multiPresetsRow.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(multiPresetsRow.gameObject, 22f);

            CreateMultiBiomePresetButton(multiPresetsRow, Loc.Tr("Default", "Стандарт"), TerrainGenSettings.DefaultMultiBiomeMask);
            CreateMultiBiomePresetButton(
                multiPresetsRow,
                Loc.Tr("North", "Север"),
                (1u << (int)BiomeId.Snow) | (1u << (int)BiomeId.Taiga) | (1u << (int)BiomeId.Forest) | (1u << (int)BiomeId.RockyHighlands) | (1u << (int)BiomeId.Grassland));
            CreateMultiBiomePresetButton(
                multiPresetsRow,
                Loc.Tr("Tropics", "Тропики"),
                (1u << (int)BiomeId.Jungle) | (1u << (int)BiomeId.Swamp) | (1u << (int)BiomeId.AncientRuins) | (1u << (int)BiomeId.Grassland));
            CreateMultiBiomePresetButton(
                multiPresetsRow,
                Loc.Tr("Darklands", "Тьма"),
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

        private void BuildWaterTabContent(RectTransform parent)
        {
            // Card 1: One-Click Procedural Hydrology Presets & Flow Direction
            var presetCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "WaterPresetCard");
            var presetTitle = UiFactory.CreateLabel(presetCard, Loc.Tr("WATER BODIES & RIVERS (1-CLICK PRESETS)", "ВОДОЁМЫ И РЕКИ (ПРЕСЕТЫ В 1 КЛИК)"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(presetTitle.gameObject, 15f);

            var presetRow1 = UiFactory.CreateRect("WaterPresetRow1", presetCard);
            UiFactory.AddHorizontalLayout(presetRow1.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(presetRow1.gameObject, 24f);

            var presetRow2 = UiFactory.CreateRect("WaterPresetRow2", presetCard);
            UiFactory.AddHorizontalLayout(presetRow2.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(presetRow2.gameObject, 24f);

            var presetRow3 = UiFactory.CreateRect("WaterPresetRow3", presetCard);
            UiFactory.AddHorizontalLayout(presetRow3.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(presetRow3.gameObject, 24f);

            AutoWaterPreset[] waterPresets =
            {
                AutoWaterPreset.None,
                AutoWaterPreset.ThroughRiver,
                AutoWaterPreset.RiverAndTributaries,
                AutoWaterPreset.Lakeland,
                AutoWaterPreset.GreatLake,
                AutoWaterPreset.SeaCoast
            };

            for (int i = 0; i < waterPresets.Length; i++)
            {
                AutoWaterPreset wp = waterPresets[i];
                Transform rowParent = i < 2 ? presetRow1 : (i < 4 ? presetRow2 : presetRow3);
                var btn = UiFactory.CreateButton(
                    rowParent,
                    TerrainGenSettings.GetWaterPresetNameRu(wp),
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    10.5f,
                    () =>
                    {
                        _settings.WaterPreset = wp;
                        if (wp == AutoWaterPreset.SeaCoast && _settings.ShoreBlendCells < 9)
                            _settings.ShoreBlendCells = 9;
                        else if (wp == AutoWaterPreset.GreatLake && _settings.ShoreBlendCells < 7)
                            _settings.ShoreBlendCells = 7;
                        SyncControlsFromSettings();
                        OnSettingsMutated(immediate: true);
                    },
                    true,
                    TextAlignmentOptions.Center,
                    $"WaterPresetBtn_{wp}");
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 24f, preferredHeight: 24f, flexibleHeight: 0f);
                _waterPresetButtons[wp] = btn;
            }

            var dirGroupRt = UiFactory.CreateRect("RiverDirectionGroup", presetCard);
            _riverDirectionGroup = dirGroupRt.gameObject;
            UiFactory.AddVerticalLayout(_riverDirectionGroup, 4f, new RectOffset(0, 0, 2, 0), TextAnchor.UpperLeft, true, false);

            var dirTitle = UiFactory.CreateLabel(dirGroupRt, Loc.Tr("FLOW DIRECTION & VALLEY ROUTING", "НАПРАВЛЕНИЕ ТЕЧЕНИЯ И ОБХОД ХОЛМОВ"), 10.5f, UiTheme.Gold, true);
            UiFactory.FixHeight(dirTitle.gameObject, 14f);

            var dirRow = UiFactory.CreateRect("RiverDirectionRow", dirGroupRt);
            UiFactory.AddHorizontalLayout(dirRow.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(dirRow.gameObject, 23f);

            RiverFlowDirection[] dirs =
            {
                RiverFlowDirection.AutoByRelief,
                RiverFlowDirection.TopToBottom,
                RiverFlowDirection.Horizontal
            };

            for (int i = 0; i < dirs.Length; i++)
            {
                RiverFlowDirection fd = dirs[i];
                var btn = UiFactory.CreateButton(
                    dirRow,
                    TerrainGenSettings.GetRiverDirectionNameRu(fd),
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    10f,
                    () =>
                    {
                        _settings.RiverDirection = fd;
                        SyncControlsFromSettings();
                        OnSettingsMutated(immediate: true);
                    },
                    true,
                    TextAlignmentOptions.Center,
                    $"RiverDirBtn_{fd}");
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);
                _riverDirectionButtons[fd] = btn;
            }

            var valleyHint = UiFactory.CreateLabel(
                dirGroupRt,
                Loc.Tr(
                    "Rivers route around hills through low valleys. Great Lakes and Sea Coasts anchor along map borders with wide beaches and river mouths.",
                    "Реки огибают холмы по низинам. Большое озеро и море всегда располагаются на краю карты с широким берегом и устьем реки."),
                10f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "ValleyRoutingHint");
            UiFactory.FixHeight(valleyHint.gameObject, 30f);

            // Card 2: Channel Width, Shoreline Valley Width & Beach/Gravel Tile Blending
            var shoreCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "ShorelineTuningCard");
            var shoreTitle = UiFactory.CreateLabel(shoreCard, Loc.Tr("CHANNEL WIDTH, SLOPED BANKS & BEACHES", "РУСЛО, ПОЛОГИЕ БЕРЕГА И ОТМЕЛИ"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(shoreTitle.gameObject, 15f);

            _riverWidthSlider = UiFactory.CreateLabeledSlider(
                shoreCard,
                Loc.Tr("River Channel Width (2×2 cells = 2..8 u.)", "Ширина русла реки (яч. 2×2 = 2..8 ед.)"),
                1f,
                4f,
                _settings.RiverWidthCells,
                true,
                v =>
                {
                    int c = Mathf.RoundToInt(v);
                    return Loc.Tr($"{c} cells ({c * 2} u.)", $"{c} яч. ({c * 2} ед.)");
                },
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.RiverWidthCells = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                },
                stepSize: 1f);

            _shoreBlendSlider = UiFactory.CreateLabeledSlider(
                shoreCard,
                Loc.Tr("Sloped Bank / Beach & Dune Width", "Ширина пологого берега / пляжа и дюн"),
                1f,
                14f,
                _settings.ShoreBlendCells,
                true,
                v =>
                {
                    int c = Mathf.RoundToInt(v);
                    return Loc.Tr($"{c} cells ({c * 2} u.)", $"{c} яч. ({c * 2} ед.)");
                },
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.ShoreBlendCells = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                },
                stepSize: 1f);

            _blendShoreTilesToggleBtn = UiFactory.CreateButton(
                shoreCard,
                Loc.Tr("[✓] Shoreline tiles (sand, gravel, marsh)", "[✓] Прибрежные тайлы (песок, галька, топь у воды)"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                10.5f,
                () =>
                {
                    _settings.BlendShorelineTiles = !_settings.BlendShorelineTiles;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                },
                false,
                TextAlignmentOptions.MidlineLeft,
                "BlendShoreTilesToggleBtn");
            UiFactory.FixHeight(_blendShoreTilesToggleBtn.GameObject, 24f);

            var openWaterEditorBtn = UiFactory.CreateButton(
                shoreCard,
                Loc.Tr("🌊 Paint / edit streams, rivers & lakes", "🌊 Рисовать / править ручьи, реки и озёра кистью"),
                UiTheme.BtnPrimaryTeal,
                UiTheme.TextPrimary,
                10.5f,
                () => _onOpenExpandedMap?.Invoke(PaintToolMode.WaterPaint),
                true,
                TextAlignmentOptions.Center,
                "OpenWaterBrushFromTabBtn");
            UiFactory.AddBorder(openWaterEditorBtn.GameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixHeight(openWaterEditorBtn.GameObject, 26f);

            // Card 3: Global Lowland / Coastal Water Level
            var seaCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "GlobalWaterLevelCard");
            var seaTitle = UiFactory.CreateLabel(seaCard, Loc.Tr("LOWLAND FLOODING / SEA LEVEL", "ЗАТОПЛЕНИЕ НИЗИН / МОРЕ (ДЛЯ ОСТРОВОВ И БОЛОТ)"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(seaTitle.gameObject, 15f);

            _waterToggleBtn = UiFactory.CreateButton(
                seaCard,
                Loc.Tr("[ ] Flood global lowlands (Water Level)", "[ ] Заполнять глобальные низины водой (Water Level)"),
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                10.5f,
                () =>
                {
                    _settings.EnableWaterLevel = !_settings.EnableWaterLevel;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                },
                false,
                TextAlignmentOptions.MidlineLeft,
                "GlobalWaterToggleBtn");
            UiFactory.FixHeight(_waterToggleBtn.GameObject, 24f);

            _waterLevelSlider = UiFactory.CreateLabeledSlider(
                seaCard,
                Loc.Tr("Lowland Water Level (0.5 u. slabs)", "Уровень воды низин (в слоях по 0.5 ед.)"),
                0f,
                16f,
                _settings.WaterLevelStep,
                true,
                v => Loc.Tr($"{Mathf.RoundToInt(v)} sl. ({Mathf.RoundToInt(v) * 0.5f:0.0} u.)", $"{Mathf.RoundToInt(v)} сл. ({Mathf.RoundToInt(v) * 0.5f:0.0} ед.)"),
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.WaterLevelStep = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                },
                stepSize: 1f);
        }

        private void BuildRoadsTabContent(RectTransform parent)
        {
            // Card 1: Enable Roads & Auto-Road Layout (5 A* modes)
            var masterCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "RoadsMasterCard");
            var masterTitle = UiFactory.CreateLabel(masterCard, Loc.Tr("MEDIEVAL ROADS (2×2 TILES)", "СРЕДНЕВЕКОВЫЕ ДОРОГИ (ТАЙЛЫ 2×2)"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(masterTitle.gameObject, 15f);

            _enableRoadsToggleBtn = UiFactory.CreateButton(
                masterCard,
                Loc.Tr("[✓] Enable procedural / painted roads", "[✓] Включить процедурные / нарисованные дороги"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                11f,
                () =>
                {
                    _settings.EnableRoads = !_settings.EnableRoads;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                },
                false,
                TextAlignmentOptions.MidlineLeft,
                "EnableRoadsToggleBtn");
            UiFactory.FixHeight(_enableRoadsToggleBtn.GameObject, 24f);

            var layoutTitle = UiFactory.CreateLabel(masterCard, Loc.Tr("AUTO-ROAD LAYOUT (A* PATHFINDING)", "РЕЖИМ АВТОГЕНЕРАЦИИ ДОРОГ (A* ПО РЕЛЬЕФУ)"), 10.5f, UiTheme.Gold, true);
            UiFactory.FixHeight(layoutTitle.gameObject, 15f);

            var layoutRow1 = UiFactory.CreateRect("AutoRoadRow1", masterCard);
            UiFactory.AddHorizontalLayout(layoutRow1.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(layoutRow1.gameObject, 23f);

            var layoutRow2 = UiFactory.CreateRect("AutoRoadRow2", masterCard);
            UiFactory.AddHorizontalLayout(layoutRow2.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(layoutRow2.gameObject, 23f);

            AutoRoadLayout[] autoLayouts =
            {
                AutoRoadLayout.Disabled,
                AutoRoadLayout.SingleThroughRoad,
                AutoRoadLayout.Crossroads,
                AutoRoadLayout.ForkThreeWay,
                AutoRoadLayout.WindingValleyPath
            };

            for (int i = 0; i < autoLayouts.Length; i++)
            {
                AutoRoadLayout layout = autoLayouts[i];
                Transform rowParent = i < 3 ? layoutRow1 : layoutRow2;
                var btn = UiFactory.CreateButton(
                    rowParent,
                    RoadCatalog.GetAutoRoadLayoutNameRu(layout),
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    10.5f,
                    () =>
                    {
                        _settings.AutoRoadLayout = layout;
                        if (layout != AutoRoadLayout.Disabled)
                            _settings.EnableRoads = true;
                        SyncControlsFromSettings();
                        OnSettingsMutated(immediate: true);
                    },
                    true,
                    TextAlignmentOptions.Center,
                    $"AutoRoadBtn_{layout}");
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);
                _autoRoadLayoutButtons[layout] = btn;
            }

            // Card 2: Compact active Road Style Readout + Direct Map Editor Button
            var styleSummaryCard = UiFactory.CreateCard(parent, UiTheme.CardBgAlt, 5f, new RectOffset(8, 8, 6, 6), "RoadStyleSummaryCard");

            var summaryRow = UiFactory.CreateRect("RoadStyleSummaryRow", styleSummaryCard);
            UiFactory.AddHorizontalLayout(summaryRow.gameObject, 6f, null, TextAnchor.MiddleLeft, false, false);
            UiFactory.FixHeight(summaryRow.gameObject, 18f);

            var swatchRt = UiFactory.CreateRect("RoadStyleSwatch", summaryRow);
            UiFactory.FixSize(swatchRt.gameObject, 12f, 12f);
            _roadStyleSwatchImage = UiFactory.AddBackground(swatchRt.gameObject, UiTheme.Gold, false);
            UiFactory.AddBorder(swatchRt.gameObject, UiTheme.BorderGold, 1f);

            _roadStyleSummaryLabel = UiFactory.CreateLabel(
                summaryRow,
                Loc.Tr("Type: Country Road • Material: Gravel / Dirt", "Тип: Просёлочная • Материал: Гравий / Грунт"),
                10.5f,
                UiTheme.TextPrimary,
                false,
                TextAlignmentOptions.MidlineLeft,
                false,
                "RoadStyleSummaryLabel");
            UiFactory.SetLayout(_roadStyleSummaryLabel.gameObject, flexibleWidth: 1f, minHeight: 18f, preferredHeight: 18f, flexibleHeight: 0f);

            var openRoadPickerBtn = UiFactory.CreateButton(
                styleSummaryCard,
                Loc.Tr("🎨 Pick road type/material & paint roads", "🎨 Выбрать тип/материал и рисовать дорогу"),
                UiTheme.BtnPrimaryTeal,
                UiTheme.TextPrimary,
                11f,
                () =>
                {
                    if (!_settings.EnableRoads)
                    {
                        _settings.EnableRoads = true;
                        SyncControlsFromSettings();
                        OnSettingsMutated(immediate: true);
                    }
                    _onOpenExpandedMap?.Invoke(PaintToolMode.RoadPaint);
                },
                true,
                TextAlignmentOptions.Center,
                "OpenRoadStyleAndPaintBtn");
            UiFactory.AddBorder(openRoadPickerBtn.GameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixHeight(openRoadPickerBtn.GameObject, 26f);

            // Card 3: Road Geometry, Cut/Embankment, Shoulder Blend, Pathfinding & Toggles
            var tuningCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "RoadTuningCard");
            var tuningTitle = UiFactory.CreateLabel(tuningCard, Loc.Tr("ROAD PROFILE & PATHFINDING TUNING", "НАСТРОЙКА ПРОФИЛЯ И ПРОКЛАДКИ ДОРОГИ"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(tuningTitle.gameObject, 15f);

            _roadWidthSlider = UiFactory.CreateLabeledSlider(
                tuningCard,
                Loc.Tr("Road Width (2×2 cells = 2..6 u.)", "Ширина дороги (яч. 2×2 = 2..6 ед.)"),
                1f,
                3f,
                _settings.RoadWidthCells,
                true,
                v =>
                {
                    int c = Mathf.RoundToInt(v);
                    return Loc.Tr($"{c} cells ({c * 2} u.)", $"{c} яч. ({c * 2} ед.)");
                },
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.RoadWidthCells = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                },
                stepSize: 1f);

            _roadElevationOffsetSlider = UiFactory.CreateLabeledSlider(
                tuningCard,
                Loc.Tr("Cut / Embankment Offset", "Углубление / Насыпь"),
                -4f,
                4f,
                _settings.RoadElevationOffsetSteps,
                true,
                v => TerrainGenSettings.FormatRoadElevationOffsetRu(Mathf.RoundToInt(v)),
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.RoadElevationOffsetSteps = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                },
                stepSize: 1f);
            UiFactory.SetLayout(
                _roadElevationOffsetSlider.ValueLabel.gameObject,
                minWidth: 152f,
                preferredWidth: 168f,
                flexibleWidth: 0f,
                minHeight: 16f,
                preferredHeight: 16f,
                flexibleHeight: 0f);

            _roadShoulderBlendSlider = UiFactory.CreateLabeledSlider(
                tuningCard,
                Loc.Tr("Shoulder Blend Width", "Плавность обочин (Shoulder Blend)"),
                0f,
                5f,
                _settings.RoadShoulderBlendCells,
                true,
                v =>
                {
                    int c = Mathf.RoundToInt(v);
                    return c == 0
                        ? Loc.Tr("0 (Crisp edge)", "0 (Резкий край)")
                        : Loc.Tr($"{c} cells ({c * 2} u.)", $"{c} яч. ({c * 2} ед.)");
                },
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.RoadShoulderBlendCells = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                },
                stepSize: 1f);

            _roadSlopeAvoidanceSlider = UiFactory.CreateLabeledSlider(
                tuningCard,
                Loc.Tr("Steep Slope Avoidance", "Обход крутых склонов (Slope Avoidance)"),
                0f,
                1f,
                _settings.RoadSlopeAvoidance,
                false,
                v => $"{Mathf.RoundToInt(v * 100f)}%",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.RoadSlopeAvoidance = v;
                    OnSettingsMutated();
                },
                stepSize: 0.05f);

            _roadMeanderSlider = UiFactory.CreateLabeledSlider(
                tuningCard,
                Loc.Tr("Meander / Curvature", "Извилистость (Meander)"),
                0f,
                1f,
                _settings.RoadMeanderStrength,
                false,
                v => $"{Mathf.RoundToInt(v * 100f)}%",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.RoadMeanderStrength = v;
                    OnSettingsMutated();
                },
                stepSize: 0.05f);

            _roadSmoothProfileToggleBtn = UiFactory.CreateButton(
                tuningCard,
                Loc.Tr("[✓] Smooth elevation profile along road", "[✓] Сглаживать профиль высоты вдоль дороги"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                11f,
                () =>
                {
                    _settings.RoadSmoothProfile = !_settings.RoadSmoothProfile;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                },
                false,
                TextAlignmentOptions.MidlineLeft,
                "RoadSmoothProfileToggleBtn");
            UiFactory.FixHeight(_roadSmoothProfileToggleBtn.GameObject, 24f);

            _roadBridgesToggleBtn = UiFactory.CreateButton(
                tuningCard,
                Loc.Tr("[✓] Procedural 3D bridges over rivers & streams", "[✓] Процедурные 3D-мосты через реки и ручьи"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                11f,
                () =>
                {
                    _settings.RoadAllowBridgesOverWater = !_settings.RoadAllowBridgesOverWater;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                },
                false,
                TextAlignmentOptions.MidlineLeft,
                "RoadBridgesToggleBtn");
            UiFactory.FixHeight(_roadBridgesToggleBtn.GameObject, 24f);

            var bridgeStyleRow = UiFactory.CreateRect("BridgeStyleRow", tuningCard);
            _bridgeStyleRowGo = bridgeStyleRow.gameObject;
            UiFactory.AddHorizontalLayout(_bridgeStyleRowGo, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(_bridgeStyleRowGo, 22f);

            BridgeStyle[] bStyles = { BridgeStyle.AutoByRoad, BridgeStyle.Wooden, BridgeStyle.Stone };
            for (int i = 0; i < bStyles.Length; i++)
            {
                BridgeStyle bs = bStyles[i];
                var btn = UiFactory.CreateButton(
                    bridgeStyleRow,
                    TerrainGenSettings.GetBridgeStyleNameRu(bs),
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    10f,
                    () =>
                    {
                        _settings.RoadBridgeStyle = bs;
                        SyncControlsFromSettings();
                        OnSettingsMutated(immediate: true);
                    },
                    true,
                    TextAlignmentOptions.Center,
                    $"BridgeStyleBtn_{bs}");
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);
                _bridgeStyleButtons[bs] = btn;
            }
        }

        private void BuildDetailsTabContent(RectTransform parent)
        {
            // Card 1: Master Prop Toggle & Quick Paint Editor Launchers
            var masterCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "DetailsMasterCard");
            var masterTitle = UiFactory.CreateLabel(masterCard, Loc.Tr("BIOME PROPS & DETAILS (MEDIEVAL FANTASY)", "ДЕТАЛИЗАЦИЯ ПО БИОМАМ (MEDIEVAL FANTASY)"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(masterTitle.gameObject, 15f);

            _enablePropsToggleBtn = UiFactory.CreateButton(
                masterCard,
                Loc.Tr("[✓] Generate biome details (trees, flora, rocks, debris)", "[✓] Генерировать детали по биомам (деревья, трава, камни, мусор)"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                10.5f,
                () =>
                {
                    _settings.EnableProps = !_settings.EnableProps;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                },
                false,
                TextAlignmentOptions.MidlineLeft,
                "EnablePropsToggleBtn");
            UiFactory.FixHeight(_enablePropsToggleBtn.GameObject, 24f);

            var quickLaunchRow = UiFactory.CreateRect("DetailsQuickLaunchRow", masterCard);
            UiFactory.AddHorizontalLayout(quickLaunchRow.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(quickLaunchRow.gameObject, 25f);

            var paintPropsBtn = UiFactory.CreateButton(
                quickLaunchRow,
                Loc.Tr("🎨 Paint Details", "🎨 Рисовать детали"),
                UiTheme.BtnPrimaryTeal,
                UiTheme.TextPrimary,
                10.5f,
                () =>
                {
                    if (!_settings.EnableProps)
                    {
                        _settings.EnableProps = true;
                        SyncControlsFromSettings();
                        OnSettingsMutated(immediate: true);
                    }
                    _onOpenExpandedMap?.Invoke(PaintToolMode.PropPaint);
                },
                true,
                TextAlignmentOptions.Center,
                "QuickPaintPropsBtn");
            UiFactory.AddBorder(paintPropsBtn.GameObject, UiTheme.BorderGold, 1f);
            UiFactory.SetLayout(paintPropsBtn.GameObject, flexibleWidth: 1f, minHeight: 25f, preferredHeight: 25f, flexibleHeight: 0f);

            var paintWaterBtn = UiFactory.CreateButton(
                quickLaunchRow,
                Loc.Tr("🌊 Paint Water", "🌊 Рисовать воду"),
                UiTheme.BtnDefault,
                UiTheme.Teal,
                10.5f,
                () => _onOpenExpandedMap?.Invoke(PaintToolMode.WaterPaint),
                true,
                TextAlignmentOptions.Center,
                "QuickPaintWaterFromDetailsBtn");
            UiFactory.AddBorder(paintWaterBtn.GameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.SetLayout(paintWaterBtn.GameObject, flexibleWidth: 1f, minHeight: 25f, preferredHeight: 25f, flexibleHeight: 0f);

            // Card 2: Performance Limit, Dynamic FPS Warning Banner, Global Density & Quick Presets
            var perfCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "DetailsPerfCard");
            var perfTitle = UiFactory.CreateLabel(perfCard, Loc.Tr("PERFORMANCE & MAX PROPS PER 2×2 TILE", "ПРОИЗВОДИТЕЛЬНОСТЬ И ЛИМИТ НА ТАЙЛ 2×2"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(perfTitle.gameObject, 15f);

            _maxPropsPerCellSlider = UiFactory.CreateLabeledSlider(
                perfCard,
                Loc.Tr("Max Objects per 2×2 Tile", "Макс. объектов на тайл 2×2"),
                0f,
                8f,
                _settings.MaxPropsPerCell,
                true,
                v =>
                {
                    int cap = Mathf.RoundToInt(v);
                    return cap == 0 ? Loc.Tr("0 (Off)", "0 (Выкл)") : Loc.Tr($"≤{cap} obj./tile", $"≤{cap} об./тайл");
                },
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.MaxPropsPerCell = Mathf.RoundToInt(v);
                    UpdatePropPerformanceBanner();
                    UpdatePropPresetHighlights();
                    OnSettingsMutated();
                },
                stepSize: 1f);

            var bannerRt = UiFactory.CreateRect("PropPerformanceBanner", perfCard);
            UiFactory.FixHeight(bannerRt.gameObject, 34f);
            _propPerfBannerBg = UiFactory.AddBackground(bannerRt.gameObject, new Color(0.10f, 0.22f, 0.15f, 0.90f), false);
            _propPerfBannerBorder = UiFactory.AddBorder(bannerRt.gameObject, new Color(0.28f, 0.65f, 0.42f, 0.80f), 1f);
            _propPerfBannerLabel = UiFactory.CreateLabel(
                bannerRt,
                Loc.Tr("✓ Safe budget (≤3 obj./tile, e.g. 1 tree + 2 plants).", "✓ Безопасный лимит (≤3 об./тайл, напр. 1 дерево + 2 травинки)."),
                10f,
                UiTheme.Emerald,
                false,
                TextAlignmentOptions.MidlineLeft,
                true,
                "PropPerfBannerText");
            UiFactory.Stretch(_propPerfBannerLabel.rectTransform, 6f, 2f, 6f, 2f);

            _propGlobalDensitySlider = UiFactory.CreateLabeledSlider(
                perfCard,
                Loc.Tr("Global Detail Density", "Общая плотность деталей"),
                0f,
                1f,
                _settings.PropGlobalDensity,
                false,
                v => $"{Mathf.RoundToInt(v * 100f)}%",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.PropGlobalDensity = v;
                    UpdatePropPresetHighlights();
                    OnSettingsMutated();
                },
                stepSize: 0.05f);

            var presetsRow = UiFactory.CreateRect("PropDensityPresetsRow", perfCard);
            UiFactory.AddHorizontalLayout(presetsRow.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(presetsRow.gameObject, 23f);

            var presetOptions = new (int Id, string Label)[]
            {
                (0, TerrainGenSettings.GetPropDensityPresetNameRu(0)),
                (1, TerrainGenSettings.GetPropDensityPresetNameRu(1)),
                (2, TerrainGenSettings.GetPropDensityPresetNameRu(2)),
                (3, TerrainGenSettings.GetPropDensityPresetNameRu(3))
            };

            for (int i = 0; i < presetOptions.Length; i++)
            {
                int presetId = presetOptions[i].Id;
                string label = presetOptions[i].Label;
                var btn = UiFactory.CreateButton(
                    presetsRow,
                    label,
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    10f,
                    () =>
                    {
                        _settings.ApplyPropDensityPreset(presetId);
                        SyncControlsFromSettings();
                        OnSettingsMutated(immediate: true);
                    },
                    true,
                    TextAlignmentOptions.Center,
                    $"PropPresetBtn_{presetId}");
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 23f, preferredHeight: 23f, flexibleHeight: 0f);
                UiFactory.Stretch(btn.Label.rectTransform, 2f, 1f, 2f, 1f);
                _propPresetButtons[presetId] = btn;
            }

            // Card 3: Per-Category Counts (0.0 .. 4.0 per 2x2 cell)
            var catCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "DetailsCategoryCard");
            var catTitle = UiFactory.CreateLabel(catCard, Loc.Tr("PER-CATEGORY DENSITY (OBJ./TILE)", "КОЛИЧЕСТВО ПО КАТЕГОРИЯМ (ОБ./ТАЙЛ)"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(catTitle.gameObject, 15f);

            _treesPerCellSlider = UiFactory.CreateLabeledSlider(
                catCard,
                Loc.Tr("Trees & Bushes", "Деревья и кусты"),
                0f,
                4f,
                _settings.TreesPerCell,
                false,
                v => Loc.Tr($"{v:0.00} /tile", $"{v:0.00} шт/тайл"),
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.TreesPerCell = v;
                    UpdatePropPresetHighlights();
                    OnSettingsMutated();
                },
                stepSize: 0.05f);

            _grassPerCellSlider = UiFactory.CreateLabeledSlider(
                catCard,
                Loc.Tr("Grass & Flora", "Трава и флора"),
                0f,
                4f,
                _settings.GrassPerCell,
                false,
                v => Loc.Tr($"{v:0.00} /tile", $"{v:0.00} шт/тайл"),
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.GrassPerCell = v;
                    UpdatePropPresetHighlights();
                    OnSettingsMutated();
                },
                stepSize: 0.05f);

            _rocksPerCellSlider = UiFactory.CreateLabeledSlider(
                catCard,
                Loc.Tr("Rocks & Boulders", "Камни и валуны"),
                0f,
                4f,
                _settings.RocksPerCell,
                false,
                v => Loc.Tr($"{v:0.00} /tile", $"{v:0.00} шт/тайл"),
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.RocksPerCell = v;
                    UpdatePropPresetHighlights();
                    OnSettingsMutated();
                },
                stepSize: 0.05f);

            _debrisPerCellSlider = UiFactory.CreateLabeledSlider(
                catCard,
                Loc.Tr("Logs & Debris", "Мусор и декор"),
                0f,
                4f,
                _settings.DebrisPerCell,
                false,
                v => Loc.Tr($"{v:0.00} /tile", $"{v:0.00} шт/тайл"),
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.DebrisPerCell = v;
                    UpdatePropPresetHighlights();
                    OnSettingsMutated();
                },
                stepSize: 0.05f);

            // Card 4: Placement Rules & Live Detail Object Statistics
            var rulesCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(8, 8, 6, 6), "DetailsRulesCard");
            var rulesTitle = UiFactory.CreateLabel(rulesCard, Loc.Tr("PLACEMENT RULES & LIVE STATS", "ПРАВИЛА РАССТАНОВКИ И СТАТИСТИКА"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(rulesTitle.gameObject, 15f);

            _propsAvoidSteepSlopesToggleBtn = UiFactory.CreateButton(
                rulesCard,
                Loc.Tr("[✓] Keep trees off steep cliffs", "[✓] Не ставить деревья на крутых обрывах"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                11f,
                () =>
                {
                    _settings.PropsAvoidSteepSlopes = !_settings.PropsAvoidSteepSlopes;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                },
                false,
                TextAlignmentOptions.MidlineLeft,
                "PropsAvoidSteepSlopesToggleBtn");
            UiFactory.FixHeight(_propsAvoidSteepSlopesToggleBtn.GameObject, 24f);

            _showPropsOnPreviewToggleBtn = UiFactory.CreateButton(
                rulesCard,
                Loc.Tr("[✓] Show detail markers on preview map", "[✓] Показывать маркеры деталей на карте"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                11f,
                () =>
                {
                    _settings.ShowPropsOnPreview = !_settings.ShowPropsOnPreview;
                    SyncControlsFromSettings();
                    OnSettingsMutated(immediate: true);
                },
                false,
                TextAlignmentOptions.MidlineLeft,
                "ShowPropsOnPreviewToggleBtn");
            UiFactory.FixHeight(_showPropsOnPreviewToggleBtn.GameObject, 24f);

            var statsBoxRt = UiFactory.CreateRect("DetailsLiveStatsBox", rulesCard);
            UiFactory.FixHeight(statsBoxRt.gameObject, 40f);
            UiFactory.AddBackground(statsBoxRt.gameObject, UiTheme.CardBgAlt, false);
            _detailsStatsBoxBorder = UiFactory.AddBorder(statsBoxRt.gameObject, UiTheme.BorderSubtle, 1f);
            _detailsStatsLabel = UiFactory.CreateLabel(
                statsBoxRt,
                Loc.Tr(
                    "Props: 0 (Trees: 0 • Flora: 0 • Rocks: 0 • Debris: 0)\nTotal objects (tiles + props): 0",
                    "Детали: 0 (Дер: 0 • Флора: 0 • Кам: 0 • Мус: 0)\nВсего объектов (тайлы + детали): 0"),
                10.5f,
                UiTheme.TextPrimary,
                false,
                TextAlignmentOptions.MidlineLeft,
                true,
                "DetailsStatsLabel");
            UiFactory.Stretch(_detailsStatsLabel.rectTransform, 6f, 2f, 6f, 2f);
        }

        private void BuildPlacementAndLayersTabContent(RectTransform parent)
        {
            // Card 1: Under-Slab Gap Sealing & Tile Rotation
            var optCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 5f, new RectOffset(8, 8, 6, 6), "SurfaceOptCard");
            var optTitle = UiFactory.CreateLabel(optCard, Loc.Tr("GAP SEALING (2×2 UNDER-SLABS) & ROTATION", "ЗАКРЫТИЕ ПРОСВЕТОВ (ПОДПОРКИ 2×2) И ПОВОРОТ"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(optTitle.gameObject, 15f);

            _fillGapsToggleBtn = UiFactory.CreateButton(
                optCard,
                Loc.Tr("[✓] Place supporting 2×2 slabs under height steps", "[✓] Ставить подпорные слабы 2×2 под перепадами высот (без дыр)"),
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
                Loc.Tr("Under-Slab Overlap Layers", "Слоёв подпорки под перепадом в 1 слаб (Overlap)"),
                1f,
                4f,
                _settings.UnderSlabOverlapLayers,
                true,
                v => Loc.Tr($"{Mathf.RoundToInt(v)} sl.", $"{Mathf.RoundToInt(v)} сл."),
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.UnderSlabOverlapLayers = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                },
                stepSize: 1f);

            _maxStackCapSlider = UiFactory.CreateLabeledSlider(
                optCard,
                Loc.Tr("Max Cliff Column Stack Height", "Макс. высота стопки колонны на крутых скалах"),
                2f,
                32f,
                _settings.MaxColumnStackCap,
                true,
                v => Loc.Tr($"{Mathf.RoundToInt(v)} sl.", $"{Mathf.RoundToInt(v)} сл."),
                v =>
                {
                    if (_suppressCallbacks) return;
                    _settings.MaxColumnStackCap = Mathf.RoundToInt(v);
                    OnSettingsMutated();
                },
                stepSize: 1f);

            _randomRotToggleBtn = UiFactory.CreateButton(
                optCard,
                Loc.Tr("[✓] Randomize 2×2 tile rotation (0° / 90° / 180° / 270°)", "[✓] Случайный поворот тайлов 2×2 (0° / 90° / 180° / 270°)"),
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
            var origTitle = UiFactory.CreateLabel(originCard, Loc.Tr("BOARD SPAWN ORIGIN & CLEANUP", "ТОЧКА СПАВНА НА ДОСКЕ TALESPIRE"), 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(origTitle.gameObject, 15f);

            var originModeRow = UiFactory.CreateRect("OriginModeRow", originCard);
            UiFactory.AddHorizontalLayout(originModeRow.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(originModeRow.gameObject, 24f);

            _placeAtCameraBtn = UiFactory.CreateButton(
                originModeRow,
                Loc.Tr("🎯 Camera Center", "🎯 По центру камеры"),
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
                Loc.Tr("📐 Custom X/Y/Z", "📐 Координаты X/Y/Z"),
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
                Loc.Tr("📍 From Cam", "📍 Из камеры"),
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                10.5f,
                CaptureCameraCoordsIntoCustom,
                false);
            UiFactory.FixSize(snapCamBtn.GameObject, 84f, 24f);

            _clearBeforePlaceToggleBtn = UiFactory.CreateButton(
                originCard,
                Loc.Tr("[✓] Clear previous terrain before building", "[✓] Очищать старый ландшафт перед постройкой"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                11f,
                () =>
                {
                    _settings.ClearTargetAreaBeforePlace = !_settings.ClearTargetAreaBeforePlace;
                    SyncPlacementControls();
                    _onSaveSettings?.Invoke();
                },
                false,
                TextAlignmentOptions.MidlineLeft,
                "ClearBeforePlaceToggleBtn");
            UiFactory.FixHeight(_clearBeforePlaceToggleBtn.GameObject, 24f);

            _liveAssetBudgetLabel = UiFactory.CreateLabel(
                originCard,
                Loc.Tr("Live on board: ~0 obj.", "На доске (сессия): ~0 об."),
                10f,
                UiTheme.TextMuted,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "LiveAssetBudgetLabel");
            UiFactory.FixHeight(_liveAssetBudgetLabel.gameObject, 26f);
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

            // 2-column × 5-row grid cleanly fits all 10 biomes (with Луга and Лес side-by-side at top)
            for (int i = 0; i < allBiomes.Count; i++)
            {
                if (i % 2 == 0)
                {
                    currentRow = UiFactory.CreateRect($"BiomeRow_{i / 2}", parent);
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

            if (allBiomes.Count % 2 == 1 && currentRow != null)
            {
                var spacer = UiFactory.CreateRect("BiomeGridSpacer", currentRow);
                UiFactory.SetLayout(spacer.gameObject, flexibleWidth: 1f, minHeight: 24f, preferredHeight: 24f, flexibleHeight: 0f);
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
            if (_tabWaterContainer != null)
                _tabWaterContainer.SetActive(tab == SettingsTab.WaterAndShores);
            if (_tabRoadsContainer != null)
                _tabRoadsContainer.SetActive(tab == SettingsTab.Roads);
            if (_tabDetailsContainer != null)
                _tabDetailsContainer.SetActive(tab == SettingsTab.Details);
            if (_tabPlacementContainer != null)
                _tabPlacementContainer.SetActive(tab == SettingsTab.PlacementAndLayers);

            HighlightTabBtn(_tabReliefBtn, tab == SettingsTab.ReliefAndNoise);
            HighlightTabBtn(_tabBiomesBtn, tab == SettingsTab.BiomesAndBlending);
            HighlightTabBtn(_tabWaterBtn, tab == SettingsTab.WaterAndShores);
            HighlightTabBtn(_tabRoadsBtn, tab == SettingsTab.Roads);
            HighlightTabBtn(_tabDetailsBtn, tab == SettingsTab.Details);
            HighlightTabBtn(_tabPlacementBtn, tab == SettingsTab.PlacementAndLayers);
        }

        private static void HighlightTabBtn(StyledButton btn, bool active)
        {
            if (btn == null) return;
            UiFactory.ApplyButtonColor(btn.Button, active ? UiTheme.BtnActiveTab : UiTheme.BtnDefault);
            btn.Label.color = active ? UiTheme.Gold : UiTheme.TextSecondary;
            var outline = btn.GameObject.GetComponent<Outline>();
            if (outline != null)
                outline.effectColor = active ? UiTheme.BorderGold : UiTheme.BorderSubtle;
        }

        private void SetPreviewMode(PreviewRenderMode mode)
        {
            _previewMode = mode;
            UpdatePreviewModeButtonHighlights();
            RefreshPreviewTexture();
            NotifyTerrainUpdated();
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
            SetStatus(Loc.Tr($"Camera coordinates: ({cam.x:0}, {cam.y:0.#}, {cam.z:0}).", $"Координаты камеры: ({cam.x:0}, {cam.y:0.#}, {cam.z:0})."), UiTheme.Teal);
        }

        private void SyncControlsFromSettings()
        {
            _suppressCallbacks = true;
            try
            {
                _settings.ClampAndValidate();

                if (_seedInput != null)
                    _seedInput.SetTextWithoutNotify(_settings.Seed.ToString(CultureInfo.InvariantCulture));

                SetSlider(
                    _widthSlider,
                    _settings.GridWidth2x2,
                    Loc.Tr($"{_settings.GridWidth2x2} ({_settings.GridWidth2x2 * 2} tiles)", $"{_settings.GridWidth2x2} ({_settings.GridWidth2x2 * 2} тайл.)"));
                SetSlider(
                    _depthSlider,
                    _settings.GridDepth2x2,
                    Loc.Tr($"{_settings.GridDepth2x2} ({_settings.GridDepth2x2 * 2} tiles)", $"{_settings.GridDepth2x2} ({_settings.GridDepth2x2 * 2} тайл.)"));
                UpdateSizePresetHighlights();

                foreach (var kv in _profileButtons)
                    HighlightToggleBtn(kv.Value, kv.Key == _settings.Profile);

                SetSlider(
                    _maxElevationSlider,
                    _settings.MaxElevationSteps,
                    _settings.MaxElevationSteps == 0
                        ? Loc.Tr("0 (Flat)", "0 (Плоско)")
                        : Loc.Tr($"{_settings.MaxElevationSteps} sl. ({_settings.MaxElevationSteps * 0.5f:0.0} u.)", $"{_settings.MaxElevationSteps} сл. ({_settings.MaxElevationSteps * 0.5f:0.0} ед.)"));
                SetSlider(_noiseScaleSlider, _settings.NoiseScale, $"{_settings.NoiseScale:0.0}");
                SetSlider(_octavesSlider, _settings.Octaves, $"{_settings.Octaves}");
                SetSlider(_persistenceSlider, _settings.Persistence, $"{_settings.Persistence:0.00}");
                SetSlider(_lacunaritySlider, _settings.Lacunarity, $"{_settings.Lacunarity:0.00}");
                SetSlider(_warpSlider, _settings.DomainWarpStrength, $"{_settings.DomainWarpStrength:0.00}");
                SetSlider(_curvePowerSlider, _settings.ElevationCurvePower, $"{_settings.ElevationCurvePower:0.00}");
                SetSlider(
                    _terraceSlider,
                    _settings.TerraceSteps,
                    _settings.TerraceSteps == 0
                        ? Loc.Tr("Off", "Выкл")
                        : Loc.Tr($"{_settings.TerraceSteps} steps", $"{_settings.TerraceSteps} ступ."));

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
                    SetSlider(
                        _biomeBalanceSlider,
                        _settings.BiomeMixBalance,
                        Loc.Tr($"A:{100 - pctB}% / B:{pctB}%", $"А:{100 - pctB}% / Б:{pctB}%"));
                }

                SetSlider(_biomeScaleSlider, _settings.BiomeNoiseScale, $"{_settings.BiomeNoiseScale:0.0}");
                SetSlider(_biomeSharpnessSlider, _settings.BiomeTransitionSharpness, $"{Mathf.RoundToInt(_settings.BiomeTransitionSharpness * 100f)}%");

                if (_gradientAngleBlock != null)
                {
                    _gradientAngleBlock.SetActive(_settings.BlendMode == BiomeBlendMode.DualGradient);
                    SetSlider(_gradientAngleSlider, _settings.GradientAngleDegrees, $"{Mathf.RoundToInt(_settings.GradientAngleDegrees)}°");
                }

                // Tab 3: Water & Shorelines
                SyncWaterControls();

                // Tab 4: Medieval Roads
                SyncRoadControls();

                // Tab 5: Biome Details / Props
                SyncDetailsControls();

                // Tab 6: Layers & Placement
                if (_fillGapsToggleBtn != null)
                {
                    _fillGapsToggleBtn.Label.text = _settings.FillVerticalGaps
                        ? Loc.Tr("[✓] Place supporting 2×2 slabs under height steps", "[✓] Ставить подпорные слабы 2×2 под перепадами высот (без дыр)")
                        : Loc.Tr("[ ] Top 2×2 surface tile only (no under-slabs)", "[ ] Только 1 верхний тайл 2×2 на колонку (без подпорок)");
                    HighlightToggleBtn(_fillGapsToggleBtn, _settings.FillVerticalGaps);
                }
                if (_overlapLayersSlider != null)
                {
                    _overlapLayersSlider.Root.SetActive(_settings.FillVerticalGaps);
                    SetSlider(
                        _overlapLayersSlider,
                        _settings.UnderSlabOverlapLayers,
                        Loc.Tr($"{_settings.UnderSlabOverlapLayers} sl.", $"{_settings.UnderSlabOverlapLayers} сл."));
                }
                if (_maxStackCapSlider != null)
                {
                    _maxStackCapSlider.Root.SetActive(_settings.FillVerticalGaps);
                    SetSlider(
                        _maxStackCapSlider,
                        _settings.MaxColumnStackCap,
                        Loc.Tr($"{_settings.MaxColumnStackCap} sl.", $"{_settings.MaxColumnStackCap} сл."));
                }

                if (_randomRotToggleBtn != null)
                {
                    _randomRotToggleBtn.Label.text = _settings.RandomizeTileRotation
                        ? Loc.Tr("[✓] Randomize 2×2 tile rotation (0° / 90° / 180° / 270°)", "[✓] Случайный поворот тайлов 2×2 (0° / 90° / 180° / 270°)")
                        : Loc.Tr("[ ] Fixed 2×2 tile rotation (0°)", "[ ] Фиксированный поворот тайлов 2×2 (0°)");
                    HighlightToggleBtn(_randomRotToggleBtn, _settings.RandomizeTileRotation);
                }

                SyncPlacementControls();
                SyncBrushBadge();
                UpdatePreviewModeButtonHighlights();
            }
            finally
            {
                _suppressCallbacks = false;
            }
        }

        private void SyncWaterControls()
        {
            foreach (var kv in _waterPresetButtons)
                HighlightToggleBtn(kv.Value, kv.Key == _settings.WaterPreset);

            bool hasAutoWater = _settings.WaterPreset != AutoWaterPreset.None;
            if (_riverDirectionGroup != null)
                _riverDirectionGroup.SetActive(hasAutoWater);

            foreach (var kv in _riverDirectionButtons)
                HighlightToggleBtn(kv.Value, kv.Key == _settings.RiverDirection);

            if (_riverWidthSlider != null)
            {
                _riverWidthSlider.Root.SetActive(hasAutoWater);
                SetSlider(
                    _riverWidthSlider,
                    _settings.RiverWidthCells,
                    Loc.Tr($"{_settings.RiverWidthCells} cells ({_settings.RiverWidthCells * 2} u.)", $"{_settings.RiverWidthCells} яч. ({_settings.RiverWidthCells * 2} ед.)"));
            }

            SetSlider(
                _shoreBlendSlider,
                _settings.ShoreBlendCells,
                Loc.Tr($"{_settings.ShoreBlendCells} cells ({_settings.ShoreBlendCells * 2} u.)", $"{_settings.ShoreBlendCells} яч. ({_settings.ShoreBlendCells * 2} ед.)"));

            if (_blendShoreTilesToggleBtn != null)
            {
                _blendShoreTilesToggleBtn.Label.text = _settings.BlendShorelineTiles
                    ? Loc.Tr("[✓] Shoreline tiles (sand, gravel, marsh)", "[✓] Прибрежные тайлы (песок, галька, топь у воды)")
                    : Loc.Tr("[ ] Shoreline tiles disabled (standard biome tiles)", "[ ] Прибрежные тайлы выключены (обычные тайлы биома)");
                HighlightToggleBtn(_blendShoreTilesToggleBtn, _settings.BlendShorelineTiles);
            }

            if (_waterToggleBtn != null)
            {
                _waterToggleBtn.Label.text = _settings.EnableWaterLevel
                    ? Loc.Tr("[✓] Flood global lowlands (Water Level)", "[✓] Заполнять глобальные низины водой (Water Level)")
                    : Loc.Tr("[ ] Flood global lowlands (Off)", "[ ] Заполнять глобальные низины водой (Выкл)");
                HighlightToggleBtn(_waterToggleBtn, _settings.EnableWaterLevel);
            }

            if (_waterLevelSlider != null)
            {
                _waterLevelSlider.Root.SetActive(_settings.EnableWaterLevel);
                SetSlider(
                    _waterLevelSlider,
                    _settings.WaterLevelStep,
                    Loc.Tr($"{_settings.WaterLevelStep} sl. ({_settings.WaterLevelStep * 0.5f:0.0} u.)", $"{_settings.WaterLevelStep} сл. ({_settings.WaterLevelStep * 0.5f:0.0} ед.)"));
            }
        }

        private void SyncRoadControls()
        {
            if (_enableRoadsToggleBtn != null)
            {
                _enableRoadsToggleBtn.Label.text = _settings.EnableRoads
                    ? Loc.Tr("[✓] Enable procedural / painted roads", "[✓] Включить процедурные / нарисованные дороги")
                    : Loc.Tr("[ ] Enable procedural / painted roads (Off)", "[ ] Включить процедурные / нарисованные дороги (Выкл)");
                HighlightToggleBtn(_enableRoadsToggleBtn, _settings.EnableRoads);
            }

            foreach (var kv in _autoRoadLayoutButtons)
                HighlightToggleBtn(kv.Value, kv.Key == _settings.AutoRoadLayout);

            var matDef = RoadCatalog.GetMaterial(_settings.RoadMaterial);
            if (_roadStyleSwatchImage != null)
            {
                _roadStyleSwatchImage.color = new Color(
                    matDef.PreviewColor.R / 255f,
                    matDef.PreviewColor.G / 255f,
                    matDef.PreviewColor.B / 255f,
                    1f);
            }

            if (_roadStyleSummaryLabel != null)
            {
                string typeName = RoadCatalog.GetRoadTypeNameRu(_settings.RoadType);
                _roadStyleSummaryLabel.text = Loc.Tr(
                    $"Type: <b>{typeName}</b> • Material: <b>{matDef.NameRu}</b>",
                    $"Тип: <b>{typeName}</b> • Материал: <b>{matDef.NameRu}</b>");
            }

            SetSlider(
                _roadWidthSlider,
                _settings.RoadWidthCells,
                Loc.Tr($"{_settings.RoadWidthCells} cells ({_settings.RoadWidthCells * 2} u.)", $"{_settings.RoadWidthCells} яч. ({_settings.RoadWidthCells * 2} ед.)"));

            SetSlider(
                _roadElevationOffsetSlider,
                _settings.RoadElevationOffsetSteps,
                TerrainGenSettings.FormatRoadElevationOffsetRu(_settings.RoadElevationOffsetSteps));

            SetSlider(
                _roadShoulderBlendSlider,
                _settings.RoadShoulderBlendCells,
                _settings.RoadShoulderBlendCells == 0
                    ? Loc.Tr("0 (Crisp edge)", "0 (Резкий край)")
                    : Loc.Tr($"{_settings.RoadShoulderBlendCells} cells ({_settings.RoadShoulderBlendCells * 2} u.)", $"{_settings.RoadShoulderBlendCells} яч. ({_settings.RoadShoulderBlendCells * 2} ед.)"));

            SetSlider(
                _roadSlopeAvoidanceSlider,
                _settings.RoadSlopeAvoidance,
                $"{Mathf.RoundToInt(_settings.RoadSlopeAvoidance * 100f)}%");

            SetSlider(
                _roadMeanderSlider,
                _settings.RoadMeanderStrength,
                $"{Mathf.RoundToInt(_settings.RoadMeanderStrength * 100f)}%");

            if (_roadSmoothProfileToggleBtn != null)
            {
                _roadSmoothProfileToggleBtn.Label.text = _settings.RoadSmoothProfile
                    ? Loc.Tr("[✓] Smooth elevation profile along road", "[✓] Сглаживать профиль высоты вдоль дороги")
                    : Loc.Tr("[ ] Smooth elevation profile along road (Off)", "[ ] Сглаживать профиль высоты вдоль дороги (Выкл)");
                HighlightToggleBtn(_roadSmoothProfileToggleBtn, _settings.RoadSmoothProfile);
            }

            if (_roadBridgesToggleBtn != null)
            {
                _roadBridgesToggleBtn.Label.text = _settings.RoadAllowBridgesOverWater
                    ? Loc.Tr("[✓] Procedural 3D bridges over rivers & streams", "[✓] Процедурные 3D-мосты через реки и ручьи")
                    : Loc.Tr("[ ] Bridges disabled (roads route around water)", "[ ] Мосты выключены (дороги обходят воду)");
                HighlightToggleBtn(_roadBridgesToggleBtn, _settings.RoadAllowBridgesOverWater);
            }

            if (_bridgeStyleRowGo != null)
                _bridgeStyleRowGo.SetActive(_settings.RoadAllowBridgesOverWater);

            foreach (var kv in _bridgeStyleButtons)
                HighlightToggleBtn(kv.Value, kv.Key == _settings.RoadBridgeStyle);
        }

        private void SyncDetailsControls()
        {
            if (_enablePropsToggleBtn != null)
            {
                _enablePropsToggleBtn.Label.text = _settings.EnableProps
                    ? Loc.Tr("[✓] Generate biome details (trees, flora, rocks, debris)", "[✓] Генерировать детали по биомам (деревья, трава, камни, мусор)")
                    : Loc.Tr("[ ] Generate biome details (Off)", "[ ] Генерировать детали по биомам (Выкл)");
                HighlightToggleBtn(_enablePropsToggleBtn, _settings.EnableProps);
            }

            SetSlider(
                _maxPropsPerCellSlider,
                _settings.MaxPropsPerCell,
                _settings.MaxPropsPerCell == 0
                    ? Loc.Tr("0 (Off)", "0 (Выкл)")
                    : Loc.Tr($"≤{_settings.MaxPropsPerCell} obj./tile", $"≤{_settings.MaxPropsPerCell} об./тайл"));

            UpdatePropPerformanceBanner();

            SetSlider(
                _propGlobalDensitySlider,
                _settings.PropGlobalDensity,
                $"{Mathf.RoundToInt(_settings.PropGlobalDensity * 100f)}%");

            UpdatePropPresetHighlights();

            SetSlider(_treesPerCellSlider, _settings.TreesPerCell, Loc.Tr($"{_settings.TreesPerCell:0.00} /tile", $"{_settings.TreesPerCell:0.00} шт/тайл"));
            SetSlider(_grassPerCellSlider, _settings.GrassPerCell, Loc.Tr($"{_settings.GrassPerCell:0.00} /tile", $"{_settings.GrassPerCell:0.00} шт/тайл"));
            SetSlider(_rocksPerCellSlider, _settings.RocksPerCell, Loc.Tr($"{_settings.RocksPerCell:0.00} /tile", $"{_settings.RocksPerCell:0.00} шт/тайл"));
            SetSlider(_debrisPerCellSlider, _settings.DebrisPerCell, Loc.Tr($"{_settings.DebrisPerCell:0.00} /tile", $"{_settings.DebrisPerCell:0.00} шт/тайл"));

            if (_propsAvoidSteepSlopesToggleBtn != null)
            {
                _propsAvoidSteepSlopesToggleBtn.Label.text = _settings.PropsAvoidSteepSlopes
                    ? Loc.Tr("[✓] Keep trees off steep cliffs", "[✓] Не ставить деревья на крутых обрывах")
                    : Loc.Tr("[ ] Allow trees on steep cliffs", "[ ] Разрешить деревья на крутых обрывах");
                HighlightToggleBtn(_propsAvoidSteepSlopesToggleBtn, _settings.PropsAvoidSteepSlopes);
            }

            if (_showPropsOnPreviewToggleBtn != null)
            {
                _showPropsOnPreviewToggleBtn.Label.text = _settings.ShowPropsOnPreview
                    ? Loc.Tr("[✓] Show detail markers on preview map", "[✓] Показывать маркеры деталей на карте")
                    : Loc.Tr("[ ] Show detail markers on preview map (Off)", "[ ] Показывать маркеры деталей на карте (Выкл)");
                HighlightToggleBtn(_showPropsOnPreviewToggleBtn, _settings.ShowPropsOnPreview);
            }
        }

        private void UpdatePropPerformanceBanner()
        {
            bool risky = _settings.MaxPropsPerCell > TerrainGenSettings.RecommendedMaxPropsPerCell;

            if (_maxPropsPerCellSlider?.ValueLabel != null)
                _maxPropsPerCellSlider.ValueLabel.color = risky ? new Color(1.0f, 0.56f, 0.34f, 1f) : UiTheme.Gold;

            if (_propPerfBannerBg != null)
            {
                _propPerfBannerBg.color = risky
                    ? new Color(0.32f, 0.11f, 0.09f, 0.96f)
                    : new Color(0.10f, 0.22f, 0.15f, 0.90f);
            }

            if (_propPerfBannerBorder != null)
            {
                _propPerfBannerBorder.effectColor = risky
                    ? new Color(0.95f, 0.45f, 0.24f, 0.95f)
                    : new Color(0.28f, 0.65f, 0.42f, 0.80f);
            }

            if (_propPerfBannerLabel != null)
            {
                _propPerfBannerLabel.font = risky ? UiTheme.BoldFont : UiTheme.RegularFont;
                _propPerfBannerLabel.color = risky ? new Color(1.0f, 0.80f, 0.38f, 1f) : UiTheme.Emerald;
                _propPerfBannerLabel.text = risky
                    ? Loc.Tr(
                        "⚠ WARNING: >3 obj./tile at your own risk! Large maps may experience heavy FPS drops.",
                        "⚠ ВНИМАНИЕ: >3 об./тайл — на свой страх и риск! На больших картах возможна сильная просадка FPS.")
                    : Loc.Tr(
                        "✓ Safe budget (≤3 obj./tile, e.g. 1 tree + 2 plants).",
                        "✓ Безопасный лимит (≤3 об./тайл, напр. 1 дерево + 2 травинки).");
            }
        }

        private void UpdatePropPresetHighlights()
        {
            int matched = -1;
            if (!_settings.EnableProps || _settings.PropGlobalDensity <= 0.001f)
            {
                matched = 3;
            }
            else if (_settings.MaxPropsPerCell == 2 &&
                     Mathf.Abs(_settings.PropGlobalDensity - 0.35f) < 0.03f &&
                     Mathf.Abs(_settings.TreesPerCell - 0.18f) < 0.03f)
            {
                matched = 0;
            }
            else if (_settings.MaxPropsPerCell == TerrainGenSettings.RecommendedMaxPropsPerCell &&
                     Mathf.Abs(_settings.PropGlobalDensity - 0.42f) < 0.03f &&
                     Mathf.Abs(_settings.TreesPerCell - 0.30f) < 0.03f)
            {
                matched = 1;
            }
            else if (_settings.MaxPropsPerCell == TerrainGenSettings.RecommendedMaxPropsPerCell &&
                     Mathf.Abs(_settings.PropGlobalDensity - 0.68f) < 0.03f &&
                     Mathf.Abs(_settings.TreesPerCell - 0.58f) < 0.03f)
            {
                matched = 2;
            }

            foreach (var kv in _propPresetButtons)
                HighlightToggleBtn(kv.Value, kv.Key == matched);
        }

        private void SyncBrushBadge()
        {
            bool hasAny = _paintOverlay != null && _paintOverlay.HasAnyEdits;
            if (_brushActiveBadgeGroup != null)
                _brushActiveBadgeGroup.SetActive(hasAny);

            if (hasAny && _brushActiveBadgeLabel != null)
            {
                int activeLayers = 0;
                if (_paintOverlay.HasHeightEdits) activeLayers++;
                if (_paintOverlay.HasBiomeEdits) activeLayers++;
                if (_paintOverlay.HasWaterEdits) activeLayers++;
                if (_paintOverlay.HasRoadEdits) activeLayers++;
                if (_paintOverlay.HasPropEdits) activeLayers++;

                _brushActiveBadgeLabel.text = activeLayers <= 1
                    ? Loc.Tr("Brush: active", "Кисть: активна")
                    : Loc.Tr($"Brush ({activeLayers}/5)", $"Кисть ({activeLayers}/5 сл.)");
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
                    ? Loc.Tr("[✓] Clear previous terrain before building", "[✓] Очищать старый ландшафт перед постройкой")
                    : Loc.Tr("[ ] Keep previous terrain (GPU slot risk)", "[ ] Не очищать старый ландшафт (риск лимита GPU)");
                HighlightToggleBtn(_clearBeforePlaceToggleBtn, _settings.ClearTargetAreaBeforePlace);
            }

            RefreshLiveAssetBudgetLabel();
        }

        private void RefreshLiveAssetBudgetLabel()
        {
            if (_liveAssetBudgetLabel == null)
                return;

            if (TaleSpireTerrainBridge.TryQueryBoardShaderSlots(out int usedSlots, out int freeSlots, out int maxSlots))
            {
                if (freeSlots < 120000)
                {
                    _liveAssetBudgetLabel.font = UiTheme.BoldFont;
                    _liveAssetBudgetLabel.color = new Color(1.0f, 0.44f, 0.36f, 1f);
                    _liveAssetBudgetLabel.text = Loc.Tr(
                        $"⚠ TaleSpire render slots: {freeSlots:N0} / {maxSlots:N0} free — click \"🗑 Clear\" or re-enter board!",
                        $"⚠ Слоты рендера TaleSpire: своб. {freeSlots:N0} / {maxSlots:N0} — нажмите «🗑 Сброс» или перезайдите на доску!");
                }
                else if (usedSlots >= TaleSpireTerrainBridge.SoftLiveAssetWarningThreshold)
                {
                    _liveAssetBudgetLabel.font = UiTheme.BoldFont;
                    _liveAssetBudgetLabel.color = UiTheme.Amber;
                    _liveAssetBudgetLabel.text = Loc.Tr(
                        $"TaleSpire render slots: {usedSlots:N0} used, {freeSlots:N0} / {maxSlots:N0} free",
                        $"Слоты рендера TaleSpire: занято {usedSlots:N0}, свободно {freeSlots:N0} / {maxSlots:N0}");
                }
                else
                {
                    _liveAssetBudgetLabel.font = UiTheme.RegularFont;
                    _liveAssetBudgetLabel.color = UiTheme.TextMuted;
                    _liveAssetBudgetLabel.text = Loc.Tr(
                        $"TaleSpire render slots: {freeSlots:N0} of {maxSlots:N0} free",
                        $"Слоты рендера TaleSpire: свободно {freeSlots:N0} из {maxSlots:N0}");
                }
                return;
            }

            int live = TaleSpireTerrainBridge.EstimatedLiveAssets;
            int soft = TaleSpireTerrainBridge.SoftLiveAssetWarningThreshold;
            int hard = TaleSpireTerrainBridge.HardLiveAssetSafetyLimit;

            if (live >= hard)
            {
                _liveAssetBudgetLabel.font = UiTheme.BoldFont;
                _liveAssetBudgetLabel.color = new Color(1.0f, 0.44f, 0.36f, 1f);
                _liveAssetBudgetLabel.text = Loc.Tr(
                    $"⚠ LIMIT (~{live:N0} / {hard:N0} obj.) — clear old terrain (🗑 Clear)!",
                    $"⚠ ЛИМИТ (~{live:N0} / {hard:N0} об.) — очистите старый ландшафт (🗑 Сброс)!");
            }
            else if (live >= soft)
            {
                _liveAssetBudgetLabel.font = UiTheme.BoldFont;
                _liveAssetBudgetLabel.color = UiTheme.Amber;
                _liveAssetBudgetLabel.text = Loc.Tr(
                    $"⚠ ~{live:N0} obj. on board — clearing old terrain is recommended.",
                    $"⚠ На доске ~{live:N0} об. — рекомендуется очистить старый ландшафт.");
            }
            else
            {
                _liveAssetBudgetLabel.font = UiTheme.RegularFont;
                _liveAssetBudgetLabel.color = UiTheme.TextMuted;
                _liveAssetBudgetLabel.text = Loc.Tr(
                    $"Board session: ~{live:N0} obj. (TaleSpire buffer limit: 1,048,575)",
                    $"На доске (сессия): ~{live:N0} об. (лимит буфера TaleSpire: 1 048 575)");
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

        private static int ComputeDeterministicSeedHash(string text)
        {
            if (string.IsNullOrEmpty(text))
                return 1337;

            // Deterministic FNV-1a 32-bit hash masked to non-negative int (never overflows like Math.Abs(int.MinValue))
            uint hash = 2166136261u;
            for (int i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= 16777619u;
            }
            return (int)(hash & 0x7FFFFFFFu);
        }

        private void OnSettingsMutated(bool immediate = false)
        {
            ScheduleSettingsSave();
            _onSettingsChangedForModal?.Invoke();
            if (immediate || (_settings.GridWidth2x2 * _settings.GridDepth2x2 <= 2304))
            {
                _previewDirty = false;
                RebuildTerrainAndPreviewImmediate();
            }
            else
            {
                _previewDirty = true;
                float delay = (_settings.GridWidth2x2 * _settings.GridDepth2x2 > 20000) ? 0.11f : 0.04f;
                _nextPreviewRebuildTime = Time.unscaledTime + delay;
            }
        }

        private void RebuildTerrainAndPreviewImmediate()
        {
            try
            {
                _currentResult = TerrainGeneratorEngine.Generate(_settings, _paintOverlay);
                RefreshPreviewTexture();
                RefreshStatsLabels();
                SyncBrushBadge();
                NotifyTerrainUpdated();
            }
            catch (Exception ex)
            {
                _logger?.LogError($"Terrain generation failed: {ex}");
                SetStatus(Loc.Tr($"Generation error: {ex.Message}", $"Ошибка генерации: {ex.Message}"), UiTheme.Amber);
            }
        }

        private void NotifyTerrainUpdated()
        {
            if (_currentResult != null)
                _onTerrainUpdated?.Invoke(_currentResult, _previewTexture, _previewMode);
        }

        private void RefreshPreviewTexture()
        {
            if (_currentResult == null || _previewRawImage == null)
                return;

            int w = _currentResult.Width2x2;
            int d = _currentResult.Depth2x2;

            // Keep 1:1 square cell pixels on non-square boards (letterbox/crop inside 118x112 frame instead of stretching!)
            if (_previewMapBox != null)
            {
                const float maxBoxW = 118f;
                const float maxBoxH = 112f;
                float aspect = w / (float)Math.Max(1, d);
                float fitW, fitH;
                if (maxBoxW / maxBoxH > aspect)
                {
                    fitH = maxBoxH;
                    fitW = Mathf.Clamp(Mathf.Round(maxBoxH * aspect), 10f, maxBoxW);
                }
                else
                {
                    fitW = maxBoxW;
                    fitH = Mathf.Clamp(Mathf.Round(maxBoxW / aspect), 10f, maxBoxH);
                }
                _previewMapBox.sizeDelta = new Vector2(fitW, fitH);
            }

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

            int pixelCount = w * d;
            if (_previewRgbBuffer == null || _previewRgbBuffer.Length != pixelCount)
                _previewRgbBuffer = new RgbColor[pixelCount];
            if (_previewColorBuffer == null || _previewColorBuffer.Length != pixelCount)
                _previewColorBuffer = new Color32[pixelCount];

            RgbColor[] rgb = _currentResult.RenderPreviewPixels(_previewMode, _previewRgbBuffer);
            Color32[] cols = _previewColorBuffer;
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
            int totalObjects = r.TotalPlaceableCount;
            string totalColorHex = totalObjects > 95000
                ? "#F45C5C"
                : (totalObjects > 45000 ? "#F2B146" : "#F0F2F8");

            if (_statsSummaryLabel != null)
            {
                float minH = r.MinElevationStep * 0.5f;
                float maxH = r.MaxElevationStep * 0.5f;
                _statsSummaryLabel.text = Loc.IsEn
                    ? $"Grid: <b>{r.Width2x2}×{r.Depth2x2}</b> (2×2 = <b>{r.WorldWidthUnits:0}×{r.WorldDepthUnits:0}</b>) | Hgt: <b>{minH:0.0}..{maxH:0.0}</b>\n" +
                      $"2×2 Tiles: <b>{r.TotalPlacedTileCount}</b> | Props: <b>{r.TotalPropCount}</b> (Total: <color={totalColorHex}><b>{totalObjects}</b></color>)"
                    : $"Сетка: <b>{r.Width2x2}×{r.Depth2x2}</b> (2×2 = <b>{r.WorldWidthUnits:0}×{r.WorldDepthUnits:0}</b>) | Выс: <b>{minH:0.0}..{maxH:0.0}</b>\n" +
                      $"Тайлы 2×2: <b>{r.TotalPlacedTileCount}</b> | Детали: <b>{r.TotalPropCount}</b> (Всего: <color={totalColorHex}><b>{totalObjects}</b></color>)";
            }

            if (_detailsStatsLabel != null)
            {
                _detailsStatsLabel.text = Loc.IsEn
                    ? $"Props: <b>{r.TotalPropCount}</b> (Trees: {r.TreePropCount} • Flora: {r.GrassPropCount} • Rocks: {r.RockPropCount} • Debris: {r.DebrisPropCount})\n" +
                      $"Total objects (tiles + props): <color={totalColorHex}><b>{totalObjects}</b></color>"
                    : $"Детали: <b>{r.TotalPropCount}</b> (Дер: {r.TreePropCount} • Флора: {r.GrassPropCount} • Кам: {r.RockPropCount} • Мус: {r.DebrisPropCount})\n" +
                      $"Всего объектов (тайлы + детали): <color={totalColorHex}><b>{totalObjects}</b></color>";
            }

            if (_detailsStatsBoxBorder != null)
            {
                _detailsStatsBoxBorder.effectColor = totalObjects > 30000
                    ? new Color(0.95f, 0.36f, 0.36f, 0.95f)
                    : (totalObjects > 15000 ? UiTheme.Amber : UiTheme.BorderSubtle);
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
                    if (sb.Length > 0) sb.Append(" • ");
                    sb.Append(Loc.Tr("Water ", "Вода ")).Append(wpct).Append('%');
                }
                if (r.RoadCellCount > 0)
                {
                    int rpct = Mathf.Max(1, Mathf.RoundToInt(r.RoadCellCount * 100f / totalCells));
                    if (sb.Length > 0) sb.Append(" • ");
                    sb.Append(Loc.Tr("Roads ", "Дороги ")).Append(rpct).Append('%');
                }

                _biomeBreakdownLabel.text = sb.ToString();
            }
        }

        private void UpdateBoardStatusIfIdle()
        {
            RefreshLiveAssetBudgetLabel();

            if (!TaleSpireTerrainBridge.IsInBoardAndGm(out string msg))
            {
                SetStatus(msg, UiTheme.Amber);
                return;
            }

            int live = TaleSpireTerrainBridge.EstimatedLiveAssets;
            if (live >= TaleSpireTerrainBridge.HardLiveAssetSafetyLimit)
            {
                SetStatus(
                    Loc.Tr(
                        $"⚠ ~{live:N0} obj. on board — clear old terrain (🗑 Clear) before generating!",
                        $"⚠ На доске ~{live:N0} об. — очистите старый ландшафт (🗑 Сброс) перед новой генерацией!"),
                    new Color(1.0f, 0.44f, 0.36f, 1f));
            }
            else if (live >= TaleSpireTerrainBridge.SoftLiveAssetWarningThreshold)
            {
                SetStatus(
                    Loc.Tr(
                        $"⚠ ~{live:N0} obj. on board — clearing old terrain is recommended.",
                        $"⚠ На доске ~{live:N0} об. — рекомендуется очистить старый ландшафт."),
                    UiTheme.Amber);
            }
            else
            {
                SetStatus(msg, UiTheme.TextSecondary);
            }
        }

        public void SetStatus(string text, Color color)
        {
            if (_statusBannerLabel == null)
                return;
            _statusBannerLabel.text = text ?? string.Empty;
            _statusBannerLabel.color = color;
        }

        private void HandleQuickResetBrushEditsClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.HasAnyEdits)
                return;

            _paintOverlay.ClearAll(recordUndo: true);
            SyncBrushBadge();
            RebuildTerrainAndPreviewImmediate();
            SetStatus(Loc.Tr("Manual brush edits cleared.", "Ручные правки кисти сброшены."), UiTheme.Gold);
        }

        private void HandleGenerateOnBoardClicked()
        {
            GenerateTerrainOnBoard(out _);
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
            RefreshLiveAssetBudgetLabel();
        }

        private void HandleClearLastAreaClicked()
        {
            if (TaleSpireTerrainBridge.TryClearLastGeneratedArea(_logger, out string msg))
                SetStatus(msg, UiTheme.Gold);
            else
                SetStatus(msg, UiTheme.Amber);
            RefreshLiveAssetBudgetLabel();
        }
    }
}
