using System;

namespace BlockPet.Feed
{
    /// <summary>
    /// 品種表（新空間開蛋，2026-11-15 使用者決定；docs/superpowers/specs/2026-11-15-new-room-egg-hatch-design.md）。
    /// 品種存在 Rooms/{room}/petState/petIndex：0 一般牧羊犬、1 茶色牧羊犬、2 小丑魚。只能往後加，順序不能換。
    /// 圖在 Resources/Pets/PetBreedArt（同一個順序）。
    /// </summary>
    public static class PetBreeds
    {
        public const string Dog = "dog";
        public const string Fish = "fish";
        /// <summary>不分種類（蛋還沒開時的商店家具分頁，2026-11-26 使用者決定）。</summary>
        public const string Any = "any";

        static readonly string[] Names = { "一般牧羊犬", "茶色牧羊犬", "小丑魚" };
        static readonly string[] Kinds = { Dog, Dog, Fish };

        public static int Count => Names.Length;

        /// <summary>超出範圍（舊資料）當一般牧羊犬。</summary>
        public static int Normalize(int i) => i >= 0 && i < Count ? i : 0;

        public static string Name(int i) => Names[Normalize(i)];

        public static string Kind(int i) => Kinds[Normalize(i)];

        /// <summary>沒存過背景時用的背景：狗住森林、魚住水族館。</summary>
        public static string DefaultScene(int i) => Kind(i) == Fish ? "aquarium" : "forest";

        /// <summary>開蛋抽品種，每種機率一樣（使用者 2026-11-15 決定各 1/3）。</summary>
        public static int Roll(Random rng)
        {
            int i = (int)(rng.NextDouble() * Count);
            return i < 0 ? 0 : i >= Count ? Count - 1 : i;
        }

        /// <summary>商店家具分頁要看的種類：蛋還沒開時狗和魚的家具都給看、都能買（2026-11-26 使用者決定）；開了就照寵物分。</summary>
        public static string ShopFurnitureKind(bool isEgg, string petKind) => isEgg ? Any : petKind;

        /// <summary>背景、家具照寵物分：沒標種類的算狗的；petKind 是 Any 就都算。</summary>
        public static bool KindMatches(string itemKind, string petKind)
        {
            if (petKind == Any) return true;
            string a = string.IsNullOrEmpty(itemKind) ? Dog : itemKind;
            string b = string.IsNullOrEmpty(petKind) ? Dog : petKind;
            return a == b;
        }
    }
}
