namespace BlockPet.Home
{
    /// <summary>一個空間上次在營地顯示的樣子：寵物品種（-1＝寵物還沒記到）、進化型（null＝一般型）、第 1 塊地的背景（null＝沒記到）。</summary>
    public struct RoomLook
    {
        public const int NoPet = -1;

        public int breed;
        public string look;
        public string scene;

        /// <summary>寵物記過了（只記了背景時不能拿來畫寵物，不然會先畫成一般型）。</summary>
        public bool HasPet => breed >= 0;
    }

    /// <summary>營地寵物這一刻照什麼畫。</summary>
    public enum PetLookSource
    {
        /// <summary>寵物資料和進化記錄都讀到了：照正式資料。</summary>
        Live,
        /// <summary>還沒讀齊：照手機記住的樣子。</summary>
        Cached,
        /// <summary>還沒讀齊、手機也沒記錄（第一次進這個空間）：先不顯示寵物。</summary>
        Hidden,
    }

    /// <summary>
    /// 進空間時先照手機記住的樣子畫（2026-12-10 使用者決定）。
    /// 原因：進空間那一刻 Firebase 的寵物、進化、背景資料還沒回來，原本會先畫場景裡預設的黑白牧羊犬和森林，資料到了才換，看起來閃一下。
    /// 手機記的是每個空間真的顯示過的樣子（PlayerPrefs，key＝<see cref="PrefsPrefix"/>＋空間 id）；資料讀到後一律照正式資料。
    /// </summary>
    public static class RoomLookRules
    {
        public const string PrefsPrefix = "Blockpet.RoomLook.";
        const string Version = "v1";
        const char Sep = '|';

        public static string Encode(RoomLook l)
            => Version + Sep + l.breed + Sep + (l.look ?? "") + Sep + (l.scene ?? "");

        public static bool TryDecode(string s, out RoomLook l)
        {
            l = default;
            if (string.IsNullOrEmpty(s)) return false;
            var parts = s.Split(Sep);
            if (parts.Length != 4 || parts[0] != Version) return false;
            if (!int.TryParse(parts[1], out int breed) || breed < RoomLook.NoPet) return false;
            l = new RoomLook
            {
                breed = breed,
                look = parts[2].Length > 0 ? parts[2] : null,
                scene = parts[3].Length > 0 ? parts[3] : null,
            };
            return true;
        }

        /// <summary>寵物資料和進化記錄都到了才照正式資料（只等寵物資料會先畫成一般型）；沒到齊時有記錄照記錄、沒有就藏起來。</summary>
        public static PetLookSource PetSource(bool petLoaded, bool evolutionLoaded, bool hasCache)
        {
            if (petLoaded && evolutionLoaded) return PetLookSource.Live;
            return hasCache ? PetLookSource.Cached : PetLookSource.Hidden;
        }
    }
}
