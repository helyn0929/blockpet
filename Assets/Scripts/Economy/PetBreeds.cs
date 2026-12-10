using System;

namespace BlockPet.Feed
{
    /// <summary>
    /// 品種表（新空間開蛋，2026-11-15 使用者決定；docs/superpowers/specs/2026-11-15-new-room-egg-hatch-design.md）。
    /// 品種存在 Rooms/{room}/petState/petIndex：0 牧羊犬、1 舊資料（以前的茶色牧羊犬，現在也當牧羊犬）、2 小丑魚、
    /// 3～9 舊資料（最早的版本集滿照片會隨機換成 0～9 號寵物，3 也是以前的三花牧羊犬；都當牧羊犬）、10 貓咪（2026-12-10）。只能往後加，順序不能換。
    /// 2026-12-06 使用者決定：牧羊犬的顏色改成進化的型——黑色＝一般型（還沒進化也是黑色）、茶色＝極致型、花色＝彩虹型；三花蛋拿掉。
    /// 圖在 Resources/Pets/PetBreedArt，順序看 <see cref="ArtIndex"/>。
    /// </summary>
    public static class PetBreeds
    {
        public const string Dog = "dog";
        public const string Fish = "fish";
        /// <summary>不分種類（蛋還沒開時的商店家具分頁，2026-11-26 使用者決定）。</summary>
        public const string Any = "any";

        /// <summary>
        /// 貓咪的品種編號（2026-12-10）。0～9 都可能是舊資料（最早的版本 Random.Range(0, 10) 隨機換寵物），
        /// 一開始用 4 讓舊房間的茶色牧羊犬變成貓，所以改用 10。
        /// </summary>
        public const int Cat = 10;

        // 種類＝住哪裡、用哪些背景和家具：貓跟狗一樣（2026-12-10 使用者決定）
        static readonly string[] Names = { "牧羊犬", "牧羊犬", "小丑魚", "牧羊犬", "牧羊犬", "牧羊犬", "牧羊犬", "牧羊犬", "牧羊犬", "牧羊犬", "貓咪" };
        static readonly string[] Kinds = { Dog, Dog, Fish, Dog, Dog, Dog, Dog, Dog, Dog, Dog, Dog };

        /// <summary>新空間開蛋抽得到的品種：牧羊犬、小丑魚、貓咪（2026-12-10 加貓）。</summary>
        static readonly int[] NewRoomPool = { 0, 2, Cat };

        /// <summary>PetBreedArt.sprites 的位置：黑色牧羊犬、茶色牧羊犬、一般小丑魚、花色牧羊犬、進化小丑魚、彩虹小丑魚、貓咪。</summary>
        public const int ArtBlack = 0, ArtTan = 1, ArtFish = 2, ArtCalico = 3, ArtFishExtreme = 4, ArtFishRainbow = 5, ArtCat = 6;

        public static int Count => Names.Length;

        /// <summary>超出範圍（舊資料）當一般牧羊犬。</summary>
        public static int Normalize(int i) => i >= 0 && i < Count ? i : 0;

        public static string Name(int i) => Names[Normalize(i)];

        public static string Kind(int i) => Kinds[Normalize(i)];

        /// <summary>
        /// 穿搭位置表（Resources/Shop/outfit_anchors.json）用的品種名：貓 cat、魚 fish、其他牧羊犬 dog（2026-12-10）。
        /// 貓的「種類」算狗（背景家具一樣），但長相不同，穿搭位置要分開。
        /// </summary>
        public static string AnchorKey(int i) => Normalize(i) == Cat ? "cat" : Kind(i) == Fish ? Fish : Dog;

        /// <summary>沒存過背景時用的背景：狗（和貓）住大草地、魚住水族館。2026-12-10 森林拿掉（舊森林圖是別人的圖），大草地改成免費預設。</summary>
        public static string DefaultScene(int i) => Kind(i) == Fish ? "aquarium" : "meadow";

        /// <summary>新空間開蛋抽品種：牧羊犬、小丑魚、貓咪各 1/3（2026-12-10 使用者決定）。</summary>
        public static int Roll(Random rng)
        {
            int n = NewRoomPool.Length;
            int i = (int)(rng.NextDouble() * n);
            return NewRoomPool[i < 0 ? 0 : i >= n ? n - 1 : i];
        }

        /// <summary>
        /// 寵物要用哪張圖（PetBreedArt.sprites 的位置）。evolvedType＝進化的型（DexRules；還沒進化傳 null）。
        /// 牧羊犬：還沒進化、一般型＝黑色，極致型＝茶色，彩虹型＝花色。
        /// 小丑魚：一般型＝fish00，極致型＝fish01，彩虹型＝fish02。
        /// 貓咪：三型先用同一張（2026-12-10 使用者決定，之後美術補圖再分）。
        /// </summary>
        public static int ArtIndex(int breed, string evolvedType)
        {
            if (Normalize(breed) == Cat) return ArtCat;
            if (Kind(breed) == Fish)
            {
                if (evolvedType == DexRules.Extreme) return ArtFishExtreme;
                if (evolvedType == DexRules.Rainbow) return ArtFishRainbow;
                return ArtFish;
            }
            if (evolvedType == DexRules.Extreme) return ArtTan;
            if (evolvedType == DexRules.Rainbow) return ArtCalico;
            return ArtBlack;
        }

        /// <summary>商店家具分頁要看的種類：蛋還沒開時狗和魚的家具都給看、都能買（2026-11-26 使用者決定）；開了就照寵物分。</summary>
        public static string ShopFurnitureKind(bool isEgg, string petKind) => isEgg ? Any : petKind;

        /// <summary>背景、家具照寵物分：沒標種類的算狗的；petKind 是 Any 就都算。</summary>
        public static bool KindMatches(string itemKind, string petKind)
        {
            if (petKind == Any || itemKind == Any) return true; // 狗魚都能用的商品（多一塊地）
            string a = string.IsNullOrEmpty(itemKind) ? Dog : itemKind;
            string b = string.IsNullOrEmpty(petKind) ? Dog : petKind;
            return a == b;
        }
    }
}
