using UnityEngine;
using UnityEngine.UI;
using TMPro;
using BlockPet.Home;

public enum CameraState { Idle, Preview, Frozen }

public class CameraController : MonoBehaviour
{
    [Header("UI")]
    public RawImage cameraPreview;
    public Button mainButton;
    public TMP_Text buttonText;
    [Tooltip("Album page/panel to hide when opening camera (avoids Album showing over Camera).")]
    public GameObject albumPanel;
    [Tooltip("When set, opening the camera returns UI to Home (closes Chat/Album pages).")]
    [SerializeField] PageManager pageManager;
    [Tooltip("Camera preview panel to show when opening camera; optional.")]
    public GameObject cameraPreviewPanel;

    [Header("Settings")]
    public FeedController feedController;
    public PetHealthManager healthManager;

    WebCamTexture webcamTexture;
    Texture2D capturedPhoto;
    CameraState state = CameraState.Idle;
    bool isFrontCamera;

    Quaternion _previewBaseRotation = Quaternion.identity;
    Vector3 _previewBaseScale = Vector3.one;

    // 鏡頭（設計文件 5.27 的 2026-12-11 改版）：倍率照手機實際有的鏡頭（CameraLensRules）。
    // 點按鈕／放開手指才切實體鏡頭；縮放中用目前的鏡頭數字縮放（裁切中間的正方形，預覽和照片一樣）。
    float _zoom = 1f;
    CamLens _lens = CamLens.Wide;
    bool _fisheye;
    float _pinchDist = -1f;

    // 切鏡頭：先把最後一格畫面停在框裡，開新鏡頭，新鏡頭有畫面才換上、再關舊的；
    // 手機不能同時開兩顆的話，等一下就先關舊的再試一次（停格，不黑畫面）。
    readonly LensSwitchGate _gate = new LensSwitchGate();
    WebCamTexture _pending;
    RenderTexture _freeze;
    float _pendingSince;
    bool _retried;
    const float ParallelWait = 1f; // 新舊同時開等這麼久還沒畫面，就先關舊的

    /// <summary>【未定，暫用】魚眼開關（設計文件 5.27 的 2026-12-11 改版）：新設計沒有，暫時拿掉；
    /// 拿掉期間相機一律當作魚眼關，手機上存的設定不動（2026-12-11 使用者決定）。</summary>
    public const bool FisheyeSwitchShown = false;

    /// <summary>目前倍率（0.5～最大）。</summary>
    public float Zoom => _zoom;
    /// <summary>正在兩指縮放。</summary>
    public bool IsPinching => _pinchDist > 0f;
    /// <summary>切鏡頭中（縮放鈕不能點）。</summary>
    public bool IsSwitchingLens => _gate.IsBusy(Time.unscaledTime);
    /// <summary>目前這一邊（前／後）有哪些鏡頭。</summary>
    public CamLensSet LensSet => isFrontCamera ? CameraLenses.Get().frontSet : CameraLenses.Get().back;

    /// <summary>魚眼；開關藏起來時一律關。設定照樣記在 PlayerPrefs，開關放回來時沿用。</summary>
    public bool Fisheye
    {
        get => FisheyeSwitchShown && _fisheye;
        set
        {
            _fisheye = value;
            PlayerPrefs.SetInt(BlockPet.UI.FisheyeImage.PrefsCameraFisheye, value ? 1 : 0);
            PlayerPrefs.Save();
            ApplyFisheye();
        }
    }

    /// <summary>點縮放鈕：跳到那顆鏡頭的倍率（切鏡頭中不能點）。</summary>
    public void PickPreset(int index)
    {
        if (state != CameraState.Preview || IsSwitchingLens || _pending != null) return;
        var presets = CameraLensRules.Presets(LensSet);
        if (index < 0 || index >= presets.Length) return;
        _zoom = presets[index];
        SwitchLensIfNeeded();
        ApplyZoom();
    }

    void SetZoom(float z)
    {
        _zoom = CameraLensRules.ClampZoom(LensSet, z);
        ApplyZoom();
    }

    /// <summary>預覽只顯示中間的正方形（再依數字縮放縮小）；停格和拍好的照片顯示整張。</summary>
    void ApplyZoom()
    {
        if (cameraPreview == null) return;
        if (state == CameraState.Frozen || cameraPreview.texture != webcamTexture || webcamTexture == null)
        {
            return; // 停格（拍好、切鏡頭中）：方向和裁切維持預覽那樣，畫面才不會跳

        }
        var uv = CameraLensRules.PreviewUv(webcamTexture.width, webcamTexture.height, CameraLensRules.Digital(LensSet, _lens, _zoom));
        cameraPreview.uvRect = new Rect(uv.x, uv.y, uv.w, uv.h);
    }

