using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.EventSystems;
using Cainos.PixelArtTopDown_Basic;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class PauseManager : MonoBehaviour
{
    // Dicek dari script lain (player, attack, dll) buat nge-block input saat pause
    public static bool IsPaused { get; private set; }
    // Juga true pada frame saat tombol Resume diklik, supaya klik Resume tidak ikut memicu skill player
    public static bool IsInputBlocked => IsPaused || Time.timeScale == 0f || Time.frameCount == lastResumedFrame;

    [Header("UI")]
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private Slider volumeSlider;
    [SerializeField] private Button resumeButton;
    [SerializeField, FormerlySerializedAs("lobbyButton")] private Button mainMenuButton;

    [Header("Setting")]
    [SerializeField, FormerlySerializedAs("lobbySceneName")] private string mainMenuSceneName = "MainMenu";
    [SerializeField] private bool pauseAudioToo = false; // true = semua suara ikut berhenti

    [Header("Tutorial Mini Guide (Pojok Kanan Atas)")]
    [SerializeField] private bool showControlsGuide = true;
    [SerializeField] private Sprite moveGuideSprite;
    [SerializeField] private Sprite combatGuideSprite;
    [SerializeField] private Sprite dashGuideSprite;

    private static int lastResumedFrame = -1;
    private RectTransform controlsGuideRect;
    private GameObject moveCardGo;
    private GameObject combatCardGo;
    private GameObject dashCardGo;

    private void Awake()
    {
        // Hilangkan kotak putih bawaan prefab di objek PauseMenu jika masih ada
        var selfImg = GetComponent<Image>();
        if (selfImg != null)
        {
            selfImg.enabled = false;
            selfImg.raycastTarget = false;
        }

        EnsureCanvasAndEventSystem();

        if (pausePanel != null)
        {
            var pr = pausePanel.GetComponent<RectTransform>();
            if (pr != null)
            {
                pr.anchorMin = Vector2.zero;
                pr.anchorMax = Vector2.one;
                pr.anchoredPosition = Vector2.zero;
                pr.sizeDelta = Vector2.zero;
            }
            pausePanel.SetActive(false);
            BuildControlsGuidePanel();
        }
    }

    private void Start()
    {
        IsPaused = false;
        lastResumedFrame = -1;
        Time.timeScale = 1f;
        if (pausePanel != null) pausePanel.SetActive(false);

        // Sinkron dengan GameSettings (dipakai juga oleh Main Menu)
        float saved = GameSettings.Volume;
        if (volumeSlider != null)
        {
            volumeSlider.SetValueWithoutNotify(saved);
            volumeSlider.onValueChanged.AddListener(SetVolume);
        }
        AudioListener.volume = saved;

        if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
        if (mainMenuButton != null) mainMenuButton.onClick.AddListener(BackToMainMenu);
    }

    private void EnsureCanvasAndEventSystem()
    {
        Canvas parentCanvas = GetComponentInParent<Canvas>();
        if (parentCanvas == null)
        {
            var canvasGo = new GameObject("PauseCanvas");
            var c = canvasGo.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 100;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            transform.SetParent(canvasGo.transform, false);
        }
        else
        {
            var ownCanvas = GetComponent<Canvas>();
            if (ownCanvas == null) ownCanvas = gameObject.AddComponent<Canvas>();
            ownCanvas.overrideSorting = true;
            ownCanvas.sortingOrder = 100;
            if (GetComponent<GraphicRaycaster>() == null)
                gameObject.AddComponent<GraphicRaycaster>();
        }

        var rt = GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
            rt.localScale = Vector3.one;
        }

        if (EventSystem.current == null)
        {
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }
    }

    private void Update()
    {
        if (EscPressed())
        {
            if (IsPaused) Resume();
            else Pause();
        }
    }

    private bool EscPressed()
    {
        bool pressed = false;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            pressed = true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Escape))
            pressed = true;
