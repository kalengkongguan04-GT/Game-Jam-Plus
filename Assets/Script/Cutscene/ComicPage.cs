using System.Collections;
using UnityEngine;
using UnityEngine.Events;

public class ComicPage : MonoBehaviour
{
    public enum SlideFrom { Bottom, Top, Left, Right }

    [System.Serializable]
    public class PanelEntry
    {
        public CanvasGroup panel;
        public SlideFrom slideFrom = SlideFrom.Bottom;
        [Tooltip("Jarak geser panel ini. 0 = pakai Slide Distance umum.")]
        public float customDistance = 0f;
    }

    [System.Serializable]
    public class PanelStep
    {
        public PanelEntry[] panels;
        [Tooltip("Jeda antar panel (detik). Isi kecil, misal 0 sampai 0.3.")]
        public float staggerDelay = 0f;
        [Tooltip("Suara khusus step ini. Kosong = pakai Panel Sound default.")]
        public AudioClip sound;
        public UnityEvent onStepStart;

        [Tooltip("Hanya untuk mode Auto Play. Centang kalau step ini butuh waktu tunggu sendiri (mis. panel dengan banyak teks).")]
        public bool useCustomHold = false;
        [Tooltip("Lama menunggu setelah step ini selesai muncul sebelum lanjut otomatis (detik).")]
        public float customHold = 2f;
    }

    [Header("Step (1 step = 1 klik)")]
    [SerializeField] private PanelStep[] steps;

    [Header("Animasi")]
    [SerializeField] private float fadeDuration = 0.4f;
    [SerializeField] private float slideDistance = 80f;

    [Header("Opsi")]
    [SerializeField] private bool showFirstStepAutomatically = false;

    [Header("Auto Play (panel muncul sendiri tanpa klik)")]
    [Tooltip("Centang = step berikutnya muncul otomatis, pemain tidak perlu klik.")]
    [SerializeField] private bool autoPlay = false;
    [Tooltip("Jeda sebelum step pertama muncul (detik).")]
    [SerializeField] private float autoFirstStepDelay = 0.5f;
    [Tooltip("Lama menunggu setelah satu step selesai muncul sebelum step berikutnya (detik).")]
    [SerializeField] private float autoDelayBetweenSteps = 2f;
    [Tooltip("Centang = setelah step terakhir, halaman otomatis lanjut (ke halaman berikutnya / On Page Finished).")]
    [SerializeField] private bool autoFinishPage = true;
    [Tooltip("Lama menunggu setelah step terakhir sebelum halaman lanjut (detik).")]
    [SerializeField] private float autoPageEndDelay = 2.5f;
    [Tooltip("Centang = pemain masih bisa klik untuk mempercepat saat Auto Play. Hilangkan kalau mau murni otomatis.")]
    [SerializeField] private bool allowClickInAuto = true;

    [Header("Debug")]
    [Tooltip("Tulis log di Console: kapan halaman aktif dan kapan Auto Play memajukan step. Untuk mencari tahu kenapa Auto Play tidak mulai.")]
    [SerializeField] private bool debugAuto = false;

    [Header("Petunjuk Klik (dipakai saat Auto Play mati)")]
    [Tooltip("Objek UI (mis. teks \"Klik untuk lanjut\" atau ikon panah) yang muncul saat game menunggu klik. Opsional.")]
    [SerializeField] private GameObject clickHint;
    [Tooltip("Petunjuk baru muncul setelah menunggu sekian detik, supaya tidak berkedip di sela animasi.")]
    [SerializeField] private float hintDelay = 0.6f;
    [Tooltip("Petunjuk berdenyut pelan (butuh CanvasGroup di objek petunjuk).")]
    [SerializeField] private bool pulseHint = true;

    [Header("Event")]
    [SerializeField] private UnityEvent onPageFinished;

    private Vector2[][] finalPositions;
    private int currentStep = -1;
    private bool isAnimating;
    private bool initialized;
    private int enabledFrame;
    private Coroutine animRoutine;
    private float stepDoneTime;        // kapan step terakhir selesai (waktu real)
    private bool autoPageFinished;
    private CanvasGroup hintGroup;
    private bool started;              // Start() sudah pernah jalan

