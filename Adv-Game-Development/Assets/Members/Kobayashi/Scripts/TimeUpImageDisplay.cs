using System.Collections;
using Toufuku.Hud;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// セッション終了時に、左右のふすま画像を画面中央へスライド表示します。
/// </summary>
[DefaultExecutionOrder(-200)]
public class TimeUpImageDisplay : MonoBehaviour
{
    [Header("左右の画像")]
    [SerializeField] private Sprite leftPanelSprite;
    [SerializeField] private Sprite rightPanelSprite;

    [Header("襖の効果音")]
    [SerializeField] private AudioClip openSe;
    [SerializeField] private AudioClip closeSe;
    [SerializeField, Range(0f, 1f)] private float seVolume = 1f;

    [Header("スライド演出")]
    [SerializeField, Min(0f)] private float slideDuration = 0.8f;
    [SerializeField] private AnimationCurve slideCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [SerializeField] private Vector2 referenceResolution = new Vector2(1920f, 1080f);
    [SerializeField] private int sortingOrder = 55;

    [Header("シーン開始時の襖演出")]
    [SerializeField] private bool openOnSceneStart;
    [SerializeField, Min(0f)] private float closedHoldDuration = 0.5f;

    [Header("リザルトスコアのカウントアップ")]
    [SerializeField, Min(0f)] private float resultScoreStartDelay = 0.25f;
    [SerializeField, Min(0.05f)] private float resultScoreCountDuration = 2f;

    [Header("リザルトランク表示SE")]
    [SerializeField] private AudioClip resultLowRankRevealSe;
    [SerializeField] private AudioClip resultRankRevealSe;
    [SerializeField, Min(0f)] private float resultRankRevealDelay = 2.36f;
    [SerializeField, Range(0f, 6f)] private float resultLowRankRevealVolume = 5f;
    [SerializeField, Range(0f, 3f)] private float resultRankRevealVolume = 2.5f;

    private GameSession subscribedSession;
    private Canvas overlayCanvas;
    private Image leftPanelImage;
    private Image rightPanelImage;
    private Coroutine slideRoutine;
    private bool allowSessionStartToHidePanels;
    private ResultScreen resultScreen;
    private GameObject resultCanvasObject;
    private Text resultScoreText;
    private Coroutine resultScoreCountRoutine;
    private bool resultScoreCountStarted;
    private Coroutine resultRankSeRoutine;
    private bool resultRankSeStarted;
    private bool resultUISearchCompleted;

    private void Start()
    {
        TryFindResultScoreUI();
        // シーン側のInspector設定に加え、現在のメインゲームシーン名でも開始を判定します。
        // シーンのシリアライズ値が更新されていない場合もGameScene1では必ず開きます。
        bool shouldOpenOnSceneStart = openOnSceneStart
            || SceneManager.GetActiveScene().name == "GameScene1";

        if (shouldOpenOnSceneStart)
        {
            Debug.Log("[TimeUpImageDisplay] GameScene1の襖を開く演出を開始します。", this);
            StartCoroutine(OpenFusumaThenStartSession());
        }
        else
        {
            // GameScene1をエディターから直接再生した場合も、セッションを開始します。
            StartCoroutine(StartSessionWhenReady());
        }
    }

    private void OnEnable()
    {
        Subscribe();
    }

    private void Update()
    {
        TryFindResultScoreUI();
        // GameSessionが後から生成される場合に備えて、イベント購読だけを再試行します。
        if (subscribedSession == null)
        {
            Subscribe();
        }
    }

    // ResultScreen.Update が結果Canvasを有効にした後、描画前にスコアを0へ戻して始めます。
    private void LateUpdate()
    {
        if (resultCanvasObject == null || resultScoreText == null)
        {
            return;
        }

        if (!resultCanvasObject.activeInHierarchy)
        {
            if (resultScoreCountRoutine != null)
            {
                StopCoroutine(resultScoreCountRoutine);
                resultScoreCountRoutine = null;
            }
            resultScoreCountStarted = false;
            if (resultRankSeRoutine != null)
            {
                StopCoroutine(resultRankSeRoutine);
                resultRankSeRoutine = null;
            }
            resultRankSeStarted = false;
            return;
        }

        if (!resultScoreCountStarted && resultScreen != null)
        {
            resultScoreCountStarted = true;
            Debug.Log($"リザルトスコアのカウントアップ開始: {resultScreen.ShownEn}", this);
            resultScoreCountRoutine = StartCoroutine(CountUpResultScore(resultScreen.ShownEn));
        }

        ScheduleResultRankSe();
    }

