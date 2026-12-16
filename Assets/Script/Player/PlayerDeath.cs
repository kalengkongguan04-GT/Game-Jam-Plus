using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace Cainos.PixelArtTopDown_Basic
{
    // Mati satu hit, lalu respawn di checkpoint terakhir.
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerDeath : MonoBehaviour
    {
        public float respawnDelay = 0.6f;
        public bool invincibleWhileDashing = true;   // i-frame saat dash
        public bool godMode = false;                 // cheat/testing: tidak bisa mati sama sekali
        public float respawnGraceTime = 1f;          // kebal sebentar setelah respawn (detik), 0 = tidak ada
        public string projectileTag = "EnemyProjectile";
        public DeathScreen deathScreen;              // opsional: layar fade + tulisan DEAD (dicari otomatis kalau kosong)

        [Header("Game Feel & Efek Mati")]
        public bool enableDeathEffects = true;
        [Range(0f, 0.5f)] public float deathShakeIntensity = 0.22f;
        public Color deathBurstColor = new Color(1f, 0.3f, 0.3f, 1f);
        public GameObject deathEffectPrefab;
        public UnityEvent onPlayerDeath;

        public bool IsDead { get; private set; }

        private Vector3 respawnPoint;
        private float graceUntil;
        private Rigidbody2D rb;
        private PlayerEnergy energy;
        private PlayerSkills skills;
        private TopDownCharacterController controller;
        private SpriteRenderer bodySprite;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            energy = GetComponent<PlayerEnergy>();
            skills = GetComponent<PlayerSkills>();
            controller = GetComponent<TopDownCharacterController>();
            bodySprite = GetComponent<SpriteRenderer>();
            respawnPoint = transform.position; // posisi awal = checkpoint pertama
            if (deathScreen == null) deathScreen = FindObjectOfType<DeathScreen>(true);
        }

        public void SetCheckpoint(Vector3 position) => respawnPoint = position;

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

            Die();
            return true;
        }

        public void Die()
        {
            if (IsDead || godMode) return;
            StartCoroutine(DieRoutine());
        }

        private IEnumerator DieRoutine()
        {
            IsDead = true;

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

            // Pindah ke checkpoint, isi ulang energi
            transform.position = respawnPoint;
            rb.velocity = Vector2.zero;
            if (bodySprite != null) bodySprite.enabled = true;
            if (energy != null) energy.RefillFull();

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
            if (bodySprite != null) bodySprite.enabled = true;
        }
    }
}