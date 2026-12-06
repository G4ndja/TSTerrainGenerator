using UnityEngine;
using UnityEngine.EventSystems;

namespace TSTerrainGenerator.UI
{
    public sealed class WindowDragHandle : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler
    {
        public RectTransform TargetWindow;

        private RectTransform _parentRect;
        private Vector2 _pointerOffset;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (TargetWindow != null)
                TargetWindow.SetAsLastSibling();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (TargetWindow == null) return;
            _parentRect = TargetWindow.parent as RectTransform;
            if (_parentRect == null) return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_parentRect, eventData.position, eventData.pressEventCamera, out var localPoint))
            {
                _parentRect = null;
                return;
            }
            _pointerOffset = TargetWindow.anchoredPosition - localPoint;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (TargetWindow == null || _parentRect == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_parentRect, eventData.position, eventData.pressEventCamera, out var localPoint))
                return;

            Vector2 pos = localPoint + _pointerOffset;
            Rect bounds = _parentRect.rect;
            float sizeX = TargetWindow.rect.width > 1f ? TargetWindow.rect.width : TargetWindow.sizeDelta.x;
            float sizeY = TargetWindow.rect.height > 1f ? TargetWindow.rect.height : TargetWindow.sizeDelta.y;
            Vector2 size = new Vector2(sizeX, sizeY);
            Vector2 pivot = TargetWindow.pivot;

            float halfW = bounds.width * 0.5f;
            float halfH = bounds.height * 0.5f;
            float minVisibleX = Mathf.Min(120f, size.x);
            float minVisibleTop = Mathf.Min(44f, size.y);

            pos.x = Mathf.Clamp(pos.x, -halfW + minVisibleX - size.x * (1f - pivot.x), halfW - minVisibleX + size.x * pivot.x);
            pos.y = Mathf.Clamp(pos.y, -halfH + minVisibleTop - size.y * (1f - pivot.y), halfH - size.y * (1f - pivot.y));

            TargetWindow.anchoredPosition = pos;
        }
    }

    public sealed class WindowResizeHandle : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IDragHandler
    {
        public RectTransform TargetWindow;
        public Vector2 MinSize = new Vector2(380f, 540f);
        public Vector2 MaxSize = new Vector2(720f, 1040f);

        private RectTransform _parentRect;
        private Vector2 _startPointerLocal;
        private Vector2 _startSize;
        private Vector2 _startPos;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (TargetWindow != null)
                TargetWindow.SetAsLastSibling();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (TargetWindow == null) return;
            _parentRect = TargetWindow.parent as RectTransform;
            if (_parentRect == null) return;

            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_parentRect, eventData.position, eventData.pressEventCamera, out _startPointerLocal))
            {
                _parentRect = null;
                return;
            }
            _startSize = TargetWindow.sizeDelta;
            _startPos = TargetWindow.anchoredPosition;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (TargetWindow == null || _parentRect == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_parentRect, eventData.position, eventData.pressEventCamera, out var currentLocal))
                return;

            Vector2 delta = currentLocal - _startPointerLocal;
            Rect bounds = _parentRect.rect;

            float maxW = Mathf.Min(MaxSize.x, Mathf.Max(MinSize.x, bounds.width * 0.96f));
            float maxH = Mathf.Min(MaxSize.y, Mathf.Max(MinSize.y, bounds.height * 0.94f));

            float newW = Mathf.Clamp(_startSize.x + delta.x, MinSize.x, maxW);
            float newH = Mathf.Clamp(_startSize.y - delta.y, MinSize.y, maxH);

            float dw = newW - _startSize.x;
            float dh = newH - _startSize.y;

            TargetWindow.sizeDelta = new Vector2(newW, newH);
            TargetWindow.anchoredPosition = new Vector2(_startPos.x + dw * 0.5f, _startPos.y - dh * 0.5f);
        }
    }
}
