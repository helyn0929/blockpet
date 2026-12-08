using BlockPet.Travel;
using BlockPet.UI.Travel;
using UnityEditor;
using UnityEngine;

namespace BlockPet.EditorTools.Travel
{
    /// <summary>
    /// 寄明信片測試用（Play 時才能用）：不用真的等 1～3 小時、不用第二個帳號。會真的寫進目前空間的 Firebase。
    /// 去好友營地＝送明信片（5.21），所以只有：加測試好友、寄一張、快轉到送到／回家（回家 +5 金幣；測試好友沒有營地明信片，只會說回來了）、
    /// 假裝別的營地來加好友或寄明信片過來、假裝寵物帶回對方的營地明信片、重看彈出；
    /// 營地明信片（2026-12-08）：假裝被帶走（只在這台、看首頁小橫幅）、重看小橫幅、清掉營地明信片（寄出後會再問要用哪張）。
    /// </summary>
    static class TravelDebugMenu
    {
        const string Root = "BlockPet/Debug/寄明信片/";
        const long Min = 60L * 1000L;

        static FirebaseManager Fb => FirebaseManager.Instance;

        [MenuItem(Root + "加一個測試好友營地", false, 0)]
        static void AddFriend() { Fb.StartCampFriends(); Fb.DebugFriend(false); }

        [MenuItem(Root + "清掉測試好友營地", false, 1)]
        static void ClearFriends() => Fb.DebugFriend(true);

        [MenuItem(Root + "寄一張明信片給第一個好友營地", false, 20)]
        static void Send()
        {
            Fb.StartCampFriends();
            if (Fb.CampFriends.Count == 0) { Debug.LogWarning("[Postcard] 還沒有營地好友：先用「加一個測試好友營地」，或在明信片地圖抽好友"); return; }
            Fb.SendPostcard(Fb.CampFriends[0], 15, TestImage(), "測試明信片", err => Debug.Log("[Postcard] 寄出：" + (err ?? "成功")));
        }

        [MenuItem(Root + "快轉到送到", false, 21)]
        static void ToThere() => ShiftTo(t => TripRules.ArriveAt(t.departAt, t.oneWayMin) + Min);

        [MenuItem(Root + "快轉到回家", false, 22)]
        static void ToHome() => ShiftTo(t => t.HomeAt + Min);

        [MenuItem(Root + "假裝有營地想跟我們當好友", false, 40)]
        static void MatchIn() { Fb.StartCampFriends(); Fb.DebugMatchIn(); }

        [MenuItem(Root + "假裝好友寄來一張明信片", false, 41)]
        static void PostcardIn() { Fb.StartCampFriends(); Fb.DebugPostcardIn(TestImage(), FirebaseManager.PostcardKindPhoto); }

        [MenuItem(Root + "重看明信片彈出", false, 42)]
        static void ResetSeen()
        {
            PlayerPrefs.DeleteKey("BlockPet.Postcard.Seen." + Fb.RoomId + "." + Fb.GetUserId());
            PlayerPrefs.Save();
        }

        [MenuItem(Root + "假裝寵物帶回對方的營地明信片", false, 43)]
        static void MemorialIn()
        {
            Fb.StartCampFriends();
            var jpg = PostcardArt.RenderMemorial(TestImage(), BlockPet.UI.PetBreedArt.Current(), PostcardRules.StampFish,
                                                 PostcardRules.StampColors[1], "（測試）海邊小屋", Fb.ServerNowMs);
            Fb.DebugPostcardIn(jpg, FirebaseManager.PostcardKindMemorial);
        }

        [MenuItem(Root + "營地明信片/假裝被好友帶走（只在這台）", false, 60)]
        static void FakeTaken() { Fb.StartCampFriends(); Fb.DebugFakeCampTaken(); }

        [MenuItem(Root + "營地明信片/重看被帶走的小橫幅", false, 61)]
        static void ResetTakenSeen()
        {
            PlayerPrefs.DeleteKey("BlockPet.Postcard.TakenSeen." + Fb.RoomId + "." + Fb.GetUserId());
            PlayerPrefs.Save();
        }