    private void Awake()
    {
        finalPositions = new Vector2[steps.Length][];
        for (int s = 0; s < steps.Length; s++)
        {
            PanelEntry[] list = steps[s].panels;
            if (list == null) list = new PanelEntry[0];
            finalPositions[s] = new Vector2[list.Length];

            for (int p = 0; p < list.Length; p++)
            {
                if (list[p].panel == null)
                {
                    Debug.LogWarning($"[{name}] Step {s}, Panel {p} masih None. Isi di Inspector.", this);
                    continue;
                }
                RectTransform rt = (RectTransform)list[p].panel.transform;
                finalPositions[s][p] = rt.anchoredPosition;
                list[p].panel.alpha = 0f;
            }
        }
        if (clickHint != null)
        {
            hintGroup = clickHint.GetComponent<CanvasGroup>();
            clickHint.SetActive(false);
        }

        initialized = true;
    }

    private void OnEnable()
    {
        enabledFrame = Time.frameCount;
        stepDoneTime = Time.unscaledTime;

        if (debugAuto)
            Debug.Log($"[ComicPage] \"{name}\" AKTIF. autoPlay={autoPlay}, jumlah step={(steps != null ? steps.Length : 0)}, " +
                      $"delay step pertama={autoFirstStepDelay}s", this);

        // Diaktifkan ULANG setelah Start() (mis. ComicManager mematikan lalu menyalakan halaman):
        // state sudah di-reset di OnDisable, jadi mulai lagi dari step pertama kalau memang diminta
        if (started && showFirstStepAutomatically && currentStep < 0) Next();
    }

    // Halaman dimatikan (mis. oleh ComicManager): animasi yang sedang jalan ikut mati, jadi state HARUS di-reset.
    // Kalau tidak, isAnimating tertinggal true dan halaman macet sampai ada klik.
    private void OnDisable()
    {
        StopAllCoroutines();
        animRoutine = null;
        isAnimating = false;
        currentStep = -1;
        autoPageFinished = false;

        if (initialized && steps != null)
        {
            for (int s = 0; s < steps.Length; s++)
            {
                PanelEntry[] list = steps[s].panels;
                if (list == null) continue;
                for (int p = 0; p < list.Length; p++)
                {
                    if (list[p].panel == null) continue;
                    list[p].panel.alpha = 0f;
                    ((RectTransform)list[p].panel.transform).anchoredPosition = finalPositions[s][p];
                }
            }
        }

        if (clickHint != null) clickHint.SetActive(false);
    }

    private void Start()
    {
        started = true;
        if (showFirstStepAutomatically) Next();
    }

    private void Update()
    {
        if (!initialized) return;
        if (Time.frameCount == enabledFrame) return;

        if (WasClickedThisFrame() && (!autoPlay || allowClickInAuto)) Next();

        HandleAuto();
        UpdateHint();
    }

    // Lama menunggu setelah step "index" selesai, sebelum lanjut otomatis
    private float GetHold(int index)
    {
        if (index >= 0 && index < steps.Length && steps[index].useCustomHold) return Mathf.Max(0f, steps[index].customHold);
        return index == steps.Length - 1 ? autoPageEndDelay : autoDelayBetweenSteps;
    }

    private void HandleAuto()
    {
        if (!autoPlay || isAnimating || steps == null || steps.Length == 0) return;

        float waited = Time.unscaledTime - stepDoneTime;
        int last = steps.Length - 1;

        if (currentStep < last)
        {
            float delay = currentStep < 0 ? autoFirstStepDelay : GetHold(currentStep);
            if (waited >= delay)
            {
                if (debugAuto) Debug.Log($"[ComicPage] \"{name}\" Auto Play -> Next() dari step {currentStep} (menunggu {waited:0.00}s)", this);
                Next();
            }
        }
        else if (autoFinishPage && !autoPageFinished && waited >= GetHold(last))
        {
            autoPageFinished = true;
            if (debugAuto) Debug.Log($"[ComicPage] \"{name}\" Auto Play -> halaman selesai", this);
            FinishPage();
        }
    }

