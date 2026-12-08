using System.Collections.Generic;
using UnityEngine;

namespace BlockPet.Decoration
{
    /// <summary>
    /// 水族館背景的小魚群（2026-11-15，使用者提供 docs/aquarium/aquarium_fish_preview.mp4）：
    /// 幾群混色小魚一直橫著游過畫面，每條魚在兩張圖（_1、_2）之間交替，像在擺尾。
    /// 只是背景：點不到、不擋家具和寵物（畫在背景的排序圖層、背景上面一層），只有營地背景是 aquarium 時才出現。
    /// 掛在 MainRoomBackground_world（CampBackground 同一個物件）。
    /// </summary>
    public class AquariumFishSchool : MonoBehaviour
    {
        public const string SceneId = "aquarium";

        [Tooltip("兩張一組：每種顏色的 _1、_2（照順序排：blue_1, blue_2, orange_1, orange_2…）")]
        [SerializeField] Sprite[] frames;
        [SerializeField] int schools = 4;
        [SerializeField] int minFish = 4, maxFish = 7;
        [Tooltip("每秒換幾格（兩張圖交替）")]
        [SerializeField] float fps = 6f;
        [Tooltip("一條魚的世界寬度")]
        [SerializeField] float fishWidth = 0.22f;
        [SerializeField] float minSpeed = 0.35f, maxSpeed = 0.7f;
        [Tooltip("魚群游的高度（世界座標 y）：水面以下、海草頂以上（bg_aquarium.png 約 y 450～1150 px）")]
        [SerializeField] float minY = -0.9f, maxY = 2.5f;

        class Fish { public SpriteRenderer sr; public int color; public Vector2 offset; public float phase; }
        class School { public Transform root; public List<Fish> fish = new List<Fish>(); public float speed; public int dir; public float bob; }

        readonly List<School> _schools = new List<School>();
        Transform _holder;
        SpriteRenderer _bg;
        bool _active;

        void Awake() => _bg = GetComponent<SpriteRenderer>();

        void Update()
        {
            var dm = DecorationManager.Instance;
            var fb = FirebaseManager.Instance;
            bool on = dm != null && dm.SceneId == SceneId && !(fb != null && fb.IsFirstEgg) && frames != null && frames.Length >= 2;
            if (on != _active) SetActive(on);
            if (!_active) return;

            var cam = Camera.main;
            float halfW = cam != null ? cam.orthographicSize * cam.aspect : 2.3f;
            float t = Time.time;
            foreach (var s in _schools)
            {
                var p = s.root.position;
                p.x += s.dir * s.speed * Time.deltaTime;
                p.y += Mathf.Sin(t * 0.7f + s.bob) * 0.06f * Time.deltaTime;
                if ((s.dir > 0 && p.x > halfW + 1.2f) || (s.dir < 0 && p.x < -halfW - 1.2f)) Respawn(s, halfW, false);
                else s.root.position = p;

                foreach (var f in s.fish)
                {
                    int frame = (int)((t + f.phase) * fps) & 1;
                    f.sr.sprite = frames[Mathf.Min(frames.Length - 1, f.color * 2 + frame)];
                    f.sr.transform.localPosition = new Vector3(f.offset.x, f.offset.y + Mathf.Sin(t * 2f + f.phase * 6f) * 0.02f, 0f);
                }
            }
        }

        void SetActive(bool on)
        {
            _active = on;
            if (on && _holder == null) Build();
            if (_holder != null) _holder.gameObject.SetActive(on);
        }

        void Build()
        {
            _holder = new GameObject("AquariumFish").transform;
            var cam = Camera.main;
            float halfW = cam != null ? cam.orthographicSize * cam.aspect : 2.3f;
            for (int i = 0; i < schools; i++)
            {
                var s = new School { root = new GameObject("School" + i).transform };
                s.root.SetParent(_holder, false);
                _schools.Add(s);
                Respawn(s, halfW, true);
            }
        }

        /// <summary>魚群出界：從另一側、換個高度、換一組魚再進來（第一次放在畫面裡隨機位置）。</summary>
        void Respawn(School s, float halfW, bool first)
        {
            foreach (var f in s.fish) Destroy(f.sr.gameObject);
            s.fish.Clear();
            s.dir = Random.value < 0.5f ? 1 : -1;
            s.speed = Random.Range(minSpeed, maxSpeed);
            s.bob = Random.value * 10f;
            float x = first ? Random.Range(-halfW, halfW) : -s.dir * (halfW + 1.0f);
            s.root.position = new Vector3(x, Random.Range(minY, maxY), 0f);

            int colors = frames.Length / 2;
            int n = Random.Range(minFish, maxFish + 1);
            for (int i = 0; i < n; i++)
            {
                var go = new GameObject("Fish");
                go.transform.SetParent(s.root, false);
                var sr = go.AddComponent<SpriteRenderer>();
                if (_bg != null) sr.sortingLayerID = _bg.sortingLayerID;
                sr.sortingOrder = (_bg != null ? _bg.sortingOrder : 0) + 1;
                sr.flipX = s.dir < 0; // 圖是往右游
                var f = new Fish
                {
                    sr = sr,
                    color = Random.Range(0, Mathf.Max(1, colors)),
                    offset = new Vector2(Random.Range(-0.45f, 0.45f), Random.Range(-0.22f, 0.22f)),
                    phase = Random.value,
                };
                sr.sprite = frames[Mathf.Min(frames.Length - 1, f.color * 2)];
                float w = sr.sprite != null ? sr.sprite.bounds.size.x : 1f;
                float scale = fishWidth * Random.Range(0.85f, 1.15f) / Mathf.Max(0.0001f, w);
                go.transform.localScale = new Vector3(scale, scale, 1f);
                s.fish.Add(f);
            }
        }
    }
}