    void ApplyFisheye()
    {
        if (cameraPreview != null) BlockPet.UI.FisheyeImage.Set(cameraPreview, Fisheye);
    }

    /// <summary>兩指縮放：兩指距離的比例乘上倍率；縮放中不切鏡頭，放開手指才切。</summary>
    void UpdatePinch()
    {
        if (Input.touchCount != 2)
        {
            if (_pinchDist > 0f) { _pinchDist = -1f; SwitchLensIfNeeded(); }
            return;
        }
        float d = Vector2.Distance(Input.GetTouch(0).position, Input.GetTouch(1).position);
        if (_pinchDist > 0f && d > 1f) SetZoom(_zoom * d / _pinchDist);
        _pinchDist = d;
    }

    /// <summary>When true, CameraUIManager handles all button labels and cooldown display.</summary>
    [HideInInspector] public bool uiManagedExternally;

    public CameraState CurrentState => state;
    public bool IsFrontCamera => isFrontCamera;

    void Awake()
    {
        if (pageManager == null)
            pageManager = FindObjectOfType<PageManager>();

        if (albumPanel == null)
        {
            var go = GameObject.Find("AlbumPage") ?? GameObject.Find("AlbumPanel");
            if (go != null) albumPanel = go;
        }
        if (cameraPreviewPanel == null && cameraPreview != null && cameraPreview.gameObject != null)
            cameraPreviewPanel = cameraPreview.gameObject;

        _fisheye = PlayerPrefs.GetInt(BlockPet.UI.FisheyeImage.PrefsCameraFisheye, 0) == 1;

        // 取景框＋框裡的縮放鈕（取代舊的鏡頭列）；預覽搬進框裡，方向從頭算
        var vf = GetComponent<CameraViewfinder>();
        if (vf == null) vf = gameObject.AddComponent<CameraViewfinder>();
        vf.Init(this, cameraPreview);
        _previewBaseRotation = Quaternion.identity;
        _previewBaseScale = Vector3.one;
    }

    void Start()
    {
        ClearOtherPanelsBeforeCamera();
        if (cameraPreview != null && cameraPreview.gameObject != null)
            cameraPreview.gameObject.SetActive(false);
        if (buttonText != null) buttonText.text = "Camera";
    }

    void OnDisable()
    {
        ReleaseCamera();
    }

    void OnDestroy()
    {
        ReleaseCamera();
    }

    void ReleaseCamera()
    {
        ResetFlow();
    }

    /// <summary>Hides album and other panels so they don't overlap the camera. Call before opening camera.</summary>
    public void ClearOtherPanelsBeforeCamera()
    {
        if (pageManager != null)
            pageManager.ShowHomePage();
        else if (albumPanel != null)
            albumPanel.SetActive(false);
        if (cameraPreviewPanel != null) cameraPreviewPanel.SetActive(false);
    }

    void Update()
    {
        UpdatePendingSwitch();

        // iOS/Android: sensor buffer is often sideways; WebCamTexture reports how much to rotate the preview.
        if (state == CameraState.Preview && webcamTexture != null && cameraPreview != null && cameraPreview.texture == webcamTexture)
        {
            ApplyWebcamPreviewOrientation();
            ApplyZoom();
        }
        if (state == CameraState.Preview) UpdatePinch();
        else _pinchDist = -1f;

        // 只有在 Idle 狀態時，才檢查並顯示冷卻倒數
        if (state == CameraState.Idle && !uiManagedExternally)
        {
            UpdateCooldownDisplay();
        }
    }

    /// <summary>
    /// Aligns RawImage with <see cref="WebCamTexture.videoRotationAngle"/> and <see cref="WebCamTexture.videoVerticallyMirrored"/> (required on most phones, especially iOS).
    /// 存照片時用同一套轉法（CameraLensRules.SourcePixel），看到什麼存什麼。
    /// </summary>
    void ApplyWebcamPreviewOrientation()
    {
        if (cameraPreview == null || webcamTexture == null)
            return;

        var rt = cameraPreview.rectTransform;
        float angle = webcamTexture.videoRotationAngle;
        rt.localRotation = _previewBaseRotation * Quaternion.AngleAxis(-angle, Vector3.forward);

        Vector3 s = _previewBaseScale;
        if (webcamTexture.videoVerticallyMirrored)
            s.y *= -1f;
        rt.localScale = s;
    }

    void ResetPreviewOrientation()
    {
        if (cameraPreview == null)
            return;
        var rt = cameraPreview.rectTransform;
        rt.localRotation = _previewBaseRotation;
        rt.localScale = _previewBaseScale;
    }

