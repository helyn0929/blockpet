using BlockPet.Feed;
using UnityEngine;

namespace BlockPet.UI
{
    /// <summary>
    /// 寵物圖（新空間開蛋，2026-11-15）：sprites 的順序看 PetBreeds.ArtIndex（0 黑色牧羊犬、1 茶色牧羊犬、2 小丑魚、3 花色牧羊犬）。
    /// 2026-12-06：牧羊犬照進化的型換圖（黑色＝一般型、茶色＝極致型、花色＝彩虹型；還沒進化是黑色）。
    /// 資產在 Resources/Pets/PetBreedArt（BlockPet/Build Egg Hatch 建立）。所有畫面的寵物圖都從這裡拿。
    /// </summary>
    [CreateAssetMenu(menuName = "BlockPet/Pet Breed Art")]
    public class PetBreedArt : ScriptableObject
    {
        public Sprite[] sprites;
        [Tooltip("新空間還沒開的蛋（轉盤格子、首頁）")]
        public Sprite egg;

        static PetBreedArt _loaded;

        static PetBreedArt Asset()
        {
            if (_loaded == null) _loaded = Resources.Load<PetBreedArt>("Pets/PetBreedArt");
            return _loaded;
        }

        /// <summary>這個品種還沒進化的圖；找不到回 null（呼叫的地方用原本的圖）。</summary>
        public static Sprite For(int breed) => ForLook(breed, null);

        /// <summary>這個品種、這個進化型（DexRules；還沒進化傳 null）的圖；找不到回 null。</summary>
        public static Sprite ForLook(int breed, string evolvedType)
        {
            var a = Asset();
            if (a == null || a.sprites == null || a.sprites.Length == 0) return null;
            int i = PetBreeds.ArtIndex(breed, evolvedType);
            var s = i < a.sprites.Length ? a.sprites[i] : a.sprites[0];
            return s != null ? s : null; // 缺圖時回真正的 null（Unity 的假 null 不能用 ??，2026-11-30 修）
        }

        /// <summary>
        /// 現有的每一種樣子（照 sprites 順序：黑白牧羊犬、茶色牧羊犬、小丑魚、隕石牧羊犬），缺圖的跳過。
        /// 登入畫面的朋友頭像輪流用（2026-12-07）。
        /// </summary>
        public static System.Collections.Generic.List<Sprite> AllLooks()
        {
            var list = new System.Collections.Generic.List<Sprite>();
            var a = Asset();
            if (a == null || a.sprites == null) return list;
            foreach (var s in a.sprites)
                if (s != null) list.Add(s);
            return list;
        }

        /// <summary>每一種樣子照 sprites 的順序（索引＝PetBreeds.ArtIndex），缺圖是 null。手機小工具存圖用（2026-12-08）。</summary>
        public static Sprite[] AllLooksByIndex()
        {
            var a = Asset();
            if (a == null || a.sprites == null) return new Sprite[0];
            var list = new Sprite[a.sprites.Length];
            for (int i = 0; i < list.Length; i++) list[i] = a.sprites[i] != null ? a.sprites[i] : null;
            return list;
        }

        static string CurrentLook(FirebaseManager fb) => fb != null && fb.CurrentEvolution != null ? fb.CurrentEvolution.type : null;

        /// <summary>蛋的圖；沒設定回 null。</summary>
        public static Sprite Egg()
        {
            var a = Asset();
            return a != null && a.egg != null ? a.egg : null;
        }

        /// <summary>目前房間寵物的圖；還是蛋就是蛋（不要先露出狗）。</summary>
        public static Sprite Current()
        {
            var fb = FirebaseManager.Instance;
            if (fb != null && fb.IsEgg && Egg() != null) return Egg();
            return ForLook(fb != null ? fb.CurrentBreed : 0, CurrentLook(fb));
        }

        /// <summary>目前房間的寵物圖（index＝目前房間的 petIndex）：還是蛋就是蛋。</summary>
        public static Sprite ForCurrentRoom(int index)
        {
            var fb = FirebaseManager.Instance;
            if (fb != null && fb.IsEgg && Egg() != null) return Egg();
            return ForLook(index, CurrentLook(fb));
        }

        /// <summary>有品種圖就用品種圖，沒有就用 fallback。</summary>
        public static Sprite Or(Sprite fallback)
        {
            var s = Current();
            return s != null ? s : fallback; // 不用 ??：Unity 物件缺圖是「假 null」，?? 判斷不到（2026-11-30 修）
        }
    }
}
