using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BlockPet.UI.Onboarding
{
    /// <summary>新手導覽畫面的小動畫：上下浮（寵物）、左右搖（蛋）、擴散圈、手指點、彈出。</summary>
    public class OnbAnim : MonoBehaviour
    {
        enum Kind { Bob, Wobble, Pulse, Tap, Pop }

        Kind _kind;
        float _amount, _period, _t;
        Vector2 _base;
        bool _hasBase;
        CanvasGroup _group;

        public OnbAnim Bob(float px, float period) => Set(Kind.Bob, px, period);
        public OnbAnim Wobble(float degrees, float period) => Set(Kind.Wobble, degrees, period);
        public OnbAnim Pulse(float maxScale, float period) => Set(Kind.Pulse, maxScale, period);
        public OnbAnim Tap(float px, float period) => Set(Kind.Tap, px, period);
        public OnbAnim Pop(float seconds) => Set(Kind.Pop, 0f, seconds);

        OnbAnim Set(Kind k, float amount, float period)
        {
            _kind = k;
            _amount = amount;
            _period = Mathf.Max(0.05f, period);
            _t = 0f;
            if (k == Kind.Pulse && _group == null) _group = gameObject.AddComponent<CanvasGroup>();
            return this;
        }

        void OnDisable() => _hasBase = false;

        void Update()
        {
            var rt = (RectTransform)transform;
            _t += Time.unscaledDeltaTime;
            float u = _t / _period;
            switch (_kind)
            {
                case Kind.Bob:
                    if (!_hasBase) { _base = rt.anchoredPosition; _hasBase = true; }
                    rt.anchoredPosition = _base + new Vector2(0f, Mathf.Sin(u * Mathf.PI * 2f) * _amount * 0.5f);
                    break;
                case Kind.Wobble:
                    rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(u * Mathf.PI * 2f) * _amount);
                    break;
                case Kind.Pulse:
                    float f = u - Mathf.Floor(u);
                    rt.localScale = Vector3.one * Mathf.Lerp(1f, _amount, f);
                    if (_group != null) _group.alpha = 1f - f;
                    break;
                case Kind.Tap:
                    // 手指「按下去」：位置由外面每幀設定，這裡只用縮小表示按
                    float p = u - Mathf.Floor(u);
                    float press = p < 0.3f ? p / 0.3f : p < 0.5f ? 1f - (p - 0.3f) / 0.2f : 0f;
                    rt.localScale = Vector3.one * (1f - 0.25f * press);
                    break;
                case Kind.Pop:
                    float k = Mathf.Clamp01(_t / _period);
                    const float c1 = 1.70158f, c3 = c1 + 1f;
                    float x = k - 1f;
                    rt.localScale = Vector3.one * (k >= 1f ? 1f : 1f + c3 * x * x * x + c1 * x * x);
                    if (k >= 1f) enabled = false;
                    break;
            }
        }
    }

    /// <summary>TMP 文字裡的 &lt;link=id&gt; 點了開網址（綁帳號頁的服務條款、隱私權政策）。</summary>
    public class OnbLinks : MonoBehaviour, IPointerClickHandler
    {
        public Action<string> Open;

        public void OnPointerClick(PointerEventData e)
        {
            var text = GetComponent<TMP_Text>();
            if (text == null) return;
            int i = TMP_TextUtilities.FindIntersectingLink(text, e.position, e.pressEventCamera);
            if (i < 0) return;
            Open?.Invoke(text.textInfo.linkInfo[i].GetLinkID());
        }
    }
}