        [MenuItem(Root + "營地明信片/清掉營地明信片（寄出後會再問）", false, 62)]
        static void ClearCampPostcard()
        {
            Fb.DebugClearCampPostcard();
            ResetAsk();
        }

        [MenuItem(Root + "營地明信片/重新問「要用哪張」", false, 63)]
        static void ResetAsk()
        {
            PlayerPrefs.DeleteKey("BlockPet.Postcard.CampAsked." + Fb.RoomId + "." + Fb.GetUserId());
            PlayerPrefs.Save();
        }

        /// <summary>測試用的明信片圖：白邊拍立得、照片區一塊草綠色＋「測試明信片」（2026-12-07 風景明信片拿掉後改用這張）。</summary>
        static byte[] TestImage()
        {
            int k = BlockPet.UI.Polaroid.PolaroidScreen.PostcardScale;
            int w = Mathf.RoundToInt(BlockPet.Polaroid.PolaroidRules.CardW * k), h = Mathf.RoundToInt(BlockPet.Polaroid.PolaroidRules.CardH * k);
            return BlockPet.UI.Polaroid.PolaroidExport.RenderUI(w, h, holder =>
            {
                var card = BlockPet.UI.Polaroid.PUI.Stretch(holder, "Card");
                card.gameObject.AddComponent<UnityEngine.UI.Image>().color = Color.white;
                var photo = BlockPet.UI.Polaroid.PUI.Place(card, "Photo", BlockPet.Polaroid.PolaroidRules.PhotoX * k, BlockPet.Polaroid.PolaroidRules.PhotoY * k,
                                                           BlockPet.Polaroid.PolaroidRules.PhotoSize * k, BlockPet.Polaroid.PolaroidRules.PhotoSize * k);
                photo.gameObject.AddComponent<UnityEngine.UI.Image>().color = BlockPet.UI.Polaroid.PUI.Hex(0x8FA868);
                var font = TravelSkin.Load() != null ? TravelSkin.Load().font : null;
                BlockPet.UI.Polaroid.PUI.Label(font, card, 0, (BlockPet.Polaroid.PolaroidRules.PhotoY + BlockPet.Polaroid.PolaroidRules.PhotoSize + 22f) * k,
                                               BlockPet.Polaroid.PolaroidRules.CardW * k, 40f * k, "測試明信片", 20f * k,
                                               BlockPet.UI.Polaroid.PUI.Hex(0x3A2E22), TMPro.TextAlignmentOptions.Center);
            }, 85);
        }

        /// <summary>把出發時間往前推，讓現在剛好到 target（以目前出發時間算）。</summary>
        static void ShiftTo(System.Func<FirebaseManager.TravelTrip, long> target)
        {
            var t = Fb.CurrentTrip;
            if (t == null) { Debug.LogWarning("[Postcard] 寵物現在沒有出門"); return; }
            long shift = target(t) - Fb.ServerNowMs;
            if (shift > 0) Fb.DebugShiftTrip(shift);
        }

        [MenuItem(Root + "加一個測試好友營地", true)]
        [MenuItem(Root + "清掉測試好友營地", true)]
        [MenuItem(Root + "寄一張明信片給第一個好友營地", true)]
        [MenuItem(Root + "快轉到送到", true)]
        [MenuItem(Root + "快轉到回家", true)]
        [MenuItem(Root + "假裝有營地想跟我們當好友", true)]
        [MenuItem(Root + "假裝好友寄來一張明信片", true)]
        [MenuItem(Root + "重看明信片彈出", true)]
        [MenuItem(Root + "假裝寵物帶回對方的營地明信片", true)]
        [MenuItem(Root + "營地明信片/假裝被好友帶走（只在這台）", true)]
        [MenuItem(Root + "營地明信片/重看被帶走的小橫幅", true)]
        [MenuItem(Root + "營地明信片/清掉營地明信片（寄出後會再問）", true)]
        [MenuItem(Root + "營地明信片/重新問「要用哪張」", true)]
        static bool CanRun() => Application.isPlaying && Fb != null && !string.IsNullOrEmpty(Fb.RoomId);
    }
}