    // 冷卻檢查（與手牌共用，見 PhotoCooldown）
    void UpdateCooldownDisplay()
    {
        if (buttonText == null || mainButton == null) return;

        if (PhotoCooldown.IsActive)
        {
            mainButton.interactable = false;
            buttonText.text = PhotoCooldown.RemainingText;
        }
        else
        {
            mainButton.interactable = true;
            buttonText.text = "Camera";
        }
    }

    public void OnMainButtonPressed()
    {
        if (uiManagedExternally) return;

        switch (state)
        {
            case CameraState.Idle: StartCamera(); break;
            case CameraState.Preview: TakePhoto(); break;
            case CameraState.Frozen: FeedPhoto(); break;
        }
    }

    public void StartCamera()
    {
        ClearOtherPanelsBeforeCamera();
        if (pageManager == null && albumPanel != null) albumPanel.SetActive(false);
        if (cameraPreviewPanel != null) cameraPreviewPanel.SetActive(true);

        _zoom = 1f;
        _lens = CamLens.Wide;
        StopAll();
        CameraLenses.Refresh();
        webcamTexture = Open(isFrontCamera, _lens);
        if (cameraPreview != null)
        {
            cameraPreview.texture = webcamTexture;
            ResetPreviewOrientation();
        }

        if (cameraPreview != null && cameraPreview.gameObject != null)
            cameraPreview.gameObject.SetActive(true);
        state = CameraState.Preview;
        ApplyZoom();
        ApplyFisheye();
        if (buttonText != null) buttonText.text = "Shot";
    }

    /// <summary>翻轉前後鏡頭（切鏡頭中不能按）；翻轉時倍率回到 1×。</summary>
    public void SwitchCamera()
    {
        if (state != CameraState.Preview || IsSwitchingLens || _pending != null) return;
        isFrontCamera = !isFrontCamera;
        _zoom = 1f;
        BeginSwitch(CamLens.Wide);
    }

    /// <summary>倍率對應的實體鏡頭和目前的不一樣就切（點按鈕、放開手指時）。</summary>
    void SwitchLensIfNeeded()
    {
        if (state != CameraState.Preview || isFrontCamera) return;
        var want = CameraLensRules.LensFor(LensSet, _zoom);
        if (want == _lens) return;
        var lenses = CameraLenses.Get();
        if (lenses.NameFor(false, want) == lenses.NameFor(false, _lens)) { _lens = want; return; } // 同一顆，不用切
        BeginSwitch(want);
    }

    void BeginSwitch(CamLens lens)
    {
        if (_pending != null || !_gate.TryBegin(Time.unscaledTime)) return;

        // 停在最後一格：把目前畫面拷一份顯示（方向、裁切照舊）
        if (webcamTexture != null && webcamTexture.width > 16 && cameraPreview != null) FreezeFrame();

        _lens = lens;
        _pending = Open(isFrontCamera, lens);
        _pendingSince = Time.unscaledTime;
        _retried = false;
    }

    /// <summary>新鏡頭有畫面才換上、再關舊的；同時開不了就先關舊的重試；再不行逾時後也換上，不會卡住。</summary>
    void UpdatePendingSwitch()
    {
        if (_pending == null) return;
        bool ready = _pending.isPlaying && _pending.width > 16 && _pending.didUpdateThisFrame;
        if (!ready && !_retried && Time.unscaledTime - _pendingSince > ParallelWait)
        {
            _retried = true;
            if (webcamTexture != null) { webcamTexture.Stop(); webcamTexture = null; }
            _pending.Stop();
            _pending.Play();
            return;
        }
        if (!ready && _gate.IsBusy(Time.unscaledTime)) return;

        if (webcamTexture != null && webcamTexture != _pending) webcamTexture.Stop();
        webcamTexture = _pending;
        _pending = null;
        _gate.Finish();
        if (state == CameraState.Preview && cameraPreview != null)
        {
            cameraPreview.texture = webcamTexture;
            ApplyWebcamPreviewOrientation();
            ApplyZoom();
        }
        // 切換中又縮放到別顆鏡頭的範圍
        if (!IsPinching) SwitchLensIfNeeded();
    }

    WebCamTexture Open(bool front, CamLens lens)
    {
        string deviceName = CameraLenses.Get().NameFor(front, lens);
        var tex = string.IsNullOrEmpty(deviceName) ? new WebCamTexture() : new WebCamTexture(deviceName);
        tex.Play();
        return tex;
    }

    void StopAll()
    {
        if (_pending != null) { _pending.Stop(); _pending = null; }
        if (webcamTexture != null) { webcamTexture.Stop(); webcamTexture = null; }
        _gate.Finish();
    }

