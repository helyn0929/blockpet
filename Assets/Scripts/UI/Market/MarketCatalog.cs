using System.Collections.Generic;
using UnityEngine;

namespace BlockPet.UI.Market
{
    /// <summary>商店分頁（2026-11-06：「裝飾」「道具」分頁刪除；11-07 新增「穿搭」）。順序就是畫面上的順序。</summary>
    public enum MarketTab { Furniture, Environment, Outfit, Egg }

    /// <summary>商店一件商品（設計稿「商店 A」MarketA.dc.html 的 DATA）。價格全部是空間金幣。</summary>
    public class MarketEntry
    {
        public string id;          // 也是 Rooms/{roomId}/shop/{id} 的 key；家具同時是 DecorationItem.itemId
        public MarketTab tab;
        public string name;
        public string desc;
        public int price;
        public string sprite;      // Assets/Art/UI/Market/Sprites 的檔名
        public Color tone;         // 卡片圖底色
        public bool petLikes;      // 寵物喜歡（左上愛心、試擺時「好喜歡！」）
        public string requires;    // 要先買過哪個商品才解鎖（例如投影幕要先有湖畔環境）
        public string lockText;
        public string outfitSlot;  // 穿搭：部位（head／face／neck／side）；其他分頁是 null
        public string petKind;     // 給哪種寵物：null／dog＝狗、fish＝魚（2026-11-15 背景與家具照寵物分）；穿搭不分
    }

    /// <summary>
    /// 商店商品清單。設計稿原本環境（原「擴建」）與寵物蛋用鑽石，2026-10-23 定案「都改用錢」：
    /// 鑽石價格先以 1 鑽 = 20 金幣換算（投影幕 30 鑽 → 600、湖畔 60 → 1200、樹屋 90 → 1800、抽蛋 30 → 600），之後調價改這裡。
    /// </summary>
    public static class MarketCatalog
    {
        public const string Lake = "exp_lake";

