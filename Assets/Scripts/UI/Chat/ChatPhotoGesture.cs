using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BlockPet.UI.Chat
{
    /// <summary>
    /// 聊天室訊息的手勢（照片 2026-11-26 使用者決定；文字訊息 2026-12-11 也用，點一下和長壓都出選單）：
    /// 點一下＝打開拍立得分割畫面；長壓＝只出 emoji 列；左右滑出去＝回覆。
    /// 上下拖照樣交給聊天室的 ScrollRect 捲動。滑的時候整列（follow）跟著手指走，放開彈回原位。
    /// </summary>
    public class ChatPhotoGesture : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerClickHandler,
        IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        const float LongPressSeconds = 0.45f;
        const float SwipeDistance = 60f;   // 設計座標；滑超過這麼多放開就回覆
        const float MaxPull = 90f;         // 最多拉這麼遠
        const float SnapSpeed = 14f;

        public Action onTap, onLongPress, onSwipe;
        /// <summary>滑的時候跟著動的那一列（設計座標）。</summary>
        public RectTransform follow;

        ScrollRect _scroll;
        bool _down, _longFired, _dragging, _horizontal;
        float _downAt, _baseX, _pull;
        bool _hasBase;

        void Awake() => _scroll = GetComponentInParent<ScrollRect>();

        void Update()
        {
            if (_down && !_longFired && !_dragging && Time.unscaledTime - _downAt >= LongPressSeconds)
            {
                _longFired = true;
                onLongPress?.Invoke();
            }
            // 放開後彈回原位
            if (!(_dragging && _horizontal) && follow != null && _hasBase && Mathf.Abs(_pull) > 0.01f)
            {
                _pull = Mathf.Lerp(_pull, 0f, 1f - Mathf.Exp(-SnapSpeed * Time.unscaledDeltaTime));
                if (Mathf.Abs(_pull) < 0.5f) _pull = 0f;
                SetPull(_pull);
            }
        }

        public void OnPointerDown(PointerEventData e)
        {
            _down = true;
            _longFired = false;
            _dragging = false;
            _downAt = Time.unscaledTime;
        }

        public void OnPointerUp(PointerEventData e) => _down = false;

        public void OnPointerClick(PointerEventData e)
        {
            if (_longFired || _dragging || e.dragging) return;
            onTap?.Invoke();
        }

        public void OnInitializePotentialDrag(PointerEventData e) { if (_scroll != null) _scroll.OnInitializePotentialDrag(e); }

        public void OnBeginDrag(PointerEventData e)
        {
            _dragging = true;
            if (_longFired) { _horizontal = false; return; } // 長壓出了 emoji 就不再滑
            var d = e.position - e.pressPosition;
            _horizontal = Mathf.Abs(d.x) > Mathf.Abs(d.y);
            if (!_horizontal) { if (_scroll != null) _scroll.OnBeginDrag(e); return; }
            if (follow != null && !_hasBase) { _baseX = follow.anchoredPosition.x; _hasBase = true; }
        }

        public void OnDrag(PointerEventData e)
        {
            if (_longFired) return;
            if (!_horizontal) { if (_scroll != null) _scroll.OnDrag(e); return; }
            float dx = LocalDx(e);
            // 拉越遠越緊（阻尼），最多 MaxPull
            float sign = Mathf.Sign(dx);
            float a = Mathf.Abs(dx);
            _pull = sign * MaxPull * (1f - Mathf.Exp(-a / MaxPull));
            SetPull(_pull);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!_horizontal || _longFired)
            {
                if (!_longFired && _scroll != null) _scroll.OnEndDrag(e);
                _dragging = false;
                return;
            }
            _dragging = false;
            if (Mathf.Abs(LocalDx(e)) >= SwipeDistance) onSwipe?.Invoke(); // 手指實際滑的距離
        }

        public void OnScroll(PointerEventData e) { if (_scroll != null) _scroll.OnScroll(e); }

        float LocalDx(PointerEventData e)
        {
            var parent = follow != null ? follow.parent as RectTransform : transform as RectTransform;
            if (parent == null) return 0f;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.pressPosition, e.pressEventCamera, out var a);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, e.position, e.pressEventCamera, out var b);
            return b.x - a.x;
        }

        void SetPull(float x)
        {
            if (follow == null || !_hasBase) return;
            follow.anchoredPosition = new Vector2(_baseX + x, follow.anchoredPosition.y);
        }
    }
}
