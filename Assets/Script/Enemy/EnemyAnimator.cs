using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Cainos.PixelArtTopDown_Basic
{
    public interface IEnemyAnimSource
    {
        bool IsChasing { get; }
        bool IsAttacking { get; }
        bool IsDead { get; }
        float DeathDestroyDelay { get; }
        event System.Action OnWindupStart;
        event System.Action OnAttackFire;
        event System.Action OnDied;
    }

    public interface IEnemyAttackVariant
    {
        int AttackVariant { get; }
    }

    public enum AttackAnimStart
    {
        WindupStart,  // animasi attack mulai bersamaan dengan aba-aba (cocok kalau animasinya sudah termasuk gerak bersiap)
        AttackFire    // animasi attack mulai saat serangan keluar (peluru ditembak / area serang aktif)
    }

    // Pasang di prefab musuh / boss (satu objek dengan EnemyAI atau BossAI).
    // Membaca kecepatan Rigidbody2D dan status IEnemyAnimSource tiap frame, lalu mengisi parameter Animator.
    //
    // Dibuat untuk musuh yang hanya punya animasi: Jalan Kanan, Jalan Kiri, dan Attack.
    //   - Idle  = animasi jalan yang dibekukan (freezeWhenIdle)
    //   - Mati  = sprite memudar (fallbackDeathFade) kalau tidak ada trigger Die
    //
    // Parameter Animator (semuanya opsional, yang tidak ada dilewati tanpa error):
    //   Direction (Int)     : 2 = kanan, 3 = kiri
    //   Attack    (Trigger) : serangan
    //   IsMoving  (Bool)    : jalan atau diam (kalau kamu punya animasi idle)
    //   Windup    (Trigger) : aba-aba (kalau kamu punya animasi aba-aba)
    //   Die       (Trigger) : mati (kalau kamu punya animasi mati)
    public class EnemyAnimator : MonoBehaviour
    {
        [Header("Referensi (kosong = dicari otomatis)")]
        public Animator animator;
        public SpriteRenderer spriteRenderer;

        [Header("Menghadap kiri/kanan")]
        [Tooltip("false = pakai parameter Direction (animasi jalan kiri dan kanan terpisah, ini kasus kamu). true = satu animasi lalu sprite dibalik.")]
        public bool useFlipX = false;
        [Tooltip("(useFlipX) Centang kalau gambar asli sprite menghadap kanan.")]
        public bool spriteFacesRight = true;
        [Tooltip("Kalau arah hadap terbalik di game, centang ini.")]
        public bool invertFacing = false;

        [Header("Gerak")]
        public float moveThreshold = 0.25f;
        public float stopDelay = 0.1f;
        [Tooltip("Animasi jalan dibekukan saat musuh diam (jadi pose idle).")]
        public bool freezeWhenIdle = true;

        [Header("Attack (satu animasi untuk semua arah)")]
        public AttackAnimStart attackAnimStart = AttackAnimStart.WindupStart;
        [Tooltip("Nama state attack di Animator. Dipakai untuk tahu kapan animasi attack sedang main.")]
        public string attackStateName = "Attack";
        [Tooltip("Centang kalau animasi Attack hanya SATU arah, supaya sprite otomatis dibalik saat musuh menyerang ke sisi lain.")]
        public bool attackSingleDirection = false;
        [Tooltip("Arah gambar asli animasi Attack. Dipakai kalau Attack Single Direction dicentang.")]
        public bool attackSpriteFacesRight = true;

        [Header("Mati")]
        [Tooltip("Kalau tidak ada animasi mati: sprite memudar selama Death Destroy Delay di EnemyAI.")]
        public bool fallbackDeathFade = true;
        public Color hitFlashColor = new Color(0.45f, 0.95f, 1f, 1f);
        public float hitFlashDuration = 0.08f;

        [Header("Nama parameter Animator")]
        public string moveBool = "IsMoving";
        public string directionInt = "Direction";
        public string windupTrigger = "Windup";
        public string attackTrigger = "Attack";
        public string attackTypeInt = "AttackType";
        public string dieTrigger = "Die";

        private const int DirRight = 2;
        private const int DirLeft = 3;

        private IEnemyAnimSource ai;
        private IEnemyAttackVariant attackVariantSource;
        private Rigidbody2D rb;
        private Transform player;
        private readonly HashSet<string> parameters = new HashSet<string>();

        private bool facingRight = true;
        private bool lastRight = true;
        private float lastMoveTime = -10f;
        private float runUntil;           // animator dipaksa jalan sampai waktu ini (supaya transisi bisa terjadi)
        private float attackStartedTime = -10f;
        private Vector3 baseScale = Vector3.one;

        private void Awake()
        {
            ai = GetComponent<IEnemyAnimSource>();
            attackVariantSource = GetComponent<IEnemyAttackVariant>();
            rb = GetComponent<Rigidbody2D>();
            baseScale = transform.localScale;
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();

            if (animator != null)
                foreach (var p in animator.parameters) parameters.Add(p.name);
        }

        private void Start()
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }

        private void OnEnable()
        {
            if (ai == null) ai = GetComponent<IEnemyAnimSource>();
            if (attackVariantSource == null) attackVariantSource = GetComponent<IEnemyAttackVariant>();
            if (ai == null) return;
            ai.OnWindupStart += HandleWindup;
            ai.OnAttackFire += HandleFire;
            ai.OnDied += HandleDied;
        }

        private void OnDisable()
        {
            if (ai == null) return;
            ai.OnWindupStart -= HandleWindup;
            ai.OnAttackFire -= HandleFire;
            ai.OnDied -= HandleDied;
        }

        private void Update()
        {
            if (animator == null || ai == null || ai.IsDead) return;

            bool attackAnim = IsAttackAnimActive();

            // ---- Jalan atau diam ----
            bool moving = false;
            if (!ai.IsAttacking)
            {
                if (rb.velocity.magnitude > moveThreshold) lastMoveTime = Time.time;
                moving = Time.time - lastMoveTime <= stopDelay;
            }
            SetBool(moveBool, moving);

            // ---- Arah hadap ----
            if (!ai.IsAttacking)
            {
                if (ai.IsChasing && player != null)
                {
                    float dx = player.position.x - transform.position.x;
                    if (Mathf.Abs(dx) > 0.05f) facingRight = dx > 0f;
                }
                else if (Mathf.Abs(rb.velocity.x) > moveThreshold)
                {
                    facingRight = rb.velocity.x > 0f;
                }
            }

            bool right = invertFacing ? !facingRight : facingRight;

            // Arah berubah: beri waktu animator untuk pindah state walau sedang dibekukan
            if (right != lastRight)
            {
                runUntil = Time.time + 0.2f;
                lastRight = right;
            }

            if (useFlipX)
            {
                if (spriteRenderer != null)
                    spriteRenderer.flipX = spriteFacesRight ? !right : right;
            }
            else
            {
                SetInt(directionInt, right ? DirRight : DirLeft);

                // Animasi attack satu arah: balik sprite hanya selama animasi attack
                if (attackSingleDirection && spriteRenderer != null)
                    spriteRenderer.flipX = attackAnim && (attackSpriteFacesRight ? !right : right);
            }

            // ---- Idle: bekukan animasi jalan ----
            if (freezeWhenIdle)
            {
                bool run = moving || attackAnim || Time.time < runUntil || animator.IsInTransition(0);
                animator.speed = run ? 1f : 0f;
            }
        }

        private bool IsAttackAnimActive()
        {
            if (Time.time - attackStartedTime < 0.15f) return true;
            if (string.IsNullOrEmpty(attackStateName)) return ai.IsAttacking;

            var curr = animator.GetCurrentAnimatorStateInfo(0);
            if (curr.IsName(attackStateName) || curr.IsTag("Attack")) return true;

            if (animator.IsInTransition(0))
            {
                var next = animator.GetNextAnimatorStateInfo(0);
                if (next.IsName(attackStateName) || next.IsTag("Attack")) return true;
            }
            return false;
        }

        // ---------- Event dari EnemyAI ----------
        private void HandleWindup()
        {
            SetTrigger(windupTrigger);
            if (attackAnimStart == AttackAnimStart.WindupStart) PlayAttack();
        }

        private void HandleFire()
        {
            if (attackAnimStart == AttackAnimStart.AttackFire) PlayAttack();
        }

        private void PlayAttack()
        {
            attackStartedTime = Time.time;
            runUntil = Time.time + 0.2f;
            if (animator != null) animator.speed = 1f; // animator yang beku tidak bisa pindah state
            if (attackVariantSource != null)
                SetInt(attackTypeInt, attackVariantSource.AttackVariant);
            SetTrigger(attackTrigger);
        }

        private void HandleDied()
        {
            SetBool(moveBool, false);

            if (animator != null && parameters.Contains(dieTrigger))
            {
                animator.speed = 1f;
                SetTrigger(dieTrigger);
                if (spriteRenderer != null) StartCoroutine(HitFlashOnly());
            }
            else if (fallbackDeathFade && spriteRenderer != null)
            {
                if (animator != null) animator.speed = 0f; // bekukan di pose terakhir
                StartCoroutine(FadeOut(ai.DeathDestroyDelay));
            }
        }

        private IEnumerator HitFlashOnly()
        {
            Color original = spriteRenderer.color;
            spriteRenderer.color = hitFlashColor;
            yield return new WaitForSeconds(hitFlashDuration);
            if (spriteRenderer != null) spriteRenderer.color = original;
        }

        private IEnumerator FadeOut(float duration)
        {
            if (duration <= 0f) yield break;

            Color startColor = spriteRenderer.color;
            Vector3 popScale = baseScale * 1.2f;
            Vector3 endScale = baseScale * 0.65f;

            // Fase 1: kilatan hit-flash + scale pop
            float flashTime = Mathf.Min(hitFlashDuration, duration * 0.4f);
            spriteRenderer.color = hitFlashColor;
            transform.localScale = popScale;
            if (flashTime > 0f) yield return new WaitForSeconds(flashTime);

            // Fase 2: menyusut sambil memudar
            float fadeTime = Mathf.Max(0.01f, duration - flashTime);
            float t = 0f;
            while (t < fadeTime)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / fadeTime);
                Color c = Color.Lerp(hitFlashColor, startColor, Mathf.Clamp01(k * 2f));
                c.a = startColor.a * (1f - k);
                spriteRenderer.color = c;
                transform.localScale = Vector3.Lerp(popScale, endScale, k);
                yield return null;
            }
        }

        // ---------- Helper aman: parameter yang tidak ada dilewati ----------
        private void SetBool(string name, bool value)
        {
            if (animator != null && parameters.Contains(name)) animator.SetBool(name, value);
        }

        private void SetInt(string name, int value)
        {
            if (animator != null && parameters.Contains(name)) animator.SetInteger(name, value);
        }

        private void SetTrigger(string name)
        {
            if (animator != null && parameters.Contains(name)) animator.SetTrigger(name);
        }
    }
}