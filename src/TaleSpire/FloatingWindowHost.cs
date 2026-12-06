using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using TSTerrainGenerator.Core;
using TSTerrainGenerator.UI;
using UnityEngine;
using UnityEngine.UI;

namespace TSTerrainGenerator.TaleSpire
{
    public enum DockSide
    {
        Right,
        Left
    }

    /// <summary>
    /// Hosts the procedural terrain generator as a vertical side-panel floating window on TaleSpire's Canvas,
    /// parked neatly on the side of the screen so the center 3D board remains unobstructed.
    /// </summary>
    public sealed class FloatingWindowHost
    {
        private static readonly FieldInfo GuiCanvasField = AccessTools.Field(typeof(GUIManager), "_canvas");
        private static readonly FieldInfo GuiTsRectField = AccessTools.Field(typeof(GUIManager), "_tsRect");
        private static readonly FieldInfo RightBorderField = AccessTools.Field(typeof(GUIManager), "_rightBornerContainer");
        private static readonly FieldInfo LeftBorderField = AccessTools.Field(typeof(GUIManager), "_leftBornerContainer");
        private static readonly FieldInfo ContentContainerField = AccessTools.Field(typeof(UI_BorderContainer), "_contentContainer");
        private static readonly FieldInfo ContentIconField = AccessTools.Field(typeof(UIContainerContent), "_icon");
        private static readonly FieldInfo ContentNameField = AccessTools.Field(typeof(UIContainerContent), "_panelName");

        private readonly TerrainGenSettings _settings;
        private readonly TerrainPaintOverlay _paintOverlay;
        private readonly Sprite _tabIcon;
        private readonly ManualLogSource _logger;
        private readonly Func<DockSide> _dockSideProvider;
        private readonly Action _onSaveSettings;
        private readonly Action _onToggleLanguage;

        private GUIManager _mountedGui;
        private UI_BorderContainer _mountedContainer;
        private GameObject _dockTriggerRoot;
        private UIContainerContent _dockContent;
        private GameObject _windowRoot;
        private TerrainGeneratorPanelView _panelView;
        private GameObject _expandedModalRoot;
        private ExpandedMapModalView _expandedModalView;

        public bool IsMounted =>
            _windowRoot != null &&
            _panelView != null &&
            _expandedModalRoot != null &&
            _expandedModalView != null &&
            GUIManager.HasInstance &&
            _mountedGui == GUIManager.Instance;

        public bool IsOpen => IsMounted && _windowRoot.activeSelf;
        public bool IsExpandedMapOpen => IsMounted && _expandedModalRoot.activeSelf;

        public FloatingWindowHost(
            TerrainGenSettings settings,
            TerrainPaintOverlay paintOverlay,
            Sprite tabIcon,
            ManualLogSource logger,
            Func<DockSide> dockSideProvider,
            Action onSaveSettings,
            Action onToggleLanguage = null)
        {
            _settings = settings ?? new TerrainGenSettings();
            _paintOverlay = paintOverlay ?? new TerrainPaintOverlay(_settings.GridWidth2x2, _settings.GridDepth2x2);
            _tabIcon = tabIcon;
            _logger = logger;
            _dockSideProvider = dockSideProvider;
            _onSaveSettings = onSaveSettings;
            _onToggleLanguage = onToggleLanguage;
        }