        public static readonly List<MarketEntry> All = new List<MarketEntry>
        {
            // 家具
            F("furn_lights", "拍立得燈串", "多掛 6 張大家餵過的照片", 450, 0xFFF0D0, true),
            F("furn_fire", "營火", "晚上會亮，寵物喜歡圍著轉", 200, 0xFDE6DE, true),
            F("furn_tent", "照片帳篷", "帳篷外面貼一張照片", 300, 0xFDE6DE, sprite: "furniture_tent_00"), // 2026-12-06 換新美術 Assets/Art/Furniture/furniture_tent_00.png
            F("furn_hammock", "吊床", "寵物休息的地方", 380, 0xE3EAF9),
            F("furn_mat", "野餐墊", "美食照片會擺在墊子上", 150, 0xFCE7A6, true),
            F("furn_easel", "大照片畫架", "營地中央放一張大照片", 500, 0xF1E8D6),
            F("furn_lantern", "燈籠", "照亮營地的小角落", 120, 0xFFF0D0),
            F("furn_mailbox", "明信片信箱", "朋友寄來的明信片放這裡", 260, 0xE3EAF9),
            F("furn_bone", "骨頭", "狗狗最愛的玩具", 100, 0xF1E8D6, sprite: "furniture_bone_00"), // 2026-11-15 使用者新增：底座 1×1；2026-12-06 換成新美術 Assets/Art/Furniture/furniture_bone_00.png
            F("furn_bear", "熊熊", "毛茸茸的大熊熊", 250, 0xF1E8D6, sprite: "furniture_bear_00"), // 2026-12-06 使用者新增：底座 2×2、250 金幣、只有狗的房間（魚缸不能放）；美術 Assets/Art/Furniture/furniture_bear_00.png
            new MarketEntry { id = "furn_screen", tab = MarketTab.Furniture, name = "露天投影幕", desc = "晚上輪播營地照片", price = 600,
                              sprite = "furn_screen", tone = Hex(0xDCE4F0), requires = Lake, lockText = "先解鎖湖畔環境" },

            // 海底家具（2026-11-15 使用者決定：只有魚的房間看得到；名字、格子、價格照 docs/superpowers/specs/2026-11-15-new-room-egg-hatch-design.md）
            // 美術 Assets/Art/Furniture/furniture_*_00.png；管珊瑚、海草石頭底座 2×1（Assets/Data/Market/*.asset），其他 1×1
            Sea("furn_anemone", "海葵", "軟軟的，小魚最愛躲", 100),
            Sea("furn_clam_pearl", "珍珠貝", "裡面藏著一顆珍珠", 50),
            Sea("furn_coral_brain_pink", "腦珊瑚", "粉粉的，花紋像迷宮", 100),
            Sea("furn_coral_branch_orange", "橘色樹枝珊瑚", "像一棵小樹", 100),
            Sea("furn_coral_branch_red", "紅色樹枝珊瑚", "像一棵小樹", 100),
            Sea("furn_coral_fan_purple", "紫色扇珊瑚", "一把大扇子", 100),
            Sea("furn_coral_tube_orange", "管珊瑚", "一根一根的小煙囪", 150),
            Sea("furn_kelp_bush", "海草叢", "跟著水流搖來搖去", 100),
            Sea("furn_rock_seaweed", "海草石頭", "長了海草的石頭", 150),
            Sea("furn_sea_urchin", "海膽", "刺刺的，別碰", 50),
            Sea("furn_shell_scallop", "扇貝", "粉紅色的貝殼", 50),
            Sea("furn_shell_spiral", "螺貝", "捲捲的大海螺", 50),
            Sea("furn_starfish_blue", "藍色海星", "趴在沙地上", 50),
            Sea("furn_starfish_pink", "粉紅海星", "趴在沙地上", 50),
            Sea("furn_starfish_yellow", "黃色海星", "趴在沙地上", 50),

            // 環境（2026-10-23「擴建」改名「環境」；id 沿用 exp_*，已買的不受影響）
            new MarketEntry { id = Lake, tab = MarketTab.Environment, name = "湖畔", desc = "營地往右多一塊，空位 +4", price = 1200, sprite = "exp_lake", tone = Hex(0xDDEFF6), petLikes = true },
            new MarketEntry { id = "exp_tree", tab = MarketTab.Environment, name = "樹屋", desc = "多一層，寵物可以爬上去", price = 1800, sprite = "exp_tree", tone = Hex(0xE3EED9) },
            new MarketEntry { id = "exp_flower", tab = MarketTab.Environment, name = "花田", desc = "營地往左多一塊，空位 +3", price = 1200, sprite = "exp_flower", tone = Hex(0xE3EED9) },
            // 2026-11-15 使用者新增：大草地背景（Assets/Art/Background/bg_forest.jpg）。買了之後在佈置的「環境」分類換
            // （格子表 Resources/Camp/CampGrid_meadow，草地上全部格子都能擺家具）。
            // 2026-12-07 使用者決定：買地和買背景分開賣；多一塊地 500 金幣、最多 5 塊（含第 1 塊），新的地背景是大草地
            new MarketEntry { id = FirebaseManager.LandItemId, tab = MarketTab.Environment, name = "多一塊地", desc = "營地多一塊地，可以多叫一隻寵物出來玩，最多 5 塊", price = 500, sprite = "env_meadow", tone = Hex(0xF6EBD2), petKind = BlockPet.Feed.PetBreeds.Any },
            new MarketEntry { id = "env_meadow", tab = MarketTab.Environment, name = "大草地", desc = "一整片空曠的草地。買了在佈置的「環境」換", price = 100, sprite = "env_meadow", tone = Hex(0xE3EED9) },

            // 寵物蛋（2026-12-04 定案，設計文件 5.24 ①-2）：一種蛋固定孵出一個品種，但不說是什麼，孵化時才揭曉（不是機率商品）；買了放進蛋籃，送寵物出發時挑；
            // id 沿用舊的（已經買過的蛋不會不見），品種對照在 EggRules
            // 2026-12-06 使用者決定：狗的蛋都叫小狗蛋（城市蛋也孵牧羊犬，商店只留一顆；已經買的城市蛋照樣能孵）
            new MarketEntry { id = "egg_forest", tab = MarketTab.Egg, name = "小狗蛋", desc = "毛茸茸的蛋，孵出來才知道是誰。買了先放進營地蛋籃", price = 600, sprite = "egg_forest", tone = Hex(0xE3EED9) },
            new MarketEntry { id = "egg_star", tab = MarketTab.Egg, name = "星空蛋", desc = "流星落下來的蛋，孵出來才知道是誰。買了先放進營地蛋籃", price = 600, sprite = "egg_star", tone = Hex(0xEFE3F6) },
        };

