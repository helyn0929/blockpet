using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 寵物進化進度（2026-10-29 定案）：集滿 <see cref="EvolveTarget"/> 張照片就「可進化」，
/// 從空間的第一張照片開始算（空間裡每個人餵的都算），集滿後停在滿格，等進化系統（開發順序第 10 步）做好再處理。
/// 以前的佔位寫法「集滿就隨機換一種寵物、進度歸零」已拿掉；房間裡舊的 startingPhotoCount 會被歸零（之前的照片要算）。
/// startingPhotoCount 留著給之後進化／換寵物時用。
/// </summary>
public class PetCollectionManager : MonoBehaviour
{
    public static PetCollectionManager Instance;

    static string PrefsPetIndex => $"PetCollection_PetIndex_{SaveManager.Instance?.CurrentRoomId ?? ""}";
    static string PrefsStartingCount => $"PetCollection_StartingCount_{SaveManager.Instance?.CurrentRoomId ?? ""}";

    /// <summary>集滿幾張照片可以進化（每種寵物都一樣）。</summary>
    public const int EvolveTarget = 100;

    static int GetTargetAmountForPet(int petIndex) => EvolveTarget;

    [Header("UI")]
    [SerializeField] Slider progressSlider;
    [SerializeField] TextMeshProUGUI progressPercentText;
    [SerializeField] TextMeshProUGUI progressCountText;
    [SerializeField] TextMeshProUGUI petNameText;

    int currentPetIndex;
    int startingPhotoCount;

    public int CurrentPetIndex => currentPetIndex;
    public int StartingPhotoCount => startingPhotoCount;

    /// <summary>目前寵物的收集進度（0～100），給新版頂部狀態欄的進化條用。</summary>
    public float ProgressPercent => DebugPalette != null ? Mathf.Clamp(Sum(DebugPalette), 0, 100)
        : TargetAmount > 0 ? Mathf.Clamp(100f * CurrentProgress / TargetAmount, 0f, 100f) : 0f;

    // ─── 進化（設計文件 5.17 ④-2，2026-11-14）────────────────────────

    /// <summary>（測試用，BlockPet/Debug/進化）假的五色張數：設了就用它當進化條和進化判定，不存檔、只在這台手機。</summary>
    public static int[] DebugPalette;
    /// <summary>（測試用）假的最後餵的類別；-1＝取張數最多的那類。</summary>
    public static int DebugLastFed = -1;

    static int Sum(int[] p) { int s = 0; if (p != null) foreach (var v in p) s += Mathf.Max(0, v); return s; }

    /// <summary>目前主角的 petId（多寵物，2026-12-07）。</summary>
    static string MainPetId => FirebaseManager.Instance != null ? FirebaseManager.Instance.MainPetId : BlockPet.Feed.PetRosterRules.LegacyPetId;

    /// <summary>
    /// 這隻寵物的照片（2026-12-07 多寵物）：有記 pet 的看 pet；沒記的舊照片只算舊營地的第一隻、從 startingPhotoCount 那張開始。
    /// </summary>
    public static System.Collections.Generic.List<PhotoMeta> PhotosOf(System.Collections.Generic.IList<PhotoMeta> photos, string petId, int legacyStart)
    {
        var list = new System.Collections.Generic.List<PhotoMeta>();
        if (photos == null) return list;
        for (int i = 0; i < photos.Count; i++)
            if (photos[i] != null && BlockPet.Feed.PetRosterRules.PhotoBelongs(photos[i].pet, i, petId, legacyStart)) list.Add(photos[i]);
        return list;
    }

    System.Collections.Generic.List<PhotoMeta> MyPhotos() =>
        PhotosOf(SaveManager.Instance != null ? SaveManager.Instance.data?.photos : null, MainPetId, startingPhotoCount);

    /// <summary>這隻寵物全部照片的類別（2026-12-07：不進化可以一直累積，進化時用全部照片算）。</summary>
    System.Collections.Generic.List<string> PhotoCategories()
    {
        var list = new System.Collections.Generic.List<string>();
        foreach (var p in MyPhotos()) list.Add(p?.category);
        return list;
    }

