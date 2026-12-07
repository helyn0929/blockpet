using UnityEngine;

namespace BlockPet.Decoration
{
    /// <summary>
    /// 家具擺在格子上的樣子（設計文件 5.28 ③；規則在 GridMath）：
    /// - 圖片底部對齊底座最下角往上 6，寬約 (寬 + 深) × 30 × 0.86，水平置中在底座中心。
    /// - 前後：AIController.SortOrderForY（用底座最下角的高度），i + j + 寬 + 深 越大越前面；寵物永遠在家具上面（2026-12-06）。
    /// - 腳下的影子：2026-12-06 拿掉（使用者決定），要加回來看 git 紀錄。
    /// 沒有格子座標的（舊的自由擺放）先藏起來，佈置時列在「還沒擺出來的家具」；沒有格子表時照舊的 x、y 擺。
    /// </summary>
    public static class DecorationLayout
    {
        public static void Apply(DecorationObject obj, DecorationItem item, CampGrid grid)
        {
            if (obj == null || item == null) return;
            if (grid == null || grid.tileWorldWidth <= 0f)
            {
                obj.gameObject.SetActive(true);
                obj.transform.localScale = Vector3.one * item.worldScale;
                return;
            }
            bool show = obj.HasGrid && !item.hangPoint;
            obj.gameObject.SetActive(show);
            if (show) ApplyAt(obj, item, grid, obj.Anchor);
        }

        /// <summary>把家具畫在某個 anchor（拖曳時跟著手指一格一格吸附；不改資料）。</summary>
        public static void ApplyAt(DecorationObject obj, DecorationItem item, CampGrid grid, Cell anchor)
        {
            var sr = obj.Renderer;
            obj.transform.rotation = Quaternion.identity;
            float scale = PlaceSprite(obj.transform, sr != null ? sr.sprite : null, item, grid, anchor, item.worldScale);
            var foot = FootWorld(item, anchor, grid);
            if (sr != null) sr.sortingOrder = AIController.SortOrderForY(foot.y);
            // 家具腳下的影子 2026-12-06 使用者決定先拿掉；舊的（這次執行前就建好的）一起清掉
            var oldShadow = obj.transform.Find("Shadow");
            if (oldShadow != null) Object.Destroy(oldShadow.gameObject);
        }

        /// <summary>把一張家具圖放到 anchor 上（底部對齊、寬度照底座），回傳縮放；拖曳預覽也用這個。</summary>
        public static float PlaceSprite(Transform t, Sprite sprite, DecorationItem item, CampGrid grid, Cell anchor, float fallbackScale = 1f)
        {
            int w = Mathf.Max(1, item.footprintW), d = Mathf.Max(1, item.footprintD);
            var place = GridMath.ImagePlacement(anchor, w, d, Vector2.zero, item.imageScale);
            var bottom = grid.ToWorld(new Vector2(place.centerX, place.bottom));
            float targetW = place.width * grid.WorldPerPx;
            float scale = sprite != null && sprite.bounds.size.x > 0f ? targetW / sprite.bounds.size.x : fallbackScale;
            t.localScale = Vector3.one * scale;
            var local = sprite != null ? new Vector3(sprite.bounds.center.x, sprite.bounds.min.y, 0f) : Vector3.zero;
            t.position = bottom - local * scale;
            return scale;
        }

        /// <summary>底座中心的世界座標（拖曳時手指抓的點）。</summary>
        public static Vector3 CenterWorld(DecorationItem item, Cell anchor, CampGrid grid) =>
            grid.ToWorld(GridMath.AnchorPoint(anchor, Mathf.Max(1, item.footprintW), Mathf.Max(1, item.footprintD), Vector2.zero));

        /// <summary>底座最下角的世界座標（寵物的腳用同一個高度比前後）。</summary>
        public static Vector3 FootWorld(DecorationItem item, Cell anchor, CampGrid grid)
        {
            int w = item != null ? Mathf.Max(1, item.footprintW) : 1, d = item != null ? Mathf.Max(1, item.footprintD) : 1;
            var place = GridMath.ImagePlacement(anchor, w, d, Vector2.zero);
            return grid.ToWorld(new Vector2(place.centerX, place.bottom + GridMath.ImageLift));
        }
    }
}
