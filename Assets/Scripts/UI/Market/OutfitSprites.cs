using System;
using System.Collections.Generic;
using UnityEngine;

namespace BlockPet.UI.Market
{
    /// <summary>
    /// 穿搭的正式圖（2026-12-10 起；聖誕帽 decor_hat_00）：品項 id → Sprite。放在 Resources/Shop/OutfitSprites，執行時自己讀。
    /// 這裡沒有圖的品項照舊用 OutfitArt 程式畫的佔位圖。戴的位置在 Resources/Shop/outfit_anchors.json。
    /// </summary>
    [CreateAssetMenu(menuName = "BlockPet/Outfit Sprites", fileName = "OutfitSprites")]
    public class OutfitSprites : ScriptableObject
    {
        public const string ResourcePath = "Shop/OutfitSprites";

        [Serializable]
        public class Entry
        {
            public string id;
            public Sprite sprite;
        }

        public List<Entry> entries = new List<Entry>();

        static OutfitSprites _loaded;
        static bool _tried;

        public static Sprite For(string id)
        {
            if (!_tried) { _tried = true; _loaded = Resources.Load<OutfitSprites>(ResourcePath); }
            if (_loaded == null || id == null) return null;
            foreach (var e in _loaded.entries) if (e != null && e.id == id) return e.sprite;
            return null;
        }
    }
}
