using UnityEngine;

namespace BlockPet.Decoration
{
    /// <summary>
    /// 營地背景圖（2026-11-15）：跟著 DecorationManager.SceneId 換成那張格子表的 background；
    /// 格子表沒有背景圖（森林）就用場景裡原本的圖。換圖後 FitWidth 重新撐滿螢幕。
    /// 掛在 MainRoomBackground_world（SpriteRenderer）上。
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class CampBackground : MonoBehaviour
    {
        /// <summary>
        /// 現在營地背景的圖（給拍立得寵物頁、商店試擺、圖鑑的小營地圖用；旅行地圖不跟著換，2026-11-15 使用者決定）。
        /// 格子表沒有背景圖時回 fallback（各畫面原本的森林圖）。
        /// </summary>
        public static Texture CurrentTexture(Texture fallback)
        {
            var dm = DecorationManager.Instance;
            var bg = dm != null && dm.Grid != null ? dm.Grid.background : null;
            return bg != null ? bg.texture : fallback;
        }

        SpriteRenderer _sr;
        Sprite _original;
        string _applied;

        void Awake()
        {
            _sr = GetComponent<SpriteRenderer>();
            _original = _sr.sprite;
        }

        /// <summary>新空間的蛋還沒開時，營地沒有背景，用素色底 #FFF8EC（2026-11-15 使用者決定）。</summary>
        static readonly Color EggBackground = new Color32(0xFF, 0xF8, 0xEC, 0xFF);
        static Sprite _plain;

        static Sprite Plain()
        {
            if (_plain != null) return _plain;
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px);
            tex.Apply();
            _plain = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            _plain.name = "CampEggPlain";
            return _plain;
        }

        void Update()
        {
            var dm = DecorationManager.Instance;
            var fb = FirebaseManager.Instance;
            bool egg = fb != null && fb.IsEgg;
            string scene = egg ? "(egg)" : dm != null ? dm.SceneId : CampSceneRules.Default;
            if (scene == _applied) return;
            _applied = scene;
            var grid = dm != null ? dm.Grid : null;
            var sprite = egg ? Plain() : grid != null && grid.background != null ? grid.background : _original;
            _sr.color = egg ? EggBackground : Color.white;
            if (_sr.sprite == sprite) return;
            _sr.sprite = sprite;
            var fit = GetComponent<FitWidth>();
            if (fit != null) fit.Fit();
        }
    }

    /// <summary>掛在小營地圖（RawImage）上：營地背景換了就跟著換圖，uv 由畫面自己算（等比裁切）。</summary>
    [RequireComponent(typeof(UnityEngine.UI.RawImage))]
    public class CampTextureFollower : MonoBehaviour
    {
        public Texture fallback;
        public System.Func<Texture, Rect> uv;
        UnityEngine.UI.RawImage _raw;

        void LateUpdate()
        {
            if (_raw == null) _raw = GetComponent<UnityEngine.UI.RawImage>();
            var tex = CampBackground.CurrentTexture(fallback);
            if (tex == null || _raw.texture == tex) return;
            _raw.texture = tex;
            _raw.color = Color.white;
            if (uv != null) _raw.uvRect = uv(tex);
        }
    }
}
