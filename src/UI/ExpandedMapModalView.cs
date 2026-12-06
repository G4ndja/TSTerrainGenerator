using System;
using System.Collections.Generic;
using BepInEx.Logging;
using TaleSpire.Ui;
using TMPro;
using TSTerrainGenerator.Core;
using TSTerrainGenerator.TaleSpire;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TSTerrainGenerator.UI
{
    /// <summary>
    /// Large movable & resizable floating map editor window for zooming, panning, and painting
    /// elevation sculpting, biome overrides, medieval roads (with type/material pickers),
    /// water channels/lakes, and biome props directly onto the 2x2 terrain grid.
    /// </summary>
    public sealed class ExpandedMapModalView : MonoBehaviour
    {
        public static readonly Vector2 DefaultWindowSize = new Vector2(960f, 760f);
        public static readonly Vector2 MinWindowSize = new Vector2(700f, 540f);
        public static readonly Vector2 MaxWindowSize = new Vector2(1500f, 980f);

        private TerrainGenSettings _settings;
        private TerrainPaintOverlay _paintOverlay;
        private ManualLogSource _logger;
        private Action _onCloseRequested;
        private Action _onPaintOverlayMutated;
        private Action<PreviewRenderMode> _onPreviewModeChanged;
        private Action _onGenerateOnBoardRequested;
        private Action _onSettingsMutated;
        private Action _onToggleLanguage;

        private TerrainGenerationResult _currentResult;
        private Texture2D _sharedTexture;
        private Texture2D _ownedPreviewTexture;
        private RgbColor[] _ownedRgbBuffer;
        private Color32[] _ownedColorBuffer;
        private ScrollRect _paletteScroll;

        private bool _uiBuilt;
        private bool _suppressCallbacks;
        private bool _rebuildDirty;
        private float _nextRebuildTime;
        private bool _strokeChangedAnyCell;

        private PaintToolMode _activeTool = PaintToolMode.None;
        private PreviewRenderMode _previewMode = PreviewRenderMode.BiomeAndRelief;
        private BiomeId _selectedPaintBiome = BiomeId.Grassland;
        private WaterBrushType _activeWaterType = WaterBrushType.River;
        private short _lakeTargetStep = TerrainPaintOverlay.WaterTargetStepAuto;
        private PropCategory _selectedPropCategory = PropCategory.AllBiome;

        private float _brushRadiusCells = 3.0f;
        private float _brushStrength01 = 0.60f;
        private float _flattenTargetNorm01 = 0.50f;
        private bool _flattenAutoPickOnClick = true;

        // Top toolbar controls
        private TextMeshProUGUI _zoomPercentLabel;
        private StyledButton _prevModeReliefBtn;
        private StyledButton _prevModeHeightBtn;
        private StyledButton _prevModeBiomeBtn;
        private StyledButton _showPropsPreviewBtn;
        private StyledButton _undoBtn;
        private StyledButton _redoBtn;

        // Left vertical tool palette controls
        private readonly Dictionary<PaintToolMode, StyledButton> _toolButtons = new Dictionary<PaintToolMode, StyledButton>();
        private readonly Dictionary<PaintToolMode, Image> _toolAccentStrips = new Dictionary<PaintToolMode, Image>();

        // Contextual sub-panel: Roads (Type + Medieval Material 2x2)
        private GameObject _roadStyleCard;
        private readonly Dictionary<RoadType, StyledButton> _roadTypeButtons = new Dictionary<RoadType, StyledButton>();
        private readonly Dictionary<RoadMaterial, StyledButton> _roadMaterialButtons = new Dictionary<RoadMaterial, StyledButton>();
        private TextMeshProUGUI _roadMaterialDescLabel;

        // Contextual sub-panel: Water (Stream / River / Lake + Shoreline Blend)
        private GameObject _waterTypeCard;
        private readonly Dictionary<WaterBrushType, StyledButton> _waterTypeButtons = new Dictionary<WaterBrushType, StyledButton>();
        private LabeledSliderControl _editorShoreBlendSlider;
        private StyledButton _editorShoreTilesToggleBtn;

        // Contextual sub-panel: Biomes (3x3)
        private GameObject _biomePickerCard;
        private readonly Dictionary<BiomeId, StyledButton> _biomeSwatchButtons = new Dictionary<BiomeId, StyledButton>();
        private TextMeshProUGUI _selectedBiomeLabel;

        // Contextual sub-panel: Props (5 categories + limit readout)
        private GameObject _propPickerCard;
        private readonly Dictionary<PropCategory, StyledButton> _propCategoryButtons = new Dictionary<PropCategory, StyledButton>();
        private TextMeshProUGUI _propLimitReadoutLabel;

        // Brush parameters
        private LabeledSliderControl _radiusSlider;
        private LabeledSliderControl _strengthSlider;
        private GameObject _flattenOptionsGroup;
        private LabeledSliderControl _flattenTargetSlider;
        private StyledButton _flattenAutoPickBtn;

        // Reset manual layers (all 5 layers + Clear All)
        private TextMeshProUGUI _editsSummaryLabel;
        private StyledButton _clearHeightsBtn;
        private StyledButton _clearBiomesBtn;
        private StyledButton _clearWaterBtn;
        private StyledButton _clearRoadsBtn;
        private StyledButton _clearPropsBtn;
        private StyledButton _clearAllBtn;

        // Pinned bottom quick build card
        private StyledButton _generateOnBoardBtn;
        private TextMeshProUGUI _buildStatusLabel;

        // Right main workspace
        private InteractiveMapCanvas _mapCanvas;
        private TextMeshProUGUI _cursorInfoLabel;

        public PaintToolMode ActiveTool => _activeTool;
        public PreviewRenderMode PreviewMode => _previewMode;
        public WaterBrushType ActiveWaterType => _activeWaterType;
        public PropCategory SelectedPropCategory => _selectedPropCategory;
        public InteractiveMapCanvas MapCanvas => _mapCanvas;

        public void Initialize(
            TerrainGenSettings settings,
            TerrainPaintOverlay paintOverlay,
            ManualLogSource logger,
            Action onCloseRequested,
            Action onPaintOverlayMutated,
            Action<PreviewRenderMode> onPreviewModeChanged = null,
            Action onGenerateOnBoardRequested = null,
            Action onSettingsMutated = null,
            Action onToggleLanguage = null)
        {
            _settings = settings ?? new TerrainGenSettings();
            _paintOverlay = paintOverlay ?? new TerrainPaintOverlay(_settings.GridWidth2x2, _settings.GridDepth2x2);
            _logger = logger;
            _onCloseRequested = onCloseRequested;
            _onPaintOverlayMutated = onPaintOverlayMutated;
            _onPreviewModeChanged = onPreviewModeChanged;
            _onGenerateOnBoardRequested = onGenerateOnBoardRequested;
            _onSettingsMutated = onSettingsMutated;
            _onToggleLanguage = onToggleLanguage;

            if (!_uiBuilt)
                BuildUi();

            SyncAllControls();
        }

        public void RebuildForLanguageChange()
        {
            if (!_uiBuilt)
                return;

            var rootRt = GetComponent<RectTransform>();
            if (rootRt == null)
                return;

            float savedZoom = _mapCanvas != null ? _mapCanvas.Zoom : 1.0f;
            Vector2 savedPan = _mapCanvas != null ? _mapCanvas.PanOffset : Vector2.zero;
            float savedScroll = _paletteScroll != null ? _paletteScroll.verticalNormalizedPosition : 1.0f;

            if (_mapCanvas != null)
            {
                _mapCanvas.OnStrokeBegin -= HandleStrokeBegin;
                _mapCanvas.OnStrokeSegment -= HandleStrokeSegment;
                _mapCanvas.OnStrokeEnd -= HandleStrokeEnd;
                _mapCanvas.OnHoverCellChanged -= HandleHoverCellChanged;
                _mapCanvas.OnZoomChanged -= HandleZoomChanged;
                _mapCanvas = null;
            }

            _toolButtons.Clear();
            _toolAccentStrips.Clear();
            _roadTypeButtons.Clear();
            _roadMaterialButtons.Clear();
            _waterTypeButtons.Clear();
            _biomeSwatchButtons.Clear();
            _propCategoryButtons.Clear();

            for (int i = rootRt.childCount - 1; i >= 0; i--)
            {
                var child = rootRt.GetChild(i);
                child.SetParent(null, false);
                Destroy(child.gameObject);
            }

            BuildUi();

            // Rebuild layout BEFORE SetTexture/RestoreViewState so viewport rect has final dimensions and pan isn't clamped to (0,0)
            LayoutRebuilder.ForceRebuildLayoutImmediate(rootRt);

            if (_currentResult != null && _mapCanvas != null)
            {
                Texture2D displayTex = _sharedTexture != null
                    ? _sharedTexture
                    : RenderOwnedPreviewTexture(_currentResult, _previewMode);
                _mapCanvas.SetTexture(displayTex, _currentResult.Width2x2, _currentResult.Depth2x2);
                _mapCanvas.RestoreViewState(savedZoom, savedPan);
            }

            SyncAllControls();
            SyncSettingsUI();
            UpdateCursorInfoBar(-1, -1, false);
            UpdateBoardStatusIfIdle();

            if (_paletteScroll != null)
                _paletteScroll.verticalNormalizedPosition = savedScroll;
        }

        public void OnModalHidden()
        {
            _sharedTexture = null;
        }

        /// <summary>
        /// Syncs settings-backed controls (Road Type, Road Material, ShowPropsOnPreview toggle,
        /// and Prop max-per-cell limit readout) from _settings without firing callbacks.
        /// </summary>
        public void SyncSettingsUI()
        {
            if (!_uiBuilt || _settings == null)
                return;

            bool prevSuppress = _suppressCallbacks;
            _suppressCallbacks = true;
            try
            {
                SyncRoadStyleVisuals();
                SyncWaterSettingsVisuals();
                SyncShowPropsToggleVisual();
                SyncPropLimitReadout();
                RefreshFlattenTargetLabel();
            }
            finally
            {
                _suppressCallbacks = prevSuppress;
            }
        }

        public void OnModalOpened(
            TerrainGenerationResult currentResult,
            Texture2D sharedTexture = null,
            PreviewRenderMode? previewMode = null,
            PaintToolMode? initialTool = null)
        {
            if (!_uiBuilt)
                BuildUi();

            transform.SetAsLastSibling();

            if (initialTool.HasValue)
                SetActiveTool(initialTool.Value);

            SyncSettingsUI();
            RefreshFromTerrain(currentResult, sharedTexture, previewMode);
            UpdateBoardStatusIfIdle();
        }

        public void RefreshFromTerrain(
            TerrainGenerationResult result,
            Texture2D sharedTexture = null,
            PreviewRenderMode? previewMode = null)
        {
            if (!_uiBuilt)
                BuildUi();

            _currentResult = result;
            _sharedTexture = sharedTexture;

            if (previewMode.HasValue)
            {
                _previewMode = previewMode.Value;
                UpdatePreviewModeHighlights();
            }

            if (_currentResult != null && _mapCanvas != null)
            {
                Texture2D displayTex = _sharedTexture != null
                    ? _sharedTexture
                    : RenderOwnedPreviewTexture(_currentResult, _previewMode);
                _mapCanvas.SetTexture(displayTex, _currentResult.Width2x2, _currentResult.Depth2x2);
            }

            SyncOverlayButtonsAndSummary();
            SyncSettingsUI();
            UpdateCursorInfoBar(_mapCanvas != null && _mapCanvas.IsPointerInside ? _mapCanvas.HoverGridX : -1,
                                _mapCanvas != null && _mapCanvas.IsPointerInside ? _mapCanvas.HoverGridZ : -1,
                                _mapCanvas != null && _mapCanvas.IsPointerInside && _mapCanvas.HoverGridX >= 0);
        }

        public void SetActiveTool(PaintToolMode tool)
        {
            _activeTool = tool;
            SyncToolSelectionVisuals();
        }

        public void SetPreviewMode(PreviewRenderMode mode, bool notifyCallback = true)
        {
            _previewMode = mode;
            UpdatePreviewModeHighlights();

            if (notifyCallback && _onPreviewModeChanged != null)
            {
                _onPreviewModeChanged.Invoke(mode);
            }
            else if (_currentResult != null && _sharedTexture == null && _mapCanvas != null)
            {
                Texture2D ownTex = RenderOwnedPreviewTexture(_currentResult, _previewMode);
                _mapCanvas.SetTexture(ownTex, _currentResult.Width2x2, _currentResult.Depth2x2);
            }
        }

        public void SetStatus(string text, Color color)
        {
            if (_buildStatusLabel == null)
                return;
            _buildStatusLabel.text = text ?? string.Empty;
            _buildStatusLabel.color = color;
        }

        private void OnDisable()
        {
            if (_rebuildDirty)
            {
                _rebuildDirty = false;
                TriggerOverlayRebuildNow();
            }
        }

        private void OnDestroy()
        {
            if (_mapCanvas != null)
            {
                _mapCanvas.OnStrokeBegin -= HandleStrokeBegin;
                _mapCanvas.OnStrokeSegment -= HandleStrokeSegment;
                _mapCanvas.OnStrokeEnd -= HandleStrokeEnd;
                _mapCanvas.OnHoverCellChanged -= HandleHoverCellChanged;
                _mapCanvas.OnZoomChanged -= HandleZoomChanged;
            }

            if (_ownedPreviewTexture != null)
            {
                Destroy(_ownedPreviewTexture);
                _ownedPreviewTexture = null;
            }
        }

        private void Update()
        {
            if (_rebuildDirty && Time.unscaledTime >= _nextRebuildTime)
            {
                _rebuildDirty = false;
                TriggerOverlayRebuildNow();
            }

            HandleEditorHotkeys();
        }

        private void HandleEditorHotkeys()
        {
            if (!gameObject.activeInHierarchy || IsAnyInputFocused())
                return;

            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            if (ctrl && Input.GetKeyDown(KeyCode.Z))
            {
                if (shift)
                    HandleRedoClicked();
                else
                    HandleUndoClicked();
                return;
            }

            if (ctrl && Input.GetKeyDown(KeyCode.Y))
            {
                HandleRedoClicked();
                return;
            }

            if (!ctrl)
            {
                float step = _brushRadiusCells < 3.0f ? 0.5f : 1.0f;
                if (Input.GetKeyDown(KeyCode.LeftBracket))
                    SetBrushRadius(_brushRadiusCells - (_brushRadiusCells <= 3.0f ? 0.5f : 1.0f));
                else if (Input.GetKeyDown(KeyCode.RightBracket))
                    SetBrushRadius(_brushRadiusCells + step);
            }
        }

        private void SetBrushRadius(float radiusCells)
        {
            float snapped = Mathf.Clamp(Mathf.Round(radiusCells * 2f) * 0.5f, 1.0f, 16.0f);
            if (Mathf.Abs(snapped - _brushRadiusCells) < 0.01f)
                return;

            _brushRadiusCells = snapped;
            if (_radiusSlider != null)
            {
                bool prev = _suppressCallbacks;
                _suppressCallbacks = true;
                _radiusSlider.Slider.SetValueWithoutNotify(_brushRadiusCells);
                _radiusSlider.ValueLabel.text = FormatRadiusLabel(_brushRadiusCells);
                _suppressCallbacks = prev;
            }
            UpdateCanvasBrushPreview();
        }

        private void BuildUi()
        {
            _uiBuilt = true;
            var rootRt = GetComponent<RectTransform>();

            UiFactory.AddBackground(gameObject, UiTheme.WindowBg, true);
            UiFactory.AddBorder(gameObject, UiTheme.BorderGold, 1.5f);

            // CRITICAL: expandHeight = false on all VerticalLayoutGroups so NO buttons/toolbars ever stretch!
            UiFactory.AddVerticalLayout(gameObject, 5f, new RectOffset(6, 6, 6, 6), TextAnchor.UpperLeft, true, false);

            BuildTopToolbar(rootRt);
            BuildWorkspaceBody(rootRt);
            BuildResizeCorner(rootRt);
        }

        private void BuildTopToolbar(RectTransform parent)
        {
            var barRt = UiFactory.CreateRect("EditorTopToolbar", parent);
            UiFactory.AddBackground(barRt.gameObject, UiTheme.TitleBarBg, true);
            UiFactory.AddBorder(barRt.gameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.FixHeight(barRt.gameObject, 32f);
            UiFactory.AddHorizontalLayout(barRt.gameObject, 3f, new RectOffset(8, 6, 3, 3), TextAnchor.MiddleLeft, false, false);

            var drag = barRt.gameObject.AddComponent<WindowDragHandle>();
            drag.TargetWindow = GetComponent<RectTransform>();

            var titleLbl = UiFactory.CreateLabel(
                barRt,
                Loc.Tr("TERRAIN MAP EDITOR — ZOOM & BRUSHES", "КАРТА-РЕДАКТОР ЛАНДШАФТА — УВЕЛИЧЕНИЕ И КИСТИ"),
                11.5f,
                UiTheme.TextPrimary,
                true,
                TextAlignmentOptions.MidlineLeft,
                false,
                "EditorWindowTitle");
            UiFactory.SetLayout(titleLbl.gameObject, minWidth: 80f, flexibleWidth: 1f, minHeight: 24f, preferredHeight: 24f, flexibleHeight: 0f);

            // Zoom controls: −  100%  +  Reset View
            var zoomOutBtn = UiFactory.CreateButton(
                barRt,
                "−",
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                13f,
                () => _mapCanvas?.ZoomOut(),
                true,
                TextAlignmentOptions.Center,
                "ZoomOutBtn");
            UiFactory.FixSize(zoomOutBtn.GameObject, 22f, 24f);

            _zoomPercentLabel = UiFactory.CreateLabel(
                barRt,
                "100%",
                10.5f,
                UiTheme.Gold,
                true,
                TextAlignmentOptions.Center,
                false,
                "ZoomPercentLabel");
            UiFactory.FixSize(_zoomPercentLabel.gameObject, 38f, 24f);

            var zoomInBtn = UiFactory.CreateButton(
                barRt,
                "+",
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                13f,
                () => _mapCanvas?.ZoomIn(),
                true,
                TextAlignmentOptions.Center,
                "ZoomInBtn");
            UiFactory.FixSize(zoomInBtn.GameObject, 22f, 24f);

            var resetViewBtn = UiFactory.CreateButton(
                barRt,
                Loc.Tr("Reset View", "Сброс вида"),
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                9.5f,
                () => _mapCanvas?.ResetView(),
                false,
                TextAlignmentOptions.Center,
                "ResetViewBtn");
            UiFactory.FixSize(resetViewBtn.GameObject, 60f, 24f);

            CreateToolbarSeparator(barRt);

            // Preview Mode pills: Relief + Biomes | Height | Biomes | [✓] Props
            _prevModeReliefBtn = UiFactory.CreateButton(
                barRt,
                Loc.Tr("Relief + Biomes", "Рельеф + Биомы"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                9.5f,
                () => SetPreviewMode(PreviewRenderMode.BiomeAndRelief, notifyCallback: true),
                true,
                TextAlignmentOptions.Center,
                "ModeReliefBtn");
            UiFactory.FixSize(_prevModeReliefBtn.GameObject, 86f, 24f);

            _prevModeHeightBtn = UiFactory.CreateButton(
                barRt,
                Loc.Tr("Height", "Высоты"),
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                9.5f,
                () => SetPreviewMode(PreviewRenderMode.Heightmap, notifyCallback: true),
                false,
                TextAlignmentOptions.Center,
                "ModeHeightBtn");
            UiFactory.FixSize(_prevModeHeightBtn.GameObject, 48f, 24f);

            _prevModeBiomeBtn = UiFactory.CreateButton(
                barRt,
                Loc.Tr("Biomes", "Биомы"),
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                9.5f,
                () => SetPreviewMode(PreviewRenderMode.BiomeMask, notifyCallback: true),
                false,
                TextAlignmentOptions.Center,
                "ModeBiomeBtn");
            UiFactory.FixSize(_prevModeBiomeBtn.GameObject, 48f, 24f);

            _showPropsPreviewBtn = UiFactory.CreateButton(
                barRt,
                Loc.Tr("[✓] Props", "[✓] Детали"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                9.5f,
                () =>
                {
                    if (_suppressCallbacks || _settings == null) return;
                    _settings.ShowPropsOnPreview = !_settings.ShowPropsOnPreview;
                    SyncShowPropsToggleVisual();
                    NotifySettingsMutated();
                },
                true,
                TextAlignmentOptions.Center,
                "TogglePropsPreviewBtn");
            UiFactory.FixSize(_showPropsPreviewBtn.GameObject, 66f, 24f);

            CreateToolbarSeparator(barRt);

            // Paint Undo / Redo
            _undoBtn = UiFactory.CreateButton(
                barRt,
                "↩",
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                12.5f,
                HandleUndoClicked,
                true,
                TextAlignmentOptions.Center,
                "PaintUndoBtn");
            UiFactory.FixSize(_undoBtn.GameObject, 24f, 24f);

            _redoBtn = UiFactory.CreateButton(
                barRt,
                "↪",
                UiTheme.BtnDefault,
                UiTheme.TextPrimary,
                12.5f,
                HandleRedoClicked,
                true,
                TextAlignmentOptions.Center,
                "PaintRedoBtn");
            UiFactory.FixSize(_redoBtn.GameObject, 24f, 24f);

            CreateToolbarSeparator(barRt);

            string langBtnText = Loc.IsEn
                ? "🌐 <b><color=#F0C362>EN</color></b> <color=#8A95AA>| RU</color>"
                : "🌐 <color=#8A95AA>EN |</color> <b><color=#F0C362>RU</color></b>";
            var langSwitchBtn = UiFactory.CreateButton(
                barRt,
                langBtnText,
                UiTheme.BtnActiveTab,
                UiTheme.TextPrimary,
                10f,
                HandleLanguageToggleClicked,
                false,
                TextAlignmentOptions.Center,
                "EditorLangSwitchBtn");
            UiFactory.AddBorder(langSwitchBtn.GameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixSize(langSwitchBtn.GameObject, 64f, 24f);

            // Close button
            var closeBtn = UiFactory.CreateButton(
                barRt,
                "✕",
                UiTheme.BtnDanger,
                UiTheme.TextPrimary,
                13f,
                () => _onCloseRequested?.Invoke(),
                true,
                TextAlignmentOptions.Center,
                "EditorCloseBtn");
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
                RebuildForLanguageChange();
            }
        }

        private static void CreateToolbarSeparator(Transform parent)
        {
            var sep = UiFactory.CreateRect("ToolbarSep", parent);
            UiFactory.AddBackground(sep.gameObject, UiTheme.BorderSubtle, false);
            UiFactory.FixSize(sep.gameObject, 1f, 18f);
        }

        private void BuildWorkspaceBody(RectTransform parent)
        {
            var bodyRow = UiFactory.CreateRect("WorkspaceBody", parent);
            UiFactory.SetLayout(bodyRow.gameObject, flexibleWidth: 1f, flexibleHeight: 1f, minHeight: 240f);
            UiFactory.AddHorizontalLayout(bodyRow.gameObject, 6f, null, TextAnchor.UpperLeft, expandWidth: false, expandHeight: true);

            BuildLeftToolPalette(bodyRow);
            BuildRightMapWorkspace(bodyRow);
        }

        private void BuildLeftToolPalette(RectTransform parent)
        {
            var paletteHost = UiFactory.CreateRect("LeftToolPalette", parent);
            UiFactory.AddBackground(paletteHost.gameObject, UiTheme.SidebarBg, false);
            UiFactory.AddBorder(paletteHost.gameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.SetLayout(paletteHost.gameObject, minWidth: 268f, preferredWidth: 268f, flexibleWidth: 0f, flexibleHeight: 1f);
            // Strictly expandHeight = false so the pinned QuickBuildCard at bottom never stretches!
            UiFactory.AddVerticalLayout(paletteHost.gameObject, 4f, new RectOffset(3, 3, 3, 3), TextAnchor.UpperLeft, true, false);

            // Top scrollable region: Tools + Contextual Pickers + Brush Params + Layer Resets
            var scrollHost = UiFactory.CreateRect("PaletteScrollHost", paletteHost);
            UiFactory.SetLayout(scrollHost.gameObject, flexibleWidth: 1f, flexibleHeight: 1f, minHeight: 140f);

            var scroll = UiFactory.CreateVerticalScrollView(scrollHost, out var contentRt, "ToolPaletteScroll");
            _paletteScroll = scroll;
            UiFactory.Stretch(scroll.GetComponent<RectTransform>(), 0f, 0f, 0f, 0f);

            BuildToolsCard(contentRt);
            BuildRoadStyleSubPanel(contentRt);
            BuildWaterTypeSubPanel(contentRt);
            BuildBiomePickerSubPanel(contentRt);
            BuildPropPickerSubPanel(contentRt);
            BuildBrushParamsCard(contentRt);
            BuildClearLayersCard(contentRt);

            // Bottom pinned card: Quick Build to Board (never clipped even at 540px window height!)
            BuildPinnedQuickBuildCard(paletteHost);
        }

        private void BuildToolsCard(RectTransform parent)
        {
            var toolsCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 3f, new RectOffset(6, 6, 5, 5), "ToolsCard");
            var toolsTitle = UiFactory.CreateLabel(toolsCard, Loc.Tr("BRUSH TOOL", "ИНСТРУМЕНТ КИСТИ"), 10.5f, UiTheme.Gold, true);
            UiFactory.FixHeight(toolsTitle.gameObject, 15f);

            // Full-width Navigation tool
            AddToolToggleButton(toolsCard, PaintToolMode.None, Loc.Tr("👁 Inspect / Pan", "👁 Просмотр / Навигация"), fullWidth: true);

            // Compact 2-column pairs for all 12 painting/sculpting tools
            AddToolPairRow(toolsCard,
                PaintToolMode.HeightRaise, Loc.Tr("⬆ Raise", "⬆ Поднять"),
                PaintToolMode.HeightLower, Loc.Tr("⬇ Lower", "⬇ Опустить"),
                "ToolRow_Height1");

            AddToolPairRow(toolsCard,
                PaintToolMode.HeightFlatten, Loc.Tr("═ Flatten", "═ Выровнять"),
                PaintToolMode.HeightSmooth, Loc.Tr("〰 Smooth", "〰 Сгладить"),
                "ToolRow_Height2");

            AddToolPairRow(toolsCard,
                PaintToolMode.BiomePaint, Loc.Tr("🌿 Paint Biome", "🌿 Кисть биома"),
                PaintToolMode.BiomeErase, Loc.Tr("🧹 Erase Biome", "🧹 Стереть биом"),
                "ToolRow_Biome");

            AddToolPairRow(toolsCard,
                PaintToolMode.WaterPaint, Loc.Tr("🌊 Paint Water", "🌊 Нарисовать воду"),
                PaintToolMode.WaterErase, Loc.Tr("✖ Erase Water", "✖ Стереть воду"),
                "ToolRow_Water");

            AddToolPairRow(toolsCard,
                PaintToolMode.RoadPaint, Loc.Tr("🛣 Paint Road", "🛣 Нарисовать дорогу"),
                PaintToolMode.RoadErase, Loc.Tr("✖ Erase Road", "✖ Стереть дорогу"),
                "ToolRow_Road");

            AddToolPairRow(toolsCard,
                PaintToolMode.PropPaint, Loc.Tr("🌲 Paint Props", "🌲 Кисть деталей"),
                PaintToolMode.PropErase, Loc.Tr("✖ Erase Props", "✖ Стереть детали"),
                "ToolRow_Props");
        }

        private void AddToolPairRow(
            Transform parent,
            PaintToolMode leftMode,
            string leftLabel,
            PaintToolMode rightMode,
            string rightLabel,
            string rowName)
        {
            var row = UiFactory.CreateRect(rowName, parent);
            UiFactory.AddHorizontalLayout(row.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(row.gameObject, 22f);

            AddToolToggleButton(row, leftMode, leftLabel, fullWidth: false);
            AddToolToggleButton(row, rightMode, rightLabel, fullWidth: false);
        }

        private void AddToolToggleButton(Transform parent, PaintToolMode mode, string label, bool fullWidth)
        {
            var btn = UiFactory.CreateButton(
                parent,
                label,
                UiTheme.BtnSubtle,
                UiTheme.TextPrimary,
                fullWidth ? 10.5f : 9.5f,
                () => SetActiveTool(mode),
                false,
                TextAlignmentOptions.MidlineLeft,
                $"ToolBtn_{mode}");

            if (fullWidth)
                UiFactory.FixHeight(btn.GameObject, 22f);
            else
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);

            var stripRt = UiFactory.CreateRect("AccentStrip", btn.GameObject.transform);
            stripRt.anchorMin = new Vector2(0f, 0f);
            stripRt.anchorMax = new Vector2(0f, 1f);
            stripRt.pivot = new Vector2(0f, 0.5f);
            stripRt.anchoredPosition = new Vector2(2f, 0f);
            stripRt.sizeDelta = new Vector2(3f, -6f);
            var stripImg = UiFactory.AddBackground(stripRt.gameObject, GetCurrentToolBrushColor(mode), false);

            btn.Label.rectTransform.offsetMin = new Vector2(8f, 1f);
            btn.Label.rectTransform.offsetMax = new Vector2(-3f, -1f);

            _toolButtons[mode] = btn;
            _toolAccentStrips[mode] = stripImg;
        }

        private void BuildRoadStyleSubPanel(RectTransform parent)
        {
            var card = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(6, 6, 5, 5), "RoadStyleSubPanel");
            _roadStyleCard = card.gameObject;

            var typeTitle = UiFactory.CreateLabel(card, Loc.Tr("ROAD TYPE (PRESETS)", "ТИП ДОРОГИ (ПРЕСЕТЫ)"), 10.5f, UiTheme.Gold, true);
            UiFactory.FixHeight(typeTitle.gameObject, 14f);

            var typeRow1 = UiFactory.CreateRect("RoadTypeRow1", card);
            UiFactory.AddHorizontalLayout(typeRow1.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(typeRow1.gameObject, 22f);

            AddRoadTypeButton(typeRow1, RoadType.Trail, Loc.Tr("Trail", "Тропинка"), fullWidth: false);
            AddRoadTypeButton(typeRow1, RoadType.CountryRoad, Loc.Tr("Country Road", "Просёлочная"), fullWidth: false);
            AddRoadTypeButton(card, RoadType.IntercityHighway, Loc.Tr("King's Highway", "Межгородской тракт"), fullWidth: true);

            var matTitle = UiFactory.CreateLabel(card, Loc.Tr("MEDIEVAL MATERIAL (2×2)", "СРЕДНЕВЕКОВЫЙ МАТЕРИАЛ (2×2)"), 10.5f, UiTheme.Gold, true);
            UiFactory.FixHeight(matTitle.gameObject, 14f);

            var allMaterials = RoadCatalog.AllMaterials;
            RectTransform currentRow = null;
            for (int i = 0; i < allMaterials.Count; i++)
            {
                if (i % 2 == 0)
                {
                    currentRow = UiFactory.CreateRect($"EditorRoadMatRow_{i / 2}", card);
                    UiFactory.AddHorizontalLayout(currentRow.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
                    UiFactory.FixHeight(currentRow.gameObject, 22f);
                }

                RoadMaterialDef matDef = allMaterials[i];
                RoadMaterial matId = matDef.Id;
                var btn = UiFactory.CreateButton(
                    currentRow,
                    matDef.NameRu,
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    9.5f,
                    () =>
                    {
                        if (_suppressCallbacks || _settings == null) return;
                        _settings.RoadMaterial = matId;
                        SyncRoadStyleVisuals();
                        NotifySettingsMutated();
                    },
                    true,
                    TextAlignmentOptions.MidlineLeft,
                    $"EditorRoadMatBtn_{matId}");
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);

                var swatchRt = UiFactory.CreateRect("Swatch", btn.GameObject.transform);
                swatchRt.anchorMin = new Vector2(0f, 0f);
                swatchRt.anchorMax = new Vector2(0f, 1f);
                swatchRt.pivot = new Vector2(0f, 0.5f);
                swatchRt.anchoredPosition = new Vector2(2f, 0f);
                swatchRt.sizeDelta = new Vector2(4f, -6f);
                UiFactory.AddBackground(swatchRt.gameObject, ToUnityColor(matDef.PreviewColor), false);

                btn.Label.rectTransform.offsetMin = new Vector2(9f, 1f);
                btn.Label.rectTransform.offsetMax = new Vector2(-3f, -1f);
                _roadMaterialButtons[matId] = btn;
            }

            _roadMaterialDescLabel = UiFactory.CreateLabel(
                card,
                string.Empty,
                9.5f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "EditorRoadMatDesc");
            UiFactory.FixHeight(_roadMaterialDescLabel.gameObject, 28f);
        }

        private void AddRoadTypeButton(Transform parent, RoadType roadType, string label, bool fullWidth)
        {
            var btn = UiFactory.CreateButton(
                parent,
                label,
                UiTheme.BtnSubtle,
                UiTheme.TextPrimary,
                9.5f,
                () =>
                {
                    if (_suppressCallbacks || _settings == null) return;
                    _settings.ApplyRoadTypePreset(roadType);
                    SyncRoadStyleVisuals();
                    NotifySettingsMutated();
                },
                true,
                TextAlignmentOptions.Center,
                $"EditorRoadTypeBtn_{roadType}");

            if (fullWidth)
                UiFactory.FixHeight(btn.GameObject, 22f);
            else
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);

            _roadTypeButtons[roadType] = btn;
        }

        private void BuildWaterTypeSubPanel(RectTransform parent)
        {
            var card = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(6, 6, 5, 5), "WaterTypeSubPanel");
            _waterTypeCard = card.gameObject;

            var title = UiFactory.CreateLabel(card, Loc.Tr("WATER BODY TYPE", "ТИП ВОДОЁМА"), 10.5f, UiTheme.Gold, true);
            UiFactory.FixHeight(title.gameObject, 14f);

            var row = UiFactory.CreateRect("WaterTypeRow", card);
            UiFactory.AddHorizontalLayout(row.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(row.gameObject, 22f);

            AddWaterTypeButton(row, WaterBrushType.Stream, Loc.Tr("Stream", "Ручей"), 1.5f);
            AddWaterTypeButton(row, WaterBrushType.River, Loc.Tr("River", "Река"), 3.0f);
            AddWaterTypeButton(row, WaterBrushType.Lake, Loc.Tr("Lake", "Озеро"), 6.0f);

            var hintLbl = UiFactory.CreateLabel(
                card,
                Loc.Tr(
                    "Stream & River: carve a valley with sloped banks • Lake: level basin + lily pads",
                    "Ручей и Река: прорезают долину с пологими берегами • Озеро: ровная котловина + кувшинки"),
                9.5f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "WaterBrushHint");
            UiFactory.FixHeight(hintLbl.gameObject, 30f);

            _editorShoreBlendSlider = UiFactory.CreateLabeledSlider(
                card,
                Loc.Tr("Bank / Beach Width", "Ширина берега / пляжа"),
                1f,
                14f,
                _settings != null ? _settings.ShoreBlendCells : 5f,
                true,
                v =>
                {
                    int c = Mathf.RoundToInt(v);
                    return Loc.Tr($"{c} cells ({c * 2} u.)", $"{c} яч. ({c * 2} ед.)");
                },
                v =>
                {
                    if (_suppressCallbacks || _settings == null) return;
                    _settings.ShoreBlendCells = Mathf.RoundToInt(v);
                    NotifySettingsMutated();
                },
                stepSize: 1f);
            TightenSliderValueWidth(_editorShoreBlendSlider, 74f, 86f);

            _editorShoreTilesToggleBtn = UiFactory.CreateButton(
                card,
                Loc.Tr("[✓] Sand / gravel along water", "[✓] Песок / галька у воды"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                9.5f,
                () =>
                {
                    if (_suppressCallbacks || _settings == null) return;
                    _settings.BlendShorelineTiles = !_settings.BlendShorelineTiles;
                    SyncWaterSettingsVisuals();
                    NotifySettingsMutated();
                },
                false,
                TextAlignmentOptions.MidlineLeft,
                "EditorShoreTilesBtn");
            UiFactory.FixHeight(_editorShoreTilesToggleBtn.GameObject, 22f);
        }

        private void AddWaterTypeButton(Transform parent, WaterBrushType waterType, string label, float defaultRadius)
        {
            var btn = UiFactory.CreateButton(
                parent,
                label,
                UiTheme.BtnSubtle,
                UiTheme.TextPrimary,
                10f,
                () =>
                {
                    _activeWaterType = waterType;
                    SyncWaterTypeVisuals();
                    UpdateToolAccentStrip(PaintToolMode.WaterPaint);
                    SetBrushRadius(defaultRadius);
                    UpdateCanvasBrushPreview();
                },
                true,
                TextAlignmentOptions.Center,
                $"WaterTypeBtn_{waterType}");
            UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);

            var swatchRt = UiFactory.CreateRect("WaterSwatch", btn.GameObject.transform);
            swatchRt.anchorMin = new Vector2(0f, 0f);
            swatchRt.anchorMax = new Vector2(0f, 1f);
            swatchRt.pivot = new Vector2(0f, 0.5f);
            swatchRt.anchoredPosition = new Vector2(2f, 0f);
            swatchRt.sizeDelta = new Vector2(3f, -6f);
            UiFactory.AddBackground(
                swatchRt.gameObject,
                InteractiveMapCanvas.GetToolBrushColor(PaintToolMode.WaterPaint, _selectedPaintBiome, _selectedPropCategory, waterType),
                false);
            btn.Label.rectTransform.offsetMin = new Vector2(7f, 1f);

            _waterTypeButtons[waterType] = btn;
        }

        private void BuildBiomePickerSubPanel(RectTransform parent)
        {
            var biomeCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(6, 6, 5, 5), "BiomeSwatchCard");
            _biomePickerCard = biomeCard.gameObject;
            var biomeTitle = UiFactory.CreateLabel(
                biomeCard,
                Loc.Tr($"BRUSH BIOME ({BiomeCatalog.AllBiomes.Count})", $"БИОМ КИСТИ ({BiomeCatalog.AllBiomes.Count})"),
                10.5f,
                UiTheme.Gold,
                true);
            UiFactory.FixHeight(biomeTitle.gameObject, 14f);

            BuildCompactBiomeSwatchGrid(biomeCard);

            _selectedBiomeLabel = UiFactory.CreateLabel(
                biomeCard,
                string.Empty,
                9.5f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.MidlineLeft,
                false,
                "SelectedBiomeInfo");
            UiFactory.FixHeight(_selectedBiomeLabel.gameObject, 15f);
        }

        private void BuildCompactBiomeSwatchGrid(Transform parent)
        {
            var allBiomes = BiomeCatalog.AllBiomes;
            RectTransform currentRow = null;

            // 2-column x 5-row grid cleanly fits all 10 biomes (with Луга and Лес side by side at top)
            for (int i = 0; i < allBiomes.Count; i++)
            {
                if (i % 2 == 0)
                {
                    currentRow = UiFactory.CreateRect($"PaintBiomeRow_{i / 2}", parent);
                    UiFactory.AddHorizontalLayout(currentRow.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
                    UiFactory.FixHeight(currentRow.gameObject, 22f);
                }

                BiomeDefinition def = allBiomes[i];
                BiomeId id = def.Id;

                var btn = UiFactory.CreateButton(
                    currentRow,
                    def.ShortNameRu,
                    UiTheme.BtnSubtle,
                    UiTheme.TextPrimary,
                    9.5f,
                    () =>
                    {
                        _selectedPaintBiome = id;
                        SyncBiomeSwatchVisuals();
                        UpdateToolAccentStrip(PaintToolMode.BiomePaint);
                        UpdateCanvasBrushPreview();
                    },
                    true,
                    TextAlignmentOptions.MidlineLeft,
                    $"PaintBiomeBtn_{id}");
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);

                var swatchRt = UiFactory.CreateRect("Swatch", btn.GameObject.transform);
                swatchRt.anchorMin = new Vector2(0f, 0f);
                swatchRt.anchorMax = new Vector2(0f, 1f);
                swatchRt.pivot = new Vector2(0f, 0.5f);
                swatchRt.anchoredPosition = new Vector2(2f, 0f);
                swatchRt.sizeDelta = new Vector2(4f, -6f);
                UiFactory.AddBackground(swatchRt.gameObject, ToUnityColor(def.AccentColor), false);

                btn.Label.rectTransform.offsetMin = new Vector2(9f, 1f);
                btn.Label.rectTransform.offsetMax = new Vector2(-3f, -1f);
                _biomeSwatchButtons[id] = btn;
            }

            if (allBiomes.Count % 2 == 1 && currentRow != null)
            {
                var spacer = UiFactory.CreateRect("PaintBiomeSpacer", currentRow);
                UiFactory.SetLayout(spacer.gameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);
            }
        }

        private void BuildPropPickerSubPanel(RectTransform parent)
        {
            var card = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(6, 6, 5, 5), "PropPickerSubPanel");
            _propPickerCard = card.gameObject;

            var title = UiFactory.CreateLabel(card, Loc.Tr("DETAIL CATEGORY", "ТИП ДЕТАЛЕЙ"), 10.5f, UiTheme.Gold, true);
            UiFactory.FixHeight(title.gameObject, 14f);

            AddPropCategoryButton(card, PropCategory.AllBiome, Loc.Tr("All (Biome Auto)", "Все (биом)"), fullWidth: true);

            var row1 = UiFactory.CreateRect("PropCatRow1", card);
            UiFactory.AddHorizontalLayout(row1.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(row1.gameObject, 22f);
            AddPropCategoryButton(row1, PropCategory.Trees, Loc.Tr("Trees", "Деревья"), fullWidth: false);
            AddPropCategoryButton(row1, PropCategory.Grass, Loc.Tr("Grass / Flora", "Трава / Флора"), fullWidth: false);

            var row2 = UiFactory.CreateRect("PropCatRow2", card);
            UiFactory.AddHorizontalLayout(row2.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(row2.gameObject, 22f);
            AddPropCategoryButton(row2, PropCategory.Rocks, Loc.Tr("Rocks", "Камни"), fullWidth: false);
            AddPropCategoryButton(row2, PropCategory.Debris, Loc.Tr("Logs / Debris", "Мусор / Декор"), fullWidth: false);

            _propLimitReadoutLabel = UiFactory.CreateLabel(
                card,
                Loc.Tr("Cap: ≤3 obj./tile", "Лимит: ≤3 об./тайл"),
                9.5f,
                UiTheme.Emerald,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "PropLimitReadout");
            UiFactory.FixHeight(_propLimitReadoutLabel.gameObject, 26f);
        }

        private void AddPropCategoryButton(Transform parent, PropCategory category, string label, bool fullWidth)
        {
            var btn = UiFactory.CreateButton(
                parent,
                label,
                UiTheme.BtnSubtle,
                UiTheme.TextPrimary,
                9.5f,
                () =>
                {
                    _selectedPropCategory = category;
                    SyncPropCategoryVisuals();
                    UpdateToolAccentStrip(PaintToolMode.PropPaint);
                    UpdateCanvasBrushPreview();
                },
                true,
                TextAlignmentOptions.MidlineLeft,
                $"PropCatBtn_{category}");

            if (fullWidth)
                UiFactory.FixHeight(btn.GameObject, 22f);
            else
                UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);

            var swatchRt = UiFactory.CreateRect("Swatch", btn.GameObject.transform);
            swatchRt.anchorMin = new Vector2(0f, 0f);
            swatchRt.anchorMax = new Vector2(0f, 1f);
            swatchRt.pivot = new Vector2(0f, 0.5f);
            swatchRt.anchoredPosition = new Vector2(2f, 0f);
            swatchRt.sizeDelta = new Vector2(4f, -6f);
            UiFactory.AddBackground(swatchRt.gameObject, ToUnityColor(PropCatalog.GetCategoryPreviewColor(category)), false);

            btn.Label.rectTransform.offsetMin = new Vector2(9f, 1f);
            btn.Label.rectTransform.offsetMax = new Vector2(-3f, -1f);
            _propCategoryButtons[category] = btn;
        }

        private void BuildBrushParamsCard(RectTransform parent)
        {
            var paramsCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 4f, new RectOffset(6, 6, 5, 5), "BrushParamsCard");
            var paramsTitle = UiFactory.CreateLabel(paramsCard, Loc.Tr("BRUSH PARAMETERS", "ПАРАМЕТРЫ КИСТИ"), 10.5f, UiTheme.Gold, true);
            UiFactory.FixHeight(paramsTitle.gameObject, 15f);

            _radiusSlider = UiFactory.CreateLabeledSlider(
                paramsCard,
                Loc.Tr("Brush Radius", "Радиус кисти"),
                1.0f,
                16.0f,
                _brushRadiusCells,
                false,
                v => FormatRadiusLabel(Mathf.Round(v * 2f) * 0.5f),
                v =>
                {
                    if (_suppressCallbacks) return;
                    _brushRadiusCells = Mathf.Clamp(Mathf.Round(v * 2f) * 0.5f, 1.0f, 16.0f);
                    UpdateCanvasBrushPreview();
                },
                stepSize: 0.5f);
            TightenSliderValueWidth(_radiusSlider, 84f, 96f);

            _strengthSlider = UiFactory.CreateLabeledSlider(
                paramsCard,
                Loc.Tr("Strength / Falloff", "Сила / Мягкость"),
                0.10f,
                1.00f,
                _brushStrength01,
                false,
                v => $"{Mathf.RoundToInt(v * 100f)}%",
                v =>
                {
                    if (_suppressCallbacks) return;
                    _brushStrength01 = Mathf.Clamp(v, 0.10f, 1.00f);
                },
                stepSize: 0.05f);
            TightenSliderValueWidth(_strengthSlider, 52f, 60f);

            // Flatten target height controls (shown only when HeightFlatten is selected)
            var flattenGroup = UiFactory.CreateRect("FlattenOptionsGroup", paramsCard);
            _flattenOptionsGroup = flattenGroup.gameObject;
            UiFactory.AddVerticalLayout(_flattenOptionsGroup, 4f, null, TextAnchor.UpperLeft, true, false);

            _flattenTargetSlider = UiFactory.CreateLabeledSlider(
                flattenGroup,
                Loc.Tr("Target Height", "Целевая высота"),
                0f,
                1f,
                _flattenTargetNorm01,
                false,
                FormatFlattenTargetLabel,
                v =>
                {
                    if (_suppressCallbacks) return;
                    _flattenTargetNorm01 = Mathf.Clamp01(v);
                },
                stepSize: 0.05f);
            TightenSliderValueWidth(_flattenTargetSlider, 84f, 96f);

            _flattenAutoPickBtn = UiFactory.CreateButton(
                flattenGroup,
                Loc.Tr("[✓] Sample height on click", "[✓] Брать высоту по клику"),
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                10f,
                () =>
                {
                    _flattenAutoPickOnClick = !_flattenAutoPickOnClick;
                    SyncFlattenAutoPickVisual();
                },
                false,
                TextAlignmentOptions.MidlineLeft,
                "FlattenAutoPickBtn");
            UiFactory.FixHeight(_flattenAutoPickBtn.GameObject, 22f);

            var hotkeyHint = UiFactory.CreateLabel(
                paramsCard,
                Loc.Tr("Keys: [ / ] radius • Ctrl+Z / Y", "Клавиши: [ / ] радиус • Ctrl+Z / Y"),
                9.5f,
                UiTheme.TextMuted,
                false,
                TextAlignmentOptions.MidlineLeft,
                false,
                "HotkeyHint");
            UiFactory.FixHeight(hotkeyHint.gameObject, 14f);
        }

        private void BuildClearLayersCard(RectTransform parent)
        {
            var clearCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 3f, new RectOffset(6, 6, 5, 5), "ClearLayersCard");
            var clearTitle = UiFactory.CreateLabel(clearCard, Loc.Tr("CLEAR PAINTED LAYERS", "СБРОС РУЧНЫХ СЛОЁВ"), 10.5f, UiTheme.Gold, true);
            UiFactory.FixHeight(clearTitle.gameObject, 15f);

            _editsSummaryLabel = UiFactory.CreateLabel(
                clearCard,
                Loc.Tr("No manual edits", "Ручных правок нет"),
                9.5f,
                UiTheme.TextMuted,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "EditsSummaryLabel");
            UiFactory.FixHeight(_editsSummaryLabel.gameObject, 24f);

            var clearRow1 = UiFactory.CreateRect("ClearRow1", clearCard);
            UiFactory.AddHorizontalLayout(clearRow1.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(clearRow1.gameObject, 22f);

            _clearHeightsBtn = CreateClearLayerBtn(clearRow1, Loc.Tr("Heights", "Высоты"), HandleClearHeightsClicked, false, "ClearHeightsBtn");
            _clearBiomesBtn = CreateClearLayerBtn(clearRow1, Loc.Tr("Biomes", "Биомы"), HandleClearBiomesClicked, false, "ClearBiomesBtn");

            var clearRow2 = UiFactory.CreateRect("ClearRow2", clearCard);
            UiFactory.AddHorizontalLayout(clearRow2.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(clearRow2.gameObject, 22f);

            _clearWaterBtn = CreateClearLayerBtn(clearRow2, Loc.Tr("Water", "Вода"), HandleClearWaterClicked, false, "ClearWaterBtn");
            _clearRoadsBtn = CreateClearLayerBtn(clearRow2, Loc.Tr("Roads", "Дороги"), HandleClearRoadsClicked, false, "ClearRoadsBtn");

            var clearRow3 = UiFactory.CreateRect("ClearRow3", clearCard);
            UiFactory.AddHorizontalLayout(clearRow3.gameObject, 3f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(clearRow3.gameObject, 22f);

            _clearPropsBtn = CreateClearLayerBtn(clearRow3, Loc.Tr("Props", "Детали"), HandleClearPropsClicked, false, "ClearPropsBtn");
            _clearAllBtn = CreateClearLayerBtn(clearRow3, Loc.Tr("Clear All", "Сбросить всё"), HandleClearAllClicked, true, "ClearAllBtn", UiTheme.BtnDanger);
        }

        private static StyledButton CreateClearLayerBtn(
            Transform parent,
            string text,
            Action onClick,
            bool bold,
            string name,
            Color? bg = null)
        {
            var btn = UiFactory.CreateButton(
                parent,
                text,
                bg ?? UiTheme.BtnSubtle,
                UiTheme.TextPrimary,
                9.5f,
                onClick,
                bold,
                TextAlignmentOptions.Center,
                name);
            UiFactory.SetLayout(btn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);
            return btn;
        }

        private void BuildPinnedQuickBuildCard(RectTransform parent)
        {
            var buildCard = UiFactory.CreateCard(parent, UiTheme.CardBg, 3f, new RectOffset(6, 6, 5, 5), "QuickBuildCard");
            UiFactory.SetLayout(buildCard.gameObject, flexibleWidth: 1f, flexibleHeight: 0f);

            var buildTitle = UiFactory.CreateLabel(buildCard, Loc.Tr("QUICK BUILD", "БЫСТРАЯ ПОСТРОЙКА"), 10.5f, UiTheme.Gold, true);
            UiFactory.FixHeight(buildTitle.gameObject, 14f);

            _generateOnBoardBtn = UiFactory.CreateButton(
                buildCard,
                Loc.Tr("⚡ GENERATE ON BOARD", "⚡ СГЕНЕРИРОВАТЬ НА СТОЛ"),
                UiTheme.BtnPrimaryGreen,
                UiTheme.TextPrimary,
                11f,
                HandleGenerateOnBoardClicked,
                true,
                TextAlignmentOptions.Center,
                "EditorGenerateBtn");
            UiFactory.AddBorder(_generateOnBoardBtn.GameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixHeight(_generateOnBoardBtn.GameObject, 28f);

            _buildStatusLabel = UiFactory.CreateLabel(
                buildCard,
                Loc.Tr("Ready to edit.", "Готово к редактированию."),
                9.5f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "EditorStatusLabel");
            _buildStatusLabel.enableAutoSizing = true;
            _buildStatusLabel.fontSizeMin = 7.8f;
            _buildStatusLabel.fontSizeMax = 9.5f;
            _buildStatusLabel.overflowMode = TextOverflowModes.Overflow;
            UiFactory.FixHeight(_buildStatusLabel.gameObject, 36f);
        }

        private static void CreateCardinalCompassBadge(RectTransform frame, string text, bool isNorth, Vector2 anchor, Vector2 offset)
        {
            var rt = UiFactory.CreateRect($"CompassBadge_{text}", frame);
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = offset;
            rt.sizeDelta = new Vector2(18f, 15f);
            UiFactory.AddBackground(rt.gameObject, new Color(0.05f, 0.07f, 0.11f, 0.80f), false);
            UiFactory.AddBorder(rt.gameObject, UiTheme.BorderSubtle, 1f);
            var lbl = UiFactory.CreateLabel(rt, text, 9f, isNorth ? UiTheme.Gold : UiTheme.TextSecondary, true, TextAlignmentOptions.Center, false);
            UiFactory.Stretch(lbl.rectTransform);
        }

        private void BuildRightMapWorkspace(RectTransform parent)
        {
            var rightCol = UiFactory.CreateRect("RightMapWorkspace", parent);
            UiFactory.SetLayout(rightCol.gameObject, flexibleWidth: 1f, flexibleHeight: 1f, minWidth: 340f, minHeight: 220f);
            UiFactory.AddVerticalLayout(rightCol.gameObject, 4f, null, TextAnchor.UpperLeft, true, false);

            var canvasFrame = UiFactory.CreateRect("MapViewportFrame", rightCol);
            UiFactory.AddBackground(canvasFrame.gameObject, new Color(0.03f, 0.038f, 0.055f, 1f), false);
            UiFactory.AddBorder(canvasFrame.gameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.SetLayout(canvasFrame.gameObject, flexibleWidth: 1f, flexibleHeight: 1f, minHeight: 180f);

            var canvasRt = UiFactory.CreateRect("InteractiveMapCanvas", canvasFrame);
            UiFactory.Stretch(canvasRt, 1f, 1f, 1f, 1f);
            _mapCanvas = canvasRt.gameObject.AddComponent<InteractiveMapCanvas>();
            _mapCanvas.EnsureInitialized();

            CreateCardinalCompassBadge(canvasFrame, Loc.Tr("N", "С"), true, new Vector2(0.5f, 1f), new Vector2(0f, -4f));
            CreateCardinalCompassBadge(canvasFrame, Loc.Tr("S", "Ю"), false, new Vector2(0.5f, 0f), new Vector2(0f, 4f));
            CreateCardinalCompassBadge(canvasFrame, Loc.Tr("W", "З"), false, new Vector2(0f, 0.5f), new Vector2(4f, 0f));
            CreateCardinalCompassBadge(canvasFrame, Loc.Tr("E", "В"), false, new Vector2(1f, 0.5f), new Vector2(-4f, 0f));

            _mapCanvas.OnStrokeBegin += HandleStrokeBegin;
            _mapCanvas.OnStrokeSegment += HandleStrokeSegment;
            _mapCanvas.OnStrokeEnd += HandleStrokeEnd;
            _mapCanvas.OnHoverCellChanged += HandleHoverCellChanged;
            _mapCanvas.OnZoomChanged += HandleZoomChanged;

            // Crisp 22px bottom info bar
            var infoBar = UiFactory.CreateRect("BottomInfoBar", rightCol);
            UiFactory.AddBackground(infoBar.gameObject, UiTheme.TitleBarBg, false);
            UiFactory.AddBorder(infoBar.gameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.FixHeight(infoBar.gameObject, 22f);
            UiFactory.AddHorizontalLayout(infoBar.gameObject, 8f, new RectOffset(8, 8, 2, 2), TextAnchor.MiddleLeft, false, false);

            _cursorInfoLabel = UiFactory.CreateLabel(
                infoBar,
                Loc.Tr("Hover over the map to inspect cell details.", "Наведите курсор на карту для просмотра параметров ячейки."),
                10f,
                UiTheme.TextPrimary,
                false,
                TextAlignmentOptions.MidlineLeft,
                false,
                "CursorInfoLabel");
            UiFactory.SetLayout(_cursorInfoLabel.gameObject, minWidth: 140f, flexibleWidth: 1f, minHeight: 18f, preferredHeight: 18f, flexibleHeight: 0f);

            var hintLbl = UiFactory.CreateLabel(
                infoBar,
                Loc.Tr("LMB: paint • RMB/MMB: pan • Wheel: zoom", "ЛКМ: рисовать • ПКМ/СКМ: двигать • Колесо: зум"),
                9.5f,
                UiTheme.TextMuted,
                false,
                TextAlignmentOptions.MidlineRight,
                false,
                "ControlsHintLabel");
            UiFactory.SetLayout(hintLbl.gameObject, minWidth: 210f, preferredWidth: 262f, flexibleWidth: 0f, minHeight: 18f, preferredHeight: 18f, flexibleHeight: 0f);
        }

        private void BuildResizeCorner(RectTransform rootRt)
        {
            var cornerRt = UiFactory.CreateRect("EditorResizeGrip", rootRt);
            var le = cornerRt.gameObject.AddComponent<LayoutElement>();
            le.ignoreLayout = true;

            cornerRt.anchorMin = new Vector2(1f, 0f);
            cornerRt.anchorMax = new Vector2(1f, 0f);
            cornerRt.pivot = new Vector2(1f, 0f);
            cornerRt.anchoredPosition = new Vector2(-2f, 2f);
            cornerRt.sizeDelta = new Vector2(18f, 18f);

            UiFactory.AddBackground(cornerRt.gameObject, new Color(0.85f, 0.65f, 0.28f, 0.24f), true);
            var lbl = UiFactory.CreateLabel(cornerRt, "◢", 10.5f, UiTheme.Gold, false, TextAlignmentOptions.BottomRight, false);
            UiFactory.Stretch(lbl.rectTransform, 0f, 0f, 2f, 0f);

            var resize = cornerRt.gameObject.AddComponent<WindowResizeHandle>();
            resize.TargetWindow = rootRt;
            resize.MinSize = MinWindowSize;
            resize.MaxSize = MaxWindowSize;
        }

        private void HandleStrokeBegin(int gx, int gz)
        {
            if (_paintOverlay == null || _settings == null || _activeTool == PaintToolMode.None)
                return;

            // If panel resized the grid during debounce, flush rebuild first so base height & overlay dimensions match
            if (_currentResult != null &&
                (_currentResult.Width2x2 != _settings.GridWidth2x2 || _currentResult.Depth2x2 != _settings.GridDepth2x2))
            {
                TriggerOverlayRebuildNow();
            }

            _paintOverlay.EnsureSize(_settings.GridWidth2x2, _settings.GridDepth2x2);

            bool autoEnabledSetting = false;
            if (_activeTool == PaintToolMode.RoadPaint && !_settings.EnableRoads)
            {
                _settings.EnableRoads = true;
                autoEnabledSetting = true;
            }
            else if (_activeTool == PaintToolMode.PropPaint && !_settings.EnableProps)
            {
                _settings.EnableProps = true;
                autoEnabledSetting = true;
            }

            if (_activeTool == PaintToolMode.HeightFlatten &&
                _flattenAutoPickOnClick &&
                _currentResult != null &&
                gx >= 0 && gx < _currentResult.Width2x2 &&
                gz >= 0 && gz < _currentResult.Depth2x2)
            {
                _flattenTargetNorm01 = Mathf.Clamp01(_currentResult.NormalizedHeightGrid[gx, gz]);
                SyncFlattenTargetSlider();
            }

            if (_activeTool == PaintToolMode.WaterPaint)
            {
                if (_activeWaterType == WaterBrushType.Lake &&
                    _currentResult != null &&
                    gx >= 0 && gx < _currentResult.Width2x2 &&
                    gz >= 0 && gz < _currentResult.Depth2x2)
                {
                    ref TerrainCell2x2 startCell = ref _currentResult.Cells[gx, gz];
                    _lakeTargetStep = (startCell.IsWater && startCell.WaterKind == WaterBodyKind.Lake)
                        ? (short)Math.Max(0, startCell.ElevationStep)
                        : TerrainPaintOverlay.WaterTargetStepAuto;
                }
                else
                {
                    _lakeTargetStep = TerrainPaintOverlay.WaterTargetStepAuto;
                }
            }

            _paintOverlay.BeginUndoStroke();
            _strokeChangedAnyCell = false;

            float[,] baseHeight = _currentResult != null ? _currentResult.BaseNormalizedHeightGrid : null;
            bool changed = _paintOverlay.ApplyBrush(
                _activeTool,
                gx,
                gz,
                _brushRadiusCells,
                _brushStrength01,
                _selectedPaintBiome,
                _flattenTargetNorm01,
                baseHeight,
                _activeWaterType,
                _lakeTargetStep,
                _selectedPropCategory);

            if (changed)
                _strokeChangedAnyCell = true;

            if (autoEnabledSetting)
            {
                SyncSettingsUI();
                if (_onSettingsMutated != null)
                    _onSettingsMutated.Invoke();
                else
                    RequestOverlayRebuild(immediate: true);
                SyncOverlayButtonsAndSummary();
            }
            else if (changed)
            {
                int cellCount = _settings.GridWidth2x2 * _settings.GridDepth2x2;
                RequestOverlayRebuild(immediate: cellCount <= 4096);
            }
        }

        private void HandleStrokeSegment(int x0, int z0, int x1, int z1)
        {
            if (_paintOverlay == null || _settings == null || _activeTool == PaintToolMode.None)
                return;

            float[,] baseHeight = _currentResult != null ? _currentResult.BaseNormalizedHeightGrid : null;
            bool changed = _paintOverlay.ApplyBrushLine(
                _activeTool,
                x0,
                z0,
                x1,
                z1,
                _brushRadiusCells,
                _brushStrength01,
                _selectedPaintBiome,
                _flattenTargetNorm01,
                baseHeight,
                skipStartPoint: true,
                waterType: _activeWaterType,
                lakeTargetStep: _lakeTargetStep,
                paintPropCategory: _selectedPropCategory);

            if (changed)
            {
                _strokeChangedAnyCell = true;
                int cellCount = _settings.GridWidth2x2 * _settings.GridDepth2x2;
                RequestOverlayRebuild(immediate: cellCount <= 1024);
            }
        }

        private void HandleStrokeEnd()
        {
            _paintOverlay?.CommitUndoStroke(_strokeChangedAnyCell);
            _strokeChangedAnyCell = false;

            if (_rebuildDirty)
            {
                _rebuildDirty = false;
                TriggerOverlayRebuildNow();
            }
            else
            {
                SyncOverlayButtonsAndSummary();
            }
        }

        private void HandleHoverCellChanged(int gx, int gz, bool isInside)
        {
            UpdateCursorInfoBar(gx, gz, isInside);
        }

        private void HandleZoomChanged(float zoom)
        {
            if (_zoomPercentLabel != null)
                _zoomPercentLabel.text = $"{Mathf.RoundToInt(zoom * 100f)}%";

            if (_mapCanvas != null)
            {
                bool inside = _mapCanvas.IsPointerInside && _mapCanvas.HoverGridX >= 0;
                UpdateCursorInfoBar(_mapCanvas.HoverGridX, _mapCanvas.HoverGridZ, inside);
            }
        }

        private void HandleUndoClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.CanUndo)
                return;

            if (_paintOverlay.Undo())
            {
                RequestOverlayRebuild(immediate: true);
                SetStatus(Loc.Tr($"Stroke undone (remaining: {_paintOverlay.UndoCount}).", $"Отмена штриха (осталось: {_paintOverlay.UndoCount})."), UiTheme.TextSecondary);
            }
        }

        private void HandleRedoClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.CanRedo)
                return;

            if (_paintOverlay.Redo())
            {
                RequestOverlayRebuild(immediate: true);
                SetStatus(Loc.Tr($"Stroke redone (redos: {_paintOverlay.RedoCount}).", $"Повтор штриха (повторов: {_paintOverlay.RedoCount})."), UiTheme.TextSecondary);
            }
        }

        private void HandleClearHeightsClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.HasHeightEdits)
                return;

            _paintOverlay.ClearHeights(recordUndo: true);
            RequestOverlayRebuild(immediate: true);
            SetStatus(Loc.Tr("Manual height layer cleared.", "Ручной слой высот сброшен."), UiTheme.Gold);
        }

        private void HandleClearBiomesClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.HasBiomeEdits)
                return;

            _paintOverlay.ClearBiomes(recordUndo: true);
            RequestOverlayRebuild(immediate: true);
            SetStatus(Loc.Tr("Manual biome layer cleared.", "Ручной слой биомов сброшен."), UiTheme.Gold);
        }

        private void HandleClearWaterClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.HasWaterEdits)
                return;

            _paintOverlay.ClearWater(recordUndo: true);
            RequestOverlayRebuild(immediate: true);
            SetStatus(Loc.Tr("Manual water layer cleared.", "Ручной слой воды сброшен."), UiTheme.Gold);
        }

        private void HandleClearRoadsClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.HasRoadEdits)
                return;

            _paintOverlay.ClearRoads(recordUndo: true);
            RequestOverlayRebuild(immediate: true);
            SetStatus(Loc.Tr("Manual road layer cleared.", "Ручной слой дорог сброшен."), UiTheme.Gold);
        }

        private void HandleClearPropsClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.HasPropEdits)
                return;

            _paintOverlay.ClearProps(recordUndo: true);
            RequestOverlayRebuild(immediate: true);
            SetStatus(Loc.Tr("Manual props layer cleared.", "Ручной слой деталей сброшен."), UiTheme.Gold);
        }

        private void HandleClearAllClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.HasAnyEdits)
                return;

            _paintOverlay.ClearAll(recordUndo: true);
            RequestOverlayRebuild(immediate: true);
            SetStatus(Loc.Tr("All manual brush edits cleared.", "Все ручные правки кисти сброшены."), UiTheme.Gold);
        }

        private void HandleGenerateOnBoardClicked()
        {
            if (_rebuildDirty)
            {
                _rebuildDirty = false;
                TriggerOverlayRebuildNow();
            }

            if (_onGenerateOnBoardRequested != null)
            {
                _onGenerateOnBoardRequested.Invoke();
                return;
            }

            if (_currentResult == null && _settings != null)
                _currentResult = TerrainGeneratorEngine.Generate(_settings, _paintOverlay);

            if (_currentResult == null)
            {
                SetStatus(Loc.Tr("No terrain data to generate.", "Нет данных рельефа для генерации."), UiTheme.Amber);
                return;
            }

            if (TaleSpireTerrainBridge.TryPlaceTerrainOnBoard(_currentResult, _settings, _logger, out string msg))
                SetStatus(msg, UiTheme.Emerald);
            else
                SetStatus(msg, UiTheme.Amber);
        }

        private void NotifySettingsMutated()
        {
            if (_onSettingsMutated != null)
            {
                _onSettingsMutated.Invoke();
                return;
            }

            RequestOverlayRebuild(immediate: true);
        }

        private void RequestOverlayRebuild(bool immediate)
        {
            if (immediate)
            {
                _rebuildDirty = false;
                TriggerOverlayRebuildNow();
                _nextRebuildTime = Time.unscaledTime + 0.045f;
            }
            else
            {
                _rebuildDirty = true;
                if (Time.unscaledTime >= _nextRebuildTime)
                {
                    _rebuildDirty = false;
                    TriggerOverlayRebuildNow();
                    _nextRebuildTime = Time.unscaledTime + 0.045f;
                }
            }
        }

        private void TriggerOverlayRebuildNow()
        {
            if (_onPaintOverlayMutated != null)
            {
                _onPaintOverlayMutated.Invoke();
                SyncOverlayButtonsAndSummary();
                return;
            }

            // Standalone fallback if no parent panel callback is attached
            if (_settings != null)
            {
                try
                {
                    var rebuilt = TerrainGeneratorEngine.Generate(_settings, _paintOverlay);
                    RefreshFromTerrain(rebuilt, sharedTexture: null, previewMode: _previewMode);
                }
                catch (Exception ex)
                {
                    _logger?.LogError($"ExpandedMapModalView terrain rebuild failed: {ex}");
                    SetStatus(Loc.Tr($"Rebuild error: {ex.Message}", $"Ошибка пересчёта: {ex.Message}"), UiTheme.Amber);
                }
            }
        }

        private Texture2D RenderOwnedPreviewTexture(TerrainGenerationResult result, PreviewRenderMode mode)
        {
            int w = result.Width2x2;
            int d = result.Depth2x2;

            if (_ownedPreviewTexture == null || _ownedPreviewTexture.width != w || _ownedPreviewTexture.height != d)
            {
                if (_ownedPreviewTexture != null)
                    Destroy(_ownedPreviewTexture);

                _ownedPreviewTexture = new Texture2D(w, d, TextureFormat.RGBA32, false)
                {
                    name = "TSTerrainGenerator_ModalPreviewTex",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
            }

            int pixelCount = w * d;
            if (_ownedRgbBuffer == null || _ownedRgbBuffer.Length != pixelCount)
                _ownedRgbBuffer = new RgbColor[pixelCount];
            if (_ownedColorBuffer == null || _ownedColorBuffer.Length != pixelCount)
                _ownedColorBuffer = new Color32[pixelCount];

            RgbColor[] rgb = result.RenderPreviewPixels(mode, _ownedRgbBuffer);
            Color32[] cols = _ownedColorBuffer;
            for (int i = 0; i < rgb.Length; i++)
            {
                RgbColor c = rgb[i];
                cols[i] = new Color32(c.R, c.G, c.B, 255);
            }

            _ownedPreviewTexture.SetPixels32(cols);
            _ownedPreviewTexture.Apply(false, false);
            return _ownedPreviewTexture;
        }

        private void SyncAllControls()
        {
            SyncToolSelectionVisuals();
            SyncRoadStyleVisuals();
            SyncWaterTypeVisuals();
            SyncBiomeSwatchVisuals();
            SyncPropCategoryVisuals();
            SyncPropLimitReadout();
            SyncShowPropsToggleVisual();
            SyncFlattenTargetSlider();
            SyncFlattenAutoPickVisual();
            UpdatePreviewModeHighlights();
            SyncOverlayButtonsAndSummary();

            if (_zoomPercentLabel != null && _mapCanvas != null)
                _zoomPercentLabel.text = $"{_mapCanvas.ZoomPercent}%";
        }

        private void SyncToolSelectionVisuals()
        {
            foreach (var kv in _toolButtons)
            {
                bool active = kv.Key == _activeTool;
                HighlightToggleBtn(kv.Value, active);
                kv.Value.Label.font = active ? UiTheme.BoldFont : UiTheme.RegularFont;
            }

            if (_roadStyleCard != null)
                _roadStyleCard.SetActive(_activeTool == PaintToolMode.RoadPaint || _activeTool == PaintToolMode.RoadErase);

            if (_waterTypeCard != null)
                _waterTypeCard.SetActive(_activeTool == PaintToolMode.WaterPaint || _activeTool == PaintToolMode.WaterErase);

            if (_biomePickerCard != null)
                _biomePickerCard.SetActive(_activeTool == PaintToolMode.BiomePaint);

            if (_propPickerCard != null)
                _propPickerCard.SetActive(_activeTool == PaintToolMode.PropPaint);

            if (_flattenOptionsGroup != null)
                _flattenOptionsGroup.SetActive(_activeTool == PaintToolMode.HeightFlatten);

            UpdateCanvasBrushPreview();
        }

        private void SyncRoadStyleVisuals()
        {
            if (_settings == null)
                return;

            foreach (var kv in _roadTypeButtons)
                HighlightToggleBtn(kv.Value, kv.Key == _settings.RoadType);

            foreach (var kv in _roadMaterialButtons)
                HighlightToggleBtn(kv.Value, kv.Key == _settings.RoadMaterial);

            if (_roadMaterialDescLabel != null)
            {
                RoadMaterialDef mat = RoadCatalog.GetMaterial(_settings.RoadMaterial);
                _roadMaterialDescLabel.text = $"{mat.NameRu}: {mat.TilesSummaryRu}";
            }
        }

        private void SyncWaterTypeVisuals()
        {
            foreach (var kv in _waterTypeButtons)
                HighlightToggleBtn(kv.Value, kv.Key == _activeWaterType);
            SyncWaterSettingsVisuals();
        }

        private void SyncWaterSettingsVisuals()
        {
            if (_settings == null)
                return;

            if (_editorShoreBlendSlider != null)
            {
                _editorShoreBlendSlider.Slider.SetValueWithoutNotify(_settings.ShoreBlendCells);
                _editorShoreBlendSlider.ValueLabel.text = Loc.Tr(
                    $"{_settings.ShoreBlendCells} cells ({_settings.ShoreBlendCells * 2} u.)",
                    $"{_settings.ShoreBlendCells} яч. ({_settings.ShoreBlendCells * 2} ед.)");
            }

            if (_editorShoreTilesToggleBtn != null)
            {
                _editorShoreTilesToggleBtn.Label.text = _settings.BlendShorelineTiles
                    ? Loc.Tr("[✓] Sand / gravel along water", "[✓] Песок / галька у воды")
                    : Loc.Tr("[ ] No shoreline tiles", "[ ] Без прибрежных тайлов");
                HighlightToggleBtn(_editorShoreTilesToggleBtn, _settings.BlendShorelineTiles);
            }
        }

        private void SyncBiomeSwatchVisuals()
        {
            foreach (var kv in _biomeSwatchButtons)
                HighlightToggleBtn(kv.Value, kv.Key == _selectedPaintBiome);

            if (_selectedBiomeLabel != null)
            {
                var def = BiomeCatalog.GetBiome(_selectedPaintBiome);
                _selectedBiomeLabel.text = Loc.Tr($"Selected: {def.NameRu}", $"Выбран: {def.NameRu}");
            }
        }

        private void SyncPropCategoryVisuals()
        {
            foreach (var kv in _propCategoryButtons)
                HighlightToggleBtn(kv.Value, kv.Key == _selectedPropCategory);
        }

        private void SyncPropLimitReadout()
        {
            if (_propLimitReadoutLabel == null || _settings == null)
                return;

            int cap = _settings.MaxPropsPerCell;
            if (cap <= TerrainGenSettings.RecommendedMaxPropsPerCell)
            {
                _propLimitReadoutLabel.text = Loc.Tr($"Cap: ≤{cap} obj./tile (safe)", $"Лимит: ≤{cap} об./тайл (безопасно)");
                _propLimitReadoutLabel.color = UiTheme.Emerald;
            }
            else
            {
                _propLimitReadoutLabel.text = Loc.Tr($"⚠ Cap: ≤{cap} obj./tile — at your own risk!", $"⚠ Лимит: ≤{cap} об./тайл — на свой страх и риск!");
                _propLimitReadoutLabel.color = cap >= 6
                    ? new Color(1.00f, 0.42f, 0.34f, 1f)
                    : UiTheme.Amber;
            }
        }

        private void SyncShowPropsToggleVisual()
        {
            if (_showPropsPreviewBtn == null || _settings == null)
                return;

            bool on = _settings.ShowPropsOnPreview;
            _showPropsPreviewBtn.Label.text = on
                ? Loc.Tr("[✓] Props", "[✓] Детали")
                : Loc.Tr("[ ] Props", "[ ] Детали");
            HighlightToggleBtn(_showPropsPreviewBtn, on);
        }

        private void SyncFlattenTargetSlider()
        {
            if (_flattenTargetSlider == null)
                return;

            bool prev = _suppressCallbacks;
            _suppressCallbacks = true;
            _flattenTargetSlider.Slider.SetValueWithoutNotify(_flattenTargetNorm01);
            _flattenTargetSlider.ValueLabel.text = FormatFlattenTargetLabel(_flattenTargetNorm01);
            _suppressCallbacks = prev;
        }

        private void RefreshFlattenTargetLabel()
        {
            if (_flattenTargetSlider != null)
                _flattenTargetSlider.ValueLabel.text = FormatFlattenTargetLabel(_flattenTargetNorm01);
        }

        private void SyncFlattenAutoPickVisual()
        {
            if (_flattenAutoPickBtn == null)
                return;

            _flattenAutoPickBtn.Label.text = _flattenAutoPickOnClick
                ? Loc.Tr("[✓] Sample height on click", "[✓] Брать высоту по клику")
                : Loc.Tr("[ ] Sample height on click", "[ ] Брать высоту по клику");
            HighlightToggleBtn(_flattenAutoPickBtn, _flattenAutoPickOnClick);
        }

        private void UpdatePreviewModeHighlights()
        {
            HighlightToggleBtn(_prevModeReliefBtn, _previewMode == PreviewRenderMode.BiomeAndRelief);
            HighlightToggleBtn(_prevModeHeightBtn, _previewMode == PreviewRenderMode.Heightmap);
            HighlightToggleBtn(_prevModeBiomeBtn, _previewMode == PreviewRenderMode.BiomeMask);
        }

        private void SyncOverlayButtonsAndSummary()
        {
            bool canUndo = _paintOverlay != null && _paintOverlay.CanUndo;
            bool canRedo = _paintOverlay != null && _paintOverlay.CanRedo;
            bool hasH = _paintOverlay != null && _paintOverlay.HasHeightEdits;
            bool hasB = _paintOverlay != null && _paintOverlay.HasBiomeEdits;
            bool hasW = _paintOverlay != null && _paintOverlay.HasWaterEdits;
            bool hasR = _paintOverlay != null && _paintOverlay.HasRoadEdits;
            bool hasP = _paintOverlay != null && _paintOverlay.HasPropEdits;
            bool hasAny = _paintOverlay != null && _paintOverlay.HasAnyEdits;

            int hCnt = 0, bCnt = 0, wCnt = 0, rCnt = 0, pCnt = 0;
            if (hasAny)
                _paintOverlay.GetLayerEditCounts(out hCnt, out bCnt, out wCnt, out rCnt, out pCnt);

            SetButtonInteractable(_undoBtn, canUndo, UiTheme.BtnDefault);
            SetButtonInteractable(_redoBtn, canRedo, UiTheme.BtnDefault);

            UpdateClearButton(_clearHeightsBtn, Loc.Tr("Heights", "Высоты"), hCnt, hasH, UiTheme.BtnDefault);
            UpdateClearButton(_clearBiomesBtn, Loc.Tr("Biomes", "Биомы"), bCnt, hasB, UiTheme.BtnDefault);
            UpdateClearButton(_clearWaterBtn, Loc.Tr("Water", "Вода"), wCnt, hasW, UiTheme.BtnDefault);
            UpdateClearButton(_clearRoadsBtn, Loc.Tr("Roads", "Дороги"), rCnt, hasR, UiTheme.BtnDefault);
            UpdateClearButton(_clearPropsBtn, Loc.Tr("Props", "Детали"), pCnt, hasP, UiTheme.BtnDefault);
            SetButtonInteractable(_clearAllBtn, hasAny, hasAny ? UiTheme.BtnDanger : UiTheme.BtnSubtle);

            if (_editsSummaryLabel != null)
            {
                if (!hasAny)
                {
                    _editsSummaryLabel.text = Loc.Tr("No manual edits", "Ручных правок нет");
                    _editsSummaryLabel.color = UiTheme.TextMuted;
                }
                else
                {
                    _editsSummaryLabel.text = Loc.Tr(
                        $"Hgt:{hCnt} • Bio:{bCnt} • Wat:{wCnt} • Rd:{rCnt} • Prp:{pCnt}",
                        $"Выс:{hCnt} • Биом:{bCnt} • Вода:{wCnt} • Дор:{rCnt} • Дет:{pCnt}");
                    _editsSummaryLabel.color = UiTheme.Gold;
                }
            }
        }

        private static void UpdateClearButton(StyledButton btn, string baseLabel, int count, bool active, Color activeBg)
        {
            if (btn == null) return;
            btn.Label.text = count > 0 ? $"{baseLabel} ({count})" : baseLabel;
            SetButtonInteractable(btn, active, active ? activeBg : UiTheme.BtnSubtle);
        }

        private void UpdateToolAccentStrip(PaintToolMode mode)
        {
            if (_toolAccentStrips.TryGetValue(mode, out Image img) && img != null)
                img.color = GetCurrentToolBrushColor(mode);
        }

        private void UpdateCanvasBrushPreview()
        {
            if (_mapCanvas == null)
                return;

            _mapCanvas.SetBrushPreview(_activeTool, _brushRadiusCells, GetCurrentToolBrushColor(_activeTool));
        }

        private Color GetCurrentToolBrushColor(PaintToolMode mode)
        {
            return InteractiveMapCanvas.GetToolBrushColor(mode, _selectedPaintBiome, _selectedPropCategory, _activeWaterType);
        }

        private void UpdateCursorInfoBar(int gx, int gz, bool isInside)
        {
            if (_cursorInfoLabel == null)
                return;

            int zoomPct = _mapCanvas != null ? _mapCanvas.ZoomPercent : 100;

            if (!isInside || _currentResult == null ||
                gx < 0 || gx >= _currentResult.Width2x2 ||
                gz < 0 || gz >= _currentResult.Depth2x2)
            {
                if (_currentResult != null)
                {
                    _cursorInfoLabel.text = Loc.IsEn
                        ? $"Map {_currentResult.Width2x2}×{_currentResult.Depth2x2} ({_currentResult.WorldWidthUnits:0}×{_currentResult.WorldDepthUnits:0} u.) | Water: {_currentResult.WaterCellCount} | Roads: {_currentResult.RoadCellCount} | Props: {_currentResult.TotalPropCount} | Zoom: {zoomPct}%"
                        : $"Карта {_currentResult.Width2x2}×{_currentResult.Depth2x2} ({_currentResult.WorldWidthUnits:0}×{_currentResult.WorldDepthUnits:0} ед.) | Вода: {_currentResult.WaterCellCount} | Дор: {_currentResult.RoadCellCount} | Детали: {_currentResult.TotalPropCount} | Зум: {zoomPct}%";
                }
                else
                {
                    _cursorInfoLabel.text = Loc.IsEn ? $"Zoom: {zoomPct}%" : $"Зум: {zoomPct}%";
                }
                return;
            }

            ref TerrainCell2x2 cell = ref _currentResult.Cells[gx, gz];
            int worldX = gx * 2;
            int worldZ = gz * 2;

            string surfaceText;
            if (cell.IsWater)
            {
                string kindName = cell.WaterKind != WaterBodyKind.None
                    ? TerrainPaintOverlay.GetWaterBodyKindNameRu(cell.WaterKind)
                    : (cell.IsManualWater ? Loc.Tr("Water (manual)", "Вода (ручн.)") : Loc.Tr("Water", "Вода"));
                surfaceText = cell.WaterDepthSteps > 0
                    ? (Loc.IsEn ? $"{kindName} (bed −{cell.WaterDepthSteps} sl.)" : $"{kindName} (дно −{cell.WaterDepthSteps} сл.)")
                    : kindName;
            }
            else
            {
                string biomeName = BiomeCatalog.GetBiome(cell.ResolvedBiome).ShortNameRu;
                surfaceText = cell.IsShoreline
                    ? (Loc.IsEn ? $"{biomeName} (shore)" : $"{biomeName} (берег)")
                    : biomeName;
            }

            string roadSegment = string.Empty;
            if (cell.IsRoad)
            {
                string matName = RoadCatalog.GetRoadMaterialShortNameRu(cell.RoadMaterial);
                roadSegment = cell.IsManualRoad
                    ? (Loc.IsEn ? $" | Road (manual, {matName})" : $" | Дорога (ручн., {matName})")
                    : (Loc.IsEn ? $" | Road (auto, {matName})" : $" | Дорога (авто, {matName})");
            }
            else if (cell.IsRoadShoulder)
            {
                roadSegment = Loc.Tr(" | Verge", " | Обочина");
            }

            int cellProps = _currentResult.CellPropCount != null
                ? _currentResult.CellPropCount[gx, gz]
                : 0;

            _cursorInfoLabel.text = Loc.IsEn
                ? $"X:{worldX} Z:{worldZ} (2×2: {gx},{gz}) | Hgt: {cell.WorldY:0.0} ({cell.ElevationStep} sl.) | {surfaceText}{roadSegment} | Props: {cellProps} | Zoom: {zoomPct}%"
                : $"X:{worldX} Z:{worldZ} (2×2: {gx},{gz}) | Выс: {cell.WorldY:0.0} ({cell.ElevationStep} сл.) | {surfaceText}{roadSegment} | Детали: {cellProps} | Зум: {zoomPct}%";
        }

        private void UpdateBoardStatusIfIdle()
        {
            if (TaleSpireTerrainBridge.IsInBoardAndGm(out string msg))
                SetStatus(msg, UiTheme.TextSecondary);
            else
                SetStatus(msg, UiTheme.Amber);
        }

        private string FormatFlattenTargetLabel(float norm01)
        {
            int pct = Mathf.RoundToInt(norm01 * 100f);
            if (_settings != null && _settings.MaxElevationSteps > 0)
            {
                int step = Mathf.RoundToInt(norm01 * _settings.MaxElevationSteps);
                return Loc.Tr($"{pct}% ({step} sl.)", $"{pct}% ({step} сл.)");
            }
            return $"{pct}%";
        }

        private static string FormatRadiusLabel(float radiusCells)
        {
            float rounded = Mathf.Round(radiusCells);
            if (Mathf.Abs(radiusCells - rounded) < 0.05f)
            {
                int rInt = Mathf.RoundToInt(rounded);
                return Loc.Tr($"{rInt} cells ({rInt * 2} u.)", $"{rInt} яч. ({rInt * 2} ед.)");
            }
            return Loc.Tr($"{radiusCells:0.0} cells ({radiusCells * 2f:0.#} u.)", $"{radiusCells:0.0} яч. ({radiusCells * 2f:0.#} ед.)");
        }

        private static void TightenSliderValueWidth(LabeledSliderControl ctrl, float minW, float prefW)
        {
            if (ctrl?.ValueLabel == null)
                return;
            UiFactory.SetLayout(ctrl.ValueLabel.gameObject, minWidth: minW, preferredWidth: prefW, flexibleWidth: 0f);
        }

        private static void HighlightToggleBtn(StyledButton btn, bool active)
        {
            if (btn == null) return;
            UiFactory.ApplyButtonColor(btn.Button, active ? UiTheme.BtnActiveTab : UiTheme.BtnSubtle);
            btn.Label.color = active ? UiTheme.Gold : UiTheme.TextSecondary;
        }

        private static void SetButtonInteractable(StyledButton btn, bool interactable, Color baseColor)
        {
            if (btn?.Button == null) return;
            btn.Button.interactable = interactable;
            UiFactory.ApplyButtonColor(btn.Button, baseColor, forceInstant: true);
            btn.Label.color = interactable ? UiTheme.TextPrimary : UiTheme.TextMuted;
        }

        private static Color ToUnityColor(RgbColor c)
        {
            return new Color(c.R / 255f, c.G / 255f, c.B / 255f, 1f);
        }

        private static bool IsAnyInputFocused()
        {
            if (InputFieldManager.IsInputFieldActive())
                return true;

            try
            {
                var current = EventSystem.current?.currentSelectedGameObject;
                if (current != null)
                {
                    var tmpInput = current.GetComponent<TMP_InputField>();
                    if (tmpInput != null && tmpInput.isFocused)
                        return true;

                    var legacyInput = current.GetComponent<InputField>();
                    if (legacyInput != null && legacyInput.isFocused)
                        return true;
                }
            }
            catch
            {
            }

            return false;
        }
    }
}