    /// <summary>這隻寵物的第一張照片（養了幾天用）；沒有是 null。</summary>
    public PhotoMeta FirstPhoto()
    {
        var mine = MyPhotos();
        return mine.Count > 0 ? mine[0] : null;
    }

    /// <summary>這隻寵物已經餵了幾張（最多 100，進化條的長度）。</summary>
    public int FedCount => DebugPalette != null ? Mathf.Min(EvolveTarget, Sum(DebugPalette)) : Mathf.Min(EvolveTarget, CurrentProgress);

    /// <summary>進化調色盤：這隻寵物全部照片各類幾張（順序同 PetPreferences.Categories；2026-12-07 不再只算前 100 張）。</summary>
    public int[] Palette() => DebugPalette != null ? (int[])DebugPalette.Clone()
        : BlockPet.Feed.EvolutionRules.Palette(PhotoCategories(), 0, int.MaxValue);

    /// <summary>算進調色盤的最後一張是哪一類（主色一樣多時用）。</summary>
    public int LastFed()
    {
        if (DebugPalette == null) return BlockPet.Feed.EvolutionRules.LastFedCategory(PhotoCategories(), 0, int.MaxValue);
        if (DebugLastFed >= 0) return DebugLastFed;
        int best = 0;
        for (int i = 1; i < DebugPalette.Length; i++) if (DebugPalette[i] > DebugPalette[best]) best = i;
        return best;
    }

    /// <summary>這隻寵物進化過了沒（營地共用的 Rooms/{營地}/evolution）。</summary>
    public static bool IsEvolved => FirebaseManager.Instance != null && FirebaseManager.Instance.CurrentEvolution != null;

    /// <summary>
    /// 進化條各色段（0～100，加起來＝ProgressPercent）：目前這隻寵物開始後餵的照片，依辨識類別分段。
    /// categories 是色段順序；辨識前的舊照片沒有類別，算在第一段（和以前整段一色一樣）。
    /// </summary>
    public float[] EnergyByCategory(System.Collections.Generic.IList<string> categories)
    {
        if (DebugPalette != null)
        {
            var r = new float[categories.Count];
            for (int i = 0; i < categories.Count; i++)
            {
                int k = System.Array.IndexOf(BlockPet.Feed.PetPreferences.Categories, categories[i]);
                r[i] = k >= 0 && k < DebugPalette.Length ? DebugPalette[k] : 0f;
            }
            return r;
        }
        return EnergyFromCounts(Palette(), categories);
    }

    /// <summary>五類張數（PetPreferences.Categories 順序）→ 進化條色段（categories 順序；滿 100 張後照佔比，EvolutionRules.BarFill）。</summary>
    static float[] EnergyFromCounts(int[] counts, System.Collections.Generic.IList<string> categories)
    {
        var fill = BlockPet.Feed.EvolutionRules.BarFill(counts, EvolveTarget);
        var r = new float[categories.Count];
        for (int i = 0; i < categories.Count; i++)
        {
            int k = System.Array.IndexOf(BlockPet.Feed.PetPreferences.Categories, categories[i]);
            if (k >= 0 && k < fill.Length) r[i] += fill[k];
        }
        // 辨識前的舊照片沒有類別：BarFill 算在第一類（美食），和以前一樣
        return r;
    }

    /// <summary>任一空間的進化條色段（選擇空間轉盤用）：照片清單、這隻寵物從第幾張開始算、寵物種類。</summary>
    /// <summary>
    /// 別的營地的進化條（封面轉盤用）：和目前營地同一套算法——只算主角（petId）的照片、滿 100 張後照佔比。
    /// </summary>
    public static float[] EnergyForPet(System.Collections.Generic.IList<PhotoMeta> photos, string petId, int legacyStart,
                                       System.Collections.Generic.IList<string> categories)
    {
        var cats = new System.Collections.Generic.List<string>();
        foreach (var p in PhotosOf(photos, string.IsNullOrEmpty(petId) ? BlockPet.Feed.PetRosterRules.LegacyPetId : petId, legacyStart))
            cats.Add(p?.category);
        return EnergyFromCounts(BlockPet.Feed.EvolutionRules.Palette(cats, 0, int.MaxValue), categories);
    }

