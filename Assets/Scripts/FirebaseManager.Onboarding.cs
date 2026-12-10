using System;
using System.Collections.Generic;
using BlockPet.Onboarding;
using BlockPet.Travel;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 新手導覽要用的資料（docs/design/blockpet-onboarding-spec.md）：
/// - Users/{uid}/onboarding＝{ step, done, roomId }（只透過 <see cref="RtdbOnboardingStore"/> 讀寫）。
/// - Rooms/{營地}/meta/egg＝主角還是蛋（true；孵了刪掉）：還不是成員的人只讀得到 meta，用它擋「加入還是蛋的營地」（第三版定案）。
///   新空間建立時寫 true、開蛋成功時刪；舊空間由成員進營地時補（<see cref="SyncMetaEggFlag"/>）。
/// - 營地預覽：meta（名稱、寵物名、建立者）＋ CampProfiles（品種、底圖、成員數）＋建立者暱稱。
/// </summary>
public partial class FirebaseManager
{
    /// <summary>加入營地前看到的營地資料（J2 營地預覽）。</summary>
    public class RoomPreview
    {
        public string roomId, name, petName, ownerName;
        public bool egg;
        /// <summary>公開營地卡（可能沒有）。</summary>
        public CampProfile profile;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void InitOnboardingHooks()
    {
        OnPetStateApplied -= SyncMetaEggFlagStatic;
        OnPetStateApplied += SyncMetaEggFlagStatic;
        OnRoomMetaChanged -= SyncMetaEggFlagStatic;
        OnRoomMetaChanged += SyncMetaEggFlagStatic;
    }

    static void SyncMetaEggFlagStatic() => Instance?.SyncMetaEggFlag();

    /// <summary>Firebase 登入元件準備好了（可以判斷「沒有登入」）。</summary>
    public bool AuthReady => auth != null;

    /// <summary>meta/egg 跟著主角是不是蛋（舊空間補上、孵了以後刪掉）。寵物狀態和 meta 都讀到才比。</summary>
    void SyncMetaEggFlag()
    {
        if (dbRef == null || _roomMeta == null || !PetStateLoaded || string.IsNullOrEmpty(_roomId)) return;
        bool egg = IsEgg;
        if (egg == _roomMeta.egg) return;
        _roomMeta.egg = egg;
        RoomRoot().Child("meta").Child("egg").SetValueAsync(egg ? (object)true : null);
    }

    // ─── 進度 ──────────────────────────────────────────────────────

    /// <summary>讀 Users/{uid}/rooms 有沒有東西＋Users/{uid}/onboarding。done(成功, 有營地, 進度)，主執行緒。</summary>
    public void ReadOnboarding(Action<bool, bool, OnboardingProgress> done)
    {
        var u = UserRoot();
        if (u == null) { done?.Invoke(false, false, null); return; }
        u.Child("onboarding").GetValueAsync().ContinueWith(t1 =>
        {
            bool ok1 = t1.IsCompleted && !t1.IsFaulted && !t1.IsCanceled;
            OnboardingProgress p = null;
            if (ok1 && t1.Result != null && t1.Result.Exists)
                p = OnboardingProgress.FromData(t1.Result.Value as IDictionary<string, object>);
            u.Child("rooms").GetValueAsync().ContinueWith(t2 =>
            {
                bool ok2 = t2.IsCompleted && !t2.IsFaulted && !t2.IsCanceled;
                bool hasRooms = ok2 && t2.Result != null && t2.Result.Exists && t2.Result.ChildrenCount > 0;
                OnMain(() => done?.Invoke(ok1 && ok2, hasRooms, p));
            });
        });
    }

    /// <summary>寫 Users/{uid}/onboarding（整個換掉）。done 在主執行緒。</summary>
    public void WriteOnboarding(OnboardingProgress p, Action<bool> done)
    {
        var u = UserRoot();
        if (u == null || p == null) { done?.Invoke(false); return; }
        u.Child("onboarding").SetValueAsync(p.ToData()).ContinueWith(t =>
        {
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            if (!ok) Debug.LogWarning("[Onboarding] 進度寫入失敗：" + t.Exception?.GetBaseException()?.Message);
            OnMain(() => done?.Invoke(ok));
        });
    }

    // ─── 加入營地 ──────────────────────────────────────────────────

