using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BlockPet.Decoration;
using BlockPet.Feed;
using BlockPet.UI.Chat;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace BlockPet.Widget
{
    /// <summary>
    /// 把營地的資料交給 iOS 手機桌面小工具（設計文件 5.22）：寫進 App Group 共用資料夾的 widget/，小工具（ios-widget/BlockPetWidget）讀這裡。
    ///
    /// 2026-12-08 改版（使用者：小工具要能選顯示哪個營地、不要再是舊圖）：
    /// - widget/rooms.json：我所有的營地（名字、主角的圖、背景、愛心＋下一次掉心時間、進化條、最新照片），last＝最後進的營地。
    ///   進過的營地有完整資料（進化後的樣子、營地背景、最新照片、進化條）；沒進過的只有轉盤摘要（品種、愛心）。
    /// - widget/art/：寵物每一種樣子 pet_{n}.png、蛋 pet_egg.png、每個背景 bg_{場景}.jpg（換美術時跟著 App 版本重寫）。
    /// - widget/photos/{營地}.jpg：那個營地的最新照片（置中裁成正方形 600px）。
    /// 小工具長按「編輯小工具」可以選營地（iOS 17 以上；15、16 顯示最後進的營地）。
    /// 有新照片、換空間、餵食結算、App 退到背景時寫一次，內容有變才通知 iOS 重畫；開著 App 時每 5 分鐘檢查一次，營地清單每 30 分鐘重抓。
    /// 只在 iOS 實機有作用（Editor、Android 沒有小工具）。執行時自動建立。
    /// </summary>
    public class WidgetSync : MonoBehaviour
    {
        public const string AppGroupId = "group.com.linnTech.blockpet";
        /// <summary>美術換了（寵物圖、背景）就加 1，讓已經寫過的手機重寫一次。</summary>
        const int ArtVersion = 2;
        const int PhotoSize = 600;
        const int BackgroundWidth = 690;
        const int PetMaxSide = 360;
        const float PeriodicSeconds = 300f;
        const float RoomsPeriodicSeconds = 1800f;
        const float Debounce = 2f;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern string _BlockPet_AppGroupPath(string groupId);
        [DllImport("__Internal")] static extern void _BlockPet_ReloadWidgets();
#endif

        [Serializable]
        public class WidgetRoom
        {
            public string id, name;
            /// <summary>art/ 裡的寵物圖檔名。</summary>
            public string pet;
            /// <summary>art/ 裡的背景檔名；空字串＝素色底（新空間的蛋還沒開）。</summary>
            public string bg;
            public float hearts;
            public long nextDropAt;
            public float dropHours;
            public float[] evolution = new float[0];
            /// <summary>最新照片（photos/ 裡的檔名）；空字串＝營地還沒有照片。</summary>
            public string photo = "";
            public string who = "", initial = "", color = "";
            public long takenAt;
            /// <summary>這個營地進去過（有進化條、照片、真的背景）。</summary>
            public bool full;
            public bool egg;
        }

        [Serializable]
        public class WidgetIndex
        {
            public int version = 2;
            public string last = "";
            public List<WidgetRoom> rooms = new List<WidgetRoom>();
        }

        static WidgetSync _instance;
        string _dir;
        string _lastJson, _lastPhoto;
        float _dueAt = -1f, _nextPeriodic, _nextRooms;
        WidgetIndex _index;
        bool _fetchingRooms;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
#if UNITY_IOS && !UNITY_EDITOR
            if (_instance != null) return;
            var go = new GameObject("WidgetSync (auto)");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<WidgetSync>();
#endif
        }

        void Awake()
        {
            SaveManager.OnSaveDataChanged += Schedule;
            SaveManager.OnRoomSwitched += Schedule;
            FirebaseManager.OnRoomChanged += OnRoomChanged;
            FirebaseManager.OnEvolutionChanged += Schedule;
            FeedSettlement.OnSettled += OnSettled;
        }

        void OnDestroy()
        {
            SaveManager.OnSaveDataChanged -= Schedule;
            SaveManager.OnRoomSwitched -= Schedule;
            FirebaseManager.OnRoomChanged -= OnRoomChanged;
            FirebaseManager.OnEvolutionChanged -= Schedule;
            FeedSettlement.OnSettled -= OnSettled;
            if (_instance == this) _instance = null;
        }

        void OnSettled(FeedResult r) => Schedule();

        void OnRoomChanged()
        {
            _nextRooms = 0f; // 換營地：營地清單也重抓（新建、離開的營地）
            Schedule();
        }

        /// <summary>資料變了：等一下再寫（連續變動只寫一次）。</summary>
        void Schedule()
        {
            if (_dueAt < 0f) _dueAt = Time.realtimeSinceStartup + Debounce;
        }

        void Update()
        {
            float now = Time.realtimeSinceStartup;
            if ((_dueAt >= 0f && now >= _dueAt) || now >= _nextPeriodic)
            {
                _dueAt = -1f;
                _nextPeriodic = now + PeriodicSeconds;
                Write();
            }
            if (now >= _nextRooms && !_fetchingRooms) FetchRooms();
        }

        // 退到背景時一定寫一次（使用者接著就會看到桌面）
        void OnApplicationPause(bool paused) { if (paused) Write(); }

        // ─── 營地清單（轉盤的摘要：名字、品種、愛心）──────────────────────

        void FetchRooms()
        {
            var fb = FirebaseManager.Instance;
            if (fb == null || string.IsNullOrEmpty(fb.GetUserId()) || Dir() == null) return;
            _fetchingRooms = true;
            _nextRooms = Time.realtimeSinceStartup + RoomsPeriodicSeconds;
            fb.GetMyRoomSummaries(list =>
            {
                _fetchingRooms = false;
                if (this == null || list == null) return;
                try { MergeSummaries(list); Write(); }
                catch (Exception e) { Debug.LogWarning("[WidgetSync] " + e.Message); }
            });
        }

        void MergeSummaries(List<FirebaseManager.RoomSummary> list)
        {
            var index = Index();
            var keep = new List<WidgetRoom>();
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            foreach (var s in list)
            {
                if (s == null || string.IsNullOrEmpty(s.roomId)) continue;
                var r = index.rooms.Find(x => x.id == s.roomId) ?? new WidgetRoom { id = s.roomId };
                r.name = string.IsNullOrWhiteSpace(s.name) ? "營地" : s.name.Trim();
                bool egg = EggRules.IsEgg(s.egg);
                // 進去過的營地保留進化後的樣子和真的背景；蛋孵了（或變回蛋）才換
                if (!r.full || r.egg != egg)
                {
                    r.pet = egg ? "pet_egg.png" : PetFile(s.petIndex, null);
                    if (!r.full) r.bg = egg ? "" : BgFile(PetBreeds.DefaultScene(s.petIndex));
                }
                r.egg = egg;
                if (s.heartsAt > 0)
                {
                    float h = PetHearts.At(s.hearts, s.heartsAt, now);
                    var until = PetHearts.UntilNextDrop(s.hearts, s.heartsAt, now);
                    r.hearts = Mathf.Max(0f, h);
                    r.nextDropAt = until > TimeSpan.Zero ? now + (long)until.TotalMilliseconds : 0;
                }
                else { r.hearts = PetHearts.Max; r.nextDropAt = 0; }
                r.dropHours = (float)PetHearts.DecayHours;
                keep.Add(r);
            }
            index.rooms = keep; // 離開的營地從清單拿掉
        }

        // ─── 寫檔 ─────────────────────────────────────────────────

        void Write()
        {
            try
            {
                string dir = Dir();
                if (dir == null) return;
                WriteArt(dir);
                var fb = FirebaseManager.Instance;
                if (fb == null || string.IsNullOrEmpty(fb.RoomId) || !fb.PetStateLoaded) return;

                var index = Index();
                string id = fb.RoomId;
                var r = index.rooms.Find(x => x.id == id);
                if (r == null) { r = new WidgetRoom { id = id, name = "營地" }; index.rooms.Add(r); }
                index.last = id;

                // 最新照片：檔名變了才重新產生
                var latest = Latest();
                bool photoChanged = false;
                string photoKey = latest != null ? id + "/" + latest.fileName : id + "/";
                string photoFile = "photos/" + Safe(id) + ".jpg";
                if (photoKey != _lastPhoto)
                {
                    string path = Path.Combine(dir, photoFile);
                    if (latest != null && WritePhoto(latest, path)) photoChanged = true;
                    else if (latest == null && File.Exists(path)) { File.Delete(path); photoChanged = true; }
                    _lastPhoto = photoKey;
                }
                FillCurrent(fb, r, latest, latest != null && File.Exists(Path.Combine(dir, photoFile)) ? photoFile : "");

                string json = JsonUtility.ToJson(index);
                if (json != _lastJson || photoChanged)
                {
                    WriteAtomic(Path.Combine(dir, "rooms.json"), Encoding.UTF8.GetBytes(json));
                    _lastJson = json;
                    Reload();
                }
            }
            catch (Exception e) { Debug.LogWarning("[WidgetSync] " + e.Message); }
        }

        /// <summary>現在這個營地的完整資料（主角＝第 1 塊地的寵物）。</summary>
        static void FillCurrent(FirebaseManager fb, WidgetRoom r, PhotoMeta latest, string photoFile)
        {
            var health = FindObjectOfType<PetHealthManager>();
            float hearts = health != null ? health.Hearts : fb.GetRoomHeartsNow();
            if (hearts < 0f) hearts = PetHearts.Max;
            var next = fb.GetRoomHeartsNextDrop();
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            var pets = PetCollectionManager.Instance;
            r.full = true;
            r.egg = fb.IsEgg;
            r.pet = CurrentPetFile(fb);
            var dm = DecorationManager.Instance;
            r.bg = fb.IsFirstEgg ? "" : BgFile(dm != null ? dm.MainSceneId : DecorationManager.PetDefaultScene());
            r.hearts = hearts;
            r.nextDropAt = next > TimeSpan.Zero ? nowMs + (long)next.TotalMilliseconds : 0;
            r.dropHours = (float)PetHearts.DecayHours;
            r.evolution = pets != null ? pets.EnergyByCategory(PetPreferences.Categories) : new float[PetPreferences.Categories.Length];
            if (!string.IsNullOrWhiteSpace(fb.CurrentRoomName)) r.name = fb.CurrentRoomName.Trim();

            r.photo = photoFile ?? "";
            r.who = r.initial = r.color = "";
            r.takenAt = 0;
            if (latest != null && !string.IsNullOrEmpty(r.photo))
            {
                string me = fb.GetUserId();
                bool mine = !string.IsNullOrEmpty(me) && latest.takerUserId == me;
                string who = mine ? "我" : (string.IsNullOrEmpty(latest.takerName) ? "營地" : latest.takerName);
                DateTime.TryParse(latest.timestamp, out var t);
                r.who = who;
                r.initial = ChatScreenController.Initial(who, mine);
                r.color = "#" + ColorUtility.ToHtmlStringRGB(ChatScreenController.PersonColor(who, mine));
                r.takenAt = t == default ? 0 : new DateTimeOffset(t).ToUnixTimeSeconds();
            }
        }

        WidgetIndex Index()
        {
            if (_index != null) return _index;
            _index = new WidgetIndex();
            try
            {
                string path = Dir() != null ? Path.Combine(Dir(), "rooms.json") : null;
                if (path != null && File.Exists(path))
                {
                    var old = JsonUtility.FromJson<WidgetIndex>(File.ReadAllText(path));
                    if (old != null && old.rooms != null) _index = old;
                }
            }
            catch { _index = new WidgetIndex(); }
            return _index;
        }

        /// <summary>現在這個營地主角在 art/ 裡的圖檔名（動態島 PetIslandSync 也用這張）。</summary>
        public static string CurrentPetFile(FirebaseManager fb) =>
            fb.IsEgg ? "pet_egg.png" : PetFile(fb.CurrentBreed, fb.CurrentEvolution != null ? fb.CurrentEvolution.type : null);

        static string PetFile(int breed, string evolvedType) => $"pet_{PetBreeds.ArtIndex(breed, evolvedType)}.png";
        static string BgFile(string sceneId) => "bg_" + Safe(string.IsNullOrEmpty(sceneId) ? CampSceneRules.Default : sceneId) + ".jpg";

        static string Safe(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in s ?? "") sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            return sb.ToString();
        }

        // ─── 美術（寵物每一種樣子、每個背景）──────────────────────────────

        void WriteArt(string dir)
        {
            string art = Path.Combine(dir, "art");
            string stampPath = Path.Combine(art, "version.txt");
            string stamp = ArtVersion + "|" + Application.version;
            if (File.Exists(stampPath) && File.ReadAllText(stampPath) == stamp) return;
            Directory.CreateDirectory(art);

            var looks = BlockPet.UI.PetBreedArt.AllLooksByIndex();
            for (int i = 0; i < looks.Length; i++)
                if (looks[i] != null) WriteSprite(looks[i], Path.Combine(art, $"pet_{i}.png"), PetMaxSide, true);
            var egg = BlockPet.UI.PetBreedArt.Egg();
            if (egg != null) WriteSprite(egg, Path.Combine(art, "pet_egg.png"), PetMaxSide, true);
            foreach (var g in CampGrid.LoadAll())
                if (g != null && g.background != null) WriteSprite(g.background, Path.Combine(art, BgFile(g.sceneId)), BackgroundWidth, false);
            File.WriteAllText(stampPath, stamp);
        }

        /// <summary>把 Sprite 那一塊畫進 RenderTexture 再存檔（貼圖不能讀也可以）。png＝留透明（寵物）；不然存 JPG（背景，寬度縮到 maxSide）。</summary>
        static void WriteSprite(Sprite s, string path, int maxSide, bool png)
        {
            var tex = s.texture;
            if (tex == null) return;
            var rect = s.textureRect;
            float k = png ? Mathf.Min(1f, maxSide / Mathf.Max(rect.width, rect.height)) : Mathf.Min(1f, maxSide / rect.width);
            int w = Mathf.Max(1, Mathf.RoundToInt(rect.width * k)), h = Mathf.Max(1, Mathf.RoundToInt(rect.height * k));
            var scale = new Vector2(rect.width / tex.width, rect.height / tex.height);
            var offset = new Vector2(rect.x / tex.width, rect.y / tex.height);
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(true, true, Color.clear);
            Graphics.Blit(tex, rt, scale, offset);
            var outTex = new Texture2D(w, h, png ? TextureFormat.RGBA32 : TextureFormat.RGB24, false);
            outTex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            outTex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            WriteAtomic(path, png ? outTex.EncodeToPNG() : outTex.EncodeToJPG(85));
            Destroy(outTex);
        }

        // ─── 其他 ─────────────────────────────────────────────────

        string Dir()
        {
            if (_dir != null) return _dir;
#if UNITY_IOS && !UNITY_EDITOR
            string root = _BlockPet_AppGroupPath(AppGroupId);
            if (string.IsNullOrEmpty(root)) { Debug.LogWarning("[WidgetSync] 拿不到 App Group 資料夾（Xcode 的 App Groups 有沒有勾 " + AppGroupId + "？）"); return null; }
            _dir = Path.Combine(root, "widget");
            Directory.CreateDirectory(_dir);
            Directory.CreateDirectory(Path.Combine(_dir, "photos"));
#endif
            return _dir;
        }

        static void Reload()
        {
#if UNITY_IOS && !UNITY_EDITOR
            _BlockPet_ReloadWidgets();
#endif
        }

        static PhotoMeta Latest()
        {
            var photos = SaveManager.Instance?.data?.photos;
            if (photos == null) return null;
            PhotoMeta best = null;
            DateTime bestT = DateTime.MinValue;
            foreach (var p in photos)
            {
                if (p == null || string.IsNullOrEmpty(p.fileName)) continue;
                DateTime.TryParse(p.timestamp, out var t);
                if (best == null || t > bestT) { best = p; bestT = t; }
            }
            return best;
        }

        static bool WritePhoto(PhotoMeta meta, string path)
        {
            var full = SaveManager.Instance != null ? SaveManager.Instance.LoadPhoto(meta) : null;
            if (full == null) return false;
            try
            {
                // 置中裁成正方形、縮成 600px
                int side = Mathf.Min(full.width, full.height);
                var scale = new Vector2((float)side / full.width, (float)side / full.height);
                var offset = new Vector2((1f - scale.x) / 2f, (1f - scale.y) / 2f);
                int size = Mathf.Min(PhotoSize, side);
                var rt = RenderTexture.GetTemporary(size, size);
                Graphics.Blit(full, rt, scale, offset);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var sq = new Texture2D(size, size, TextureFormat.RGB24, false);
                sq.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                sq.Apply();
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                WriteAtomic(path, sq.EncodeToJPG(85));
                Destroy(sq);
                return true;
            }
            finally { Destroy(full); }
        }

        static void WriteAtomic(string path, byte[] bytes)
        {
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, bytes);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
    }
}
