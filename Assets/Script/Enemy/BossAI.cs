using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Cainos.PixelArtTopDown_Basic
{
    // AI terpisah khusus Boss (HP banyak, Skill 1: Speed Boost berkala, Skill 2: Pukulan Gelombang).
    [RequireComponent(typeof(Rigidbody2D))]
    public class BossAI : MonoBehaviour, IHittable, IEnemyAnimSource, IEnemyAttackVariant
    {
        public static readonly List<BossAI> All = new List<BossAI>();
        public static BossAI ActiveBoss
        {
            get
            {
                for (int i = 0; i < All.Count; i++)
                    if (All[i] != null && !All[i].IsDead) return All[i];
                return null;
            }
        }

        [Header("HP Boss")]
        public int maxHp = 6;
        public Color hitFlashColor = new Color(0.45f, 0.95f, 1f, 1f);
        public float hitFlashDuration = 0.09f;
        public float hitKnockbackSpeed = 3.2f;
        public float hitKnockbackDuration = 0.1f;

        [Header("Layer")]
        public string enemyLayerName = "Enemy";

        [Header("Deteksi & Gerak")]
        public float detectRadius = 14f;
        public float loseRadius = 22f;
        public LayerMask obstacleMask;
        public float moveSpeed = 2.6f;

        [Header("Serangan 1 - Jarak Dekat (Utama)")]
        public float meleeTriggerRange = 2.2f;
        public float meleeWindup = 0.45f;
        public float meleeHitOffset = 1.15f;
        public float meleeHitRadius = 1.2f;
        public float meleeActiveTime = 0.14f;
        public float meleeLungeSpeed = 4.5f;
        public float meleeRecovery = 0.5f;
        public float meleeCooldown = 0.9f;
        public GameObject meleeTelegraph;

        [Header("Serangan 2 - Gelombang (Momen Random)")]
        public bool enableWaveAttack = true;
        public float waveTriggerRange = 4.2f;
        public Vector2 waveCooldownRange = new Vector2(5f, 9f);
        [Range(0f, 1f)] public float waveChance = 0.6f;
        public float waveWindup = 0.68f;
        public float waveRecovery = 0.75f;
        public Color waveWindupColor = new Color(1f, 0.65f, 0.2f, 1f);
        [Space]
        public bool spawnRingWave = true;
        public float ringMaxRadius = 4.5f;
        public float ringExpandSpeed = 7.5f;
        public bool ringCanShieldBlock = true;
        [Space]
        public int waveProjectileCount = 3;
        public float waveProjectileSpread = 45f;
        public float waveProjectileSpeed = 8f;
        public float waveProjectileLifetime = 2.5f;
        public bool waveCanShieldBlock = true;
        public Color waveColor = new Color(1f, 0.35f, 0.2f, 1f);

        [Header("Opsional - Speed Boost (Random Sesekali)")]
        public bool enableSpeedBoost = true;
        public Vector2 boostCooldownRange = new Vector2(10f, 16f);
        [Range(0f, 1f)] public float boostChance = 0.6f;
        public float boostChargeTime = 0.45f;
        public float boostDuration = 2.2f;
        public float boostSpeedMultiplier = 2.2f;
        public Color boostChargeColor = new Color(1f, 0.35f, 0.2f, 1f);
        public Color boostAfterimageColor = new Color(1f, 0.22f, 0.22f, 0.55f);
        public float boostAfterimageInterval = 0.07f;

        [Header("Mati & Juice")]
        public float deathDestroyDelay = 0.8f;
        public Color deathSparkColor = new Color(1f, 0.4f, 0.25f, 1f);
        public GameObject deathEffectPrefab;

        [Header("Audio (Opsional)")]
        public AudioClip hitClip;
        public AudioClip boostClip;
        public AudioClip slamClip;
        public AudioClip waveClip;
        public AudioClip dieClip;

        [Header("Event")]
        public UnityEvent onBossDied;

        // Status untuk EnemyAnimator & BossHealthBarUI
        public int CurrentHp { get; private set; }
        public int MaxHp => maxHp;
        public bool IsChasing { get; private set; }
        public bool IsAttacking { get; private set; }
        public bool IsBoosted { get; private set; }
        public bool IsDead { get; private set; }
        public int AttackVariant { get; private set; }
        public float DeathDestroyDelay => deathDestroyDelay;

        public event Action<int, int> OnHealthChanged;
        public event Action OnWindupStart;
        public event Action OnAttackFire;
        public event Action OnDied;

        private Rigidbody2D rb;
        private Transform player;
        private SpriteRenderer spriteRenderer;
        private Color baseColor = Color.white;
        private Vector3 baseScale = Vector3.one;

        private Vector2 desiredVelocity;
        private Vector2 knockbackVelocity;
        private float knockbackRemaining;
        private float nextAttackTime;
        private float nextWaveTime;
        private float nextBoostTime;
        private float afterimageTimer;
        private Coroutine hitFlashRoutine;

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;

            CurrentHp = Mathf.Max(1, maxHp);
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            if (spriteRenderer != null) baseColor = spriteRenderer.color;
            baseScale = transform.localScale;
            if (meleeTelegraph == null)
            {
                Transform t = transform.Find("MeleeTelegraph");
                if (t != null) meleeTelegraph = t.gameObject;
            }
            if (meleeTelegraph != null) meleeTelegraph.SetActive(false);

            if (obstacleMask.value == 0)
            {
                int wallLayer = LayerMask.NameToLayer("Wall");
                if (wallLayer >= 0) obstacleMask = 1 << wallLayer;
            }

            ApplyEnemyLayer();
        }

        private void Start()
        {
            ApplyEnemyLayer();
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
            nextWaveTime = Time.time + UnityEngine.Random.Range(waveCooldownRange.x, waveCooldownRange.y) * 0.6f;
            nextBoostTime = Time.time + UnityEngine.Random.Range(boostCooldownRange.x, boostCooldownRange.y) * 0.7f;
            OnHealthChanged?.Invoke(CurrentHp, maxHp);
        }

        private void Update()
        {
            if (IsDead || PauseManager.IsPaused) return;

            if (player == null)
            {
                var p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) player = p.transform;
                else { desiredVelocity = Vector2.zero; return; }
            }

            float dist = Vector2.Distance(transform.position, player.position);

            if (!IsChasing && dist <= detectRadius && HasLineOfSight())
                IsChasing = true;
            else if (IsChasing && dist > loseRadius)
                IsChasing = false;

            if (!IsChasing)
            {
                if (!IsAttacking) desiredVelocity = Vector2.zero;
                return;
            }

            // Opsional: Speed Boost muncul sesekali secara random saat mengejar
            if (enableSpeedBoost && !IsAttacking && !IsBoosted && Time.time >= nextBoostTime && dist > meleeTriggerRange)
            {
                if (UnityEngine.Random.value <= boostChance)
                {
                    StartCoroutine(SpeedBoostRoutine());
                    return;
                }
                nextBoostTime = Time.time + UnityEngine.Random.Range(3f, 5f);
            }

            if (!IsAttacking)
            {
                Vector2 toPlayer = ((Vector2)player.position - (Vector2)transform.position).normalized;
                float speed = moveSpeed * (IsBoosted ? boostSpeedMultiplier : 1f);
                desiredVelocity = dist > meleeTriggerRange * 0.75f ? toPlayer * speed : Vector2.zero;
            }

            // Trail bayangan saat Speed Boost aktif
            if (IsBoosted && !IsAttacking)
            {
                afterimageTimer += Time.deltaTime;
                if (afterimageTimer >= boostAfterimageInterval)
                {
                    afterimageTimer = 0f;
                    CombatFeedback.SpawnAfterimage(spriteRenderer, boostAfterimageColor, 0.2f);
                    int layerId = spriteRenderer != null ? spriteRenderer.sortingLayerID : 0;
                    int order = spriteRenderer != null ? spriteRenderer.sortingOrder - 1 : 0;
                    CombatFeedback.SpawnBurst(transform.position + Vector3.down * 0.45f, boostAfterimageColor, layerId, order, 2, 1.8f, 0.18f, 0.1f);
                }
            }

            // Serangan: pukulan jarak dekat (utama) atau serangan gelombang (momen random)
            if (!IsAttacking && Time.time >= nextAttackTime && HasLineOfSight())
            {
                if (enableWaveAttack && Time.time >= nextWaveTime && dist <= waveTriggerRange)
                {
                    if (UnityEngine.Random.value <= waveChance)
                    {
                        StartCoroutine(PerformStrikeRoutine(true));
                        return;
                    }
                    nextWaveTime = Time.time + UnityEngine.Random.Range(1.5f, 3f);
                }

                if (dist <= meleeTriggerRange)
                    StartCoroutine(PerformStrikeRoutine(false));
            }
        }

        private void FixedUpdate()
        {
            if (IsDead || rb == null) return;

            if (knockbackRemaining > 0f && !IsAttacking)
            {
                knockbackRemaining -= Time.fixedDeltaTime;
                float k = Mathf.Clamp01(knockbackRemaining / Mathf.Max(0.01f, hitKnockbackDuration));
                rb.velocity = knockbackVelocity * k;
                return;
            }

            rb.velocity = desiredVelocity;
        }

        // ================= SKILL 1: SPEED BOOST =================
        private IEnumerator SpeedBoostRoutine()
        {
            IsAttacking = true;
            desiredVelocity = Vector2.zero;
            PlaySfx(boostClip);

            int layerId = spriteRenderer != null ? spriteRenderer.sortingLayerID : 0;
            int order = spriteRenderer != null ? spriteRenderer.sortingOrder + 2 : 4;
            CombatFeedback.SpawnBurst(transform.position, boostChargeColor, layerId, order, 8, 4.2f, 0.22f, 0.14f);

            float t = 0f;
            while (t < boostChargeTime)
            {
                t += Time.deltaTime;
                if (spriteRenderer != null)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(t * 32f);
                    spriteRenderer.color = Color.Lerp(baseColor, boostChargeColor, pulse);
                }
                yield return null;
            }
            if (spriteRenderer != null) spriteRenderer.color = baseColor;

            IsAttacking = false;
            IsBoosted = true;
            afterimageTimer = 0f;
            CombatFeedback.SpawnAfterimage(spriteRenderer, boostAfterimageColor, 0.2f);

            float elapsed = 0f;
            while (elapsed < boostDuration && IsBoosted && !IsDead)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            IsBoosted = false;
            nextBoostTime = Time.time + UnityEngine.Random.Range(boostCooldownRange.x, Mathf.Max(boostCooldownRange.x, boostCooldownRange.y));
        }

        // ================= SERANGAN: MELEE UTAMA / GELOMBANG RANDOM =================
        private IEnumerator PerformStrikeRoutine(bool withWave)
        {
            IsAttacking = true;
            IsBoosted = false;
            desiredVelocity = Vector2.zero;

            Vector2 dir = ((Vector2)player.position - (Vector2)transform.position).normalized;
            float windupDuration = withWave ? waveWindup : meleeWindup;
            float telegraphMaxScale = withWave ? 1.15f : 1f;

            ShowTelegraph(dir, true, 0.5f);
            AttackVariant = withWave ? 1 : 0;
            OnWindupStart?.Invoke();

            if (withWave)
            {
                int layerId = spriteRenderer != null ? spriteRenderer.sortingLayerID : 0;
                int order = spriteRenderer != null ? spriteRenderer.sortingOrder + 2 : 4;
                CombatFeedback.SpawnBurst(transform.position, waveWindupColor, layerId, order, 6, 3.6f, 0.2f, 0.13f);
            }

            float wt = 0f;
            while (wt < windupDuration)
            {
                wt += Time.deltaTime;
                float progress = Mathf.Clamp01(wt / Mathf.Max(0.01f, windupDuration));
                ShowTelegraph(dir, true, Mathf.Lerp(0.55f, telegraphMaxScale, progress));

                if (withWave && spriteRenderer != null)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(wt * 28f);
                    spriteRenderer.color = Color.Lerp(baseColor, waveWindupColor, pulse);
                }
                yield return null;
            }
            if (spriteRenderer != null) spriteRenderer.color = baseColor;

            ShowTelegraph(dir, false, 1f);
            OnAttackFire?.Invoke();
            PlaySfx(withWave && waveClip != null ? waveClip : slamClip);

            // Lunge singkat & pukul area dekat
            float t = 0f;
            bool contact = false;
            desiredVelocity = dir * meleeLungeSpeed;
            while (t < meleeActiveTime)
            {
                if (!contact) contact = CheckMeleeHit(dir);
                t += Time.deltaTime;
                yield return null;
            }
            desiredVelocity = Vector2.zero;

            if (withWave)
            {
                Vector2 slamPos = (Vector2)transform.position + dir * meleeHitOffset;
                SpawnShockwaves(slamPos, dir);
                CombatFeedback.ShakeCamera(0.16f, 0.16f);
                nextWaveTime = Time.time + UnityEngine.Random.Range(waveCooldownRange.x, Mathf.Max(waveCooldownRange.x, waveCooldownRange.y));
            }
            else
            {
                CombatFeedback.ShakeCamera(0.06f, 0.08f);
            }

            yield return new WaitForSeconds(withWave ? waveRecovery : meleeRecovery);

            nextAttackTime = Time.time + meleeCooldown;
            IsAttacking = false;
        }

        private void SpawnShockwaves(Vector2 slamPos, Vector2 dir)
        {
            int layerId = spriteRenderer != null ? spriteRenderer.sortingLayerID : 0;
            int order = spriteRenderer != null ? spriteRenderer.sortingOrder + 1 : 3;

            CombatFeedback.SpawnBurst(slamPos, waveColor, layerId, order + 1, 10, 5.2f, 0.24f, 0.15f);

            if (spawnRingWave)
            {
                BossShockwave.SpawnRing(
                    slamPos,
                    0.6f,
                    ringMaxRadius,
                    ringExpandSpeed,
                    waveColor,
                    layerId,
                    order,
                    true,
                    ringCanShieldBlock);
            }

            if (waveProjectileCount > 0)
            {
                float baseAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                float step = waveProjectileCount > 1 ? waveProjectileSpread / (waveProjectileCount - 1) : 0f;
                float startAngle = baseAngle - waveProjectileSpread * 0.5f;

                for (int i = 0; i < waveProjectileCount; i++)
                {
                    float a = (waveProjectileCount == 1 ? baseAngle : startAngle + step * i) * Mathf.Deg2Rad;
                    Vector2 waveDir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    BossShockwave.SpawnProjectile(
                        slamPos,
                        waveDir,
                        waveProjectileSpeed,
                        waveProjectileLifetime,
                        waveColor,
                        obstacleMask,
                        layerId,
                        order + 1,
                        true,
                        waveCanShieldBlock);
                }
            }
        }

        private bool CheckMeleeHit(Vector2 dir)
        {
            Vector2 center = (Vector2)transform.position + dir * meleeHitOffset;
            foreach (var col in Physics2D.OverlapCircleAll(center, meleeHitRadius))
            {
                if (!col.CompareTag("Player")) continue;
                var death = col.GetComponentInParent<PlayerDeath>();
                if (death != null) death.TryHit(transform.position);
                return true;
            }
            return false;
        }

        private void ShowTelegraph(Vector2 dir, bool show, float scaleFactor)
        {
            if (meleeTelegraph == null) return;
            if (show)
            {
                meleeTelegraph.transform.position = (Vector2)transform.position + dir * meleeHitOffset;
                Transform parent = meleeTelegraph.transform.parent;
                float parentScale = parent != null ? Mathf.Abs(parent.lossyScale.x) : 1f;
                meleeTelegraph.transform.localScale = Vector3.one * (meleeHitRadius * 2f * scaleFactor / Mathf.Max(0.0001f, parentScale));
            }
            meleeTelegraph.SetActive(show);
        }

        // ================= DAMAGE & MATI =================
        public void OnLaserHit() => OnLaserHit(Vector2.zero);

        public void OnLaserHit(Vector2 hitDirection)
        {
            if (IsDead) return;

            IsChasing = true;
            CurrentHp = Mathf.Max(0, CurrentHp - 1);
            OnHealthChanged?.Invoke(CurrentHp, maxHp);

            int layerId = spriteRenderer != null ? spriteRenderer.sortingLayerID : 0;
            int order = spriteRenderer != null ? spriteRenderer.sortingOrder + 2 : 5;

            if (CurrentHp > 0)
            {
                PlaySfx(hitClip);
                CombatFeedback.SpawnBurst(transform.position, hitFlashColor, layerId, order, 8, 4.5f, 0.22f, 0.14f);
                CombatFeedback.ShakeCamera(0.1f, 0.12f);

                if (hitDirection.sqrMagnitude > 0.001f && hitKnockbackSpeed > 0f && !IsAttacking)
                {
                    knockbackVelocity = hitDirection.normalized * hitKnockbackSpeed;
                    knockbackRemaining = hitKnockbackDuration;
                }

                if (spriteRenderer != null && gameObject.activeInHierarchy)
                {
                    if (hitFlashRoutine != null) StopCoroutine(hitFlashRoutine);
                    hitFlashRoutine = StartCoroutine(HitFlashRoutine());
                }
                return;
            }

            Die();
        }

        private IEnumerator HitFlashRoutine()
        {
            spriteRenderer.color = hitFlashColor;
            yield return new WaitForSeconds(hitFlashDuration);
            if (spriteRenderer != null && !IsDead) spriteRenderer.color = baseColor;
            hitFlashRoutine = null;
        }

        private void Die()
        {
            IsDead = true;
            IsBoosted = false;
            IsAttacking = false;
            desiredVelocity = Vector2.zero;

            StopAllCoroutines();
            transform.localScale = baseScale;
            if (spriteRenderer != null) spriteRenderer.color = baseColor;
            ShowTelegraph(Vector2.right, false, 1f);
            rb.velocity = Vector2.zero;
            All.Remove(this);

            foreach (var c in GetComponentsInChildren<Collider2D>())
                c.enabled = false;

            PlaySfx(dieClip);
            int layerId = spriteRenderer != null ? spriteRenderer.sortingLayerID : 0;
            int order = spriteRenderer != null ? spriteRenderer.sortingOrder + 2 : 5;
            CombatFeedback.SpawnBurst(transform.position, deathSparkColor, layerId, order, 18, 6.5f, 0.38f, 0.18f);
            CombatFeedback.SpawnRingPulse(transform.position, deathSparkColor, 0.35f, 2.6f, 0.42f, layerId, order);
            CombatFeedback.TriggerHitStop(0.22f, 0.22f);
            CombatFeedback.ShakeCamera(0.24f, 0.28f);
            if (deathEffectPrefab != null)
                Instantiate(deathEffectPrefab, transform.position, Quaternion.identity);

            OnDied?.Invoke();
            onBossDied?.Invoke();
            Destroy(gameObject, deathDestroyDelay);
        }

        private bool HasLineOfSight()
        {
            return !Physics2D.Linecast(transform.position, player.position, obstacleMask);
        }

        private void PlaySfx(AudioClip clip)
        {
            if (clip != null && AudioManager.Instance != null)
                AudioManager.Instance.PlaySfx(clip);
        }

        private void ApplyEnemyLayer()
        {
            if (string.IsNullOrEmpty(enemyLayerName)) return;
            int layer = LayerMask.NameToLayer(enemyLayerName);
            if (layer >= 0) SetLayerRecursively(gameObject, layer);
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform child in go.transform)
                SetLayerRecursively(child.gameObject, layer);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, detectRadius);
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, meleeTriggerRange);
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(transform.position + Vector3.right * meleeHitOffset, meleeHitRadius);
        }
    }
}
