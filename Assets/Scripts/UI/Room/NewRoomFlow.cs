using System;
using BlockPet.Feed;
using BlockPet.UI.Common;

namespace BlockPet.UI.Room
{
    /// <summary>
    /// 前三個自建空間免費；從第四個起每間 1,000 金幣，所有新空間都附一顆隨機蛋。
    /// done(ok, 原因)：取消時 (false, null)，不用顯示錯誤。
    /// </summary>
    public static class NewRoomFlow
    {
        public static void Create(string code, string roomName, Action<bool, string> done)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) { done?.Invoke(false, "還沒準備好，請再試一次"); return; }
            fb.GetOwnedRoomCount((ownedCount, error) =>
            {
                if (!string.IsNullOrEmpty(error)) { done?.Invoke(false, error); return; }
                int price = PetRosterRules.RoomCreationCost(ownedCount);
                if (price == 0)
                {
                    fb.CreateRoom(code, roomName, done);
                    return;
                }

                ConfirmPaidRoom(fb, code, roomName, price, done);
            });
        }

        static void ConfirmPaidRoom(FirebaseManager fb, string code, string roomName, int price, Action<bool, string> done)
        {
            PetDialog.Ask("建立新空間", $"前三個空間免費；這間需要 {price:N0} 金幣，並附一顆免費的蛋。",
                new[] { $"付 {price:N0} 金幣建立", "先不要" }, pick =>
            {
                if (pick != 0) { done?.Invoke(false, null); return; }

                string walletRoomId = fb.RoomId;
                fb.SpendRoomCoins(price, "new_room", paid =>
                {
                    if (!paid) { done?.Invoke(false, "金幣不足或扣款失敗，請重試"); return; }
                    fb.CreateRoom(code, roomName, (created, createError) =>
                    {
                        if (created) { done?.Invoke(true, null); return; }
                        string failure = string.IsNullOrWhiteSpace(createError) ? "建立失敗" : "建立失敗：" + createError;
                        fb.AddRoomCoinsToRoom(walletRoomId, price, "refund:new_room", refunded =>
                        {
                            done?.Invoke(false, refunded
                                ? failure + "，金幣已退回"
                                : failure + "，退款未完成，請聯絡客服");
                        });
                    });
                });
            });
        }
    }
}
