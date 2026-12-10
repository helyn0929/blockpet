using System;
using System.Collections.Generic;
using UnityEngine;

namespace BlockPet.Decoration
{
    /// <summary>擴建（花田、湖畔…）：買了 unlockItemId 之後多開的一塊格子（設計文件 5.28 ②；介面先留好）。</summary>
    [Serializable]
    public class GridExtension
    {
        [Tooltip("商店的環境 id（例 exp_lake）；營地買過才開這塊")]
        public string unlockItemId;
        public List<Cell> cells = new List<Cell>();
        public List<Cell> blocked = new List<Cell>();
    }

    /// <summary>
    /// 一個營地場景的格子表（設計文件 5.28 ②）：哪些格子存在（鋪滿草地）、哪些不能放（小路、樹叢、高草叢、石頭）。
    /// 在 Unity 裡標：選到這個檔案時 Scene 畫面會畫出格子，用滑鼠點選（CampGridEditor）。
    /// 對齊營地底圖：worldOrigin＝格子 (0,0) 上頂點的世界座標、tileWorldWidth＝一格的世界寬度（設計 60）；
    /// 編輯器有「對齊營地底圖」按鈕，照設計稿 OX 205、OY 370 從底圖算出來，再手動微調。
    /// 執行時放在 Resources/Camp/CampGrid_{場景}.asset。
    /// </summary>
    [CreateAssetMenu(fileName = "CampGrid_forest", menuName = "BlockPet/Camp Grid")]
    public class CampGrid : ScriptableObject
    {
        public string sceneId = "forest";
        [Tooltip("佈置「環境」分類裡顯示的名字（例 森林、大草地）")]
        public string displayName = "森林";
        [Tooltip("營地背景圖；空的＝用場景裡原本的背景")]
        public Sprite background;
        [Tooltip("夜晚版背景圖（晚上自動換，2026-12-07）；空的＝晚上也用白天的圖")]
        public Sprite nightBackground;
        [Tooltip("夜晚月亮在底圖上的位置：(0,0) 左上、(1,1) 右下")]
        public Vector2 moonPosition = new Vector2(0.62f, 0.135f);
        [Tooltip("月亮直徑佔底圖寬度的比例；0＝這個場景沒有月亮（例如室內、看不到天空）")]
        public float moonSize;
        [Tooltip("商店的環境 id（例 env_meadow）；空白＝免費（大草地、水族館）")]
        public string unlockItemId;
        [Tooltip("給哪種寵物用：dog／fish（空白算 dog）。佈置「環境」分類只列出和目前寵物一樣的（2026-11-15）")]
        public string petKind = "dog";
        [Tooltip("格子 (0,0) 上頂點的世界座標（設計稿的 OX, OY）")]
        public Vector2 worldOrigin;
        [Tooltip("一格的世界寬度（設計 60 @1x）；高度是一半")]
        public float tileWorldWidth = 1f;
        [Tooltip("存在的格子（鋪滿整片草地）")]
        public List<Cell> cells = new List<Cell>();
        [Tooltip("不能放的格子（小路、樹叢、高草叢、石頭），佈置時顯示淡紅色")]
        public List<Cell> blocked = new List<Cell>();
        [Tooltip("擴建多開的格子（買了環境才開）")]
        public List<GridExtension> extensions = new List<GridExtension>();

        // ─── 格子釘在底圖上（2026-12-07 使用者決定）────────────────────────
        // worldOrigin／tileWorldWidth 是在「參考螢幕」（iPhone 9:19.5、相機 orthographicSize 5）上對好的。
        // 首頁底圖等比填滿螢幕（FitWidth），螢幕比例不同時底圖的大小、位置會變；格子跟著底圖一起縮放移動，
        // 所以不管哪支手機、還是好友在明信片「在那邊」畫面看，家具在底圖上的位置都一樣。
        // 參考螢幕上算出來的和原本完全一樣（不會動到現在的擺法）。

        /// <summary>對格子時的參考螢幕比例（寬／高）。</summary>
        public const float ReferenceAspect = 1179f / 2556f;
        /// <summary>首頁相機的 orthographicSize（Feed.unity）。</summary>
        public const float ReferenceOrtho = 5f;

        /// <summary>
        /// 底圖等比填滿螢幕（同 FitWidth，底圖在相機中間）時的世界範圍：左邊 x、上面 y、寬。
        /// sprite＝底圖原本的世界大小（Sprite.bounds.size）。
        /// </summary>
        public static void CoverBounds(Vector2 sprite, float ortho, float aspect, out float minX, out float maxY, out float width)
        {
            float sh = 2f * ortho, sw = sh * aspect;
            float s = Mathf.Max(sw / Mathf.Max(0.0001f, sprite.x), sh / Mathf.Max(0.0001f, sprite.y));
            width = sprite.x * s;
            minX = -width / 2f;
            maxY = sprite.y * s / 2f;
        }

