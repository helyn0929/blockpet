using System;
using System.Collections.Generic;
using BlockPet.Feed;
using BlockPet.UI.Common;

namespace BlockPet.UI.Room
{
    /// <summary>
    /// 建立新空間時第一隻從哪來（設計 5.24「開新空間」、⑦，2026-12-07 使用者決定）：
    /// - 第一個空間：送一顆免費蛋（照舊開的時候抽）。
    /// - 之後：從自己營地的蛋籃選一顆（用了就從那個營地拿走）；蛋籃都空了提示「先去商店買一顆蛋」。
    /// - 不能從別的營地帶寵物、不能空著。
    /// done(ok, 原因)：取消時 (false, null)，不用顯示錯誤。
    /// </summary>
    public static class NewRoomFlow
    {
        const int MaxChoices = 6;

        public static void Create(string code, string roomName, Action<bool, string> done)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) { done?.Invoke(false, "還沒準備好，請再試一次"); return; }
            fb.CheckFreeFirstEgg(free =>
            {
                if (PetRosterRules.NewRoomFirstPet(free, 0) == PetRosterRules.NewRoomSource.FreeEgg) { fb.CreateRoom(code, roomName, done); return; }
                fb.LoadMyBasketEggs(eggs => Pick(fb, code, roomName, eggs, done));
            });
        }

        static void Pick(FirebaseManager fb, string code, string roomName, List<FirebaseManager.NewRoomEgg> eggs, Action<bool, string> done)
        {
            if (PetRosterRules.NewRoomFirstPet(false, eggs != null ? eggs.Count : 0) == PetRosterRules.NewRoomSource.NeedBuyEgg)
            {
                PetDialog.Ask("先去商店買一顆蛋", "開新空間要用一顆自己的蛋（免費的蛋只有第一個空間送）。買了蛋會放進營地的蛋籃。",
                    new[] { "去商店", "先不要" }, pick =>
                    {
                        if (pick == 0) BlockPet.UI.Market.MarketScreenController.OpenAt("egg_forest");
                    });
                done?.Invoke(false, null);
                return;
            }

            // 同一個營地、同一種蛋併成一個選項（「小狗蛋 ×3・森林小屋的蛋籃」）
            var choices = new List<FirebaseManager.NewRoomEgg>();
            var counts = new Dictionary<string, int>();
            foreach (var e in eggs)
            {
                string k = e.roomId + "|" + e.egg.egg;
                if (counts.ContainsKey(k)) { counts[k]++; continue; }
                counts[k] = 1;
                if (choices.Count < MaxChoices) choices.Add(e);
            }
            var buttons = new List<string>();
            foreach (var c in choices)
            {
                int n = counts[c.roomId + "|" + c.egg.egg];
                buttons.Add($"{FirebaseManager.EggName(c.egg.egg)}{(n > 1 ? " ×" + n : "")}・{c.roomName}的蛋籃");
            }
            buttons.Add("先不要");
            PetDialog.Ask("用哪一顆蛋開新空間？", "用了就從那個營地的蛋籃拿走。邀家人朋友一起餵照片，把牠孵出來。", buttons, pick =>
            {
                if (pick < 0 || pick >= choices.Count) { done?.Invoke(false, null); return; }
                fb.CreateRoomFromEgg(code, roomName, choices[pick], done);
            });
        }
    }
}