    // Petunjuk "klik untuk lanjut": tampil hanya saat game benar-benar menunggu klik
    private void UpdateHint()
    {
        if (clickHint == null) return;

        bool show = !autoPlay && !isAnimating && Time.unscaledTime - stepDoneTime >= hintDelay;
        if (clickHint.activeSelf != show) clickHint.SetActive(show);

        if (show && pulseHint && hintGroup != null)
            hintGroup.alpha = Mathf.Lerp(0.4f, 1f, (Mathf.Sin(Time.unscaledTime * 3f) + 1f) * 0.5f);
    }

    private bool WasClickedThisFrame()
    {
        if (Input.GetMouseButtonDown(0)) return true;
        if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began) return true;
        return false;
    }

    public void Next()
    {
        if (isAnimating)
        {
            FinishCurrentStep();
            return;
        }

        if (currentStep + 1 < steps.Length)
        {
            currentStep++;
            steps[currentStep].onStepStart?.Invoke();

            // Suara tiap panel baru, kecuali step pertama
            if (currentStep > 0 && AudioManager.Instance != null)
            {
                AudioClip s = steps[currentStep].sound;
                if (s != null) AudioManager.Instance.PlaySfx(s);
                else AudioManager.Instance.PlayPanel();
            }

            animRoutine = StartCoroutine(ShowStep(currentStep));
        }
        else
        {
            FinishPage();
        }
    }

    private void FinishPage()
    {
        if (onPageFinished != null && onPageFinished.GetPersistentEventCount() > 0)
        {
            onPageFinished.Invoke();
        }
        else
        {
            ComicManager manager = FindObjectOfType<ComicManager>();
            if (manager != null) manager.NextPage();
            else Debug.LogWarning($"[{name}] On Page Finished kosong dan ComicManager tidak ditemukan.");
        }
    }

    private Vector2 GetStartOffset(SlideFrom from, float customDistance)
    {
        float d = customDistance > 0f ? customDistance : slideDistance;
        switch (from)
        {
            case SlideFrom.Bottom: return new Vector2(0f, -d);
            case SlideFrom.Top:    return new Vector2(0f,  d);
            case SlideFrom.Left:   return new Vector2(-d, 0f);
            case SlideFrom.Right:  return new Vector2( d, 0f);
            default:               return Vector2.zero;
        }
    }

    private IEnumerator ShowStep(int stepIndex)
    {
        PanelStep step = steps[stepIndex];
        int count = step.panels != null ? step.panels.Length : 0;

        if (count == 0)
        {
            isAnimating = false;
            stepDoneTime = Time.unscaledTime;
            yield break;
        }

        isAnimating = true;
        float stagger = Mathf.Max(0f, step.staggerDelay);
        float totalTime = (count - 1) * stagger + fadeDuration;

        float elapsed = 0f;
        while (elapsed < totalTime)
        {
            elapsed += Time.unscaledDeltaTime;
            for (int p = 0; p < count; p++)
            {
                PanelEntry entry = step.panels[p];
                if (entry.panel == null) continue;

                float localT = elapsed - p * stagger;
                float k = Mathf.Clamp01(localT / fadeDuration);
                k = 1f - (1f - k) * (1f - k);

                Vector2 endPos = finalPositions[stepIndex][p];
                Vector2 startPos = endPos + GetStartOffset(entry.slideFrom, entry.customDistance);

                entry.panel.alpha = k;
                ((RectTransform)entry.panel.transform).anchoredPosition = Vector2.Lerp(startPos, endPos, k);
            }
            yield return null;
        }

        FinishCurrentStep();
    }

    private void FinishCurrentStep()
    {
        if (animRoutine != null) StopCoroutine(animRoutine);

        if (currentStep >= 0 && currentStep < steps.Length)
        {
            PanelStep step = steps[currentStep];
            int count = step.panels != null ? step.panels.Length : 0;
            for (int p = 0; p < count; p++)
            {
                if (step.panels[p].panel == null) continue;
                step.panels[p].panel.alpha = 1f;
                ((RectTransform)step.panels[p].panel.transform).anchoredPosition = finalPositions[currentStep][p];
            }
        }
        isAnimating = false;
        stepDoneTime = Time.unscaledTime;
    }
}