        public void RefreshLanguage()
        {
            try
            {
                if (_dockContent != null)
                {
                    ContentNameField?.SetValue(_dockContent, Loc.Tr("Terrain Generator", "Генератор Ландшафта"));
                    _mountedContainer?.RequestIconUpdate();
                }

                _panelView?.RebuildForLanguageChange();
                _expandedModalView?.RebuildForLanguageChange();
                if (IsExpandedMapOpen && _expandedModalView != null && _panelView?.CurrentResult != null)
                {
                    _expandedModalView.RefreshFromTerrain(
                        _panelView.CurrentResult,
                        _panelView.PreviewTexture,
                        _panelView.CurrentPreviewMode);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning($"Failed to refresh UI language: {ex.Message}");
            }
        }

        public void Shutdown()
        {
            TaleSpireTerrainBridge.OnChunkProgressMessage = null;

            var prevContainer = _mountedContainer;
            if (_dockTriggerRoot != null)
            {
                _dockTriggerRoot.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(_dockTriggerRoot);
                _dockTriggerRoot = null;
                _dockContent = null;
            }
            prevContainer?.RequestIconUpdate();

            if (_expandedModalRoot != null)
            {
                _expandedModalView?.OnModalHidden();
                UnityEngine.Object.Destroy(_expandedModalRoot);
                _expandedModalRoot = null;
                _expandedModalView = null;
            }

            if (_windowRoot != null)
            {
                UnityEngine.Object.Destroy(_windowRoot);
                _windowRoot = null;
                _panelView = null;
            }

            _mountedGui = null;
            _mountedContainer = null;
        }

        public bool EnsureMounted()
        {
            try
            {
                if (!GUIManager.HasInstance || !GUIManager.Instance.HasInitalized)
                    return false;

                var gui = GUIManager.Instance;
                var targetContainer = GetTargetContainer(gui);
                if (IsMounted && _mountedContainer == targetContainer)
                    return true;

                UiTheme.EnsureFonts(_logger);

                if (_windowRoot == null || _expandedModalRoot == null || _mountedGui != gui)
                {
                    if (_expandedModalRoot != null)
                    {
                        UnityEngine.Object.Destroy(_expandedModalRoot);
                        _expandedModalRoot = null;
                        _expandedModalView = null;
                    }

                    if (_windowRoot != null)
                    {
                        UnityEngine.Object.Destroy(_windowRoot);
                        _windowRoot = null;
                        _panelView = null;
                    }

                    var parentRt = GetCanvasRoot(gui);
                    if (parentRt == null)
                    {
                        _logger?.LogError("Could not locate GUIManager Canvas/RectTransform for terrain generator window.");
                        return false;
                    }

                    var parentRect = parentRt.rect;

                    // 1. Sibling floating modal window: Expanded Map Editor (sortingOrder = 54, centered)
                    _expandedModalRoot = new GameObject("TSTerrainGenerator_ExpandedMapModal", typeof(RectTransform));
                    var modalRt = _expandedModalRoot.GetComponent<RectTransform>();
                    modalRt.SetParent(parentRt, false);
                    modalRt.anchorMin = new Vector2(0.5f, 0.5f);
                    modalRt.anchorMax = new Vector2(0.5f, 0.5f);
                    modalRt.pivot = new Vector2(0.5f, 0.5f);

                    Vector2 defModal = ExpandedMapModalView.DefaultWindowSize;
                    Vector2 minModal = ExpandedMapModalView.MinWindowSize;
                    float modalW = parentRect.width > 120f
                        ? Mathf.Clamp(defModal.x, Mathf.Min(minModal.x, parentRect.width * 0.90f), parentRect.width * 0.90f)
                        : defModal.x;
                    float modalH = parentRect.height > 120f
                        ? Mathf.Clamp(defModal.y, Mathf.Min(minModal.y, parentRect.height * 0.90f), parentRect.height * 0.90f)
                        : defModal.y;
                    modalRt.sizeDelta = new Vector2(modalW, modalH);
                    modalRt.anchoredPosition = Vector2.zero;
                    modalRt.localScale = Vector3.one;

                    var modalCanvas = _expandedModalRoot.AddComponent<Canvas>();
                    modalCanvas.overrideSorting = true;
                    modalCanvas.sortingOrder = 54;
                    _expandedModalRoot.AddComponent<GraphicRaycaster>();

                    _expandedModalView = _expandedModalRoot.AddComponent<ExpandedMapModalView>();
                    _expandedModalView.Initialize(
                        _settings,
                        _paintOverlay,
                        _logger,
                        HideExpandedMap,
                        HandleModalPaintOverlayMutated,
                        HandleModalPreviewModeChanged,
                        HandleModalGenerateOnBoardRequested,
                        HandleModalSettingsMutated,
                        _onToggleLanguage);
                    _expandedModalRoot.SetActive(false);

                    // 2. Vertical side-panel window (sortingOrder = 52, parked along screen edge)
                    _windowRoot = new GameObject("TSTerrainGenerator_FloatingWindow", typeof(RectTransform));
                    var rt = _windowRoot.GetComponent<RectTransform>();
                    rt.SetParent(parentRt, false);
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);

                    float initW = parentRect.width > 120f ? Mathf.Min(440f, parentRect.width * 0.45f) : 440f;
                    float initH = parentRect.height > 120f ? Mathf.Min(820f, parentRect.height * 0.90f) : 820f;
                    rt.sizeDelta = new Vector2(initW, initH);

                    // Park the vertical panel along the right (or left) side of the screen so the 3D table is open
                    DockSide side = _dockSideProvider != null ? _dockSideProvider() : DockSide.Right;
                    float halfCanvasW = parentRect.width > 120f ? parentRect.width * 0.5f : 960f;
                    float sideMargin = 58f;
                    float parkedX = side == DockSide.Left
                        ? (-halfCanvasW + initW * 0.5f + sideMargin)
                        : (halfCanvasW - initW * 0.5f - sideMargin);
                    rt.anchoredPosition = new Vector2(parkedX, -10f);
                    rt.localScale = Vector3.one;

                    var winCanvas = _windowRoot.AddComponent<Canvas>();
                    winCanvas.overrideSorting = true;
                    winCanvas.sortingOrder = 52;
                    _windowRoot.AddComponent<GraphicRaycaster>();

                    TaleSpireTerrainBridge.OnChunkProgressMessage = (msg, isError) =>
                    {
                        Color col = isError ? UiTheme.Amber : UiTheme.Teal;
                        _panelView?.SetStatus(msg, col);
                        if (_expandedModalRoot != null && _expandedModalRoot.activeSelf)
                            _expandedModalView?.SetStatus(msg, col);
                    };

                    _panelView = _windowRoot.AddComponent<TerrainGeneratorPanelView>();
                    _panelView.Initialize(
                        _settings,
                        _paintOverlay,
                        _logger,
                        Hide,
                        _onSaveSettings,
                        OpenExpandedMap,
                        HandlePanelTerrainUpdated,
                        HandlePanelSettingsChanged,
                        _onToggleLanguage);

                    _windowRoot.SetActive(false);
                }
                else if (_mountedContainer != targetContainer && _windowRoot != null)
                {
                    // Reposition the floating side-panel cleanly when the user switches DockSide (Left <-> Right)
                    var parentRt = GetCanvasRoot(gui);
                    if (parentRt != null)
                    {
                        var rt = _windowRoot.GetComponent<RectTransform>();
                        Rect parentRect = parentRt.rect;
                        DockSide side = _dockSideProvider != null ? _dockSideProvider() : DockSide.Right;
                        float halfCanvasW = parentRect.width > 120f ? parentRect.width * 0.5f : 960f;
                        float winW = rt.sizeDelta.x > 1f ? rt.sizeDelta.x : 440f;
                        const float sideMargin = 58f;
                        float parkedX = side == DockSide.Left
                            ? (-halfCanvasW + winW * 0.5f + sideMargin)
                            : (halfCanvasW - winW * 0.5f - sideMargin);
                        rt.anchoredPosition = new Vector2(parkedX, rt.anchoredPosition.y);
                    }
                }

                var previousContainer = _mountedContainer;
                if (_dockTriggerRoot != null)
                {
                    _dockTriggerRoot.transform.SetParent(null, false);
                    UnityEngine.Object.Destroy(_dockTriggerRoot);
                    _dockTriggerRoot = null;
                    _dockContent = null;
                }
                if (previousContainer != null && previousContainer != targetContainer)
                    previousContainer.RequestIconUpdate();

                if (targetContainer != null)
                {
                    var contentTransform = ContentContainerField?.GetValue(targetContainer) as Transform;
                    if (contentTransform != null)
                    {
                        _dockTriggerRoot = new GameObject("TSTerrainGenerator_DockTrigger", typeof(RectTransform));
                        var drt = _dockTriggerRoot.GetComponent<RectTransform>();
                        drt.SetParent(contentTransform, false);
                        drt.SetAsLastSibling();
                        drt.anchorMin = Vector2.zero;
                        drt.anchorMax = Vector2.one;
                        drt.offsetMin = Vector2.zero;
                        drt.offsetMax = Vector2.zero;
                        drt.localScale = Vector3.one;

                        var content = _dockTriggerRoot.AddComponent<UIContainerContent>();
                        _dockContent = content;
                        content.GMVisable = true;
                        content.PlayerVisable = false;
                        content.SpectatorVisable = false;
                        content.AllowedOutsideOfBoards = false;
                        ContentIconField?.SetValue(content, _tabIcon);
                        ContentNameField?.SetValue(content, Loc.Tr("Terrain Generator", "Генератор Ландшафта"));

                        var relay = _dockTriggerRoot.AddComponent<DockTriggerRelay>();
                        relay.Initialize(targetContainer, Toggle);

                        _dockTriggerRoot.SetActive(false);
                        targetContainer.RequestIconUpdate();
                    }
                }

                _mountedGui = gui;
                _mountedContainer = targetContainer;
                _logger?.LogInfo($"Mounted vertical terrain generator side-panel + expanded map modal + {_dockSideProvider()} dock trigger.");
                return true;
            }
            catch (Exception ex)
            {
                TaleSpireTerrainBridge.OnChunkProgressMessage = null;
                if (_expandedModalRoot != null)
                {
                    UnityEngine.Object.Destroy(_expandedModalRoot);
                    _expandedModalRoot = null;
                    _expandedModalView = null;
                }
                if (_windowRoot != null)
                {
                    UnityEngine.Object.Destroy(_windowRoot);
                    _windowRoot = null;
                    _panelView = null;
                }
                _mountedGui = null;
                _mountedContainer = null;
                _logger?.LogError($"Failed to mount floating terrain generator window: {ex}");
                return false;
            }
        }