    /// <summary>
    /// 用邀請碼（＝營地 id）讀營地預覽。找不到 → done(null, JoinErrNotFound)；主角還是蛋 → done(預覽, JoinEggError(建立的人))。
    /// 回呼在主執行緒。
    /// </summary>
    public void GetRoomPreview(string code, Action<RoomPreview, string> done)
    {
        if (dbRef == null || auth?.CurrentUser == null) { done?.Invoke(null, "not signed in"); return; }
        string id = OnboardingRules.NormalizeCode(code);
        if (!OnboardingRules.CodeReady(id)) { done?.Invoke(null, OnboardingRules.JoinErrNotFound); return; }
        dbRef.Child("Rooms").Child(id).Child("meta").GetValueAsync().ContinueWith(t =>
        {
            if (t.IsFaulted || t.IsCanceled || t.Result == null || !t.Result.Exists)
            {
                OnMain(() => done?.Invoke(null, OnboardingRules.JoinErrNotFound));
                return;
            }
            RoomMeta meta = null;
            try { meta = JsonUtility.FromJson<RoomMeta>(t.Result.GetRawJsonValue()); } catch { }
            var preview = new RoomPreview
            {
                roomId = id,
                name = meta?.name,
                petName = meta?.petName,
                egg = meta != null && meta.egg,
            };
            GetNickname(meta?.ownerUserId, owner =>
            {
                preview.ownerName = owner;
                LoadCampProfile(id, profile =>
                {
                    preview.profile = profile;
                    bool mine = meta != null && meta.ownerUserId == GetUserId();
                    done?.Invoke(preview, mine || OnboardingRules.JoinAllowed(preview.egg) ? null : OnboardingRules.JoinEggError(owner));
                });
            });
        });
    }

    /// <summary>讀某人的暱稱（Users/{uid}/nickname，登入的人都讀得到）；沒有是 null。回呼在主執行緒。</summary>
    public void GetNickname(string uid, Action<string> done)
    {
        if (dbRef == null || string.IsNullOrEmpty(uid)) { done?.Invoke(null); return; }
        dbRef.Child(UsersNode).Child(uid).Child("nickname").GetValueAsync().ContinueWith(t =>
        {
            string name = t.IsCompleted && !t.IsFaulted && !t.IsCanceled && t.Result != null && t.Result.Exists
                ? t.Result.Value as string : null;
            OnMain(() => done?.Invoke(name));
        });
    }

    // ─── 新手導覽孵蛋那張照片 ─────────────────────────────────────

    /// <summary>
    /// 新手導覽 ⑥：拍下的照片也存一份到手機相機膠卷（不放 PicPals 相簿：那個相簿的照片不會變成手牌），
    /// 教學① 的手牌才看得到剛拍的這張。Editor 沒有相簿，只記一行。
    /// </summary>
    public static void SaveToCameraRoll(Texture2D photo)
    {
        if (photo == null) return;
        byte[] jpg;
        try { jpg = photo.EncodeToJPG(90); }
        catch (Exception e) { Debug.LogWarning("[Onboarding] 照片轉 JPG 失敗：" + e.Message); return; }
#if UNITY_IOS && !UNITY_EDITOR
        string path = System.IO.Path.Combine(Application.temporaryCachePath, $"PicPals_{DateTime.Now:yyyyMMdd_HHmmss}.jpg");
        System.IO.File.WriteAllBytes(path, jpg);
        _BlockPet_SaveToCameraRoll(path);
#else
        Debug.Log($"[Onboarding] 孵蛋照片存相機膠卷（這個平台沒有，略過）：{jpg.Length} bytes");
#endif
    }

#if UNITY_IOS && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    static extern void _BlockPet_SaveToCameraRoll(string path);
#endif
}

namespace BlockPet.Onboarding
{
    /// <summary>新手導覽進度接 Realtime Database（Users/{uid}/onboarding）。之後搬 Firestore 只換這個類別。</summary>
    public sealed class RtdbOnboardingStore : IOnboardingStore
    {
        public void Load(Action<bool, bool, OnboardingProgress> done)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) { done?.Invoke(false, false, null); return; }
            fb.ReadOnboarding(done);
        }

        public void Save(OnboardingProgress progress, Action<bool> done)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) { done?.Invoke(false); return; }
            fb.WriteOnboarding(progress, done);
        }
    }
}
