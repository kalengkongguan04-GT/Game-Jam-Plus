using System.Collections;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Cainos.PixelArtTopDown_Basic
{
    // HUD Pojok Kanan-Atas: Tombol Pause & Bubble Chat AI/Guider.
    // Bubble chat muncul bergeser dari kanan dan hilang otomatis setelah 15 detik,
    // atau langsung menghilang saat player men-trigger ruangan penuh monster.
    public class GuiderHUD : MonoBehaviour
    {
        public static GuiderHUD Instance { get; private set; }

        [Header("Guider Settings")]
        [Tooltip("Ikon AI/Guider di sisi kanan bubble chat (opsional).")]
        public Sprite guiderIcon;
        [Tooltip("Durasi default bubble tampil sebelum menghilang (detik).")]
        public float defaultDuration = 15f;
        [Tooltip("Centang = bubble langsung hilang saat player masuk ruangan monster (RoomLockdown / EnemySpawner).")]
        public bool hideOnCombatRoomTrigger = true;
        public AudioClip messageAppearSfx;
        public AudioSource sfxSource;
        [Range(0f, 1f)] public float messageSfxVolume = 0.7f;

        [Header("Top-Right Pause & AI Bar")]
        public bool showPauseButton = true;
        public Vector2 topRightOffset = new Vector2(-24f, -20f);

        [Header("Bubble Style")]
        public float bubbleWidth = 470f;
        public float bubbleMinHeight = 72f;
        public float slideOffsetX = 540f;
        public float slideInDuration = 0.3f;
        public float slideOutDuration = 0.24f;
        public Color bubbleBgColor = new Color(0.11f, 0.12f, 0.16f, 0.94f);
        public Color bubbleBorderColor = new Color(0.55f, 0.62f, 0.75f, 0.45f);
        public Color badgeBgColor = new Color(0.08f, 0.22f, 0.52f, 1f);

        [Header("Typewriter & Juice")]
        public bool enableTypewriter = true;
        [Min(5f)] public float charsPerSecond = 52f;
        public bool highlightKeywords = true;

        private CanvasGroup topBarGroup;
        private Button pauseButton;
        private Button guiderToggleButton;
        private PauseManager pauseManager;
        private EndingScreen endingScreen;

        private RectTransform bubbleRect;
        private CanvasGroup bubbleGroup;
        private TMP_Text bubbleText;
        private RectTransform badgeRect;
        private Image badgeIconImage;
        private Image tutorialImage;
        private RectTransform tutorialImageRect;

        private Vector2 bubbleAnchorPos;
        private Coroutine activeRoutine;
        private bool currentHideOnCombat;
        private bool isBubbleShowing;
        private string lastMessage;
        private Sprite lastTutorialSprite;
        private const float TutorialImageHeight = 190f;

        private static Sprite cachedRoundedSprite;
        private static Sprite cachedCircleSprite;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            BuildUI();
        }

        private void OnEnable()
        {
            RoomLockdown.OnAnyRoomLocked += HandleRoomTriggered;
            EnemySpawner.OnAnySpawnerTriggered += HandleSpawnerTriggered;
        }

        private void OnDisable()
        {
            RoomLockdown.OnAnyRoomLocked -= HandleRoomTriggered;
            EnemySpawner.OnAnySpawnerTriggered -= HandleSpawnerTriggered;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            pauseManager = FindObjectOfType<PauseManager>(true);
            endingScreen = FindObjectOfType<EndingScreen>(true);
        }

        private void Update()
        {
            bool hideTopBar = PauseManager.IsPaused || (endingScreen != null && endingScreen.IsShowing);
            if (topBarGroup != null)
            {
                topBarGroup.alpha = Mathf.MoveTowards(topBarGroup.alpha, hideTopBar ? 0f : 1f, 10f * Time.unscaledDeltaTime);
                topBarGroup.blocksRaycasts = !hideTopBar;
                topBarGroup.interactable = !hideTopBar;
            }

            if (bubbleGroup != null && PauseManager.IsPaused)
            {
                bubbleGroup.alpha = 0f;
            }
            else if (bubbleGroup != null && isBubbleShowing && bubbleGroup.alpha < 1f && activeRoutine == null)
            {
                bubbleGroup.alpha = 1f;
            }

            if (guiderToggleButton != null)
            {
                float targetScale = (isBubbleShowing && !hideTopBar)
                    ? 1f + 0.05f * Mathf.Sin(Time.unscaledTime * 6f)
                    : 1f;
                guiderToggleButton.transform.localScale = Vector3.Lerp(
                    guiderToggleButton.transform.localScale,
                    Vector3.one * targetScale,
                    12f * Time.unscaledDeltaTime);
            }
        }

        // ---------- Public API ----------
        public static void Show(string message, float duration = -1f, bool hideWhenRoomTriggered = true, AudioClip sfxOverride = null, Sprite tutorialSprite = null)
        {
            if (Instance == null)
            {
                Instance = FindObjectOfType<GuiderHUD>(true);
            }
            if (Instance == null)
            {
                var go = new GameObject("GuiderHUD_Auto");
                Instance = go.AddComponent<GuiderHUD>();
            }
            Instance.ShowMessage(message, duration, hideWhenRoomTriggered, sfxOverride, tutorialSprite);
        }

        public static void Dismiss()
        {
            if (Instance != null) Instance.HideImmediateOrSlide();
        }

        public void ShowMessage(string message, float duration = -1f, bool hideWhenRoomTriggered = true, AudioClip sfxOverride = null, Sprite tutorialSprite = null)
        {
            if (string.IsNullOrWhiteSpace(message) || bubbleRect == null) return;

            lastMessage = message;
            lastTutorialSprite = tutorialSprite;
            float showTime = duration > 0f ? duration : defaultDuration;
            currentHideOnCombat = hideWhenRoomTriggered && hideOnCombatRoomTrigger;

            if (activeRoutine != null) StopCoroutine(activeRoutine);
            activeRoutine = StartCoroutine(ShowBubbleRoutine(message, showTime, sfxOverride, tutorialSprite));
        }

        public void HideImmediateOrSlide()
        {
            if (!isBubbleShowing) return;
            if (activeRoutine != null) StopCoroutine(activeRoutine);
            activeRoutine = StartCoroutine(SlideOutRoutine());
        }

        private void HandleRoomTriggered(RoomLockdown room)
        {
            if (isBubbleShowing && currentHideOnCombat)
                HideImmediateOrSlide();
        }

        private void HandleSpawnerTriggered(EnemySpawner spawner)
        {
            if (isBubbleShowing && currentHideOnCombat)
                HideImmediateOrSlide();
        }

        private void PlayAppearSfx(AudioClip clip)
        {
            if (clip == null) return;

            if (sfxSource != null)
            {
                sfxSource.PlayOneShot(clip, messageSfxVolume);
                return;
            }

            if (AudioManager.Instance != null)
            {
                var amSource = AudioManager.Instance.GetComponent<AudioSource>();
                if (amSource != null)
                {
                    amSource.PlayOneShot(clip, messageSfxVolume);
                    return;
                }
                AudioManager.Instance.SendMessage("PlaySfx", clip, SendMessageOptions.DontRequireReceiver);
                return;
            }

            if (Camera.main != null && FindObjectOfType<AudioListener>() != null)
            {
                AudioSource.PlayClipAtPoint(clip, Camera.main.transform.position, messageSfxVolume);
            }
        }

        private static string FormatGuiderMessage(string msg)
        {
            if (string.IsNullOrEmpty(msg) || msg.IndexOf('<') >= 0) return msg;
            return Regex.Replace(
                msg,
                @"(\[LMB\]|\[RMB\]|\[Space\]|\[Shift\]|\[E\]|\b(?:Klik Kiri|Klik Kanan|Dash|Shield|Laser|Spasi|Boss)\b)",
                "<color=#FFE066>$1</color>",
                RegexOptions.IgnoreCase);
        }

        private IEnumerator ShowBubbleRoutine(string message, float duration, AudioClip sfxOverride, Sprite tutorialSprite)
        {
            isBubbleShowing = true;
            string formatted = highlightKeywords ? FormatGuiderMessage(message) : message;
            bubbleText.text = formatted;
            bubbleText.maxVisibleCharacters = int.MaxValue;

            bool hasImg = tutorialSprite != null && tutorialImage != null;
            float maxTextWidth = Mathf.Max(80f, bubbleWidth - 90f);
            float textHeight = bubbleText.GetPreferredValues(formatted, maxTextWidth, 1000f).y + 24f;
            float totalHeight = hasImg
                ? Mathf.Max(bubbleMinHeight, textHeight + TutorialImageHeight + 12f)
                : Mathf.Max(bubbleMinHeight, textHeight);
            bubbleRect.sizeDelta = new Vector2(bubbleWidth, totalHeight);

            var tr = bubbleText.rectTransform;
            if (hasImg)
            {
                tr.offsetMin = new Vector2(18f, TutorialImageHeight + 14f);
                tr.offsetMax = new Vector2(-72f, -10f);
                if (badgeRect != null)
                {
                    badgeRect.anchorMin = new Vector2(1f, 1f);
                    badgeRect.anchorMax = new Vector2(1f, 1f);
                    badgeRect.pivot = new Vector2(1f, 1f);
                    badgeRect.anchoredPosition = new Vector2(-12f, -12f);
                }
                tutorialImage.sprite = tutorialSprite;
                tutorialImage.gameObject.SetActive(true);
            }
            else
            {
                tr.offsetMin = new Vector2(18f, 10f);
                tr.offsetMax = new Vector2(-72f, -10f);
                if (badgeRect != null)
                {
                    badgeRect.anchorMin = new Vector2(1f, 0.5f);
                    badgeRect.anchorMax = new Vector2(1f, 0.5f);
                    badgeRect.pivot = new Vector2(1f, 0.5f);
                    badgeRect.anchoredPosition = new Vector2(-12f, 0f);
                }
                if (tutorialImage != null) tutorialImage.gameObject.SetActive(false);
            }

            bubbleRect.gameObject.SetActive(true);
            bubbleText.ForceMeshUpdate();
            int totalChars = bubbleText.textInfo != null && bubbleText.textInfo.characterCount > 0
                ? bubbleText.textInfo.characterCount
                : formatted.Length;
            if (enableTypewriter) bubbleText.maxVisibleCharacters = 0;

            AudioClip clip = sfxOverride != null ? sfxOverride : messageAppearSfx;
            PlayAppearSfx(clip);

            Vector2 hiddenPos = bubbleAnchorPos + new Vector2(slideOffsetX, 0f);

            // Slide masuk dari kanan
            float t = 0f;
            while (t < slideInDuration)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / Mathf.Max(0.01f, slideInDuration));
                float ease = 1f - Mathf.Pow(1f - k, 3f);
                bubbleRect.anchoredPosition = Vector2.Lerp(hiddenPos, bubbleAnchorPos, ease);
                bubbleGroup.alpha = PauseManager.IsPaused ? 0f : ease;
                if (badgeIconImage != null)
                {
                    float pop = 1f + 0.22f * Mathf.Sin(k * Mathf.PI);
                    badgeIconImage.transform.localScale = Vector3.one * pop;
                }
                yield return null;
            }
            bubbleRect.anchoredPosition = bubbleAnchorPos;
            bubbleGroup.alpha = PauseManager.IsPaused ? 0f : 1f;
            if (badgeIconImage != null) badgeIconImage.transform.localScale = Vector3.one;

            // Typewriter reveal (layout tetap stabil karena pakai maxVisibleCharacters)
            if (enableTypewriter && totalChars > 0)
            {
                float revealed = 0f;
                while (revealed < totalChars)
                {
                    if (!PauseManager.IsPaused)
                    {
                        bubbleGroup.alpha = 1f;
                        revealed += charsPerSecond * Time.deltaTime;
                        bubbleText.maxVisibleCharacters = Mathf.Clamp(Mathf.FloorToInt(revealed), 0, totalChars);
                    }
                    yield return null;
                }
            }
            bubbleText.maxVisibleCharacters = int.MaxValue;

            // Tunggu sesuai durasi (hanya berjalan saat tidak pause)
            float elapsed = 0f;
            while (elapsed < duration)
            {
                if (!PauseManager.IsPaused)
                {
                    bubbleGroup.alpha = 1f;
                    elapsed += Time.deltaTime;
                }
                yield return null;
            }

            yield return SlideOutRoutine();
        }

        private IEnumerator SlideOutRoutine()
        {
            Vector2 startPos = bubbleRect.anchoredPosition;
            Vector2 hiddenPos = bubbleAnchorPos + new Vector2(slideOffsetX, 0f);
            float startAlpha = bubbleGroup.alpha;

            float t = 0f;
            while (t < slideOutDuration)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / Mathf.Max(0.01f, slideOutDuration));
                float ease = k * k;
                bubbleRect.anchoredPosition = Vector2.Lerp(startPos, hiddenPos, ease);
                bubbleGroup.alpha = Mathf.Lerp(startAlpha, 0f, k);
                yield return null;
            }

            bubbleGroup.alpha = 0f;
            bubbleRect.anchoredPosition = hiddenPos;
            bubbleRect.gameObject.SetActive(false);
            isBubbleShowing = false;
            activeRoutine = null;
        }

        private void OnPauseClicked()
        {
            if (pauseManager == null) pauseManager = FindObjectOfType<PauseManager>(true);
            if (pauseManager != null) pauseManager.Pause();
        }

        private void OnGuiderBadgeClicked()
        {
            if (isBubbleShowing) HideImmediateOrSlide();
            else if (!string.IsNullOrEmpty(lastMessage)) ShowMessage(lastMessage, defaultDuration, true, null, lastTutorialSprite);
        }

        // ---------- UI Builder ----------
        private void BuildUI()
        {
            Canvas parentCanvas = GetComponentInParent<Canvas>();
            Transform uiParent;
            if (parentCanvas != null)
            {
                uiParent = parentCanvas.transform;
            }
            else
            {
                var canvasGo = new GameObject("GuiderCanvas");
                canvasGo.transform.SetParent(transform, false);
                var c = canvasGo.AddComponent<Canvas>();
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.sortingOrder = 55;
                var scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                canvasGo.AddComponent<GraphicRaycaster>();
                uiParent = canvasGo.transform;
            }

            // 1. Top-Right Bar: AI/Guider + Pause
            var barGo = new GameObject("TopRightControls");
            barGo.transform.SetParent(uiParent, false);
            var barRect = barGo.AddComponent<RectTransform>();
            barRect.anchorMin = new Vector2(1f, 1f);
            barRect.anchorMax = new Vector2(1f, 1f);
            barRect.pivot = new Vector2(1f, 1f);
            barRect.anchoredPosition = topRightOffset;
            barRect.sizeDelta = new Vector2(154f, 44f);

            topBarGroup = barGo.AddComponent<CanvasGroup>();

            // AI/Guider badge button
            guiderToggleButton = CreatePillButton(
                "Btn_Guider",
                barRect,
                new Vector2(-56f, 0f),
                new Vector2(90f, 42f),
                "GUIDE",
                new Color(0.11f, 0.14f, 0.2f, 0.88f),
                OnGuiderBadgeClicked);

            if (showPauseButton)
            {
                pauseButton = CreatePillButton(
                    "Btn_Pause",
                    barRect,
                    Vector2.zero,
                    new Vector2(46f, 42f),
                    "||",
                    new Color(0.11f, 0.14f, 0.2f, 0.88f),
                    OnPauseClicked);
            }

            // 2. Guider Bubble Chat (di bawah TopRightControls, muncul dari kanan)
            var bubbleBorderGo = new GameObject("GuiderBubble");
            bubbleBorderGo.transform.SetParent(uiParent, false);
            bubbleRect = bubbleBorderGo.AddComponent<RectTransform>();
            bubbleRect.anchorMin = new Vector2(1f, 1f);
            bubbleRect.anchorMax = new Vector2(1f, 1f);
            bubbleRect.pivot = new Vector2(1f, 1f);
            bubbleAnchorPos = new Vector2(topRightOffset.x, topRightOffset.y - 56f);
            bubbleRect.anchoredPosition = bubbleAnchorPos + new Vector2(slideOffsetX, 0f);
            bubbleRect.sizeDelta = new Vector2(bubbleWidth, bubbleMinHeight);

            bubbleGroup = bubbleBorderGo.AddComponent<CanvasGroup>();
            bubbleGroup.alpha = 0f;
            bubbleGroup.blocksRaycasts = false;
            bubbleGroup.interactable = false;

            var borderImg = bubbleBorderGo.AddComponent<Image>();
            borderImg.sprite = GetRoundedSprite();
            borderImg.type = Image.Type.Sliced;
            borderImg.color = bubbleBorderColor;
            borderImg.raycastTarget = false;

            // Inner dark pill
            var innerGo = new GameObject("Inner");
            innerGo.transform.SetParent(bubbleRect, false);
            var innerRect = innerGo.AddComponent<RectTransform>();
            innerRect.anchorMin = Vector2.zero;
            innerRect.anchorMax = Vector2.one;
            innerRect.offsetMin = new Vector2(2f, 2f);
            innerRect.offsetMax = new Vector2(-2f, -2f);
            var innerImg = innerGo.AddComponent<Image>();
            innerImg.sprite = GetRoundedSprite();
            innerImg.type = Image.Type.Sliced;
            innerImg.color = bubbleBgColor;
            innerImg.raycastTarget = false;

            // Circular AI/Guider Badge di kanan
            var badgeGo = new GameObject("GuiderBadge");
            badgeGo.transform.SetParent(innerRect, false);
            badgeRect = badgeGo.AddComponent<RectTransform>();
            badgeRect.anchorMin = new Vector2(1f, 0.5f);
            badgeRect.anchorMax = new Vector2(1f, 0.5f);
            badgeRect.pivot = new Vector2(1f, 0.5f);
            badgeRect.anchoredPosition = new Vector2(-12f, 0f);
            badgeRect.sizeDelta = new Vector2(48f, 48f);

            var badgeRing = badgeGo.AddComponent<Image>();
            badgeRing.sprite = GetCircleSprite();
            badgeRing.color = badgeBgColor;
            badgeRing.raycastTarget = false;

            var iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(badgeRect, false);
            var iconRect = iconGo.AddComponent<RectTransform>();
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = new Vector2(6f, 6f);
            iconRect.offsetMax = new Vector2(-6f, -6f);
            badgeIconImage = iconGo.AddComponent<Image>();
            badgeIconImage.preserveAspect = true;
            badgeIconImage.raycastTarget = false;
            if (guiderIcon != null)
            {
                badgeIconImage.sprite = guiderIcon;
            }
            else
            {
                badgeIconImage.sprite = GetCircleSprite();
                badgeIconImage.color = new Color(0.55f, 0.92f, 1f, 1f);
            }

            // Text di kiri
            var textGo = new GameObject("GuiderText");
            textGo.transform.SetParent(innerRect, false);
            bubbleText = textGo.AddComponent<TextMeshProUGUI>();
            bubbleText.fontSize = 18f;
            bubbleText.fontStyle = FontStyles.Bold;
            bubbleText.color = Color.white;
            bubbleText.alignment = TextAlignmentOptions.MidlineLeft;
            bubbleText.enableWordWrapping = true;
            bubbleText.raycastTarget = false;
            var tr = bubbleText.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(18f, 10f);
            tr.offsetMax = new Vector2(-72f, -10f);

            // Gambar tutorial opsional di bagian bawah bubble
            var imgGo = new GameObject("TutorialImage");
            imgGo.transform.SetParent(innerRect, false);
            tutorialImageRect = imgGo.AddComponent<RectTransform>();
            tutorialImageRect.anchorMin = new Vector2(0.5f, 0f);
            tutorialImageRect.anchorMax = new Vector2(0.5f, 0f);
            tutorialImageRect.pivot = new Vector2(0.5f, 0f);
            tutorialImageRect.anchoredPosition = new Vector2(0f, 10f);
            tutorialImageRect.sizeDelta = new Vector2(bubbleWidth - 36f, TutorialImageHeight - 8f);
            tutorialImage = imgGo.AddComponent<Image>();
            tutorialImage.preserveAspect = true;
            tutorialImage.raycastTarget = false;
            imgGo.SetActive(false);

            bubbleBorderGo.SetActive(false);
        }

        private Button CreatePillButton(
            string name,
            RectTransform parent,
            Vector2 anchoredPos,
            Vector2 size,
            string label,
            Color bgColor,
            UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0.5f);
            rect.anchorMax = new Vector2(1f, 0.5f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            var img = go.AddComponent<Image>();
            img.sprite = GetRoundedSprite();
            img.type = Image.Type.Sliced;
            img.color = bgColor;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(onClick);

            var txtGo = new GameObject("Label");
            txtGo.transform.SetParent(rect, false);
            var txt = txtGo.AddComponent<TextMeshProUGUI>();
            txt.text = label;
            txt.fontSize = 16f;
            txt.fontStyle = FontStyles.Bold;
            txt.color = Color.white;
            txt.alignment = TextAlignmentOptions.Center;
            txt.raycastTarget = false;
            var tr = txt.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = Vector2.zero;
            tr.offsetMax = Vector2.zero;

            return btn;
        }

        private static Sprite GetRoundedSprite()
        {
            if (cachedRoundedSprite != null) return cachedRoundedSprite;

            const int size = 32;
            const int radius = 10;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dx = x < radius ? radius - x : (x >= size - radius ? x - (size - radius - 1) : 0);
                    int dy = y < radius ? radius - y : (y >= size - radius ? y - (size - radius - 1) : 0);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(radius + 0.5f - dist);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();

            cachedRoundedSprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(radius, radius, radius, radius));
            cachedRoundedSprite.hideFlags = HideFlags.HideAndDontSave;
            return cachedRoundedSprite;
        }

        private static Sprite GetCircleSprite()
        {
            if (cachedCircleSprite != null) return cachedCircleSprite;

            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(half - dist + 0.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();

            cachedCircleSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            cachedCircleSprite.hideFlags = HideFlags.HideAndDontSave;
            return cachedCircleSprite;
        }
    }
}