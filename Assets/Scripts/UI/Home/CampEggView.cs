using BlockPet.Feed;
using BlockPet.Home;
using UnityEngine;

namespace BlockPet.UI.Home
{
    /// <summary>
    /// 新空間的蛋（2026-11-15，docs/superpowers/specs/2026-11-15-new-room-egg-hatch-design.md）：
    /// 房間還是蛋時，營地寵物（Zapup）的圖變透明，同位置放一顆蛋，以底部為軸左右搖 ±6°、2.4 秒一次（設計 5.8），寵物停住不走。
    /// 寵物圖只是變透明不關掉：首頁點寵物、泡泡位置都照寵物的範圍算（HandController.PetRectInDesign）。
    /// 孵化後恢復寵物圖；營地寵物的圖也在這裡照品種換（PetBreedArt）。掛在 Zapup 上。
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class CampEggView : MonoBehaviour
    {
        const float RockDegrees = 6f;
        const float RockPeriod = 2.4f;

        [SerializeField] Sprite eggSprite;

        SpriteRenderer _pet;
        Transform _pivot;
        SpriteRenderer _egg;
        bool _showing;

        static string _ownerRoom, _ownerName;

        /// <summary>其他家人點蛋時蛋說的話（開房間的人的名字查到之前用「開房間的人」）。</summary>
        public static string WaitLine()
        {
            var fb = FirebaseManager.Instance;
            string room = fb != null ? fb.RoomId : null;
            if (fb != null && !string.IsNullOrEmpty(room) && room != _ownerRoom && !string.IsNullOrEmpty(fb.RoomOwnerId))
            {
                _ownerRoom = room;
                _ownerName = null;
                string owner = fb.RoomOwnerId;
                fb.GetRoomMembers(room, list =>
                {
                    if (list == null || _ownerRoom != room) return;
                    var m = list.Find(x => x.uid == owner);
                    if (m != null) _ownerName = m.Label;
                });
            }
            return EggRules.WaitLine(room == _ownerRoom ? _ownerName : null);
        }

        /// <summary>不能餵：目前房間是蛋而且我不是開房間的人，或寵物狀態還沒載入。</summary>
        public static bool BlockedForMe
        {
            get
            {
                var fb = FirebaseManager.Instance;
                return fb != null && !string.IsNullOrEmpty(fb.RoomId)
                    && EggRules.FeedBlocked(fb.HasRoomPetState, fb.IsEgg, !string.IsNullOrEmpty(fb.RoomOwnerId), fb.IsRoomOwner, fb.IsDepartureEgg);
            }
        }

        /// <summary>擋住時要不要說「等○○來打開我」（還不知道誰開的房間就不說，2026-11-30）。</summary>
        public static bool ShouldSayWait
        {
            get
            {
                var fb = FirebaseManager.Instance;
                return fb != null && EggRules.SayWait(fb.HasRoomPetState, fb.IsEgg, !string.IsNullOrEmpty(fb.RoomOwnerId), fb.IsRoomOwner, fb.IsDepartureEgg);
            }
        }

        void Awake()
        {
            _pet = GetComponent<SpriteRenderer>();
        }

        void LateUpdate()
        {
            var fb = FirebaseManager.Instance;
            bool egg = fb != null && fb.IsEgg;
            if (egg != _showing) SetShowing(egg);
            var source = fb != null && !string.IsNullOrEmpty(fb.RoomId) ? Source(fb) : PetLookSource.Live;
            ApplyBreed(fb, source);
            // 進營地時寵物資料、進化記錄還沒讀齊：有手機記住的樣子就照那個畫，沒有就先不顯示寵物
            // （不然會先閃一下預設的黑白牧羊犬，再變成蛋、魚或進化後的樣子；2026-11-30 修、2026-12-10 加上進化記錄和手機記錄）
            bool loading = source == PetLookSource.Hidden;
            float alpha = _showing || loading ? 0f : 1f;
            if (!Mathf.Approximately(_pet.color.a, alpha)) { var c = _pet.color; c.a = alpha; _pet.color = c; }
            if (!_showing || _egg == null) return;

            _egg.sortingLayerID = _pet.sortingLayerID;
            _egg.sortingOrder = _pet.sortingOrder;
            float a = Mathf.Sin(Time.time * Mathf.PI * 2f / RockPeriod) * RockDegrees;
            _pivot.localRotation = Quaternion.Euler(0f, 0f, a);
        }

        int _appliedBreed = -1;
        string _appliedLook;

        /// <summary>進化記錄讀不到（斷線、讀取錯誤）時，寵物資料到了以後最多等這麼久就照寵物資料畫，不要一直藏著。</summary>
        const float EvolutionWaitSeconds = 3f;
        string _waitRoom;
        float _petLoadedAt = -1f;

        PetLookSource Source(FirebaseManager fb)
        {
            var cached = fb.CachedRoomLook;
            return RoomLookRules.PetSource(fb.HasRoomPetState, EvolutionReady(fb), cached.HasValue && cached.Value.HasPet);
        }

        bool EvolutionReady(FirebaseManager fb)
        {
            if (fb.EvolutionLoaded) return true;
            if (!fb.HasRoomPetState) { _petLoadedAt = -1f; return false; }
            if (_waitRoom != fb.RoomId || _petLoadedAt < 0f) { _waitRoom = fb.RoomId; _petLoadedAt = Time.unscaledTime; }
            return Time.unscaledTime - _petLoadedAt >= EvolutionWaitSeconds;
        }

        /// <summary>
        /// 營地寵物的圖照品種和進化的型換（PetBreedArt；找不到圖就留原本的圖）。
        /// 進化的型：進化動畫播完才換樣子（2026-12-06 牧羊犬照型換圖；同 EvolutionFlow 設給 EvolvedLook.Record 的值，
        /// 這裡直接算，避免進化記錄剛讀到那一格 Record 還沒更新、先畫成一般型）。
        /// 資料還沒讀齊時照手機記住的樣子（<see cref="RoomLookRules"/>，2026-12-10）；照正式資料畫了就記下來。
        /// </summary>
        void ApplyBreed(FirebaseManager fb, PetLookSource source)
        {
            if (fb == null || source == PetLookSource.Hidden) return;
            int breed;
            string look;
            if (source == PetLookSource.Cached)
            {
                var cached = fb.CachedRoomLook.Value;
                breed = cached.breed;
                look = cached.look;
            }
            else
            {
                if (!fb.HasRoomPetState) return;
                breed = fb.CurrentBreed;
                look = EvolutionFlow.Playing || fb.CurrentEvolution == null ? null : fb.CurrentEvolution.type;
                if (fb.EvolutionLoaded && !fb.IsEgg && !EvolutionFlow.Playing) fb.RememberRoomPet(breed, look);
            }
            if (breed == _appliedBreed && look == _appliedLook) return;
            bool breedChanged = breed != _appliedBreed;
            _appliedBreed = breed;
            _appliedLook = look;
            var sprite = BlockPet.UI.PetBreedArt.ForLook(breed, look);
            if (sprite != null) _pet.sprite = sprite;
            if (!breedChanged) return;
            var ai = GetComponent<AIController>();
            if (ai != null) ai.SetSwimming(PetBreeds.Kind(breed) == PetBreeds.Fish); // 魚用游的
            OnBreedApplied?.Invoke(breed);
        }

        /// <summary>營地寵物換了品種（例如魚要改成用游的）。</summary>
        public event System.Action<int> OnBreedApplied;

        void SetShowing(bool on)
        {
            _showing = on;
            if (on && _egg == null) Build();
            if (_pivot != null) _pivot.gameObject.SetActive(on);
            var ai = GetComponent<AIController>();
            if (ai != null) ai.SetEgg(on);
        }

        void Build()
        {
            // 蛋的大小：跟寵物圖一樣高；底部對齊寵物圖底部（本地座標）
            var petBounds = _pet.sprite != null ? _pet.sprite.bounds : new Bounds(Vector3.zero, Vector3.one);
            _pivot = new GameObject("EggPivot").transform;
            _pivot.SetParent(transform, false);
            _pivot.localPosition = new Vector3(petBounds.center.x, petBounds.min.y, 0f);

            var go = new GameObject("Egg");
            go.transform.SetParent(_pivot, false);
            _egg = go.AddComponent<SpriteRenderer>();
            _egg.sprite = eggSprite;
            if (eggSprite == null) return;
            var eb = eggSprite.bounds;
            float scale = petBounds.size.y * 0.8f / Mathf.Max(0.0001f, eb.size.y);
            go.transform.localScale = new Vector3(scale, scale, 1f);
            go.transform.localPosition = new Vector3(-eb.center.x * scale, -eb.min.y * scale, 0f);
        }
    }
}