    private void ScheduleResultRankSe()
    {
        if (resultRankSeStarted)
            return;

        if (resultScreen == null)
            resultScreen = FindAnyObjectByType<ResultScreen>();
        if (resultScreen == null)
            return;

        resultRankSeStarted = true;
        Debug.Log("リザルトランク表示SEを予約しました。", this);
        resultRankSeRoutine = StartCoroutine(PlayResultRankRevealSe());
    }

    private IEnumerator PlayResultRankRevealSe()
    {
        if (resultRankRevealDelay > 0f)
            yield return new WaitForSecondsRealtime(resultRankRevealDelay);

        if (!ResultScreen.IsShowing)
        {
            Debug.Log("リザルト画面が表示されていないため、ランクSEを再生しません。", this);
            resultRankSeRoutine = null;
            yield break;
        }

        ShrineRank shownRank = resultScreen != null ? resultScreen.ShownTitle : ShrineRank.C;
        bool isLowRank = shownRank == ShrineRank.C || shownRank == ShrineRank.B;
        float volume = isLowRank ? resultLowRankRevealVolume : resultRankRevealVolume;
        AudioClip clip = isLowRank
            ? (resultLowRankRevealSe != null
                ? resultLowRankRevealSe
                : Resources.Load<AudioClip>("小太鼓（単打）"))
            : (resultRankRevealSe != null
                ? resultRankRevealSe
                : Resources.Load<AudioClip>("soundlogo54"));
        if (clip == null)
        {
            Debug.LogWarning($"ランク {shownRank} の表示SEがInspectorにもResourcesにも見つかりません。", this);
            resultRankSeRoutine = null;
            yield break;
        }

        if (clip.loadState == AudioDataLoadState.Unloaded)
            clip.LoadAudioData();

        float loadWait = 0f;
        while (clip.loadState == AudioDataLoadState.Loading && loadWait < 2f)
        {
            loadWait += Time.unscaledDeltaTime;
            yield return null;
        }

        if (resultCanvasObject == null || !resultCanvasObject.activeInHierarchy)
        {
            resultRankSeRoutine = null;
            yield break;
        }

        if (clip.loadState != AudioDataLoadState.Loaded)
        {
            Debug.LogWarning($"リザルトランク表示SEを読み込めませんでした。状態: {clip.loadState}", this);
            resultRankSeRoutine = null;
            yield break;
        }

        GameObject audioObject = new GameObject("ResultRankRevealSEAudioSource", typeof(AudioSource));
        AudioSource audioSource = audioObject.GetComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;
        audioSource.volume = 1f;
        audioSource.PlayOneShot(clip, volume);
        Debug.Log($"リザルトランク表示SEを再生: ランク {shownRank}, {clip.name}, 音量倍率 {volume:0.00}", this);
        Destroy(audioObject, Mathf.Max(clip.length + 1f, 5f));
        resultRankSeRoutine = null;
    }

    private void TryFindResultScoreUI()
    {
        if (resultUISearchCompleted)
        {
            return;
        }

        if (resultScreen == null)
        {
            resultScreen = FindAnyObjectByType<ResultScreen>();
        }

        if (resultScreen == null)
        {
            resultUISearchCompleted = true;
            return;
        }

        if (resultCanvasObject == null)
        {
            Transform resultCanvas = resultScreen != null
                ? resultScreen.transform.Find("ResultScreenCanvas")
                : null;
            if (resultCanvas == null)
            {
                Canvas[] canvases = resultScreen != null
                    ? resultScreen.GetComponentsInChildren<Canvas>(true)
                    : FindObjectsByType<Canvas>(FindObjectsSortMode.None);
                for (int i = 0; i < canvases.Length; i++)
                {
                    if (canvases[i].name == "ResultScreenCanvas")
                    {
                        resultCanvas = canvases[i].transform;
                        break;
                    }
                }
            }
            if (resultCanvas != null)
            {
                resultCanvasObject = resultCanvas.gameObject;
            }
        }

        if (resultScoreText == null)
        {
            Transform value = resultScreen != null
                ? resultScreen.transform.Find("ResultScreenCanvas/Panel/EnValue/Text")
                : null;
            if (value != null)
            {
                resultScoreText = value.GetComponent<Text>();
            }
            if (resultScoreText == null)
            {
                Text[] texts = resultScreen != null
                    ? resultScreen.GetComponentsInChildren<Text>(true)
                    : FindObjectsByType<Text>(FindObjectsSortMode.None);
                for (int i = 0; i < texts.Length; i++)
                {
                    Transform parent = texts[i].transform.parent;
                    if (texts[i].gameObject.name == "Text" && parent != null && parent.name == "EnValue")
                    {
                        resultScoreText = texts[i];
                        break;
                    }
                }
            }
        }

        resultUISearchCompleted = resultCanvasObject != null && resultScoreText != null;
    }