#endif
        return pressed;
    }

    public void Pause()
    {
        IsPaused = true;
        RefreshControlsGuide();
        if (pausePanel != null) pausePanel.SetActive(true);
        Time.timeScale = 0f; // ini yang bener-bener ngefreeze game
        if (pauseAudioToo) AudioListener.pause = true;

        // Munculin kursor kalau game sebelumnya ngelock kursor
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Resume()
    {
        IsPaused = false;
        lastResumedFrame = Time.frameCount;
        if (pausePanel != null) pausePanel.SetActive(false);
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    public void BackToMainMenu()
    {
        // WAJIB dibalikin dulu, kalau nggak scene main menu ikut freeze
        Time.timeScale = 1f;
        AudioListener.pause = false;
        IsPaused = false;
        SceneManager.LoadScene(mainMenuSceneName);
    }

    private void SetVolume(float value)
    {
        GameSettings.Volume = value;
        GameSettings.Save();
    }

    // Jaga-jaga kalau objek ini kehancur pas lagi pause
    private void OnDestroy()
    {
        IsPaused = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    private void BuildControlsGuidePanel()
    {
        if (!showControlsGuide || pausePanel == null || controlsGuideRect != null) return;
        if (moveGuideSprite == null && combatGuideSprite == null && dashGuideSprite == null) return;

        var boxGo = new GameObject("PauseControlsGuide");
        boxGo.transform.SetParent(pausePanel.transform, false);
        controlsGuideRect = boxGo.AddComponent<RectTransform>();
        controlsGuideRect.anchorMin = new Vector2(1f, 1f);
        controlsGuideRect.anchorMax = new Vector2(1f, 1f);
        controlsGuideRect.pivot = new Vector2(1f, 1f);
        controlsGuideRect.anchoredPosition = new Vector2(-28f, -24f);
        controlsGuideRect.sizeDelta = new Vector2(450f, 224f);

        var bg = boxGo.AddComponent<Image>();
        bg.color = new Color(0.08f, 0.1f, 0.15f, 0.88f);
        bg.raycastTarget = false;

        var titleGo = new GameObject("Title");
        titleGo.transform.SetParent(controlsGuideRect, false);
        var title = titleGo.AddComponent<TextMeshProUGUI>();
        title.text = "GUIDE KONTROL";
        title.fontSize = 16f;
        title.fontStyle = FontStyles.Bold;
        title.color = new Color(0.75f, 0.9f, 1f, 1f);
        title.alignment = TextAlignmentOptions.Center;
        title.raycastTarget = false;
        var titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = new Vector2(0f, -8f);
        titleRect.sizeDelta = new Vector2(0f, 24f);

        moveCardGo = CreateGuideCard("MoveGuide", controlsGuideRect, moveGuideSprite);
        combatCardGo = CreateGuideCard("CombatGuide", controlsGuideRect, combatGuideSprite);
        dashCardGo = CreateGuideCard("DashGuide", controlsGuideRect, dashGuideSprite);
        RefreshControlsGuide();
    }

    private static GameObject CreateGuideCard(string name, RectTransform parent, Sprite sprite)
    {
        if (sprite == null) return null;
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0f, 0f);
        rt.anchorMax = new Vector2(0f, 0f);
        rt.pivot = new Vector2(0f, 0f);
        rt.sizeDelta = new Vector2(138f, 176f);

        var img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.preserveAspect = true;
        img.raycastTarget = false;
        return go;
    }

    private void RefreshControlsGuide()
    {
        if (controlsGuideRect == null) return;
        if (!showControlsGuide)
        {
            controlsGuideRect.gameObject.SetActive(false);
            return;
        }

        var skills = FindObjectOfType<PlayerSkills>();
        bool showDash = dashCardGo != null && (skills == null || skills.canDash);

        const float cardW = 138f;
        const float gap = 10f;
        const float padX = 12f;

        int count = 0;
        var cards = new[]
        {
            (go: moveCardGo, visible: moveCardGo != null),
            (go: combatCardGo, visible: combatCardGo != null),
            (go: dashCardGo, visible: showDash)
        };

        for (int i = 0; i < cards.Length; i++)
        {
            if (cards[i].go == null) continue;
            cards[i].go.SetActive(cards[i].visible);
            if (!cards[i].visible) continue;

            var rt = cards[i].go.GetComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(padX + count * (cardW + gap), 10f);
            count++;
        }

        controlsGuideRect.gameObject.SetActive(count > 0);
        if (count > 0)
        {
            float totalW = padX * 2f + count * cardW + (count - 1) * gap;
            controlsGuideRect.sizeDelta = new Vector2(totalW, 224f);
        }
    }
}
