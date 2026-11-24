using System;
using System.Collections.Generic;
using BepInEx.Logging;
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
    /// elevation sculpting, biome overrides, and medieval roads directly onto the 2x2 terrain grid.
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

        private TerrainGenerationResult _currentResult;
        private Texture2D _sharedTexture;
        private Texture2D _ownedPreviewTexture;

        private bool _uiBuilt;
        private bool _suppressCallbacks;
        private bool _rebuildDirty;
        private float _nextRebuildTime;

        private PaintToolMode _activeTool = PaintToolMode.None;
        private PreviewRenderMode _previewMode = PreviewRenderMode.BiomeAndRelief;
        private BiomeId _selectedPaintBiome = BiomeId.Grassland;
        private int _brushRadiusCells = 3;
        private float _brushStrength01 = 0.60f;
        private float _flattenTargetNorm01 = 0.50f;
        private bool _flattenAutoPickOnClick = true;

        // Top toolbar controls
        private TextMeshProUGUI _zoomPercentLabel;
        private StyledButton _prevModeReliefBtn;
        private StyledButton _prevModeHeightBtn;
        private StyledButton _prevModeBiomeBtn;
        private StyledButton _undoBtn;
        private StyledButton _redoBtn;

        // Left vertical tool palette controls
        private readonly Dictionary<PaintToolMode, StyledButton> _toolButtons = new Dictionary<PaintToolMode, StyledButton>();
        private GameObject _biomePickerCard;
        private readonly Dictionary<BiomeId, StyledButton> _biomeSwatchButtons = new Dictionary<BiomeId, StyledButton>();
        private TextMeshProUGUI _selectedBiomeLabel;

        private LabeledSliderControl _radiusSlider;
        private LabeledSliderControl _strengthSlider;
        private GameObject _flattenOptionsGroup;
        private LabeledSliderControl _flattenTargetSlider;
        private StyledButton _flattenAutoPickBtn;

        private TextMeshProUGUI _editsSummaryLabel;
        private StyledButton _clearHeightsBtn;
        private StyledButton _clearBiomesBtn;
        private StyledButton _clearRoadsBtn;
        private StyledButton _clearAllBtn;

        private StyledButton _generateOnBoardBtn;
        private TextMeshProUGUI _buildStatusLabel;

        // Right main workspace
        private InteractiveMapCanvas _mapCanvas;
        private TextMeshProUGUI _cursorInfoLabel;

        public PaintToolMode ActiveTool => _activeTool;
        public PreviewRenderMode PreviewMode => _previewMode;
        public InteractiveMapCanvas MapCanvas => _mapCanvas;

        public void Initialize(
            TerrainGenSettings settings,
            TerrainPaintOverlay paintOverlay,
            ManualLogSource logger,
            Action onCloseRequested,
            Action onPaintOverlayMutated,
            Action<PreviewRenderMode> onPreviewModeChanged = null,
            Action onGenerateOnBoardRequested = null)
        {
            _settings = settings ?? new TerrainGenSettings();
            _paintOverlay = paintOverlay ?? new TerrainPaintOverlay(_settings.GridWidth2x2, _settings.GridDepth2x2);
            _logger = logger;
            _onCloseRequested = onCloseRequested;
            _onPaintOverlayMutated = onPaintOverlayMutated;
            _onPreviewModeChanged = onPreviewModeChanged;
            _onGenerateOnBoardRequested = onGenerateOnBoardRequested;

            if (!_uiBuilt)
                BuildUi();

            SyncAllControls();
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
                Texture2D displayTex = _sharedTexture ?? RenderOwnedPreviewTexture(_currentResult, _previewMode);
                _mapCanvas.SetTexture(displayTex, _currentResult.Width2x2, _currentResult.Depth2x2);
            }

            SyncOverlayButtonsAndSummary();
            RefreshFlattenTargetLabel();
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
                if (Input.GetKeyDown(KeyCode.LeftBracket))
                    NudgeBrushRadius(-1);
                else if (Input.GetKeyDown(KeyCode.RightBracket))
                    NudgeBrushRadius(1);
            }
        }

        private void NudgeBrushRadius(int delta)
        {
            int next = Mathf.Clamp(_brushRadiusCells + delta, 1, 16);
            if (next == _brushRadiusCells)
                return;

            _brushRadiusCells = next;
            if (_radiusSlider != null)
            {
                _suppressCallbacks = true;
                _radiusSlider.Slider.SetValueWithoutNotify(_brushRadiusCells);
                _radiusSlider.ValueLabel.text = FormatRadiusLabel(_brushRadiusCells);
                _suppressCallbacks = false;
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
            UiFactory.AddHorizontalLayout(barRt.gameObject, 4f, new RectOffset(8, 6, 3, 3), TextAnchor.MiddleLeft, false, false);

            var drag = barRt.gameObject.AddComponent<WindowDragHandle>();
            drag.TargetWindow = GetComponent<RectTransform>();

            var titleLbl = UiFactory.CreateLabel(
                barRt,
                "КАРТА-РЕДАКТОР ЛАНДШАФТА — УВЕЛИЧЕНИЕ И КИСТИ",
                12f,
                UiTheme.TextPrimary,
                true,
                TextAlignmentOptions.MidlineLeft,
                false,
                "EditorWindowTitle");
            UiFactory.SetLayout(titleLbl.gameObject, minWidth: 110f, flexibleWidth: 1f, minHeight: 24f, preferredHeight: 24f, flexibleHeight: 0f);

            // Zoom controls: −  100%  +  Сброс вида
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
                11f,
                UiTheme.Gold,
                true,
                TextAlignmentOptions.Center,
                false,
                "ZoomPercentLabel");
            UiFactory.FixSize(_zoomPercentLabel.gameObject, 40f, 24f);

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
                "Сброс вида",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                10f,
                () => _mapCanvas?.ResetView(),
                false,
                TextAlignmentOptions.Center,
                "ResetViewBtn");
            UiFactory.FixSize(resetViewBtn.GameObject, 72f, 24f);

            CreateToolbarSeparator(barRt);

            // Preview Mode pills: Рельеф + Биомы | Высоты | Биомы
            _prevModeReliefBtn = UiFactory.CreateButton(
                barRt,
                "Рельеф + Биомы",
                UiTheme.BtnActiveTab,
                UiTheme.Gold,
                10f,
                () => SetPreviewMode(PreviewRenderMode.BiomeAndRelief, notifyCallback: true),
                true,
                TextAlignmentOptions.Center,
                "ModeReliefBtn");
            UiFactory.FixSize(_prevModeReliefBtn.GameObject, 102f, 24f);

            _prevModeHeightBtn = UiFactory.CreateButton(
                barRt,
                "Высоты",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                10f,
                () => SetPreviewMode(PreviewRenderMode.Heightmap, notifyCallback: true),
                false,
                TextAlignmentOptions.Center,
                "ModeHeightBtn");
            UiFactory.FixSize(_prevModeHeightBtn.GameObject, 52f, 24f);

            _prevModeBiomeBtn = UiFactory.CreateButton(
                barRt,
                "Биомы",
                UiTheme.BtnSubtle,
                UiTheme.TextSecondary,
                10f,
                () => SetPreviewMode(PreviewRenderMode.BiomeMask, notifyCallback: true),
                false,
                TextAlignmentOptions.Center,
                "ModeBiomeBtn");
            UiFactory.FixSize(_prevModeBiomeBtn.GameObject, 50f, 24f);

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
            UiFactory.FixSize(_undoBtn.GameObject, 26f, 24f);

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
            UiFactory.FixSize(_redoBtn.GameObject, 26f, 24f);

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
            UiFactory.SetLayout(paletteHost.gameObject, minWidth: 248f, preferredWidth: 248f, flexibleWidth: 0f, flexibleHeight: 1f);

            var scroll = UiFactory.CreateVerticalScrollView(paletteHost, out var contentRt, "ToolPaletteScroll");
            UiFactory.Stretch(scroll.GetComponent<RectTransform>(), 2f, 2f, 2f, 2f);

            // Card 1: Brush Tools
            var toolsCard = UiFactory.CreateCard(contentRt, UiTheme.CardBg, 3f, new RectOffset(7, 7, 6, 6), "ToolsCard");
            var toolsTitle = UiFactory.CreateLabel(toolsCard, "ИНСТРУМЕНТ КИСТИ", 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(toolsTitle.gameObject, 15f);

            AddToolToggleButton(toolsCard, PaintToolMode.None, "👁 Просмотр / Навигация");
            AddToolToggleButton(toolsCard, PaintToolMode.HeightRaise, "⬆ Поднять рельеф");
            AddToolToggleButton(toolsCard, PaintToolMode.HeightLower, "⬇ Опустить рельеф");
            AddToolToggleButton(toolsCard, PaintToolMode.HeightFlatten, "═ Выровнять высоту");
            AddToolToggleButton(toolsCard, PaintToolMode.HeightSmooth, "〰 Сгладить рельеф");
            AddToolToggleButton(toolsCard, PaintToolMode.BiomePaint, "🌿 Кисть биома");
            AddToolToggleButton(toolsCard, PaintToolMode.BiomeErase, "🧹 Стереть биом");
            AddToolToggleButton(toolsCard, PaintToolMode.RoadPaint, "🛣 Нарисовать дорогу");
            AddToolToggleButton(toolsCard, PaintToolMode.RoadErase, "✖ Стереть дорогу");

            // Card 2: Compact 3x3 Biome Swatch Grid (shown when BiomePaint is active)
            var biomeCard = UiFactory.CreateCard(contentRt, UiTheme.CardBg, 4f, new RectOffset(7, 7, 6, 6), "BiomeSwatchCard");
            _biomePickerCard = biomeCard.gameObject;
            var biomeTitle = UiFactory.CreateLabel(biomeCard, "БИОМ КИСТИ (3×3)", 10.5f, UiTheme.Gold, true);
            UiFactory.FixHeight(biomeTitle.gameObject, 14f);

            BuildCompactBiomeSwatchGrid(biomeCard);

            _selectedBiomeLabel = UiFactory.CreateLabel(
                biomeCard,
                string.Empty,
                10f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.MidlineLeft,
                false,
                "SelectedBiomeInfo");
            UiFactory.FixHeight(_selectedBiomeLabel.gameObject, 15f);

            // Card 3: Brush Parameters
            var paramsCard = UiFactory.CreateCard(contentRt, UiTheme.CardBg, 4f, new RectOffset(7, 7, 6, 6), "BrushParamsCard");
            var paramsTitle = UiFactory.CreateLabel(paramsCard, "ПАРАМЕТРЫ КИСТИ", 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(paramsTitle.gameObject, 15f);

            _radiusSlider = UiFactory.CreateLabeledSlider(
                paramsCard,
                "Радиус кисти",
                1f,
                16f,
                _brushRadiusCells,
                true,
                v => FormatRadiusLabel(Mathf.RoundToInt(v)),
                v =>
                {
                    if (_suppressCallbacks) return;
                    _brushRadiusCells = Mathf.Clamp(Mathf.RoundToInt(v), 1, 16);
                    UpdateCanvasBrushPreview();
                },
                stepSize: 1f);
            TightenSliderValueWidth(_radiusSlider, 82f, 94f);

            _strengthSlider = UiFactory.CreateLabeledSlider(
                paramsCard,
                "Сила / Мягкость",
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
                "Целевая высота",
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
            TightenSliderValueWidth(_flattenTargetSlider, 82f, 94f);

            _flattenAutoPickBtn = UiFactory.CreateButton(
                flattenGroup,
                "[✓] Брать высоту по клику",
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
                "Клавиши: [ / ] радиус • Ctrl+Z / Y",
                9.5f,
                UiTheme.TextMuted,
                false,
                TextAlignmentOptions.MidlineLeft,
                false,
                "HotkeyHint");
            UiFactory.FixHeight(hotkeyHint.gameObject, 14f);

            // Card 4: Clear manual layers
            var clearCard = UiFactory.CreateCard(contentRt, UiTheme.CardBg, 4f, new RectOffset(7, 7, 6, 6), "ClearLayersCard");
            var clearTitle = UiFactory.CreateLabel(clearCard, "СБРОС РУЧНЫХ СЛОЁВ", 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(clearTitle.gameObject, 15f);

            _editsSummaryLabel = UiFactory.CreateLabel(
                clearCard,
                "Ручных правок нет",
                9.5f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.MidlineLeft,
                false,
                "EditsSummaryLabel");
            UiFactory.FixHeight(_editsSummaryLabel.gameObject, 15f);

            var clearRow1 = UiFactory.CreateRect("ClearRow1", clearCard);
            UiFactory.AddHorizontalLayout(clearRow1.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(clearRow1.gameObject, 22f);

            _clearHeightsBtn = UiFactory.CreateButton(
                clearRow1,
                "Сброс высот",
                UiTheme.BtnSubtle,
                UiTheme.TextPrimary,
                10f,
                HandleClearHeightsClicked,
                false,
                TextAlignmentOptions.Center,
                "ClearHeightsBtn");
            UiFactory.SetLayout(_clearHeightsBtn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);

            _clearBiomesBtn = UiFactory.CreateButton(
                clearRow1,
                "Сброс биомов",
                UiTheme.BtnSubtle,
                UiTheme.TextPrimary,
                10f,
                HandleClearBiomesClicked,
                false,
                TextAlignmentOptions.Center,
                "ClearBiomesBtn");
            UiFactory.SetLayout(_clearBiomesBtn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);

            var clearRow2 = UiFactory.CreateRect("ClearRow2", clearCard);
            UiFactory.AddHorizontalLayout(clearRow2.gameObject, 4f, null, TextAnchor.MiddleLeft, true, false);
            UiFactory.FixHeight(clearRow2.gameObject, 22f);

            _clearRoadsBtn = UiFactory.CreateButton(
                clearRow2,
                "Сброс дорог",
                UiTheme.BtnSubtle,
                UiTheme.TextPrimary,
                10f,
                HandleClearRoadsClicked,
                false,
                TextAlignmentOptions.Center,
                "ClearRoadsBtn");
            UiFactory.SetLayout(_clearRoadsBtn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);

            _clearAllBtn = UiFactory.CreateButton(
                clearRow2,
                "Сбросить всё",
                UiTheme.BtnDanger,
                UiTheme.TextPrimary,
                10f,
                HandleClearAllClicked,
                true,
                TextAlignmentOptions.Center,
                "ClearAllBtn");
            UiFactory.SetLayout(_clearAllBtn.GameObject, flexibleWidth: 1f, minHeight: 22f, preferredHeight: 22f, flexibleHeight: 0f);

            // Card 5: Quick Build to Board
            var buildCard = UiFactory.CreateCard(contentRt, UiTheme.CardBg, 4f, new RectOffset(7, 7, 6, 6), "QuickBuildCard");
            var buildTitle = UiFactory.CreateLabel(buildCard, "БЫСТРАЯ ПОСТРОЙКА", 11f, UiTheme.Gold, true);
            UiFactory.FixHeight(buildTitle.gameObject, 15f);

            _generateOnBoardBtn = UiFactory.CreateButton(
                buildCard,
                "⚡ СГЕНЕРИРОВАТЬ НА СТОЛ",
                UiTheme.BtnPrimaryGreen,
                UiTheme.TextPrimary,
                11.5f,
                HandleGenerateOnBoardClicked,
                true,
                TextAlignmentOptions.Center,
                "EditorGenerateBtn");
            UiFactory.AddBorder(_generateOnBoardBtn.GameObject, UiTheme.BorderGold, 1f);
            UiFactory.FixHeight(_generateOnBoardBtn.GameObject, 28f);

            _buildStatusLabel = UiFactory.CreateLabel(
                buildCard,
                "Готово к редактированию.",
                9.5f,
                UiTheme.TextSecondary,
                false,
                TextAlignmentOptions.TopLeft,
                true,
                "EditorStatusLabel");
            UiFactory.FixHeight(_buildStatusLabel.gameObject, 26f);
        }

        private void AddToolToggleButton(Transform parent, PaintToolMode mode, string label)
        {
            var btn = UiFactory.CreateButton(
                parent,
                label,
                UiTheme.BtnSubtle,
                UiTheme.TextPrimary,
                10.5f,
                () => SetActiveTool(mode),
                false,
                TextAlignmentOptions.MidlineLeft,
                $"ToolBtn_{mode}");
            UiFactory.FixHeight(btn.GameObject, 23f);

            var stripRt = UiFactory.CreateRect("AccentStrip", btn.GameObject.transform);
            stripRt.anchorMin = new Vector2(0f, 0f);
            stripRt.anchorMax = new Vector2(0f, 1f);
            stripRt.pivot = new Vector2(0f, 0.5f);
            stripRt.anchoredPosition = new Vector2(2f, 0f);
            stripRt.sizeDelta = new Vector2(3f, -6f);
            UiFactory.AddBackground(stripRt.gameObject, GetToolBrushColor(mode), false);

            btn.Label.rectTransform.offsetMin = new Vector2(10f, 1f);
            _toolButtons[mode] = btn;
        }

        private void BuildCompactBiomeSwatchGrid(Transform parent)
        {
            var allBiomes = BiomeCatalog.AllBiomes;
            RectTransform currentRow = null;

            for (int i = 0; i < allBiomes.Count; i++)
            {
                if (i % 3 == 0)
                {
                    currentRow = UiFactory.CreateRect($"PaintBiomeRow_{i / 3}", parent);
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
                _biomeSwatchButtons[id] = btn;
            }
        }

        private void BuildRightMapWorkspace(RectTransform parent)
        {
            var rightCol = UiFactory.CreateRect("RightMapWorkspace", parent);
            UiFactory.SetLayout(rightCol.gameObject, flexibleWidth: 1f, flexibleHeight: 1f, minWidth: 360f, minHeight: 220f);
            UiFactory.AddVerticalLayout(rightCol.gameObject, 4f, null, TextAnchor.UpperLeft, true, false);

            var canvasFrame = UiFactory.CreateRect("MapViewportFrame", rightCol);
            UiFactory.AddBackground(canvasFrame.gameObject, new Color(0.03f, 0.038f, 0.055f, 1f), false);
            UiFactory.AddBorder(canvasFrame.gameObject, UiTheme.BorderSubtle, 1f);
            UiFactory.SetLayout(canvasFrame.gameObject, flexibleWidth: 1f, flexibleHeight: 1f, minHeight: 180f);

            var canvasRt = UiFactory.CreateRect("InteractiveMapCanvas", canvasFrame);
            UiFactory.Stretch(canvasRt, 1f, 1f, 1f, 1f);
            _mapCanvas = canvasRt.gameObject.AddComponent<InteractiveMapCanvas>();
            _mapCanvas.EnsureInitialized();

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
                "Наведите курсор на карту для просмотра параметров ячейки.",
                10.5f,
                UiTheme.TextPrimary,
                false,
                TextAlignmentOptions.MidlineLeft,
                false,
                "CursorInfoLabel");
            UiFactory.SetLayout(_cursorInfoLabel.gameObject, minWidth: 140f, flexibleWidth: 1f, minHeight: 18f, preferredHeight: 18f, flexibleHeight: 0f);

            var hintLbl = UiFactory.CreateLabel(
                infoBar,
                "ЛКМ: рисовать • ПКМ/СКМ: двигать • Колесо: зум",
                10f,
                UiTheme.TextMuted,
                false,
                TextAlignmentOptions.MidlineRight,
                false,
                "ControlsHintLabel");
            UiFactory.SetLayout(hintLbl.gameObject, minWidth: 230f, preferredWidth: 278f, flexibleWidth: 0f, minHeight: 18f, preferredHeight: 18f, flexibleHeight: 0f);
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

            _paintOverlay.EnsureSize(_settings.GridWidth2x2, _settings.GridDepth2x2);

            if (_activeTool == PaintToolMode.RoadPaint && !_settings.EnableRoads)
                _settings.EnableRoads = true;

            if (_activeTool == PaintToolMode.HeightFlatten &&
                _flattenAutoPickOnClick &&
                _currentResult != null &&
                gx >= 0 && gx < _currentResult.Width2x2 &&
                gz >= 0 && gz < _currentResult.Depth2x2)
            {
                _flattenTargetNorm01 = Mathf.Clamp01(_currentResult.NormalizedHeightGrid[gx, gz]);
                SyncFlattenTargetSlider();
            }

            _paintOverlay.PushUndoSnapshot();

            float[,] baseHeight = _currentResult != null ? _currentResult.BaseNormalizedHeightGrid : null;
            bool changed = _paintOverlay.ApplyBrush(
                _activeTool,
                gx,
                gz,
                _brushRadiusCells,
                _brushStrength01,
                _selectedPaintBiome,
                _flattenTargetNorm01,
                baseHeight);

            if (changed || _activeTool == PaintToolMode.RoadPaint)
                RequestOverlayRebuild(immediate: true);
            else
                SyncOverlayButtonsAndSummary();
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
                skipStartPoint: true);

            if (changed)
            {
                int cellCount = _settings.GridWidth2x2 * _settings.GridDepth2x2;
                RequestOverlayRebuild(immediate: cellCount <= 4096);
            }
        }

        private void HandleStrokeEnd()
        {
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
                SetStatus($"Отмена штриха (осталось: {_paintOverlay.UndoCount}).", UiTheme.TextSecondary);
            }
        }

        private void HandleRedoClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.CanRedo)
                return;

            if (_paintOverlay.Redo())
            {
                RequestOverlayRebuild(immediate: true);
                SetStatus($"Повтор штриха (повторов: {_paintOverlay.RedoCount}).", UiTheme.TextSecondary);
            }
        }

        private void HandleClearHeightsClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.HasHeightEdits)
                return;

            _paintOverlay.ClearHeights(recordUndo: true);
            RequestOverlayRebuild(immediate: true);
            SetStatus("Ручной слой высот сброшен.", UiTheme.Gold);
        }

        private void HandleClearBiomesClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.HasBiomeEdits)
                return;

            _paintOverlay.ClearBiomes(recordUndo: true);
            RequestOverlayRebuild(immediate: true);
            SetStatus("Ручной слой биомов сброшен.", UiTheme.Gold);
        }

        private void HandleClearRoadsClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.HasRoadEdits)
                return;

            _paintOverlay.ClearRoads(recordUndo: true);
            RequestOverlayRebuild(immediate: true);
            SetStatus("Ручной слой дорог сброшен.", UiTheme.Gold);
        }

        private void HandleClearAllClicked()
        {
            if (_paintOverlay == null || !_paintOverlay.HasAnyEdits)
                return;

            _paintOverlay.ClearAll(recordUndo: true);
            RequestOverlayRebuild(immediate: true);
            SetStatus("Все ручные правки кисти сброшены.", UiTheme.Gold);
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
                SetStatus("Запрос генерации отправлен на доску TaleSpire.", UiTheme.Emerald);
                return;
            }

            if (_currentResult == null && _settings != null)
                _currentResult = TerrainGeneratorEngine.Generate(_settings, _paintOverlay);

            if (_currentResult == null)
            {
                SetStatus("Нет данных рельефа для генерации.", UiTheme.Amber);
                return;
            }

            if (TaleSpireTerrainBridge.TryPlaceTerrainOnBoard(_currentResult, _settings, _logger, out string msg))
                SetStatus(msg, UiTheme.Emerald);
            else
                SetStatus(msg, UiTheme.Amber);
        }

        private void RequestOverlayRebuild(bool immediate)
        {
            if (immediate)
            {
                _rebuildDirty = false;
                TriggerOverlayRebuildNow();
            }
            else
            {
                _rebuildDirty = true;
                if (Time.unscaledTime >= _nextRebuildTime)
                {
                    _nextRebuildTime = Time.unscaledTime + 0.045f;
                    _rebuildDirty = false;
                    TriggerOverlayRebuildNow();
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
                    SetStatus($"Ошибка пересчёта: {ex.Message}", UiTheme.Amber);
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

            RgbColor[] rgb = result.RenderPreviewPixels(mode);
            var cols = new Color32[rgb.Length];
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
            SyncBiomeSwatchVisuals();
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

            if (_biomePickerCard != null)
                _biomePickerCard.SetActive(_activeTool == PaintToolMode.BiomePaint);

            if (_flattenOptionsGroup != null)
                _flattenOptionsGroup.SetActive(_activeTool == PaintToolMode.HeightFlatten);

            UpdateCanvasBrushPreview();
        }

        private void SyncBiomeSwatchVisuals()
        {
            foreach (var kv in _biomeSwatchButtons)
                HighlightToggleBtn(kv.Value, kv.Key == _selectedPaintBiome);

            if (_selectedBiomeLabel != null)
            {
                var def = BiomeCatalog.GetBiome(_selectedPaintBiome);
                _selectedBiomeLabel.text = $"Выбран: {def.NameRu}";
            }
        }

        private void SyncFlattenTargetSlider()
        {
            if (_flattenTargetSlider == null)
                return;

            _suppressCallbacks = true;
            _flattenTargetSlider.Slider.SetValueWithoutNotify(_flattenTargetNorm01);
            _flattenTargetSlider.ValueLabel.text = FormatFlattenTargetLabel(_flattenTargetNorm01);
            _suppressCallbacks = false;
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
                ? "[✓] Брать высоту по клику"
                : "[ ] Брать высоту по клику";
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
            bool hasR = _paintOverlay != null && _paintOverlay.HasRoadEdits;
            bool hasAny = _paintOverlay != null && _paintOverlay.HasAnyEdits;

            SetButtonInteractable(_undoBtn, canUndo, UiTheme.BtnDefault);
            SetButtonInteractable(_redoBtn, canRedo, UiTheme.BtnDefault);
            SetButtonInteractable(_clearHeightsBtn, hasH, UiTheme.BtnDefault);
            SetButtonInteractable(_clearBiomesBtn, hasB, UiTheme.BtnDefault);
            SetButtonInteractable(_clearRoadsBtn, hasR, UiTheme.BtnDefault);
            SetButtonInteractable(_clearAllBtn, hasAny, hasAny ? UiTheme.BtnDanger : UiTheme.BtnSubtle);

            if (_editsSummaryLabel != null)
            {
                if (!hasAny)
                {
                    _editsSummaryLabel.text = "Ручных правок нет";
                    _editsSummaryLabel.color = UiTheme.TextMuted;
                }
                else
                {
                    int hCnt = _paintOverlay.GetModifiedHeightCellCount();
                    int bCnt = _paintOverlay.GetBiomeOverrideCellCount();
                    int rCnt = _paintOverlay.GetPaintedRoadCellCount();
                    _editsSummaryLabel.text = $"Выс: {hCnt} • Биом: {bCnt} • Дор: {rCnt}";
                    _editsSummaryLabel.color = UiTheme.Gold;
                }
            }
        }

        private void UpdateCanvasBrushPreview()
        {
            if (_mapCanvas == null)
                return;

            _mapCanvas.SetBrushPreview(_activeTool, _brushRadiusCells, GetToolBrushColor(_activeTool));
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
                    _cursorInfoLabel.text =
                        $"Карта {_currentResult.Width2x2}×{_currentResult.Depth2x2} (2×2) = " +
                        $"{_currentResult.WorldWidthUnits:0}×{_currentResult.WorldDepthUnits:0} ед.  |  " +
                        $"Дорог: {_currentResult.RoadCellCount}  |  Зум: {zoomPct}%";
                }
                else
                {
                    _cursorInfoLabel.text = $"Зум: {zoomPct}%";
                }
                return;
            }

            ref TerrainCell2x2 cell = ref _currentResult.Cells[gx, gz];
            int worldX = gx * 2;
            int worldZ = gz * 2;
            string biomeText = cell.IsWater
                ? "Вода"
                : BiomeCatalog.GetBiome(cell.ResolvedBiome).ShortNameRu;

            string roadText;
            if (cell.IsRoad)
            {
                string matName = RoadCatalog.GetRoadMaterialShortNameRu(cell.RoadMaterial);
                roadText = cell.IsManualRoad ? $"Дорога (ручн., {matName})" : $"Дорога (авто, {matName})";
            }
            else if (cell.IsRoadShoulder)
            {
                roadText = "Обочина";
            }
            else
            {
                roadText = "—";
            }

            _cursorInfoLabel.text =
                $"X:{worldX} Z:{worldZ} (2×2: {gx},{gz})  |  " +
                $"Выс: {cell.WorldY:0.0} ед. ({cell.ElevationStep} сл.)  |  " +
                $"Биом: {biomeText}  |  Дорога: {roadText}  |  Зум: {zoomPct}%";
        }

        private void UpdateBoardStatusIfIdle()
        {
            if (TaleSpireTerrainBridge.IsInBoardAndGm(out string msg))
                SetStatus(msg, UiTheme.TextSecondary);
            else
                SetStatus(msg, UiTheme.Amber);
        }

        private Color GetToolBrushColor(PaintToolMode mode)
        {
            switch (mode)
            {
                case PaintToolMode.HeightRaise: return new Color(0.40f, 0.94f, 0.56f, 1f);
                case PaintToolMode.HeightLower: return new Color(0.98f, 0.52f, 0.36f, 1f);
                case PaintToolMode.HeightFlatten: return new Color(0.36f, 0.88f, 0.96f, 1f);
                case PaintToolMode.HeightSmooth: return new Color(0.64f, 0.78f, 1.00f, 1f);
                case PaintToolMode.BiomePaint:
                {
                    var accent = ToUnityColor(BiomeCatalog.GetBiome(_selectedPaintBiome).AccentColor);
                    return UiTheme.Lighten(accent, 0.14f);
                }
                case PaintToolMode.BiomeErase: return new Color(0.86f, 0.88f, 0.94f, 1f);
                case PaintToolMode.RoadPaint: return UiTheme.Gold;
                case PaintToolMode.RoadErase: return new Color(0.96f, 0.38f, 0.38f, 1f);
                default: return UiTheme.TextSecondary;
            }
        }

        private string FormatFlattenTargetLabel(float norm01)
        {
            int pct = Mathf.RoundToInt(norm01 * 100f);
            if (_settings != null && _settings.MaxElevationSteps > 0)
            {
                int step = Mathf.RoundToInt(norm01 * _settings.MaxElevationSteps);
                return $"{pct}% ({step} сл.)";
            }
            return $"{pct}%";
        }

        private static string FormatRadiusLabel(int radiusCells)
        {
            return $"{radiusCells} яч. ({radiusCells * 2} ед.)";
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
            try
            {
                var current = EventSystem.current?.currentSelectedGameObject;
                if (current != null &&
                    (current.GetComponent<TMP_InputField>() != null ||
                     current.GetComponent<InputField>() != null))
                {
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