        public void Open()
        {
            if (!EnsureMounted())
                return;

            try
            {
                _windowRoot.SetActive(true);
                _windowRoot.transform.SetAsLastSibling();
                _panelView.OnWindowOpened();
            }
            catch (Exception ex)
            {
                _logger?.LogError($"Error opening terrain generator window: {ex}");
            }
        }

        public void OpenExpandedMap(PaintToolMode? initialTool = null)
        {
            if (!EnsureMounted())
                return;

            try
            {
                _panelView.EnsureResultUpToDate();
                _expandedModalRoot.SetActive(true);
                _expandedModalRoot.transform.SetAsLastSibling();
                _expandedModalView.OnModalOpened(
                    _panelView.CurrentResult,
                    _panelView.PreviewTexture,
                    _panelView.CurrentPreviewMode,
                    initialTool);
                _expandedModalView.SyncSettingsUI();
            }
            catch (Exception ex)
            {
                _logger?.LogError($"Error opening expanded map modal: {ex}");
            }
        }

        public void HideExpandedMap()
        {
            if (_expandedModalRoot != null && _expandedModalRoot.activeSelf)
            {
                _expandedModalView?.OnModalHidden();
                _expandedModalRoot.SetActive(false);
                _onSaveSettings?.Invoke();
            }
        }

