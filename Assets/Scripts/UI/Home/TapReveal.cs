using System;
using BlockPet.Feed;
using BlockPet.Hand;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BlockPet.UI.Home
{
    /// <summary>
    /// 敲開揭曉（2026-12-06，docs/superpowers/specs/2026-12-06-tap-to-reveal-design.md）：進化的光繭、開蛋的蛋共用。
    /// 整個畫面點哪裡都算一下（小孩點不準也敲得開）；每一下殼晃一下、手機輕震、多一道裂痕；
    /// 第 15 下起殼自己發抖；第 20 下殼消失、呼叫 onOpened（碎片、白光、揭曉交給呼叫的畫面）。
    /// 節奏數字在 <see cref="TapRevealRules"/>。光繭、裂痕先用程式畫的（待美術）。
    /// </summary>
    public class TapReveal : MonoBehaviour
    {
        static readonly Color HintColor = new Color(1f, 1f, 1f, 0.85f);

        RectTransform _shellRt;
        Image _shell;
        Image[] _cracks;
        Image[] _dots;
        TMP_Text _hint;
        GameObject _catcher;
        Func<Color> _light;
        Action _onOpened;
        int _taps;
        float _kick, _kickDir = 1f;
        bool _active;

        /// <summary>殼的圖（進化放寵物剪影；開蛋放蛋圖）。</summary>
        public Image Shell => _shell;

        /// <summary>殼的位置（呼叫端要在殼上加光暈時用）。</summary>
        public RectTransform ShellRect => _shellRt;

        /// <summary>敲了幾下。</summary>
        public int TapCount => _taps;

        /// <summary>提示字跟著敲的次數變（新手導覽「點蛋 20 下…還剩 N 下」）；null＝固定的提示。</summary>
        public Func<int, string> HintFor;
        string _fixedHint;

        /// <summary>
        /// 建立。screen＝全螢幕那一層（收點擊）；design＝設計座標那一層（390 寬、上方中間為原點，y 往下是負的）；
        /// center／size＝殼的中心與大小；hint 在殼下方，再下面是 20 個進度小點。
        /// </summary>
        public static TapReveal Create(RectTransform screen, RectTransform design, Vector2 center, Vector2 size, string hint, TMP_FontAsset font)
        {
            var root = NewRect(design, "TapReveal");
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            var r = root.gameObject.AddComponent<TapReveal>();
            r.Build(screen, root, center, size, hint, font);
            r.Hide();
            return r;
        }

        void Build(RectTransform screen, RectTransform root, Vector2 center, Vector2 size, string hint, TMP_FontAsset font)
        {
            // 收點擊：全螢幕透明，蓋在設計層上面（殼還沒破之前「好」不會出現，所以擋住也沒關係）
            var catcher = NewRect(screen, "TapCatcher");
            catcher.anchorMin = Vector2.zero;
            catcher.anchorMax = Vector2.one;
            catcher.offsetMin = catcher.offsetMax = Vector2.zero;
            var img = catcher.gameObject.AddComponent<Image>();
            img.color = new Color(0f, 0f, 0f, 0f);
            img.raycastTarget = true;
            catcher.gameObject.AddComponent<Catcher>().onDown = OnTap;
            _catcher = catcher.gameObject;

            _shellRt = Centered(root, "Shell", center, size);
            _shell = _shellRt.gameObject.AddComponent<Image>();
            _shell.preserveAspect = true;
            _shell.raycastTarget = false;

            // 裂痕：19 條細線，固定種子散在殼裡面（每次都一樣的裂法）
            var rng = new System.Random(20261206);
            _cracks = new Image[TapRevealRules.Taps - 1];
            for (int i = 0; i < _cracks.Length; i++)
            {
                float a = (float)(rng.NextDouble() * Math.PI * 2.0);
                float d = (float)rng.NextDouble() * 0.33f;
                var pos = new Vector2(Mathf.Cos(a) * size.x * d, Mathf.Sin(a) * size.y * d);
                float len = 18f + (float)rng.NextDouble() * 28f;
                var c = Centered(_shellRt, "Crack" + i, Vector2.zero, new Vector2(3f, len));
                c.anchorMin = c.anchorMax = new Vector2(0.5f, 0.5f);
                c.anchoredPosition = pos;
                c.localRotation = Quaternion.Euler(0f, 0f, (float)(rng.NextDouble() * 180.0));
                _cracks[i] = c.gameObject.AddComponent<Image>();
                _cracks[i].raycastTarget = false;
            }

            var hintRt = Centered(root, "Hint", center + new Vector2(0f, -(size.y / 2f + 28f)), new Vector2(300f, 24f));
            _hint = hintRt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) _hint.font = font;
            _hint.text = hint;
            _fixedHint = hint;
            _hint.fontSize = 15f;
            _hint.color = HintColor;
            _hint.alignment = TextAlignmentOptions.Center;
            _hint.enableWordWrapping = false;
            _hint.raycastTarget = false;

            // 進度：20 個小點（直徑 6、間距 4）
            const float dot = 6f, gap = 4f;
            float total = TapRevealRules.Taps * dot + (TapRevealRules.Taps - 1) * gap;
            _dots = new Image[TapRevealRules.Taps];
            for (int i = 0; i < _dots.Length; i++)
            {
                float x = -total / 2f + dot / 2f + i * (dot + gap);
                var d = Centered(root, "Dot" + i, center + new Vector2(x, -(size.y / 2f + 52f)), new Vector2(dot, dot));
                _dots[i] = UIShapes.AddRounded(d.gameObject, Color.white, dot / 2f);
                _dots[i].raycastTarget = false;
            }
        }

        /// <summary>開始敲：歸零、顯示。crackLight＝裂痕光的顏色（每格取一次；null＝白色）；第 20 下呼叫 onOpened 一次。</summary>
        public void Begin(Func<Color> crackLight, Action onOpened)
        {
            _light = crackLight;
            _onOpened = onOpened;
            _taps = 0;
            _kick = 0f;
            _active = true;
            SetVisible(true);
            Refresh();
        }

        /// <summary>收起來（不呼叫 onOpened）。</summary>
        public void Hide()
        {
            _active = false;
            _onOpened = null;
            SetVisible(false);
        }

        void SetVisible(bool on)
        {
            if (_catcher != null) _catcher.SetActive(on);
            _shellRt.gameObject.SetActive(on);
            _hint.gameObject.SetActive(on);
            foreach (var d in _dots) d.gameObject.SetActive(on);
        }

        void OnTap()
        {
            if (!_active || TapRevealRules.IsOpen(_taps)) return;
            _taps = TapRevealRules.Tap(_taps);
            _kick = 1f;
            _kickDir = -_kickDir;
            if (_taps >= TapRevealRules.TrembleFrom) Haptics.Medium();
            else Haptics.Light();
            if (!TapRevealRules.IsOpen(_taps)) { Refresh(); return; }
            var done = _onOpened;
            _active = false;
            _onOpened = null;
            SetVisible(false);
            done?.Invoke();
        }

        void Update()
        {
            if (!_active) return;
            _kick = Mathf.MoveTowards(_kick, 0f, Time.unscaledDeltaTime / 0.25f);
            Refresh();
        }

        void Refresh()
        {
            float t = Time.unscaledTime;
            float inten = TapRevealRules.Intensity(_taps);
            float amp = Mathf.Lerp(4f, 14f, inten);
            float rot = Mathf.Sin((1f - _kick) * Mathf.PI * 3f) * amp * _kick * _kickDir;
            float scale = 1f + 0.06f * inten * _kick;
            if (TapRevealRules.Trembling(_taps))
            {
                rot += Mathf.Sin(t * Mathf.PI * 2f * 18f) * 2f;
                scale += 0.03f * (0.5f + 0.5f * Mathf.Sin(t * 12f));
            }
            _shellRt.localRotation = Quaternion.Euler(0f, 0f, rot);
            _shellRt.localScale = Vector3.one * scale;

            var c = _light != null ? _light() : Color.white;
            c.a = 0.5f + 0.5f * inten;
            int n = TapRevealRules.CrackCount(_taps);
            for (int i = 0; i < _cracks.Length; i++)
            {
                _cracks[i].enabled = i < n;
                _cracks[i].color = c;
            }
            for (int i = 0; i < _dots.Length; i++)
                _dots[i].color = new Color(1f, 1f, 1f, i < _taps ? 1f : 0.3f);
            _hint.text = HintFor != null ? HintFor(_taps) : _fixedHint;
        }

        void OnDestroy()
        {
            if (_catcher != null) Destroy(_catcher);
        }

        static RectTransform NewRect(Transform parent, string name)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>設計座標：上方中間為原點、中心點擺放。</summary>
        static RectTransform Centered(Transform parent, string name, Vector2 center, Vector2 size)
        {
            var rt = NewRect(parent, name);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = center;
            return rt;
        }

        /// <summary>按下就算一下（不用等放開，連點比較順）。</summary>
        class Catcher : MonoBehaviour, IPointerDownHandler
        {
            public Action onDown;
            public void OnPointerDown(PointerEventData e) => onDown?.Invoke();
        }
    }
}
