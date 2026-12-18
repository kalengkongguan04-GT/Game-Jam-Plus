using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Cainos.PixelArtTopDown_Basic
{
    [System.Serializable]
    public class GuiderStep
    {
        [TextArea(2, 4)] public string text;
        [Tooltip("Lama tampil (detik). Diabaikan jika Until Stage Cleared dicentang.")]
        public float duration = 15f;
        [Tooltip("Jika dicentang, pesan tetap tampil sampai Target Room bersih dari musuh.")]
        public bool untilStageCleared = false;
        [Tooltip("Jika dicentang, pesan langsung hilang saat player men-trigger ruangan monster.")]
        public bool hideOnCombatRoomTrigger = true;
        [Tooltip("Gambar tutorial opsional yang ikut tampil di dalam bubble Guider.")]
        public Sprite image;
    }

    // Pasang di objek dengan Collider2D (Is Trigger) untuk memunculkan pesan Guider saat player lewat,
    // atau centang Trigger On Start untuk langsung muncul saat level dimulai.
    public class GuiderTrigger : MonoBehaviour
    {
        [Header("Teks Guider (Tunggal)")]
        [TextArea(2, 5)]
        public string guiderText = "Gunakan WASD untuk bergerak, Klik Kiri menembak, dan Klik Kanan untuk Shield!";
        public Sprite guiderImage;

        [Header("Atau Urutan Teks Guider (Opsional)")]
        [Tooltip("Jika diisi, akan memutar urutan pesan satu per satu (misal Stage 1 Level 1).")]
        public List<GuiderStep> sequence = new List<GuiderStep>();
        [Tooltip("Referensi RoomLockdown untuk langkah yang memakai 'Until Stage Cleared'.")]
        public RoomLockdown targetRoom;

        [Header("Perilaku")]
        [Tooltip("Lama bubble chat tampil (detik) sebelum menghilang otomatis.")]
        public float displayDuration = 15f;
        [Tooltip("true = langsung hilang saat player memasuki ruangan penuh monster.")]
        public bool hideOnCombatRoomTrigger = true;
        [Tooltip("true = hanya muncul sekali.")]
        public bool triggerOnce = true;
        [Tooltip("true = otomatis muncul saat scene dimulai (tanpa perlu disentuh collider).")]
        public bool triggerOnStart = false;
        public float startDelay = 0.6f;

        [Header("Audio Opsional")]
        public AudioClip appearSfx;
        public AudioSource sfxSource;

        [Header("Event")]
        public UnityEvent onTriggered;

        private bool hasTriggered;
        private Coroutine sequenceRoutine;

        private void Awake()
        {
            var col = GetComponent<Collider2D>();
            if (col != null) col.isTrigger = true;
        }

        private void Start()
        {
            if (triggerOnStart)
                StartCoroutine(StartDelayRoutine());
        }

        private IEnumerator StartDelayRoutine()
        {
            if (startDelay > 0f) yield return new WaitForSeconds(startDelay);
            TriggerGuider();
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!other.CompareTag("Player")) return;
            TriggerGuider();
        }

        public void TriggerGuider()
        {
            if (triggerOnce && hasTriggered) return;

            if (sequence != null && sequence.Count > 0)
            {
                hasTriggered = true;
                if (sequenceRoutine != null) StopCoroutine(sequenceRoutine);
                sequenceRoutine = StartCoroutine(PlaySequenceRoutine());
                onTriggered?.Invoke();
                return;
            }

            if (string.IsNullOrWhiteSpace(guiderText)) return;

            hasTriggered = true;
            float dur = displayDuration > 0f ? displayDuration : 15f;
            ShowGuiderMessage(guiderText, dur, hideOnCombatRoomTrigger, appearSfx, guiderImage);
            onTriggered?.Invoke();
        }

        public void HideGuider()
        {
            if (sequenceRoutine != null)
            {
                StopCoroutine(sequenceRoutine);
                sequenceRoutine = null;
            }
            GuiderHUD.Dismiss();
        }

        public void ResetTrigger()
        {
            hasTriggered = false;
            HideGuider();
        }

        private IEnumerator PlaySequenceRoutine()
        {
            for (int i = 0; i < sequence.Count; i++)
            {
                var step = sequence[i];
                if (step == null || string.IsNullOrWhiteSpace(step.text)) continue;

                if (step.untilStageCleared && targetRoom != null)
                {
                    ShowGuiderMessage(step.text, 999f, step.hideOnCombatRoomTrigger, appearSfx, step.image);
                    while (targetRoom != null && targetRoom.HasAnyRemainingEnemies())
                        yield return null;

                    GuiderHUD.Dismiss();
                    yield return new WaitForSeconds(0.28f);
                }
                else
                {
                    float dur = step.duration > 0f ? step.duration : (displayDuration > 0f ? displayDuration : 15f);
                    ShowGuiderMessage(step.text, dur, step.hideOnCombatRoomTrigger, appearSfx, step.image);

                    float elapsed = 0f;
                    while (elapsed < dur)
                    {
                        if (!PauseManager.IsPaused) elapsed += Time.deltaTime;
                        yield return null;
                    }

                    yield return new WaitForSeconds(0.28f);
                }
            }

            sequenceRoutine = null;
        }

        private void ShowGuiderMessage(string text, float duration, bool hideOnCombat, AudioClip clip, Sprite tutorialImage = null)
        {
            GuiderHUD.Show(text, duration, hideOnCombat, clip, tutorialImage);

            if (clip == null) return;
            if (sfxSource != null)
            {
                sfxSource.PlayOneShot(clip);
            }
            else if (AudioManager.Instance == null && FindObjectOfType<AudioListener>() != null && Camera.main != null)
            {
                AudioSource.PlayClipAtPoint(clip, Camera.main.transform.position);
            }
        }

        private void OnDrawGizmos()
        {
            var box = GetComponent<BoxCollider2D>();
            if (box == null) return;
            Gizmos.color = new Color(0.25f, 0.78f, 1f, 0.75f);
            Gizmos.DrawWireCube(box.bounds.center, box.bounds.size);
        }
    }
}