    private IEnumerator CountUpResultScore(int finalScore)
    {
        finalScore = Mathf.Clamp(finalScore, 0, HudUi.MaxDisplayedScore);
        resultScoreText.text = HudUi.FormatScore(0);

        if (resultScoreStartDelay > 0f)
        {
            yield return new WaitForSecondsRealtime(resultScoreStartDelay);
        }

        float elapsed = 0f;
        while (elapsed < resultScoreCountDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / resultScoreCountDuration);
            int displayedScore = Mathf.RoundToInt(Mathf.Lerp(0f, finalScore, progress));
            resultScoreText.text = HudUi.FormatScore(displayedScore);
            yield return null;
        }

        resultScoreText.text = HudUi.FormatScore(finalScore);
        resultScoreCountRoutine = null;
        Debug.Log($"リザルトスコアのカウントアップ完了: {finalScore}", this);
    }

    private void OnDisable()
    {
        Unsubscribe();
        HideTimeUpPanels();
    }

    private void Subscribe()
    {
        if (subscribedSession != null || GameSession.Instance == null)
        {
            return;
        }

        subscribedSession = GameSession.Instance;
        subscribedSession.onSessionEnd.AddListener(ShowTimeUpPanels);
        subscribedSession.onSessionStart.AddListener(HidePanelsOnSessionStart);
    }

    private void Unsubscribe()
    {
        if (subscribedSession == null)
        {
            return;
        }

        subscribedSession.onSessionEnd.RemoveListener(ShowTimeUpPanels);
        subscribedSession.onSessionStart.RemoveListener(HidePanelsOnSessionStart);
        subscribedSession = null;
    }

    private void ShowTimeUpPanels()
    {
        ScheduleResultRankSe();

        if (!PrepareTimeUpPanels())
        {
            return;
        }

        StopSlide();
        slideRoutine = StartCoroutine(SlidePanelsIntoPlace());
    }

    /// <summary>
    /// Start画面からゲーム画面へ移るときも、同じ襖演出を再生します。
    /// </summary>
    public IEnumerator PlayFusumaTransition()
    {
        if (!PrepareTimeUpPanels())
        {
            yield break;
        }

        StopSlide();
        yield return SlidePanelsIntoPlace();
    }

    private IEnumerator OpenFusumaThenStartSession()
    {
        allowSessionStartToHidePanels = false;
        if (PrepareTimeUpPanels())
        {
            StopSlide();
            // UIやセッションの初期化が終わるまで、閉じた状態でフレーム描画を待ちます。
            SetPanelPositions(-PanelCenterX, PanelCenterX);
            Canvas.ForceUpdateCanvases();
            yield return new WaitForEndOfFrame();
            if (closedHoldDuration > 0f)
            {
                yield return new WaitForSecondsRealtime(closedHoldDuration);
            }

            yield return SlidePanelsOutward();
            HideTimeUpPanels();
        }

        SessionEndCountdownTMP startCountdown = GetComponent<SessionEndCountdownTMP>();
        if (startCountdown != null)
        {
            yield return startCountdown.PlayStartCountdown();
        }

        yield return StartSessionWhenReady();
    }

    private IEnumerator StartSessionWhenReady()
    {
        // GameSession.Start() が完了した後に開始して、autoStartとの二重開始を防ぎます。
        yield return null;
        allowSessionStartToHidePanels = true;
        if (GameSession.Instance != null && !GameSession.Instance.IsPlaying)
        {
            GameSession.Instance.StartSession();
        }
    }

    private void HidePanelsOnSessionStart()
    {
        // 初期化順の違いで開始イベントが襖の開き切る前に来ても、演出を消しません。
        if (allowSessionStartToHidePanels)
        {
            HideTimeUpPanels();
        }
    }

    private bool PrepareTimeUpPanels()
    {
        if (leftPanelSprite == null || rightPanelSprite == null)
        {
            Debug.LogWarning("左右のふすま画像をInspectorで設定してください。", this);
            return false;
        }

        EnsurePanels();
        leftPanelImage.sprite = leftPanelSprite;
        rightPanelImage.sprite = rightPanelSprite;
        leftPanelImage.SetNativeSize();
        rightPanelImage.SetNativeSize();
        ResizePanel(leftPanelImage.rectTransform);
        ResizePanel(rightPanelImage.rectTransform);

        overlayCanvas.gameObject.SetActive(true);
        leftPanelImage.gameObject.SetActive(true);
        rightPanelImage.gameObject.SetActive(true);
        SetPanelPositions(-OffscreenX, OffscreenX);
        return true;
    }
    private void EnsurePanels()
    {
        if (overlayCanvas != null)
        {
            return;
        }

        var canvasObject = new GameObject("TimeUpFusumaCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        overlayCanvas = canvasObject.GetComponent<Canvas>();
        overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        overlayCanvas.sortingOrder = sortingOrder;

        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = referenceResolution;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        leftPanelImage = CreatePanel(canvasObject.transform, "HusumaLeft");
        rightPanelImage = CreatePanel(canvasObject.transform, "HusumaRight");
        canvasObject.SetActive(false);
    }

    private Image CreatePanel(Transform parent, string objectName)
    {
        var imageObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageObject.transform.SetParent(parent, false);

        var rect = imageObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        ResizePanel(rect);

        var image = imageObject.GetComponent<Image>();
        image.preserveAspect = false;
        image.raycastTarget = false;
        return image;
    }

    private void ResizePanel(RectTransform rect)
    {
        rect.sizeDelta = new Vector2(referenceResolution.x * 0.5f, referenceResolution.y);
    }

    private float OffscreenX => referenceResolution.x * 0.75f;
    private float PanelCenterX => referenceResolution.x * 0.25f;

    private void SetPanelPositions(float leftX, float rightX)
    {
        leftPanelImage.rectTransform.anchoredPosition = new Vector2(leftX, 0f);
        rightPanelImage.rectTransform.anchoredPosition = new Vector2(rightX, 0f);
    }

    private IEnumerator SlidePanelsIntoPlace()
    {
        PlayFusumaSe(closeSe);
        float duration = Mathf.Max(0f, slideDuration);
        if (duration <= 0f)
        {
            SetPanelPositions(-PanelCenterX, PanelCenterX);
            slideRoutine = null;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float normalizedTime = Mathf.Clamp01(elapsed / duration);
            float easedTime = slideCurve != null ? slideCurve.Evaluate(normalizedTime) : normalizedTime;
            SetPanelPositions(
                Mathf.Lerp(-OffscreenX, -PanelCenterX, easedTime),
                Mathf.Lerp(OffscreenX, PanelCenterX, easedTime));
            yield return null;
        }

        SetPanelPositions(-PanelCenterX, PanelCenterX);
        slideRoutine = null;
    }

    private IEnumerator SlidePanelsOutward()
    {
        PlayFusumaSe(openSe);
        float duration = Mathf.Max(0f, slideDuration);
        if (duration <= 0f)
        {
            SetPanelPositions(-OffscreenX, OffscreenX);
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float normalizedTime = Mathf.Clamp01(elapsed / duration);
            // 開く演出だけは単調な補間にし、襖が行き過ぎて戻るバウンドを防ぎます。
            float easedTime = Mathf.SmoothStep(0f, 1f, normalizedTime);
            SetPanelPositions(
                Mathf.Lerp(-PanelCenterX, -OffscreenX, easedTime),
                Mathf.Lerp(PanelCenterX, OffscreenX, easedTime));
            yield return null;
        }

        SetPanelPositions(-OffscreenX, OffscreenX);
    }

    private void HideTimeUpPanels()
    {
        StopSlide();
        if (overlayCanvas != null)
        {
            overlayCanvas.gameObject.SetActive(false);
        }
    }

    private void PlayFusumaSe(AudioClip clip)
    {
        if (clip == null)
        {
            Debug.LogWarning("襖のSEがInspectorに設定されていません。", this);
            return;
        }

        if (clip.loadState == AudioDataLoadState.Unloaded)
        {
            clip.LoadAudioData();
        }

        // 遷移元のシーンが閉じるSEの途中で破棄されても、最後まで聞こえるよう独立して再生します。
        GameObject audioObject = new GameObject("FusumaSEAudioSource", typeof(AudioSource));
        AudioSource audioSource = audioObject.GetComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;
        DontDestroyOnLoad(audioObject);
        audioSource.PlayOneShot(clip, seVolume);
        Debug.Log($"襖SEを再生します: {clip.name} (読込状態: {clip.loadState})", this);
        // AudioClip.length がデータ読込前に 0 を返す環境でも、再生中にSourceを破棄しない。
        Destroy(audioObject, Mathf.Max(clip.length + 1f, 5f));
    }

    private void StopSlide()
    {
        if (slideRoutine == null)
        {
            return;
        }

        StopCoroutine(slideRoutine);
        slideRoutine = null;
    }
}
