using System;

namespace BlockPet.Onboarding
{
    /// <summary>
    /// 新手導覽進度的資料層（規格第 4 節）：畫面只透過這個介面讀寫，不直接呼叫 Firebase。
    /// 目前接 Realtime Database <c>Users/{uid}/onboarding</c>（<c>RtdbOnboardingStore</c>）；之後搬 Firestore 只換實作。
    /// </summary>
    public interface IOnboardingStore
    {
        /// <summary>讀進度和「帳號有沒有營地」。done(成功, 有營地, 進度；沒有紀錄是 null)，在主執行緒呼叫。</summary>
        void Load(Action<bool, bool, OnboardingProgress> done);

        /// <summary>寫進度。done(成功)，在主執行緒呼叫。</summary>
        void Save(OnboardingProgress progress, Action<bool> done);
    }
}