    public static float[] EnergyFor(System.Collections.Generic.IList<PhotoMeta> photos, int startingPhotoCount, int petIndex,
                                    System.Collections.Generic.IList<string> categories)
    {
        var result = new float[categories.Count];
        int target = GetTargetAmountForPet(petIndex);
        if (photos == null || target <= 0 || result.Length == 0) return result;
        float each = 100f / target;
        float sum = 0f;
        for (int i = Mathf.Max(0, startingPhotoCount); i < photos.Count && sum < 100f; i++)
        {
            int c = photos[i] != null && !string.IsNullOrEmpty(photos[i].category) ? categories.IndexOf(photos[i].category) : -1;
            float add = Mathf.Min(each, 100f - sum);
            result[c >= 0 ? c : 0] += add;
            sum += add;
        }
        return result;
    }

    int CurrentPhotoCount => SaveManager.Instance != null && SaveManager.Instance.data?.photos != null
        ? SaveManager.Instance.data.photos.Count
        : 0;

    int CurrentProgress => DebugPalette != null ? Sum(DebugPalette) : MyPhotos().Count;
    int TargetAmount => GetTargetAmountForPet(currentPetIndex);

    void Awake()
    {
        if (Instance != null)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        // Keep under a Canvas so progress slider / TMP still render. DontDestroyOnLoad + SetParent(null) breaks Screen Space UI.
        Canvas hostCanvas = GetComponentInParent<Canvas>();
        if (hostCanvas != null)
            transform.SetParent(hostCanvas.transform, false);
        else
        {
            Canvas any = FindObjectOfType<Canvas>();
            if (any != null)
                transform.SetParent(any.transform, false);
            else if (transform.parent != null)
                transform.SetParent(null);
        }
        // No DontDestroyOnLoad: the game is a single scene (Feed.unity) and this object must stay
        // under the Canvas to render, so the call only produced a "root GameObjects" warning.

        // Load persisted state first so album progress continues after restart
        LoadFromPlayerPrefs();
        EnsureValidState();
        RefreshAllUI();
    }

    void Start()
    {
        // Re-validate after SaveManager has loaded so CurrentPhotoCount is correct; save if state changed
        EnsureValidState();
        RefreshAllUI();
    }

    void OnEnable()
    {
        SaveManager.OnPhotoSaved += OnPhotoSaved;
        SaveManager.OnBeforeRoomSwitch += SaveToPlayerPrefs;
        SaveManager.OnRoomSwitched += OnRoomChanged;
    }

    void OnDisable()
    {
        SaveManager.OnPhotoSaved -= OnPhotoSaved;
        SaveManager.OnBeforeRoomSwitch -= SaveToPlayerPrefs;
        SaveManager.OnRoomSwitched -= OnRoomChanged;
    }

    void OnRoomChanged()
    {
        LoadFromPlayerPrefs();
        EnsureValidState();
        RefreshAllUI();
    }

    /// <summary>Called by FirebaseManager when Firebase pet state arrives for this room.</summary>
    public void ApplyRoomPetState(int petIndex, int startingCount)
    {
        currentPetIndex = petIndex;
        startingPhotoCount = startingCount;
        EnsureValidState();
        SaveToPlayerPrefs();
        RefreshAllUI();
    }

    void LoadFromPlayerPrefs()
    {
        currentPetIndex = PlayerPrefs.GetInt(PrefsPetIndex, 0);
        startingPhotoCount = PlayerPrefs.GetInt(PrefsStartingCount, 0);
    }