        /// <summary>10 顆蛋一起買的價格（9 折，同設計稿 270 / 300）。</summary>
        public const int EggTenPrice = 5400;

        /// <summary>營地家具空位：基本 8 格，湖畔環境 +4、花田環境 +3。</summary>
        public static int Slots(IReadOnlyDictionary<string, int> owned)
        {
            int n = 8;
            if (owned != null && owned.ContainsKey(Lake)) n += 4;
            if (owned != null && owned.ContainsKey("exp_flower")) n += 3;
            return n;
        }

        public static MarketEntry Get(string id) => All.Find(e => e.id == id) ?? Outfits.Find(e => e.id == id);

        /// <summary>這個家具（DecorationItem.itemId）要先在商店買過才能擺。</summary>
        public static bool IsShopFurniture(string itemId) =>
            All.Exists(e => e.tab == MarketTab.Furniture && e.id == itemId);

        public static List<MarketEntry> InTab(MarketTab tab) => tab == MarketTab.Outfit ? Outfits : All.FindAll(e => e.tab == tab);

        /// <summary>這個分頁裡給這種寵物的商品（家具、環境照寵物分；穿搭、寵物蛋不分）。</summary>
        public static List<MarketEntry> InTab(MarketTab tab, string petKind) =>
            tab == MarketTab.Furniture || tab == MarketTab.Environment
                ? InTab(tab).FindAll(e => BlockPet.Feed.PetBreeds.KindMatches(e.petKind, petKind))
                : InTab(tab);

        static List<MarketEntry> _outfits;

        /// <summary>
        /// 穿搭（5.11 ⑧）：品項和價格在設定檔 Resources/Shop/outfits.json（OutfitArt.Items），不寫在程式裡。
        /// 還沒開賣（例如聖誕帽 12 月限定）由 OutfitRules 判斷。
        /// </summary>
        public static List<MarketEntry> Outfits
        {
            get
            {
                if (_outfits != null) return _outfits;
                _outfits = new List<MarketEntry>();
                foreach (var o in OutfitArt.Items)
                    _outfits.Add(new MarketEntry
                    {
                        id = o.id, tab = MarketTab.Outfit, name = o.name, desc = o.desc ?? "", price = o.price,
                        tone = OutfitArt.Parse(o.tone, Hex(0xF4ECDD)), lockText = o.lockText, outfitSlot = o.slot,
                    });
                return _outfits;
            }
        }

        /// <summary>海底家具：給魚的房間（卡片底色淡水藍）。</summary>
        static MarketEntry Sea(string id, string name, string desc, int price)
        {
            var e = F(id, name, desc, price, 0xD8ECF4);
            e.petKind = "fish";
            return e;
        }

        static MarketEntry F(string id, string name, string desc, int price, int tone, bool like = false, string sprite = null) =>
            new MarketEntry { id = id, tab = MarketTab.Furniture, name = name, desc = desc, price = price, sprite = sprite ?? id, tone = Hex(tone), petLikes = like };

        static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
