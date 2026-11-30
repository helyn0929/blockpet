using BlockPet.Feed;
using UnityEngine;

namespace BlockPet.UI
{
    /// <summary>
    /// 品種圖（新空間開蛋，2026-11-15）：sprites 照 PetBreeds 的順序（0 一般牧羊犬、1 茶色牧羊犬、2 小丑魚）。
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

        /// <summary>這個品種的圖；找不到回 null（呼叫的地方用原本的圖）。</summary>
        public static Sprite For(int breed)
        {
            var a = Asset();
            if (a == null || a.sprites == null || a.sprites.Length == 0) return null;
            int i = PetBreeds.Normalize(breed);
            var s = i < a.sprites.Length ? a.sprites[i] : a.sprites[0];
            return s != null ? s : null; // 缺圖時回真正的 null（Unity 的假 null 不能用 ??，2026-11-30 修）
        }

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
            return For(fb != null ? fb.CurrentBreed : 0);
        }

        /// <summary>目前房間的寵物圖（index＝目前房間的 petIndex）：還是蛋就是蛋。</summary>
        public static Sprite ForCurrentRoom(int index)
        {
            var fb = FirebaseManager.Instance;
            if (fb != null && fb.IsEgg && Egg() != null) return Egg();
            return For(index);
        }

        /// <summary>有品種圖就用品種圖，沒有就用 fallback。</summary>
        public static Sprite Or(Sprite fallback)
        {
            var s = Current();
            return s != null ? s : fallback; // 不用 ??：Unity 物件缺圖是「假 null」，?? 判斷不到（2026-11-30 修）
        }
    }
}
