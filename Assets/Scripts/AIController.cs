using System.Collections;
using UnityEngine;
using BlockPet.Core;

public class AIController : MonoBehaviour, IEditModeFreezable
{
    public enum State { Idle, Walking }

    /// <summary>There is exactly one shared room pet — convenience accessor for systems that need
    /// to summon it (e.g. sending it to walk to a point).</summary>
    public static AIController Instance { get; private set; }

    [Header("Wander")]
    [SerializeField] float wanderRadius = 4f;

    [Header("Bounds")]
    [Tooltip("拖入 WalkableBounds 物件的 PolygonCollider2D")]
    [SerializeField] Collider2D walkableBounds;
    [Tooltip("魚游的範圍（水面以下、沙地以上；拖入 SwimBounds 的 PolygonCollider2D）")]
    [SerializeField] Collider2D swimBounds;

    [Header("Heart Level (1–5)")]
    [Tooltip("Higher level → shorter idle wait and faster movement")]
    [SerializeField, Range(1, 5)] int heartLevel = 1;

    [Header("Y-Sort")]
    [SerializeField] int sortingBase = 0;
    [SerializeField] float sortingScale = 100f;

    SpriteRenderer _sr;
    State _state = State.Idle;
    Vector3 _startPos;
    Vector3 _target;
    float _speed;
    bool _frozen;

    /// <summary>True while the pet is running a directed action (e.g. walking over to react to
    /// something) and should not be re-summoned until it finishes and calls ReleaseBusy().</summary>
    public bool IsBusy { get; private set; }

    static readonly float[] IdleMin  = { 3f, 2.5f, 2f,  1f,  0.5f };
    static readonly float[] IdleMax  = { 6f, 5f,   4f,  3f,  2f   };
    /// <summary>基本移動速度（愛心乘數 ×1.0 時，每秒幾格；2026-11-05 定：沿用原本 3 顆心的 1.5）。實際速度＝基本 × 愛心乘數（EconomyRules）。</summary>
    const float BaseSpeed = 1.5f;
    float LevelSpeed => BaseSpeed * BlockPet.Feed.EconomyRules.LevelMultiplier(heartLevel);
    bool _still;

    /// <summary>昏倒時停住不動（規格 3.2 暫用值），醒來再繼續走。</summary>
    public void SetStill(bool still) => _still = still;

    // ─── 魚用游的（2026-11-15）：位置照常走，身體另外上下浮動、左右輕擺（只是看起來，不影響目的地） ───
    bool _swimming;
    Vector3 _swimOffset;
    const float SwimBobPeriod = 2f, SwimBobAmp = 0.08f;
    const float SwimSwayPeriod = 0.8f, SwimSwayDeg = 4f;

    Collider2D ActiveBounds => _swimming && swimBounds != null ? swimBounds : walkableBounds;

    /// <summary>品種是魚：在水裡游（範圍換成 swimBounds，身體上下浮動、左右輕擺）。</summary>
    public void SetSwimming(bool on)
    {
        if (_swimming == on) return;
        transform.position -= _swimOffset;
        _swimOffset = Vector3.zero;
        transform.rotation = Quaternion.identity;
        _swimming = on;
        var b = ActiveBounds;
        if (b != null)
        {
            _startPos = b.bounds.center;
            Vector2 p = transform.position;
            if (!b.OverlapPoint(p)) { Vector2 c = b.ClosestPoint(p); transform.position = new Vector3(c.x, c.y, transform.position.z); }
        }
        _target = transform.position;
    }

    bool _egg;
    /// <summary>新空間的蛋還沒開：寵物停住不動（CampEggView；跟昏倒分開，免得愛心變化把它放開）。</summary>
    public void SetEgg(bool egg) => _egg = egg;

    /// <summary>
    /// 閒晃結束時先問一下要不要做別的事（例如走去喜歡的家具，PetFurnitureVisits）：回傳 true＝這次不自己亂走，
    /// 對方會在下一幀用 GoTo 接手。
    /// </summary>
    public System.Func<bool> TryDirectedIdle;

    void Awake()
    {
        _sr = GetComponent<SpriteRenderer>();
        Instance = this;
    }

    void OnEnable()
    {
        _startPos = transform.position;
        _target   = transform.position;
        StartCoroutine(StateMachine());
    }

