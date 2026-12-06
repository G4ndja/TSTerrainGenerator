using System;
using TSTerrainGenerator.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TSTerrainGenerator.UI
{
    /// <summary>
    /// Interactive zoomable and pannable 2D terrain map canvas with real-time brush preview
    /// and continuous grid-cell stroke events for sculpting height, biomes, and medieval roads.
    /// </summary>
    public sealed class InteractiveMapCanvas :
        MonoBehaviour,
        IPointerDownHandler,
        IPointerUpHandler,
        IDragHandler,
        IPointerEnterHandler,
        IPointerMoveHandler,
        IPointerExitHandler,
        IScrollHandler
    {
        public const float MinZoom = 1.0f;
        public const float MaxZoom = 10.0f;

        private static readonly float[] ZoomButtonStops =
        {
            1.0f, 1.25f, 1.5f, 2.0f, 2.5f, 3.0f, 4.0f, 5.0f, 6.0f, 8.0f, 10.0f
        };

        private RectTransform _viewportRect;
        private RectTransform _mapContainer;
        private RawImage _mapRawImage;
        private RectTransform _cellHighlightRect;
        private Image _cellHighlightImage;
        private RectTransform _brushCircleRect;
        private RawImage _brushCircleImage;
        private Texture2D _brushRingTexture;

        private bool _initialized;
        private int _gridW = 32;
        private int _gridD = 32;
        private float _zoom = 1.0f;
        private Vector2 _panOffset = Vector2.zero;
        private Vector2 _baseMapSize = new Vector2(400f, 400f);
        private Vector2 _lastViewportSize = Vector2.zero;

        private PaintToolMode _activeTool = PaintToolMode.None;
        private float _brushRadiusCells = 3f;
        private Color _brushColor = UiTheme.Gold;

        private bool _isPointerInside;
        private bool _hasHoverCell;
        private int _hoverGridX = -1;
        private int _hoverGridZ = -1;
        private Camera _lastEventCamera;
        private Vector3 _lastHoverMousePos = new Vector3(float.NaN, float.NaN, 0f);

        private bool _isPainting;
        private int _lastPaintX = -1;
        private int _lastPaintZ = -1;

        private bool _isPanning;
        private PointerEventData.InputButton _panButton = PointerEventData.InputButton.Right;
        private Vector2 _panStartPointerLocal;
        private Vector2 _panStartOffset;

        public float Zoom => _zoom;
        public Vector2 PanOffset => _panOffset;
        public int ZoomPercent => Mathf.RoundToInt(_zoom * 100f);
        public int GridWidth => _gridW;
        public int GridDepth => _gridD;
        public PaintToolMode ActiveTool => _activeTool;
        public float BrushRadiusCells => _brushRadiusCells;
        public Color BrushColor => _brushColor;
        public bool IsPointerInside => _isPointerInside;
        public int HoverGridX => _hoverGridX;
        public int HoverGridZ => _hoverGridZ;

        public event Action<int, int> OnStrokeBegin;
        public event Action<int, int, int, int> OnStrokeSegment;
        public event Action OnStrokeEnd;
        public event Action<int, int, bool> OnHoverCellChanged;
        public event Action<float> OnZoomChanged;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            EndStrokeIfActive();
            _isPanning = false;
            ClearHoverState();
        }

        private void OnDestroy()
        {
            if (_brushRingTexture != null)
            {
                Destroy(_brushRingTexture);
                _brushRingTexture = null;
            }
        }

        private void OnRectTransformDimensionsChange()
        {
            if (_initialized)
                RefreshMapTransform();
        }

        private void Update()
        {
            if (!_initialized)
                return;

            // Keep map centered/scaled accurately if parent layout settles after resize
            Vector2 currentViewport = _viewportRect.rect.size;
            if ((currentViewport - _lastViewportSize).sqrMagnitude > 0.25f)
                RefreshMapTransform();

            // Safety release if mouse button was released outside window / focus loss
            if (_isPainting && !Input.GetMouseButton(0))
                EndStrokeIfActive();

            if (_isPanning)
            {
                int mouseBtnIdx = _panButton == PointerEventData.InputButton.Left ? 0
                    : _panButton == PointerEventData.InputButton.Right ? 1 : 2;
                if (!Input.GetMouseButton(mouseBtnIdx))
                    _isPanning = false;
            }

            // Fallback hover sync in case custom EventSystem modules skip IPointerMoveHandler
            if (_isPointerInside && !_isPainting && !_isPanning)
            {
                Vector3 mousePos = Input.mousePosition;
                if (float.IsNaN(_lastHoverMousePos.x) || (mousePos - _lastHoverMousePos).sqrMagnitude > 0.25f)
                {
                    _lastHoverMousePos = mousePos;
                    UpdateHoverFromScreenPoint(mousePos, _lastEventCamera);
                }
            }
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;
            _viewportRect = GetComponent<RectTransform>();

            // Solid dark backdrop catches all pointer/scroll events inside the clipped viewport
            UiFactory.AddBackground(gameObject, new Color(0.036f, 0.044f, 0.064f, 1f), true);
            if (GetComponent<RectMask2D>() == null)
                gameObject.AddComponent<RectMask2D>();

            _mapContainer = UiFactory.CreateRect("MapContainer", _viewportRect);
            _mapContainer.anchorMin = new Vector2(0.5f, 0.5f);
            _mapContainer.anchorMax = new Vector2(0.5f, 0.5f);
            _mapContainer.pivot = new Vector2(0.5f, 0.5f);
            _mapContainer.anchoredPosition = Vector2.zero;
            UiFactory.AddBackground(_mapContainer.gameObject, new Color(0.02f, 0.025f, 0.035f, 1f), false);
            UiFactory.AddBorder(_mapContainer.gameObject, UiTheme.BorderGold, 1.5f);

            var rawRt = UiFactory.CreateRect("MapTexture", _mapContainer);
            UiFactory.Stretch(rawRt, 1f, 1f, 1f, 1f);
            _mapRawImage = rawRt.gameObject.AddComponent<RawImage>();
            _mapRawImage.raycastTarget = false;
            _mapRawImage.color = Color.white;

            // Single-cell hover highlight (used in inspect mode and crisp cell alignment)
            _cellHighlightRect = UiFactory.CreateRect("CellHighlight", _mapContainer);
            _cellHighlightRect.anchorMin = new Vector2(0.5f, 0.5f);
            _cellHighlightRect.anchorMax = new Vector2(0.5f, 0.5f);
            _cellHighlightRect.pivot = new Vector2(0.5f, 0.5f);
            _cellHighlightImage = UiFactory.AddBackground(_cellHighlightRect.gameObject, new Color(0.95f, 0.80f, 0.35f, 0.28f), false);
            UiFactory.AddBorder(_cellHighlightRect.gameObject, new Color(1f, 0.88f, 0.45f, 0.92f), 1f);
            _cellHighlightRect.gameObject.SetActive(false);

            // Live translucent brush circle preview synced to active brush radius and zoom
            _brushRingTexture = CreateBrushRingTexture(128);
            _brushCircleRect = UiFactory.CreateRect("BrushCircleOverlay", _mapContainer);
            _brushCircleRect.anchorMin = new Vector2(0.5f, 0.5f);
            _brushCircleRect.anchorMax = new Vector2(0.5f, 0.5f);
            _brushCircleRect.pivot = new Vector2(0.5f, 0.5f);
            _brushCircleImage = _brushCircleRect.gameObject.AddComponent<RawImage>();
            _brushCircleImage.texture = _brushRingTexture;
            _brushCircleImage.color = _brushColor;
            _brushCircleImage.raycastTarget = false;
            _brushCircleRect.gameObject.SetActive(false);

            RefreshMapTransform();
        }

        public void RestoreViewState(float zoom, Vector2 panOffset)
        {
            EnsureInitialized();
            _zoom = Mathf.Clamp(zoom, MinZoom, MaxZoom);
            _panOffset = panOffset;
            RefreshMapTransform();
        }

        public void SetTexture(Texture2D tex, int gridW, int gridD)
        {
            EnsureInitialized();

            bool gridChanged = (_gridW != gridW || _gridD != gridD);
            _gridW = Mathf.Max(1, gridW);
            _gridD = Mathf.Max(1, gridD);

            if (_mapRawImage != null)
            {
                _mapRawImage.texture = tex;
                _mapRawImage.color = tex != null ? Color.white : new Color(0.08f, 0.10f, 0.14f, 1f);
            }

            if (gridChanged)
            {
                _hoverGridX = Mathf.Clamp(_hoverGridX, -1, _gridW - 1);
                _hoverGridZ = Mathf.Clamp(_hoverGridZ, -1, _gridD - 1);
            }

            RefreshMapTransform();
        }

        public void SetBrushPreview(PaintToolMode tool, float radiusCells, Color brushColor)
        {
            EnsureInitialized();
            _activeTool = tool;
            _brushRadiusCells = Mathf.Clamp(radiusCells, 1f, 32f);
            _brushColor = brushColor;

            if (_brushCircleImage != null)
                _brushCircleImage.color = _brushColor;

            UpdateBrushVisuals();
        }

        /// <summary>
        /// Resolves the canonical brush ring tint color for any PaintToolMode,
        /// including distinct cyan/blue/deep-blue tints per WaterBrushType and category preview colors for Props.
        /// </summary>
        public static Color GetToolBrushColor(
            PaintToolMode mode,
            BiomeId selectedBiome = BiomeId.Grassland,
            PropCategory selectedPropCategory = PropCategory.AllBiome,
            WaterBrushType selectedWaterType = WaterBrushType.River)
        {
            switch (mode)
            {
                case PaintToolMode.HeightRaise: return new Color(0.40f, 0.94f, 0.56f, 1f);
                case PaintToolMode.HeightLower: return new Color(0.98f, 0.52f, 0.36f, 1f);
                case PaintToolMode.HeightFlatten: return new Color(0.36f, 0.88f, 0.96f, 1f);
                case PaintToolMode.HeightSmooth: return new Color(0.64f, 0.78f, 1.00f, 1f);
                case PaintToolMode.BiomePaint:
                {
                    RgbColor c = BiomeCatalog.GetBiome(selectedBiome).AccentColor;
                    return UiTheme.Lighten(new Color(c.R / 255f, c.G / 255f, c.B / 255f, 1f), 0.14f);
                }
                case PaintToolMode.BiomeErase: return new Color(0.86f, 0.88f, 0.94f, 1f);
                case PaintToolMode.RoadPaint: return UiTheme.Gold;
                case PaintToolMode.RoadErase: return new Color(0.96f, 0.38f, 0.38f, 1f);
                case PaintToolMode.WaterPaint:
                    switch (selectedWaterType)
                    {
                        case WaterBrushType.Stream: return new Color(0.44f, 0.92f, 1.00f, 1f);
                        case WaterBrushType.Lake: return new Color(0.16f, 0.48f, 0.96f, 1f);
                        case WaterBrushType.River:
                        default: return new Color(0.20f, 0.74f, 1.00f, 1f);
                    }
                case PaintToolMode.WaterErase: return new Color(0.95f, 0.72f, 0.40f, 1f);
                case PaintToolMode.PropPaint:
                {
                    RgbColor c = PropCatalog.GetCategoryPreviewColor(selectedPropCategory);
                    return UiTheme.Lighten(new Color(c.R / 255f, c.G / 255f, c.B / 255f, 1f), 0.18f);
                }
                case PaintToolMode.PropErase: return new Color(0.96f, 0.42f, 0.46f, 1f);
                default: return UiTheme.TextSecondary;
            }
        }

        public void SetZoom(float zoom)
        {
            SetZoomInternal(zoom, null);
        }

        public void ZoomIn()
        {
            for (int i = 0; i < ZoomButtonStops.Length; i++)
            {
                if (ZoomButtonStops[i] > _zoom + 0.04f)
                {
                    SetZoomInternal(ZoomButtonStops[i], null);
                    return;
                }
            }
            SetZoomInternal(MaxZoom, null);
        }

        public void ZoomOut()
        {
            for (int i = ZoomButtonStops.Length - 1; i >= 0; i--)
            {
                if (ZoomButtonStops[i] < _zoom - 0.04f)
                {
                    SetZoomInternal(ZoomButtonStops[i], null);
                    return;
                }
            }
            SetZoomInternal(MinZoom, null);
        }

        public void ResetView()
        {
            EnsureInitialized();
            bool zoomChanged = Mathf.Abs(_zoom - MinZoom) > 0.001f;
            _zoom = MinZoom;
            _panOffset = Vector2.zero;
            RefreshMapTransform();
            if (zoomChanged)
                OnZoomChanged?.Invoke(_zoom);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            EnsureInitialized();
            _isPointerInside = true;
            _lastEventCamera = eventData.enterEventCamera ?? eventData.pressEventCamera;
            UpdateHoverFromScreenPoint(eventData.position, _lastEventCamera);
        }

        public void OnPointerMove(PointerEventData eventData)
        {
            EnsureInitialized();
            _isPointerInside = true;
            _lastEventCamera = eventData.enterEventCamera ?? eventData.pressEventCamera;
            UpdateHoverFromScreenPoint(eventData.position, _lastEventCamera);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _isPointerInside = false;
            if (!_isPainting)
                ClearHoverState();
        }

        public void OnScroll(PointerEventData eventData)
        {
            EnsureInitialized();
            float deltaY = eventData.scrollDelta.y;
            if (Mathf.Abs(deltaY) < 0.001f)
                return;

            Camera cam = eventData.enterEventCamera ?? eventData.pressEventCamera;
            _lastEventCamera = cam;

            float factor = deltaY > 0f ? 1.20f : (1f / 1.20f);
            float targetZoom = Mathf.Clamp(_zoom * factor, MinZoom, MaxZoom);

            Vector2? focusLocal = null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewportRect, eventData.position, cam, out Vector2 lp))
                focusLocal = lp;

            SetZoomInternal(targetZoom, focusLocal);
            UpdateHoverFromScreenPoint(eventData.position, cam);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            EnsureInitialized();
            Camera cam = eventData.pressEventCamera ?? eventData.enterEventCamera;
            _lastEventCamera = cam;

            bool wantsPan = eventData.button == PointerEventData.InputButton.Right ||
                            eventData.button == PointerEventData.InputButton.Middle ||
                            (eventData.button == PointerEventData.InputButton.Left && _activeTool == PaintToolMode.None);

            if (wantsPan)
            {
                if (_isPainting)
                    return;

                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewportRect, eventData.position, cam, out Vector2 localPt))
                {
                    _isPanning = true;
                    _panButton = eventData.button;
                    _panStartPointerLocal = localPt;
                    _panStartOffset = _panOffset;
                }
                return;
            }

            if (eventData.button == PointerEventData.InputButton.Left && _activeTool != PaintToolMode.None && !_isPanning)
            {
                if (TryScreenToGridCell(eventData.position, cam, clampToBounds: false, out int gx, out int gz))
                {
                    SetHoverCell(gx, gz, true);
                    _isPainting = true;
                    _lastPaintX = gx;
                    _lastPaintZ = gz;
                    OnStrokeBegin?.Invoke(gx, gz);
                }
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            EnsureInitialized();
            Camera cam = eventData.pressEventCamera ?? eventData.enterEventCamera;
            _lastEventCamera = cam;

            if (_isPanning && eventData.button == _panButton)
            {
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewportRect, eventData.position, cam, out Vector2 currLocal))
                {
                    Vector2 delta = currLocal - _panStartPointerLocal;
                    _panOffset = ClampPanOffset(_panStartOffset + delta);
                    ApplyMapContainerRect();
                    UpdateHoverFromScreenPoint(eventData.position, cam);
                }
                return;
            }

            if (_isPainting && eventData.button == PointerEventData.InputButton.Left)
            {
                if (TryScreenToGridCell(eventData.position, cam, clampToBounds: true, out int gx, out int gz))
                {
                    SetHoverCell(gx, gz, true);
                    if (gx != _lastPaintX || gz != _lastPaintZ)
                    {
                        int prevX = _lastPaintX;
                        int prevZ = _lastPaintZ;
                        _lastPaintX = gx;
                        _lastPaintZ = gz;
                        OnStrokeSegment?.Invoke(prevX, prevZ, gx, gz);
                    }
                }
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_isPanning && eventData.button == _panButton)
            {
                _isPanning = false;
            }

            if (_isPainting && eventData.button == PointerEventData.InputButton.Left)
            {
                EndStrokeIfActive();
                if (!_isPointerInside)
                    ClearHoverState();
            }
        }

        private void EndStrokeIfActive()
        {
            if (!_isPainting)
                return;

            _isPainting = false;
            _lastPaintX = -1;
            _lastPaintZ = -1;
            OnStrokeEnd?.Invoke();
        }

        private void SetZoomInternal(float requestedZoom, Vector2? viewportFocusLocal)
        {
            EnsureInitialized();

            float oldZoom = _zoom;
            float newZoom = Mathf.Clamp(requestedZoom, MinZoom, MaxZoom);
            if (Mathf.Abs(newZoom - oldZoom) < 0.0005f)
                return;

            if (viewportFocusLocal.HasValue)
            {
                // Zoom strictly toward the cursor point in viewport local space
                Vector2 p = viewportFocusLocal.Value;
                float ratio = newZoom / Mathf.Max(0.01f, oldZoom);
                _panOffset = p - (p - _panOffset) * ratio;
            }
            else
            {
                // Zoom smoothly around viewport center
                float ratio = newZoom / Mathf.Max(0.01f, oldZoom);
                _panOffset *= ratio;
            }

            _zoom = newZoom;
            RefreshMapTransform();
            OnZoomChanged?.Invoke(_zoom);
        }

        private void RefreshMapTransform()
        {
            if (_viewportRect == null || _mapContainer == null)
                return;

            Rect vpRect = _viewportRect.rect;
            _lastViewportSize = vpRect.size;

            float availW = Mathf.Max(32f, vpRect.width - 16f);
            float availH = Mathf.Max(32f, vpRect.height - 16f);
            float aspect = _gridW / (float)Mathf.Max(1, _gridD);

            if (availW / availH > aspect)
            {
                _baseMapSize = new Vector2(availH * aspect, availH);
            }
            else
            {
                _baseMapSize = new Vector2(availW, availW / aspect);
            }

            _panOffset = ClampPanOffset(_panOffset);
            ApplyMapContainerRect();
            UpdateBrushVisuals();
        }

        private void ApplyMapContainerRect()
        {
            if (_mapContainer == null)
                return;

            _mapContainer.sizeDelta = _baseMapSize * _zoom;
            _mapContainer.anchoredPosition = _panOffset;
        }

        private Vector2 ClampPanOffset(Vector2 rawOffset)
        {
            if (_viewportRect == null)
                return Vector2.zero;

            Rect vp = _viewportRect.rect;
            Vector2 mapSize = _baseMapSize * _zoom;
            const float edgeBreathingRoom = 24f;

            float maxPanX = mapSize.x <= vp.width
                ? 0f
                : (mapSize.x - vp.width) * 0.5f + edgeBreathingRoom;
            float maxPanY = mapSize.y <= vp.height
                ? 0f
                : (mapSize.y - vp.height) * 0.5f + edgeBreathingRoom;

            return new Vector2(
                Mathf.Clamp(rawOffset.x, -maxPanX, maxPanX),
                Mathf.Clamp(rawOffset.y, -maxPanY, maxPanY));
        }

        private bool TryScreenToGridCell(
            Vector2 screenPos,
            Camera eventCamera,
            bool clampToBounds,
            out int gx,
            out int gz)
        {
            gx = -1;
            gz = -1;

            if (_mapContainer == null || _gridW <= 0 || _gridD <= 0)
                return false;

            // When not clamping (hover/start), require pointer inside the clipped viewport as well
            if (!clampToBounds && _viewportRect != null &&
                !RectTransformUtility.RectangleContainsScreenPoint(_viewportRect, screenPos, eventCamera))
            {
                return false;
            }

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_mapContainer, screenPos, eventCamera, out Vector2 localPt))
                return false;

            Rect r = _mapContainer.rect;
            if (r.width <= 1f || r.height <= 1f)
                return false;

            // Account for the 1px inset of _mapRawImage inside _mapContainer
            float innerXMin = r.xMin + 1f;
            float innerYMin = r.yMin + 1f;
            float innerW = Mathf.Max(1f, r.width - 2f);
            float innerH = Mathf.Max(1f, r.height - 2f);

            float u = (localPt.x - innerXMin) / innerW;
            float v = (localPt.y - innerYMin) / innerH;

            bool inside = u >= 0f && u <= 1f && v >= 0f && v <= 1f;
            if (!inside && !clampToBounds)
                return false;

            u = Mathf.Clamp01(u);
            v = Mathf.Clamp01(v);

            gx = Mathf.Clamp(Mathf.FloorToInt(u * _gridW), 0, _gridW - 1);
            gz = Mathf.Clamp(Mathf.FloorToInt(v * _gridD), 0, _gridD - 1);
            return true;
        }

        private void UpdateHoverFromScreenPoint(Vector2 screenPos, Camera eventCamera)
        {
            if (TryScreenToGridCell(screenPos, eventCamera, clampToBounds: false, out int gx, out int gz))
                SetHoverCell(gx, gz, true);
            else
                ClearHoverState();
        }

        private void SetHoverCell(int gx, int gz, bool isInside)
        {
            int nextX = isInside ? gx : -1;
            int nextZ = isInside ? gz : -1;
            bool changed = (_hasHoverCell != isInside) || (_hoverGridX != nextX) || (_hoverGridZ != nextZ);
            if (!changed)
                return;

            _hasHoverCell = isInside;
            _hoverGridX = nextX;
            _hoverGridZ = nextZ;

            UpdateBrushVisuals();
            OnHoverCellChanged?.Invoke(_hoverGridX, _hoverGridZ, _hasHoverCell);
        }

        private void ClearHoverState()
        {
            if (!_hasHoverCell && _hoverGridX == -1 && _hoverGridZ == -1)
                return;

            _hasHoverCell = false;
            _hoverGridX = -1;
            _hoverGridZ = -1;
            UpdateBrushVisuals();
            OnHoverCellChanged?.Invoke(-1, -1, false);
        }

        private void UpdateBrushVisuals()
        {
            if (_mapContainer == null || _cellHighlightRect == null || _brushCircleRect == null)
                return;

            if (!_hasHoverCell || _hoverGridX < 0 || _hoverGridZ < 0 || _gridW <= 0 || _gridD <= 0)
            {
                _cellHighlightRect.gameObject.SetActive(false);
                _brushCircleRect.gameObject.SetActive(false);
                return;
            }

            Vector2 mapSize = _baseMapSize * _zoom;
            float innerW = Mathf.Max(1f, mapSize.x - 2f);
            float innerH = Mathf.Max(1f, mapSize.y - 2f);

            float cellW = innerW / _gridW;
            float cellH = innerH / _gridD;

            float normCenterX = (_hoverGridX + 0.5f) / _gridW - 0.5f;
            float normCenterZ = (_hoverGridZ + 0.5f) / _gridD - 0.5f;
            Vector2 cellPos = new Vector2(normCenterX * innerW, normCenterZ * innerH);

            bool showCellBox = _activeTool == PaintToolMode.None || _brushRadiusCells <= 1.05f || cellW >= 8f;
            _cellHighlightRect.gameObject.SetActive(showCellBox);
            if (showCellBox)
            {
                _cellHighlightRect.anchoredPosition = cellPos;
                _cellHighlightRect.sizeDelta = new Vector2(Mathf.Max(3f, cellW), Mathf.Max(3f, cellH));
                if (_cellHighlightImage != null)
                {
                    _cellHighlightImage.color = _activeTool == PaintToolMode.None
                        ? new Color(0.95f, 0.80f, 0.35f, 0.28f)
                        : new Color(_brushColor.r, _brushColor.g, _brushColor.b, 0.16f);
                }
            }

            bool showBrushCircle = _activeTool != PaintToolMode.None;
            _brushCircleRect.gameObject.SetActive(showBrushCircle);
            if (showBrushCircle)
            {
                // Matches TerrainPaintOverlay brush footprint: radius 1 -> 1 cell, radius R -> diameter 2R cells
                float diameterCells = _brushRadiusCells <= 1.05f ? 1.25f : _brushRadiusCells * 2.0f;
                float pxW = Mathf.Max(10f, diameterCells * cellW);
                float pxH = Mathf.Max(10f, diameterCells * cellH);

                _brushCircleRect.anchoredPosition = cellPos;
                _brushCircleRect.sizeDelta = new Vector2(pxW, pxH);
                if (_brushCircleImage != null)
                    _brushCircleImage.color = _brushColor;
            }
        }

        /// <summary>
        /// Generates an anti-aliased ring + translucent fill + center pip texture for the brush cursor.
        /// Destroyed cleanly in OnDestroy.
        /// </summary>
        private static Texture2D CreateBrushRingTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "TSTerrainGenerator_BrushCircleTex",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            var pixels = new Color32[size * size];
            float half = (size - 1) * 0.5f;
            float invHalf = 1f / Mathf.Max(1f, half);

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) * invHalf;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) * invHalf;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    int idx = y * size + x;

                    if (dist > 1.0f)
                    {
                        pixels[idx] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    // Thin dark outer halo (0.95..1.00) for contrast on snow/desert
                    if (dist >= 0.95f)
                    {
                        float t = 1f - Mathf.InverseLerp(0.95f, 1.0f, dist);
                        byte a = (byte)Mathf.RoundToInt(170f * t);
                        pixels[idx] = new Color32(16, 18, 24, a);
                        continue;
                    }

                    // Crisp white tintable ring (0.86..0.95) blended smoothly from translucent interior
                    if (dist >= 0.86f)
                    {
                        float innerFillAlpha = Mathf.Lerp(0.16f, 0.06f, Mathf.Clamp01(dist / 0.86f));
                        float edgeIn = Mathf.InverseLerp(0.86f, 0.89f, dist);
                        float edgeOut = 1f - Mathf.InverseLerp(0.93f, 0.96f, dist);
                        float ringAlpha = Mathf.Max(innerFillAlpha, Mathf.Clamp01(Mathf.Min(edgeIn, edgeOut)) * 0.95f);
                        pixels[idx] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(ringAlpha * 255f));
                        continue;
                    }

                    // Small center reticle dot for precise cell aiming
                    if (dist <= 0.055f)
                    {
                        float dot = 1f - Mathf.InverseLerp(0.03f, 0.055f, dist);
                        pixels[idx] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(220f * dot));
                        continue;
                    }

                    // Soft radial translucent interior tint
                    float fillAlpha = Mathf.Lerp(0.16f, 0.06f, dist / 0.86f);
                    pixels[idx] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(fillAlpha * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }
    }
}