    /// <summary>Call whenever currentPetIndex or startingPhotoCount change so progress persists after restart.</summary>
    void SaveToPlayerPrefs()
    {
        PlayerPrefs.SetInt(PrefsPetIndex, currentPetIndex);
        PlayerPrefs.SetInt(PrefsStartingCount, startingPhotoCount);
        PlayerPrefs.Save();
    }

    /// <summary>
    /// 進化條從哪一張照片開始算：
    /// - 第一代（petState.genStartAt＝0）：從營地第一張照片算；舊的佔位邏輯留下的 startingPhotoCount 歸零，並寫回房間讓大家一致。
    /// - 送寵物出發後的下一代（2026-12-04）：從這一代開始的時間（伺服器毫秒）之後的照片算；
    ///   每支手機用自己的相簿算起點（照片順序可能不同，用時間比用第幾張準），不寫回房間。
    /// </summary>
    void EnsureValidState()
    {
        long genStart = FirebaseManager.Instance != null ? FirebaseManager.Instance.GenerationStartAt : 0;
        int want = genStart > 0 ? StartIndexFor(genStart) : 0;
        if (startingPhotoCount == want) return;
        startingPhotoCount = want;
        SaveToPlayerPrefs();
        if (genStart <= 0) PublishToRoomIfShared();
    }

    /// <summary>相簿裡比 startMs（伺服器毫秒）早的照片有幾張＝這一代從第幾張開始算。</summary>
    static int StartIndexFor(long startMs)
    {
        var photos = SaveManager.Instance != null ? SaveManager.Instance.data?.photos : null;
        if (photos == null) return 0;
        int n = 0;
        foreach (var p in photos)
        {
            if (p == null || !System.DateTime.TryParse(p.timestamp, out var dt)) continue;
            long ms = new System.DateTimeOffset(dt.ToUniversalTime()).ToUnixTimeMilliseconds();
            if (ms < startMs) n++;
        }
        return n;
    }

    void OnPhotoSaved()
    {
        EnsureValidState(); // 下一代：舊照片晚同步下來時起點跟著調整
        RefreshAllUI();
    }

    void PublishToRoomIfShared()
    {
        if (FirebaseManager.Instance == null) return;
        if (!FirebaseManager.Instance.HasRoomPetState) return;
        FirebaseManager.Instance.PublishRoomPetProgress(currentPetIndex, startingPhotoCount);
    }

    void RefreshAllUI()
    {
        int progress = CurrentProgress;
        int target = TargetAmount;

        // Slider (0–1)
        if (progressSlider != null)
        {
            progressSlider.minValue = 0f;
            progressSlider.maxValue = 1f;
            progressSlider.value = target > 0 ? Mathf.Clamp01((float)progress / target) : 0f;
        }

        // Percentage
        if (progressPercentText != null)
        {
            float pct = target > 0 ? (100f * progress / target) : 0f;
            progressPercentText.text = $"{Mathf.FloorToInt(pct)}%";
        }

        // Progress count e.g. "3 / 10"
        if (progressCountText != null)
            progressCountText.text = $"{progress} / {target}";

        // 品種名（PetBreeds）；換品種時馬上更新
        if (petNameText != null)
            petNameText.text = GetPetDisplayName(currentPetIndex);
    }

    /// <summary>目前寵物的名字：空間資訊裡取的名字優先（全空間共用）；還沒取名才用預設的種類名。</summary>
    public string GetPetDisplayName()
    {
        string named = FirebaseManager.Instance != null ? FirebaseManager.Instance.CurrentPetName : null;
        if (!string.IsNullOrEmpty(named)) return named;
        // 蛋還沒開：不要先說出品種（2026-11-15，用轉盤的「新蛋」標籤）
        if (FirebaseManager.Instance != null && FirebaseManager.Instance.IsEgg) return "新蛋";
        return GetPetDisplayName(currentPetIndex);
    }

    static string GetPetDisplayName(int petIndex)
    {
        return BlockPet.Feed.PetBreeds.Name(petIndex); // 品種名（2026-11-15）
    }
}