    void OnDisable() => StopAllCoroutines();

    /// <summary>愛心星等 ★1～★5（PetHealthManager 依房間愛心即時設定）：越高待機越短、走越快，下一段待機／移動開始時生效。</summary>
    public void SetHeartLevel(int level) => heartLevel = Mathf.Clamp(level, 1, 5);

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public void SetEditModeFrozen(bool frozen)
    {
        _frozen = frozen;
        if (frozen)
        {
            StopAllCoroutines();
            _state = State.Idle;
            // A directed action (e.g. GoTo) was interrupted — let the caller re-issue it later.
            IsBusy = false;
        }
        else if (gameObject.activeInHierarchy)
        {
            StartCoroutine(StateMachine());
        }
    }

    // ================================================================
    //  Directed action — interrupts wandering to walk to a specific
    //  point and hand control back via a callback.
    // ================================================================

    /// <summary>
    /// Interrupts wandering and walks the pet to <paramref name="worldPos"/>. Calls
    /// <paramref name="onArrived"/> once it gets there. Does nothing if already busy —
    /// callers should keep retrying (e.g. from an Update loop) until it returns true.
    /// The caller MUST call <see cref="ReleaseBusy"/> once it's done with the pet
    /// (e.g. after an eat animation finishes) so wandering can resume.
    /// </summary>
    public bool GoTo(Vector3 worldPos, System.Action onArrived)
    {
        if (IsBusy || _frozen) return false;
        IsBusy = true;
        StopAllCoroutines();
        StartCoroutine(GoToRoutine(worldPos, onArrived));
        return true;
    }

    /// <summary>Call once a directed action (started via GoTo) is fully done, so the pet resumes wandering.</summary>
    public void ReleaseBusy()
    {
        IsBusy = false;
        if (gameObject.activeInHierarchy) StartCoroutine(StateMachine());
    }

    IEnumerator GoToRoutine(Vector3 worldPos, System.Action onArrived)
    {
        _target = new Vector3(worldPos.x, worldPos.y, transform.position.z);
        _speed  = LevelSpeed;
        _state  = State.Walking;

        while (Vector3.Distance(BasePosition, _target) > 0.05f)
            yield return null;

        _state = State.Idle;
        onArrived?.Invoke();
        // Note: IsBusy stays true — caller releases it via ReleaseBusy() once fully done.
    }