    /// <summary>把相機目前這一格拷進 _freeze 顯示；預覽的旋轉、翻轉、裁切都不動，所以停格看起來和預覽一模一樣。</summary>
    void FreezeFrame()
    {
        if (_freeze == null || _freeze.width != webcamTexture.width || _freeze.height != webcamTexture.height)
        {
            if (_freeze != null) _freeze.Release();
            _freeze = new RenderTexture(webcamTexture.width, webcamTexture.height, 0, RenderTextureFormat.ARGB32);
        }
        Graphics.Blit(webcamTexture, _freeze);
        if (cameraPreview != null) cameraPreview.texture = _freeze;
    }

    /// <summary>拍下；切鏡頭中（停格）不能拍，回 false。</summary>
    public bool TakePhoto()
    {
        if (webcamTexture == null || _pending != null || webcamTexture.width <= 16) return false;
        // 拍下的照片＝取景框裡看到的正方形（含數字縮放），和預覽一樣旋轉／翻轉（魚眼不套進照片，存原圖）
        int w = webcamTexture.width, h = webcamTexture.height;
        CameraLensRules.SquareCrop(w, h, CameraLensRules.Digital(LensSet, _lens, _zoom), out int x0, out int y0, out int n);
        // 2026-12-11：拍好後畫面不能翻轉。停格顯示拷下來的那一格（和預覽同一套方向、裁切），
        // 照片也從同一格讀（顯卡上的方向和畫面一致），不直接用 webcamTexture.GetPixels32。
        FreezeFrame();
        var prevActive = RenderTexture.active;
        RenderTexture.active = _freeze;
        var frame = new Texture2D(w, h, TextureFormat.RGBA32, false);
        frame.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
        frame.Apply(false);
        RenderTexture.active = prevActive;
        var src = frame.GetPixels32();
        Destroy(frame);
        var dst = new Color32[n * n];
        int angle = webcamTexture.videoRotationAngle;
        bool mirrored = webcamTexture.videoVerticallyMirrored;
        for (int oy = 0; oy < n; oy++)
            for (int ox = 0; ox < n; ox++)
            {
                CameraLensRules.SourcePixel(n, angle, mirrored, ox, oy, out int sx, out int sy);
                dst[oy * n + ox] = src[(y0 + sy) * w + x0 + sx];
            }
        capturedPhoto = new Texture2D(n, n, TextureFormat.RGBA32, false);
        capturedPhoto.SetPixels32(dst);
        capturedPhoto.Apply();
        state = CameraState.Frozen; // 畫面繼續顯示 _freeze（不換成 capturedPhoto），方向、裁切照預覽

        if (buttonText != null) buttonText.text = "Feed";
        return true;
    }

    /// <summary>From Frozen → Preview: restore live webcam feed so the user can retake.</summary>
    public void RetakePhoto()
    {
        if (state != CameraState.Frozen) return;

        if (webcamTexture == null || !webcamTexture.isPlaying)
        {
            StartCamera();
            return;
        }

        if (cameraPreview != null) cameraPreview.texture = webcamTexture;
        capturedPhoto = null;
        state = CameraState.Preview;
        ApplyWebcamPreviewOrientation();
        ApplyZoom();
        if (buttonText != null) buttonText.text = "Shot";
    }

    public void FeedPhoto()
    {
        // 新手導覽 ⑥ 孵蛋那張：也存一份到相機膠卷（教學① 手牌要有它），而且不啟動冷卻（2026-12-10 第三版定案）
        bool onboardingHatch = BlockPet.UI.Onboarding.OnboardingHooks.TakeHatchPhoto();
        if (onboardingHatch) FirebaseManager.SaveToCameraRoll(capturedPhoto);

        if (feedController != null)
            feedController.FeedWithPhoto(capturedPhoto, Fisheye);

        if (BlockPet.Onboarding.OnboardingRules.HatchStartsCooldown(onboardingHatch)) PhotoCooldown.Start();
        // 回心、金幣在照片存好時由 FeedSettlement 結算

        if (cameraPreview != null && cameraPreview.gameObject != null)
            cameraPreview.gameObject.SetActive(false);
        if (mainButton != null) mainButton.gameObject.SetActive(true);
        if (mainButton != null) mainButton.interactable = true;
        if (buttonText != null) buttonText.text = "Camera";
        ResetFlow();
    }

    public void ResetFlow()
    {
        StopAll();
        if (_freeze != null) { _freeze.Release(); _freeze = null; }
        if (cameraPreview != null && cameraPreview.gameObject != null)
            cameraPreview.gameObject.SetActive(false);
        ResetPreviewOrientation();
        state = CameraState.Idle;
        _zoom = 1f;
        _lens = CamLens.Wide;
        _pinchDist = -1f;
        if (cameraPreview != null) cameraPreview.uvRect = new Rect(0f, 0f, 1f, 1f);
    }

    /// <summary>True when camera is in Preview or Frozen (album should not open).</summary>
    public bool IsCameraActive()
    {
        return state == CameraState.Preview || state == CameraState.Frozen;
    }
}
