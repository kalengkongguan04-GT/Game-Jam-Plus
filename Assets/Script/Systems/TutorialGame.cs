using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Cainos.PixelArtTopDown_Basic
{
    // Aksi yang harus dilakukan player. Bisa digabung (mis. Attack + Shield).
    [System.Flags]
    public enum TutorialAction
    {
        None = 0,
        Move = 1,     // WASD
        Attack = 2,   // laser benar-benar keluar
        Shield = 4,   // shield ditahan sebentar
        Dash = 8      // dash dipakai
    }

    [System.Serializable]
    public class TutorialStep
    {
        public string label = "Langkah";
        [Tooltip("Kartu tutorial (UI dengan CanvasGroup) yang ditampilkan di langkah ini.")]
        public CanvasGroup card;
        [Tooltip("Aksi yang harus dilakukan supaya langkah ini dianggap selesai. Kalau dipilih lebih dari satu, SEMUANYA harus dilakukan.")]
        public TutorialAction required = TutorialAction.Move;
        [Tooltip("Jeda sebelum kartu muncul (detik), dihitung sejak langkah sebelumnya selesai.")]
        public float delayBefore = 2f;
        [Tooltip("Kartu tetap tampil sebentar setelah aksi selesai, supaya player sempat melihat bahwa dia sudah benar (detik).")]
        public float lingerAfterDone = 0.6f;
        public UnityEvent onShow;
        public UnityEvent onComplete;
    }

    // Tutorial interaktif: kartu muncul satu per satu dan baru hilang saat player BENAR-BENAR melakukan aksinya.
    // Kalau player sudah melakukan aksi itu sebelum kartunya muncul, langkah itu dilewati.
    //
    // PASANG di objek yang SELALU AKTIF (mis. ==UI_Manager==). Kartu-kartunya boleh nonaktif di awal.
    // Taruh di scene gameplay yang asli. Player harus ber-tag "Player".
    public class TutorialGame : MonoBehaviour
    {
        [Header("Langkah (urut dari pertama)")]
        public List<TutorialStep> steps = new List<TutorialStep>();

        [Header("Syarat dianggap paham")]
        [Tooltip("Total lama menahan WASD (detik).")]
        public float moveSeconds = 1.5f;
        [Tooltip("Lama menahan shield (detik).")]
        public float shieldSeconds = 0.4f;
        public int attackCount = 1;
        public int dashCount = 1;

        [Header("Animasi kartu")]
        public float fadeTime = 0.4f;
        [Tooltip("Kartu bergeser dari posisi ini (piksel UI) menuju posisi aslinya. Contoh: 80,0 = masuk dari kanan.")]
        public Vector2 slideOffset = new Vector2(80f, 0f);

        [Header("Opsi")]
        public float startDelay = 1f;
        [Tooltip("Centang = tutorial hanya tampil sekali (disimpan di PlayerPrefs). Selama testing sebaiknya MATIKAN.")]
        public bool rememberCompleted = false;
        public string prefsKey = "TutorialDone";
        [Tooltip("Tombol untuk melewati seluruh tutorial. None = tidak ada.")]
        public KeyCode skipKey = KeyCode.None;

        [Header("Suara (opsional, lewat AudioManager)")]
        public AudioClip appearSound;
        public AudioClip completeSound;

        [Header("Event")]
        public UnityEvent onTutorialFinished;

        public bool IsFinished { get; private set; }

        private PlayerSkills skills;
        private PlayerDeath death;
        private TopDownCharacterController controller;

        private readonly Dictionary<CanvasGroup, Vector2> finalPositions = new Dictionary<CanvasGroup, Vector2>();

        // Progres aksi player (dihitung terus sejak awal, jadi aksi yang sudah dilakukan lebih dulu tetap dihitung)
        private float moveTime;
        private float shieldTime;
        private int attacks;
        private int dashes;
        private bool wasDashing;
        private bool skipRequested;

        private void Awake()
        {
            foreach (var s in steps)
            {
                if (s == null || s.card == null) continue;
                finalPositions[s.card] = ((RectTransform)s.card.transform).anchoredPosition;
                s.card.alpha = 0f;
                s.card.gameObject.SetActive(false);
            }
        }

        private void Start()
        {
            if (rememberCompleted && PlayerPrefs.GetInt(prefsKey, 0) == 1)
            {
                IsFinished = true;
                enabled = false;
                return;
            }

            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null)
            {
                skills = p.GetComponentInParent<PlayerSkills>();
                death = p.GetComponentInParent<PlayerDeath>();
                controller = p.GetComponentInParent<TopDownCharacterController>();
            }

            if (skills == null)
            {
                Debug.LogWarning("[TutorialManager] Player (tag \"Player\") dengan PlayerSkills tidak ditemukan. Tutorial dibatalkan.", this);
                enabled = false;
                return;
            }

            skills.LaserFired += OnLaserFired;
            StartCoroutine(TutorialRoutine());
        }

        private void OnDestroy()
        {
            if (skills != null) skills.LaserFired -= OnLaserFired;
        }

        private void OnLaserFired()
        {
            if (CanAct()) attacks++;
        }

        private bool CanAct()
        {
            return skills != null && skills.enabled && (death == null || !death.IsDead) && Time.timeScale > 0f;
        }

        // ---------- Memantau aksi player ----------
        private void Update()
        {
            if (skipKey != KeyCode.None && Input.GetKeyDown(skipKey)) skipRequested = true;
            if (skills == null || !CanAct()) return;

            bool moveLocked = controller != null && controller.movementLocked;
            if (!moveLocked && (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.A) ||
                                Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.D)))
                moveTime += Time.deltaTime;

            if (skills.IsShielding) shieldTime += Time.deltaTime;

            bool dashing = skills.IsDashing;
            if (dashing && !wasDashing) dashes++;
            wasDashing = dashing;
        }

        private bool IsDone(TutorialAction a)
        {
            if (a.HasFlag(TutorialAction.Move) && moveTime < moveSeconds) return false;
            if (a.HasFlag(TutorialAction.Attack) && attacks < attackCount) return false;
            if (a.HasFlag(TutorialAction.Shield) && shieldTime < shieldSeconds) return false;
            if (a.HasFlag(TutorialAction.Dash) && dashes < dashCount) return false;
            return true;
        }

        // ---------- Alur tutorial ----------
        private IEnumerator TutorialRoutine()
        {
            yield return WaitUnscaled(startDelay);

            foreach (var step in steps)
            {
                if (skipRequested) break;
                if (step == null || step.card == null) continue;

                yield return WaitUnscaled(step.delayBefore);

                // Jangan menampilkan kartu saat player sedang mati
                while (death != null && death.IsDead) yield return null;

                // Player sudah bisa melakukan aksinya sebelum kartu muncul, atau Dash dimatikan di level ini: lewati
                if (step.required.HasFlag(TutorialAction.Dash) && !skills.canDash) continue;
                if (IsDone(step.required)) continue;
                if (skipRequested) break;

                step.onShow.Invoke();
                PlaySfx(appearSound);
                yield return Animate(step.card, true);

                while (!IsDone(step.required) && !skipRequested) yield return null;

                if (!skipRequested)
                {
                    step.onComplete.Invoke();
                    PlaySfx(completeSound);
                    yield return Pop(step.card);
                    yield return WaitUnscaled(step.lingerAfterDone);
                }

                yield return Animate(step.card, false);
            }

            Finish();
        }

        private void Finish()
        {
            IsFinished = true;
            if (rememberCompleted)
            {
                PlayerPrefs.SetInt(prefsKey, 1);
                PlayerPrefs.Save();
            }
            onTutorialFinished.Invoke();
        }

        // ---------- Animasi kartu ----------
        private IEnumerator Animate(CanvasGroup card, bool show)
        {
            var rt = (RectTransform)card.transform;
            Vector2 end = finalPositions.ContainsKey(card) ? finalPositions[card] : rt.anchoredPosition;
            Vector2 off = end + slideOffset;

            if (show) card.gameObject.SetActive(true);

            float t = 0f;
            while (t < fadeTime)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / fadeTime);
                k = 1f - (1f - k) * (1f - k);

                card.alpha = show ? k : 1f - k;
                rt.anchoredPosition = show ? Vector2.Lerp(off, end, k) : Vector2.Lerp(end, off, k);
                yield return null;
            }

            card.alpha = show ? 1f : 0f;
            rt.anchoredPosition = show ? end : off;
            if (!show) card.gameObject.SetActive(false);
        }

        // Efek "pop" kecil saat aksi berhasil
        private IEnumerator Pop(CanvasGroup card)
        {
            var rt = (RectTransform)card.transform;
            Vector3 baseScale = rt.localScale;
            const float duration = 0.25f;

            float t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Sin(Mathf.Clamp01(t / duration) * Mathf.PI); // 0 -> 1 -> 0
                rt.localScale = baseScale * (1f + 0.12f * k);
                yield return null;
            }
            rt.localScale = baseScale;
        }

        private static IEnumerator WaitUnscaled(float seconds)
        {
            float t = 0f;
            while (t < seconds)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        private static void PlaySfx(AudioClip clip)
        {
            if (clip != null && AudioManager.Instance != null) AudioManager.Instance.PlaySfx(clip);
        }
    }
}