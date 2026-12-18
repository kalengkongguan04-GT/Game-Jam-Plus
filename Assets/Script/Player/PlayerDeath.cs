using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Cainos.PixelArtTopDown_Basic
{
    // Sistem nyawa & kematian player:
    // - useHealthSystem = false : mati 1 hit (tanpa HP Bar).
    // - useHealthSystem = true  : memakai sistem HP + otomatis menampilkan HP Bar di HUD.
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerDeath : MonoBehaviour
    {
        [Header("Sistem HP (Toggle)")]
        [Tooltip("Centang = pakai sistem HP & tampilkan HP Bar. Kosongkan = mati 1 hit.")]
        public bool useHealthSystem = false;
        [Min(1)] public int maxHp = 3;
        [Tooltip("Kebal sementara (detik) setelah terkena hit saat HP masih tersisa.")]
        public float hitInvincibilityDuration = 1.0f;
        public Color damageFlashColor = new Color(1f, 0.35f, 0.35f, 1f);

        [Header("Tampilan HP Bar (Saat Sistem HP Aktif)")]
        public Vector2 hpBarOffset = new Vector2(138.8f, -115f);
        public Vector2 hpBarSize = new Vector2(240f, 22f);
        public Color hpBarColor = new Color(0.92f, 0.24f, 0.28f, 1f);
        public Color hpTrailColor = new Color(1f, 0.72f, 0.4f, 0.9f);

        [Header("Respawn")]
        public float respawnDelay = 0.6f;
        public bool invincibleWhileDashing = true;   // i-frame saat dash
        public bool godMode = false;                 // cheat/testing: tidak bisa mati sama sekali
        public float respawnGraceTime = 1f;          // kebal sebentar setelah respawn (detik), 0 = tidak ada
        public string projectileTag = "EnemyProjectile";
        public DeathScreen deathScreen;              // opsional: layar fade + tulisan DEAD (dicari otomatis kalau kosong)

        [Header("Game Feel & Efek")]
        public bool enableDeathEffects = true;
        [Range(0f, 0.5f)] public float deathShakeIntensity = 0.22f;
        public Color deathBurstColor = new Color(1f, 0.3f, 0.3f, 1f);
        public GameObject deathEffectPrefab;
        public AudioClip hitClip;
        public UnityEvent onPlayerDamaged;
        public UnityEvent onPlayerDeath;

        public int CurrentHp { get; private set; }
        public int MaxHp => Mathf.Max(1, maxHp);
        public bool IsDead { get; private set; }

        public event Action<int, int> OnHealthChanged;

        private Vector3 respawnPoint;
        private float graceUntil;
        private Rigidbody2D rb;
        private PlayerEnergy energy;
        private PlayerSkills skills;
        private TopDownCharacterController controller;
        private SpriteRenderer bodySprite;
        private Color baseSpriteColor = Color.white;
        private Coroutine hitFlashRoutine;

        // HP Bar UI
        private GameObject hpCanvasGo;
        private CanvasGroup hpGroup;
        private Image hpFillImage;
        private Image hpTrailImage;
        private TMP_Text hpLabelText;
        private float targetHpFill = 1f;
        private bool wasUsingHealthSystem;
        private bool wasCriticalVignette;
        private static Sprite cachedSolidSprite;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            energy = GetComponent<PlayerEnergy>();
            skills = GetComponent<PlayerSkills>();
            controller = GetComponent<TopDownCharacterController>();
            bodySprite = GetComponent<SpriteRenderer>();
            if (bodySprite != null) baseSpriteColor = bodySprite.color;

            respawnPoint = transform.position; // posisi awal = checkpoint pertama
            if (deathScreen == null) deathScreen = FindObjectOfType<DeathScreen>(true);

            CurrentHp = MaxHp;
            wasUsingHealthSystem = useHealthSystem;
            BuildHealthBarUI();
            SyncHealthBarState(true);
        }

        private void Start()
        {
            OnHealthChanged?.Invoke(CurrentHp, MaxHp);
            SyncHealthBarState(true);
        }

        private void Update()
        {
            if (useHealthSystem != wasUsingHealthSystem)
            {
                wasUsingHealthSystem = useHealthSystem;
                if (useHealthSystem && CurrentHp <= 0) CurrentHp = MaxHp;
                OnHealthChanged?.Invoke(CurrentHp, MaxHp);
            }

            SyncHealthBarState(false);

            bool critical = useHealthSystem && !IsDead && CurrentHp == 1 && MaxHp > 1;
            if (critical)
            {
                wasCriticalVignette = true;
                float pulse = 0.13f + 0.09f * (0.5f + 0.5f * Mathf.Sin(Time.time * 5.5f));
                CombatFeedback.SetPersistentVignette(pulse, new Color(0.92f, 0.12f, 0.12f, 1f));
            }
            else if (wasCriticalVignette)
            {
                wasCriticalVignette = false;
                CombatFeedback.SetPersistentVignette(0f, Color.clear);
            }
        }

        private void OnDestroy()
        {
            if (hpCanvasGo != null) Destroy(hpCanvasGo);
        }

        public void SetCheckpoint(Vector3 position) => respawnPoint = position;

        public void AddMaxHp(int amount, bool healFull = true)
        {
            if (amount <= 0) return;
            maxHp = MaxHp + amount;
            CurrentHp = healFull ? MaxHp : Mathf.Min(MaxHp, CurrentHp + amount);
            OnHealthChanged?.Invoke(CurrentHp, MaxHp);
        }

        public void HealFull()
        {
            CurrentHp = MaxHp;
            OnHealthChanged?.Invoke(CurrentHp, MaxHp);
        }

        // Dipanggil peluru/musuh. Kembalikan true kalau player benar-benar kena.
        // dashCanDodge / shieldCanBlock: apakah dash/shield boleh menyelamatkan player dari serangan ini.
        // shieldIgnoresDirection: true = shield aktif melindungi dari arah mana pun (dipakai jebakan laser / gelombang cincin).
        // requirePerfectDash: true = hanya dash dalam jendela waktu sempit (perfectDashWindow) yang bisa menghindari serangan.
        public bool TryHit(Vector2 sourcePosition, bool dashCanDodge = true, bool shieldCanBlock = true, bool shieldIgnoresDirection = false, bool requirePerfectDash = false)
        {
            if (IsDead || godMode || Time.time < graceUntil) return false;

            if (dashCanDodge && invincibleWhileDashing && skills != null && skills.IsDashing)
            {
                if (!requirePerfectDash || skills.IsPerfectDashing())
                {
                    if (requirePerfectDash) skills.NotifyPerfectDodge(transform.position);
                    return false;
                }
            }

            // Shield aktif memblokir serangan dari depan (atau segala arah jika shieldIgnoresDirection)
            if (shieldCanBlock && skills != null && skills.IsShielding)
            {
                if (shieldIgnoresDirection || skills.CanShieldBlockFrom(sourcePosition))
                {
                    skills.NotifyShieldBlocked(sourcePosition);
                    return false;
                }
            }

            if (useHealthSystem)
            {
                CurrentHp = Mathf.Max(0, CurrentHp - 1);
                OnHealthChanged?.Invoke(CurrentHp, MaxHp);

                if (CurrentHp > 0)
                {
                    graceUntil = Time.time + Mathf.Max(0.1f, hitInvincibilityDuration);
                    PlayDamageFeedback();
                    PlaySfx(hitClip);
                    onPlayerDamaged?.Invoke();
                    return true;
                }
            }

            PlaySfx(hitClip);
            Die();
            return true;
        }

        private void PlaySfx(AudioClip clip)
        {
            if (clip == null) return;
            if (AudioManager.Instance != null) AudioManager.Instance.PlaySfx(clip);
            else AudioSource.PlayClipAtPoint(clip, transform.position);
        }

        private void PlayDamageFeedback()
        {
            if (enableDeathEffects)
            {
                CombatFeedback.FlashScreen(new Color(0.95f, 0.14f, 0.14f, 1f), 0.34f, 0.38f);
                CombatFeedback.ShakeCamera(Mathf.Min(0.14f, deathShakeIntensity), 0.16f);
                int layerId = bodySprite != null ? bodySprite.sortingLayerID : 0;
                int order = bodySprite != null ? bodySprite.sortingOrder + 2 : 5;
                CombatFeedback.SpawnBurst(transform.position, deathBurstColor, layerId, order, 8, 4.2f, 0.22f, 0.14f);
            }

            if (bodySprite != null && gameObject.activeInHierarchy)
            {
                if (hitFlashRoutine != null) StopCoroutine(hitFlashRoutine);
                hitFlashRoutine = StartCoroutine(HitBlinkRoutine());
            }
        }

        private IEnumerator HitBlinkRoutine()
        {
            float duration = Mathf.Max(0.15f, hitInvincibilityDuration);
            float t = 0f;
            while (t < duration && !IsDead)
            {
                t += Time.deltaTime;
                float blink = Mathf.Sin(t * 28f);
                bodySprite.color = blink > 0f ? damageFlashColor : new Color(baseSpriteColor.r, baseSpriteColor.g, baseSpriteColor.b, 0.45f);
                yield return null;
            }

            if (bodySprite != null) bodySprite.color = baseSpriteColor;
            hitFlashRoutine = null;
        }

        public void Die() => Die(false);

        public void Die(bool ignoreGodMode)
        {
            if (IsDead || (godMode && !ignoreGodMode)) return;
            if (useHealthSystem)
            {
                CurrentHp = 0;
                OnHealthChanged?.Invoke(CurrentHp, MaxHp);
            }
            StartCoroutine(DieRoutine());
        }

        private IEnumerator DieRoutine()
        {
            IsDead = true;
            if (hitFlashRoutine != null) { StopCoroutine(hitFlashRoutine); hitFlashRoutine = null; }
            if (bodySprite != null) bodySprite.color = baseSpriteColor;

            // Matikan kontrol
            if (skills != null) { skills.ResetState(); skills.enabled = false; }
            if (controller != null) controller.movementLocked = true;
            rb.velocity = Vector2.zero;

            if (enableDeathEffects)
            {
                CombatFeedback.ShakeCamera(deathShakeIntensity, 0.28f);
                int layerId = bodySprite != null ? bodySprite.sortingLayerID : 0;
                int order = bodySprite != null ? bodySprite.sortingOrder + 2 : 5;
                CombatFeedback.SpawnBurst(transform.position, deathBurstColor, layerId, order, 14, 5.5f, 0.35f, 0.18f);
                if (deathEffectPrefab != null) Instantiate(deathEffectPrefab, transform.position, Quaternion.identity);
                if (bodySprite != null) bodySprite.enabled = false;
            }
            onPlayerDeath?.Invoke();

            yield return new WaitForSeconds(respawnDelay); // jeda singkat supaya player sempat melihat apa yang membunuhnya

            // Layar memudar ke hitam, tulisan DEAD tampil beberapa detik
            if (deathScreen != null) yield return deathScreen.PlayIn();

            // Hapus semua peluru & gelombang boss yang masih aktif
            foreach (var p in GameObject.FindGameObjectsWithTag(projectileTag))
                Destroy(p);
            BossShockwave.CleanupAll();

            // Pindah ke checkpoint, isi ulang energi & HP
            transform.position = respawnPoint;
            rb.velocity = Vector2.zero;
            if (bodySprite != null)
            {
                bodySprite.color = baseSpriteColor;
                bodySprite.enabled = true;
            }
            if (energy != null) energy.RefillFull();
            if (useHealthSystem) HealFull();

            // Ulang ruangan yang belum bersih saat checkpoint terakhir (musuh muncul lagi dari awal)
            EnemySpawner.ResetAllUncommitted();
            graceUntil = Time.time + respawnGraceTime;

            // Layar mulai terang lagi (tidak ditunggu, player langsung bisa bergerak)
            if (deathScreen != null) deathScreen.PlayOut();

            if (skills != null) skills.enabled = true;
            if (controller != null) controller.movementLocked = false;
            IsDead = false;
        }

        private void OnDisable()
        {
            if (wasCriticalVignette)
            {
                wasCriticalVignette = false;
                CombatFeedback.SetPersistentVignette(0f, Color.clear);
            }
            if (bodySprite != null)
            {
                bodySprite.color = baseSpriteColor;
                bodySprite.enabled = true;
            }
        }

        // ---------- HP Bar UI (Terintegrasi dengan Toggle useHealthSystem) ----------
        private void BuildHealthBarUI()
        {
            Transform parentTransform = null;
            Vector2 anchorMin = new Vector2(0f, 1f);
            Vector2 anchorMax = new Vector2(0f, 1f);
            Vector2 pivot = new Vector2(0.5f, 0.5f);
            Vector2 targetPos = hpBarOffset;
            Vector2 targetSize = hpBarSize;

            // Jika EnergyBarUI (Mana) aktif di scene, sejajarkan HP Bar tepat di bawahnya dengan lebar yang sama
            var energyBar = FindObjectOfType<EnergyBarUI>();
            if (energyBar != null && energyBar.gameObject.activeInHierarchy)
            {
                var manaRect = energyBar.GetComponent<RectTransform>();
                var parentCanvas = energyBar.GetComponentInParent<Canvas>();
                if (manaRect != null && parentCanvas != null)
                {
                    parentTransform = manaRect.parent != null ? manaRect.parent : parentCanvas.transform;
                    anchorMin = manaRect.anchorMin;
                    anchorMax = manaRect.anchorMax;
                    pivot = manaRect.pivot;

                    float effectiveWidth = manaRect.rect.width > 0f
                        ? manaRect.rect.width * Mathf.Abs(manaRect.localScale.x)
                        : manaRect.sizeDelta.x * Mathf.Abs(manaRect.localScale.x);
                    if (effectiveWidth <= 10f) effectiveWidth = hpBarSize.x;

                    float visualHeight = manaRect.rect.height > 0f
                        ? manaRect.rect.height * Mathf.Abs(manaRect.localScale.y)
                        : manaRect.sizeDelta.y * Mathf.Abs(manaRect.localScale.y);
                    float yGap = Mathf.Clamp(visualHeight * 0.45f, 36f, 48f);

                    targetPos = new Vector2(manaRect.anchoredPosition.x, manaRect.anchoredPosition.y - yGap);
                    targetSize = new Vector2(effectiveWidth, hpBarSize.y);
                }
            }

            if (parentTransform == null)
            {
                hpCanvasGo = new GameObject("PlayerHealthCanvas");
                var canvas = hpCanvasGo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 50;

                var scaler = hpCanvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                parentTransform = hpCanvasGo.transform;
            }

            var barRoot = new GameObject("PlayerHealthBar");
            barRoot.transform.SetParent(parentTransform, false);
            var rect = barRoot.AddComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = targetPos;
            rect.sizeDelta = targetSize;

            var bg = barRoot.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.08f, 0.11f, 0.85f);
            bg.raycastTarget = false;

            hpGroup = barRoot.AddComponent<CanvasGroup>();
            hpGroup.alpha = 0f;
            hpGroup.blocksRaycasts = false;
            hpGroup.interactable = false;

            hpTrailImage = CreateBarImage("Trail", rect, hpTrailColor);
            hpFillImage = CreateBarImage("Fill", rect, hpBarColor);

            var txtGo = new GameObject("Label");
            txtGo.transform.SetParent(rect, false);
            hpLabelText = txtGo.AddComponent<TextMeshProUGUI>();
            hpLabelText.fontSize = 14f;
            hpLabelText.fontStyle = FontStyles.Bold;
            hpLabelText.color = Color.white;
            hpLabelText.alignment = TextAlignmentOptions.Center;
            hpLabelText.raycastTarget = false;

            var tr = hpLabelText.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = Vector2.zero;
            tr.offsetMax = Vector2.zero;
        }

        private void SyncHealthBarState(bool instant)
        {
            if (hpGroup == null) return;

            bool visible = useHealthSystem && !IsDead && !PauseManager.IsPaused;
            float targetAlpha = visible ? 1f : 0f;
            targetHpFill = Mathf.Clamp01((float)CurrentHp / MaxHp);

            if (hpLabelText != null)
                hpLabelText.text = $"HP  {CurrentHp} / {MaxHp}";

            if (instant)
            {
                hpGroup.alpha = targetAlpha;
                if (hpFillImage != null) hpFillImage.fillAmount = targetHpFill;
                if (hpTrailImage != null) hpTrailImage.fillAmount = targetHpFill;
                return;
            }

            hpGroup.alpha = Mathf.MoveTowards(hpGroup.alpha, targetAlpha, 10f * Time.unscaledDeltaTime);
            if (hpFillImage != null)
                hpFillImage.fillAmount = Mathf.Lerp(hpFillImage.fillAmount, targetHpFill, 14f * Time.unscaledDeltaTime);
            if (hpTrailImage != null)
                hpTrailImage.fillAmount = Mathf.MoveTowards(hpTrailImage.fillAmount, targetHpFill, 0.5f * Time.unscaledDeltaTime);
        }

        private static Image CreateBarImage(string name, RectTransform parent, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var r = go.AddComponent<RectTransform>();
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(3f, 3f);
            r.offsetMax = new Vector2(-3f, -3f);

            var img = go.AddComponent<Image>();
            img.sprite = GetSolidSprite();
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillAmount = 1f;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Sprite GetSolidSprite()
        {
            if (cachedSolidSprite != null) return cachedSolidSprite;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white });
            tex.Apply();
            cachedSolidSprite = Sprite.Create(tex, new Rect(0f, 0f, 2f, 2f), new Vector2(0.5f, 0.5f), 2f);
            cachedSolidSprite.hideFlags = HideFlags.HideAndDontSave;
            return cachedSolidSprite;
        }
    }
}