        public void Hide()
        {
            HideExpandedMap();

            if (_windowRoot != null && _windowRoot.activeSelf)
            {
                _windowRoot.SetActive(false);
                _onSaveSettings?.Invoke();
            }
        }

        public bool HandleEscape()
        {
            if (IsExpandedMapOpen)
            {
                HideExpandedMap();
                return true;
            }

            if (IsOpen)
            {
                Hide();
                return true;
            }

            return false;
        }

        public void Toggle()
        {
            if (IsOpen || IsExpandedMapOpen)
                Hide();
            else
                Open();
        }

        private void HandlePanelTerrainUpdated(TerrainGenerationResult result, Texture2D sharedTex, PreviewRenderMode mode)
        {
            if (IsExpandedMapOpen && _expandedModalView != null && result != null)
                _expandedModalView.RefreshFromTerrain(result, sharedTex, mode);
        }

        private void HandlePanelSettingsChanged()
        {
            if (_expandedModalView != null)
                _expandedModalView.SyncSettingsUI();
        }

        private void HandleModalSettingsMutated()
        {
            _panelView?.SyncFromExternalSettings(rebuildPreview: true);
        }

        private void HandleModalPaintOverlayMutated()
        {
            _panelView?.OnPaintOverlayMutatedFromModal();
        }