    void Update()
    {
        transform.position -= _swimOffset; // 浮動只是看起來：先拿掉再走
        _target = KeepOnScreen(_target);
        if (!_frozen && !_egg)
        {
            var kept = KeepOnScreen(transform.position);
            if (kept != transform.position) transform.position = kept;
        }
        if (!_frozen && !_still && !_egg && _state == State.Walking)
        {
            transform.position = Vector3.MoveTowards(transform.position, _target, _speed * Time.deltaTime);
            ApplyFlip();
        }
        ApplyYSort();
        if (_swimming && !_frozen)
        {
            float t = Time.time;
            _swimOffset = new Vector3(0f, Mathf.Sin(t * Mathf.PI * 2f / SwimBobPeriod) * SwimBobAmp, 0f);
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI * 2f / SwimSwayPeriod) * SwimSwayDeg);
        }
        else
        {
            _swimOffset = Vector3.zero;
            // 魚暫停（佈置等）時擺動停在歪的角度：擺正（2026-11-30 修）
            if (_swimming && transform.rotation != Quaternion.identity) transform.rotation = Quaternion.identity;
        }
        transform.position += _swimOffset;
    }

    const float ScreenMargin = 0.05f;

    /// <summary>
    /// 整隻寵物留在畫面裡（2026-11-26 使用者：寵物有時跑到畫面外只剩一半）：
    /// 用寵物圖的範圍（含浮動）算，位置太靠邊就往內推；走路的目的地也一起推，才走得到。
    /// </summary>
    Vector3 KeepOnScreen(Vector3 p)
    {
        var cam = Camera.main;
        if (cam == null || !cam.orthographic || _sr == null || _sr.sprite == null) return p;
        var b = _sr.bounds;
        Vector3 pos = transform.position;
        float left = pos.x - b.min.x, right = b.max.x - pos.x;
        float down = pos.y - b.min.y, up = b.max.y - pos.y;
        float halfH = cam.orthographicSize, halfW = halfH * cam.aspect;
        Vector3 c = cam.transform.position;
        float minX = c.x - halfW + left + ScreenMargin, maxX = c.x + halfW - right - ScreenMargin;
        float x = minX <= maxX ? Mathf.Clamp(p.x, minX, maxX) : c.x;
        // 上下：畫面邊緣，再加上狀態欄下緣、底部按鈕上緣（2026-11-30；PetWalkArea，沒顯示就只看畫面）
        float bottom = c.y - halfH + ScreenMargin, top = c.y + halfH - ScreenMargin;
        if (PetWalkArea.TopScreenY.HasValue) top = Mathf.Min(top, cam.ScreenToWorldPoint(new Vector3(0f, PetWalkArea.TopScreenY.Value, 0f)).y - ScreenMargin);
        if (PetWalkArea.BottomScreenY.HasValue) bottom = Mathf.Max(bottom, cam.ScreenToWorldPoint(new Vector3(0f, PetWalkArea.BottomScreenY.Value, 0f)).y + ScreenMargin);
        float y = BlockPet.Data.WalkLimits.ClampY(p.y, bottom, top, down, up);
        return new Vector3(x, y, p.z);
    }

    /// <summary>不含游泳上下浮動的位置（判斷走到了沒用；浮動只是看起來，2026-11-30 修：以前魚要等浮到剛好的高度才算到）。</summary>
    Vector3 BasePosition => transform.position - _swimOffset;

    IEnumerator StateMachine()
    {
        while (true)
        {
            if (_state == State.Idle)
                yield return RunIdle();
            else
                yield return RunWalking();
        }
    }

    IEnumerator RunIdle()
    {
        int lvl = Mathf.Clamp(heartLevel, 1, 5) - 1;
        yield return new WaitForSeconds(Random.Range(IdleMin[lvl], IdleMax[lvl]));
        while (_still || _egg) yield return null; // 昏倒中：不找新的目的地
        if (TryDirectedIdle != null && TryDirectedIdle()) yield break;

        Vector2 candidate = (Vector2)_startPos + Random.insideUnitCircle * wanderRadius;
        if (ActiveBounds != null)
        {
            // 最多試8次找一個在範圍內的點，找不到就用最近合法點
            bool found = false;
            for (int i = 0; i < 8; i++)
            {
                candidate = (Vector2)_startPos + Random.insideUnitCircle * wanderRadius;
                if (ActiveBounds.OverlapPoint(candidate)) { found = true; break; }
            }
            if (!found) candidate = ActiveBounds.ClosestPoint(candidate);
        }

        _target = new Vector3(candidate.x, candidate.y, transform.position.z);
        _speed  = LevelSpeed;
        _state  = State.Walking;
    }

    IEnumerator RunWalking()
    {
        while (Vector3.Distance(BasePosition, _target) > 0.05f)
            yield return null;
        _state = State.Idle;
    }

    void ApplyFlip()
    {
        float dx = _target.x - transform.position.x;
        if (dx > 0.05f)       _sr.flipX = false;
        else if (dx < -0.05f) _sr.flipX = true;
    }

    /// <summary>
    /// 寵物永遠畫在家具上面，不被家具蓋掉（2026-12-06 使用者決定）。
    /// 家具的順序是 SortOrderForY（大約 ±1000）；佈置時拿起來的家具再 +5000（RoomEditorController.LiftOrder），仍在寵物上面。
    /// </summary>
    public const int AboveFurniture = 3000;

    void ApplyYSort()
    {
        _sr.sortingOrder = SortOrderForY(transform.position.y) + AboveFurniture;
    }

    /// <summary>
    /// 前後順序（設計文件 5.28）：腳越低越前面。家具用底座最下角的高度，i + j + 寬 + 深 越大越前面。
    /// 寵物另外加 <see cref="AboveFurniture"/>，永遠在家具上面。
    /// </summary>
    public static int SortOrderForY(float worldY)
    {
        var a = Instance;
        int b = a != null ? a.sortingBase : 0;
        float k = a != null ? a.sortingScale : 100f;
        return b - Mathf.RoundToInt(worldY * k);
    }

    public State CurrentState => _state;
}