        /// <summary>
        /// 設計座標 → 底圖上的位置（以底圖寬為 1：x 從左邊、y 從上面往下）。明信片「在那邊」畫面用（底圖是 UI 圖）。
        /// 底圖沒設回 false。
        /// </summary>
        public bool ToBackground(Vector2 design, out Vector2 bg, out float pxToBg)
        {
            bg = Vector2.zero; pxToBg = 0f;
            if (background == null || tileWorldWidth <= 0f) return false;
            CoverBounds(background.bounds.size, ReferenceOrtho, ReferenceAspect, out float minX, out float maxY, out float w);
            float per = tileWorldWidth / GridMath.TileW;
            float wx = worldOrigin.x + design.x * per, wy = worldOrigin.y - design.y * per;
            bg = new Vector2((wx - minX) / w, (maxY - wy) / w);
            pxToBg = per / w;
            return true;
        }

        // 這台手機上的格子（照現在的螢幕比例換算；Editor 沒在 Play、沒有相機、沒有底圖時就用存的值）
        float _cachedAspect = -1f, _cachedOrtho = -1f;
        Vector2 _origin;
        float _tile;

        void Effective(out Vector2 origin, out float tile)
        {
            var cam = Application.isPlaying ? Camera.main : null;
            if (cam == null || background == null || tileWorldWidth <= 0f) { origin = worldOrigin; tile = tileWorldWidth; return; }
            if (!Mathf.Approximately(cam.aspect, _cachedAspect) || !Mathf.Approximately(cam.orthographicSize, _cachedOrtho))
            {
                _cachedAspect = cam.aspect;
                _cachedOrtho = cam.orthographicSize;
                var size = (Vector2)background.bounds.size;
                CoverBounds(size, ReferenceOrtho, ReferenceAspect, out float rMinX, out float rMaxY, out float rW);
                CoverBounds(size, cam.orthographicSize, cam.aspect, out float aMinX, out float aMaxY, out float aW);
                float k = aW / rW;
                _origin = new Vector2(aMinX + (worldOrigin.x - rMinX) * k, aMaxY - (rMaxY - worldOrigin.y) * k);
                _tile = tileWorldWidth * k;
            }
            origin = _origin;
            tile = _tile;
        }

        /// <summary>這台手機上一格的世界寬度（跟著底圖縮放）。</summary>
        public float TileWorld { get { Effective(out _, out float t); return t; } }

        /// <summary>每個設計 px 是多少世界單位。</summary>
        public float WorldPerPx => TileWorld / GridMath.TileW;

        /// <summary>設計座標（以格子原點為 0、y 向下）→ 世界座標。</summary>
        public Vector3 ToWorld(Vector2 design)
        {
            Effective(out var o, out float t);
            float per = t / GridMath.TileW;
            return new Vector3(o.x + design.x * per, o.y - design.y * per, 0f);
        }

        public Vector2 ToDesign(Vector3 world)
        {
            Effective(out var o, out float t);
            float per = t / GridMath.TileW;
            return new Vector2((world.x - o.x) / per, (o.y - world.y) / per);
        }

        public Vector3 CellCenterWorld(Cell c) => ToWorld(GridMath.Center(c, Vector2.zero));

        public Cell CellAtWorld(Vector3 world) => GridMath.CellAt(ToDesign(world), Vector2.zero);

        /// <summary>現在開放的格子（基本＋已解鎖的擴建）。owned＝營地買過的商品 id。</summary>
        public HashSet<Cell> ActiveCells(ICollection<string> owned)
        {
            var set = new HashSet<Cell>(cells);
            foreach (var e in extensions)
                if (e != null && owned != null && owned.Contains(e.unlockItemId)) set.UnionWith(e.cells);
            return set;
        }

        public HashSet<Cell> ActiveBlocked(ICollection<string> owned)
        {
            var set = new HashSet<Cell>(blocked);
            foreach (var e in extensions)
                if (e != null && owned != null && owned.Contains(e.unlockItemId)) set.UnionWith(e.blocked);
            return set;
        }

        /// <summary>可以放的格子數（存在、不是不能放）：「已用 N / M 格」的 M。</summary>
        public int PlaceableCount(ICollection<string> owned)
        {
            var c = ActiveCells(owned);
            c.ExceptWith(ActiveBlocked(owned));
            return c.Count;
        }

        /// <summary>全部的背景（Resources/Camp 裡每一張格子表）。</summary>
        public static CampGrid[] LoadAll() => Resources.LoadAll<CampGrid>("Camp");

        public static CampGrid Load(string sceneId) => Resources.Load<CampGrid>("Camp/CampGrid_" + (string.IsNullOrEmpty(sceneId) ? CampSceneRules.Default : sceneId));
    }
}