        private void HandleModalPreviewModeChanged(PreviewRenderMode mode)
        {
            _panelView?.SetPreviewModeFromExternal(mode);
        }

        private void HandleModalGenerateOnBoardRequested()
        {
            if (_panelView == null)
                return;

            _panelView.GenerateTerrainOnBoard(out string msg, out Color statusColor);
            _expandedModalView?.SetStatus(msg, statusColor);
        }

        private static RectTransform GetCanvasRoot(GUIManager gui)
        {
            var canvas = GuiCanvasField?.GetValue(gui) as Canvas;
            if (canvas != null)
                return canvas.GetComponent<RectTransform>();

            return GuiTsRectField?.GetValue(gui) as RectTransform;
        }

        private UI_BorderContainer GetTargetContainer(GUIManager gui)
        {
            var side = _dockSideProvider != null ? _dockSideProvider() : DockSide.Right;
            var primary = side == DockSide.Left
                ? LeftBorderField?.GetValue(gui) as UI_BorderContainer
                : RightBorderField?.GetValue(gui) as UI_BorderContainer;

            if (primary != null)
                return primary;

            return (RightBorderField?.GetValue(gui) as UI_BorderContainer)
                   ?? (LeftBorderField?.GetValue(gui) as UI_BorderContainer);
        }

        public static Sprite CreateTerrainDockIconSprite()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TSTerrainGenerator_TabIcon",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontUnloadUnusedAsset
            };

            var clear = new Color32(0, 0, 0, 0);
            var bg = new Color32(24, 32, 46, 235);
            var gold = new Color32(226, 178, 84, 255);
            var mtnBack = new Color32(92, 118, 152, 255);
            var mtnFront = new Color32(74, 164, 102, 255);
            var snow = new Color32(236, 242, 250, 255);

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int idx = y * size + x;
                    bool inBox = x >= 4 && x < size - 4 && y >= 4 && y < size - 4;
                    if (!inBox)
                    {
                        pixels[idx] = clear;
                        continue;
                    }

                    bool isBorder = x <= 5 || x >= size - 6 || y <= 5 || y >= size - 6;
                    if (isBorder)
                    {
                        pixels[idx] = gold;
                        continue;
                    }

                    pixels[idx] = bg;

                    float sdx = x - 44f;
                    float sdy = y - 46f;
                    if (sdx * sdx + sdy * sdy <= 36f)
                        pixels[idx] = gold;

                    int backTop = 48 - Mathf.RoundToInt(Mathf.Abs(x - 24f) * 1.45f);
                    if (y >= 14 && y <= backTop)
                    {
                        pixels[idx] = y >= 38 ? snow : mtnBack;
                    }

                    int frontTop = 40 - Mathf.RoundToInt(Mathf.Abs(x - 39f) * 1.35f);
                    if (y >= 12 && y <= frontTop)
                    {
                        pixels[idx] = mtnFront;
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            var sprite = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f);
            sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return sprite;
        }
    }

    internal sealed class DockTriggerRelay : MonoBehaviour, UIContainerContent.IOnOpen
    {
        private UI_BorderContainer _container;
        private Action _onTriggered;

        public void Initialize(UI_BorderContainer container, Action onTriggered)
        {
            _container = container;
            _onTriggered = onTriggered;
        }

        public void OnOpen()
        {
            Plugin.EnqueueMainThread(() =>
            {
                if (_container != null)
                    _container.SelectPanel((GameObject)null);
                _onTriggered?.Invoke();
            });
        }
    }
}
