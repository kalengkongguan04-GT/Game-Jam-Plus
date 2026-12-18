using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.EventSystems;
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

    private static int lastResumedFrame = -1;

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
}
