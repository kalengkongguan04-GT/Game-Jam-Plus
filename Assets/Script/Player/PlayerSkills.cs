using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Cainos.PixelArtTopDown_Basic
{
    // Objek yang bisa kena laser (musuh, switch, dll) implementasikan interface ini.
    public interface IHittable
    {
        void OnLaserHit();
    }

    [RequireComponent(typeof(PlayerEnergy))]
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerSkills : MonoBehaviour
    {
        [Header("Input")]
        public int hitMouseButton = 0;          // klik kiri
        public int defMouseButton = 1;          // klik kanan (tahan)
        public KeyCode dashKey = KeyCode.Space;

        [Header("Hit (Laser) - Dasar")]
        public float hitCostPercent = 75f;      // % dari max energi
        public float laserRange = 12f;
        public float laserWidth = 0.8f;         // lebar hitbox sekaligus lebar maksimum visual
        public float laserDuration = 0.25f;
        public LayerMask laserHitMask;          // layer musuh/dinding (JANGAN centang layer Player)
        [Tooltip("true = laser mengenai musuh (IHittable) di layer mana pun, jadi tidak terpengaruh perubahan layer saat game berjalan. false = hanya layer di Laser Hit Mask.")]
        public bool hitAllLayers = true;
        [Tooltip("true = laser berhenti saat menabrak tembok dan tidak mengenai musuh di balik tembok.")]
        public bool stopAtWalls = true;
        [Tooltip("Layer tembok/penghalang laser. Jika dibiarkan Nothing, otomatis memakai layer \"Wall\".")]
        public LayerMask laserWallMask;
        public bool debugLaser = false;         // true: tulis log + gambar kotak hitbox laser di Scene view

        [Header("Hit (Laser) - Charge-up")]
        public float chargeTime = 0.2f;                  // jeda sebelum laser keluar
        public bool lockMovementWhileCharging = false;   // true = player berhenti saat charge
        public Transform chargeEffect;                   // opsional: sprite/partikel bola energi
        public float chargeEffectOffset = 0f;            // geser bola ke depan dari titik keluar laser (0 = tepat di titik keluar)
        public float chargeEffectMaxScale = 0.6f;        // ukuran bola saat charge penuh

        [Header("Hit (Laser) - Visual")]
        public LineRenderer laserLine;          // lapisan luar (glow), lebih tebal dan transparan
        public LineRenderer laserCore;          // opsional: inti putih tipis
        [Range(0.05f, 1f)] public float coreWidthRatio = 0.3f; // lebar inti dibanding lapisan luar
        [Tooltip("Sumbu X = progres laser (0..1), sumbu Y = pengali lebar. Default: melebar cepat, bertahan, lalu mengecil.")]
        public AnimationCurve laserWidthCurve = new AnimationCurve(
            new Keyframe(0f, 0f),
            new Keyframe(0.12f, 1f),
            new Keyframe(0.6f, 1f),
            new Keyframe(1f, 0f));

        [Header("Def (Shield)")]
        public float shieldDrainPerSecond = 25f;
        public float shieldMinEnergyToStart = 10f;
        [Range(10f, 360f)]
        [Tooltip("Sudut perlindungan shield dari arah hadap (derajat). 120 = 60° ke kiri & kanan dari panah.")]
        public float shieldBlockAngle = 120f;
        public Transform shieldPivot;           // pivot shield, akan dipindah ke ArrowPivot otomatis saat aktif
        public Transform shieldBody;            // opsional: objek sprite shield (child shieldPivot), digeser sesuai shieldDistance
        public float shieldDistance = 0.9f;     // jarak shield dari ArrowPivot (satuan lokal), lihat lingkaran cyan di Scene view
        public bool shieldAutoCenter = true;    // true = titik tengah GAMBAR shield dipaksa tepat di garis panah, apa pun pivot sprite-nya

        [Header("Dash")]
        [Tooltip("Centang = player boleh memakai Dash (matikan di Level 1, aktifkan di Level 2+).")]
        public bool canDash = true;
        public float dashCostPercent = 33f;
        public float dashDistance = 4f;
        public float dashDuration = 0.12f;
        public float dashCooldown = 0.15f;

        [Header("Perfect Timing Dash (Gelombang Boss)")]
        [Tooltip("Jendela waktu (detik) sejak Dash dimulai agar bisa menembus gelombang Boss.")]
        public float perfectDashWindow = 0.1f;
        [Tooltip("Bonus energi saat berhasil Perfect Dash melewati gelombang Boss.")]
        public float perfectEnergyBonus = 15f;
        public Color perfectSparkColor = new Color(1f, 0.9f, 0.35f, 1f);

        [Header("Game Feel & Efek")]
        public bool enableGameFeel = true;
        [Range(0f, 0.4f)] public float laserShakeIntensity = 0.06f;
        [Range(0f, 0.5f)] public float laserHitShakeIntensity = 0.14f;
        [Range(0f, 0.4f)] public float shieldBlockShakeIntensity = 0.07f;
        public int dashAfterimageCount = 3;
        public Color dashAfterimageColor = new Color(0.35f, 0.9f, 1f, 0.55f);
        public Color laserSparkColor = new Color(0.45f, 0.95f, 1f, 1f);
        public Color shieldSparkColor = new Color(0.55f, 1f, 1f, 1f);
        public GameObject laserHitEffectPrefab;   // opsional: prefab partikel tambahan saat laser kena
        public GameObject shieldBlockEffectPrefab; // opsional: prefab partikel tambahan saat shield menahan serangan

        public bool IsShielding { get; private set; }
        public bool IsDashing { get; private set; }
        public bool IsCharging { get; private set; }

        // Dipanggil setiap kali laser benar-benar keluar (dipakai tutorial dan sistem lain)
        public event System.Action LaserFired;

        private PlayerEnergy energy;
        private Rigidbody2D rb;
        private TopDownCharacterController controller;
        private Camera cam;
        private AimIndicator aim; // sumber titik & arah bidik (sama dengan panah)
        private SkillSounds sounds; // opsional: sound effect skill
        private SpriteRenderer playerSprite;
        private SpriteRenderer shieldRenderer;
        private Color shieldBaseColor = Color.white;
        private Coroutine shieldFlashRoutine;
        private float lastDashTime = -99f;
        private Vector2 dashVelocity;
        private float dashRemaining;
        private float afterimageTimer;
        private float afterimageInterval;
        private bool laserActive; // true selama charge DAN saat laser menyala
        private readonly RaycastHit2D[] wallHits = new RaycastHit2D[8];

        private void Awake()
        {
            energy = GetComponent<PlayerEnergy>();
            rb = GetComponent<Rigidbody2D>();
            controller = GetComponent<TopDownCharacterController>();
            cam = Camera.main;
            aim = GetComponent<AimIndicator>();
            sounds = GetComponent<SkillSounds>();
            playerSprite = GetComponent<SpriteRenderer>();
            if (shieldBody != null) shieldRenderer = shieldBody.GetComponentInChildren<SpriteRenderer>(true); // true: objek shield awalnya nonaktif
            if (shieldRenderer == null && shieldPivot != null) shieldRenderer = shieldPivot.GetComponentInChildren<SpriteRenderer>(true);
            if (shieldRenderer != null) shieldBaseColor = shieldRenderer.color;
            SetShield(false);
            HideLaserVisuals();
            if (chargeEffect != null) chargeEffect.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (PauseManager.IsInputBlocked || IsDashing) return;

            HandleShield();

            // Tidak boleh nembak/dash sambil menahan shield
            if (IsShielding) return;

            if (Input.GetMouseButtonDown(hitMouseButton)) TryHit();
            if (canDash && Input.GetKeyDown(dashKey) && !IsCharging) TryDash(); // dash tidak bisa saat charge, supaya energi tidak terbuang
        }

        // ---------- Util ----------
        // Titik asal bidikan/laser: sama dengan ArrowPivot kalau ada AimIndicator
        private Vector2 AimOrigin => aim != null ? aim.Origin : (Vector2)transform.position;

        // Titik keluar laser (di panah)
        private Vector2 MuzzlePosition() => aim != null ? aim.GetMuzzlePosition() : AimOrigin;

        private Vector2 AimDirection()
        {
            if (aim != null) return aim.ComputeDirection();

            // Cadangan kalau AimIndicator tidak dipasang
            Vector3 sp = Input.mousePosition;
            sp.z = Mathf.Abs(cam.transform.position.z - transform.position.z);
            Vector2 d = (Vector2)cam.ScreenToWorldPoint(sp) - (Vector2)transform.position;
            return d.sqrMagnitude < 0.0001f ? Vector2.down : d.normalized;
        }

        // ---------- HIT ----------
        private void TryHit()
        {
            if (laserActive) return;
            float cost = energy.maxEnergy * hitCostPercent / 100f;
            if (!energy.TryConsume(cost))
            {
                if (sounds != null) sounds.PlayLowEnergy();
                return; // energi dipotong di awal charge
            }
            StartCoroutine(HitRoutine());
        }

        private IEnumerator HitRoutine()
        {
            laserActive = true;

            // ----- 1. Charge-up -----
            IsCharging = true;
            if (lockMovementWhileCharging && controller != null)
            {
                controller.movementLocked = true;
                rb.velocity = Vector2.zero;
            }

            if (chargeEffect != null) chargeEffect.gameObject.SetActive(true);

            float t = 0f;
            while (t < chargeTime)
            {
                t += Time.deltaTime;
                if (!PauseManager.IsInputBlocked)
                    UpdateChargeEffect(Mathf.Clamp01(t / chargeTime));
                yield return null;
            }

            if (chargeEffect != null) chargeEffect.gameObject.SetActive(false);
            if (lockMovementWhileCharging && controller != null) controller.movementLocked = false;
            IsCharging = false;

            // ----- 2. Tembak (arah diambil saat laser keluar, bukan saat klik) -----
            Vector2 dir = AimDirection();
            Vector2 aimOrigin = AimOrigin;
            Vector2 origin = MuzzlePosition();
            Vector2 aimOffset = aimOrigin - (Vector2)transform.position;
            Vector2 muzzleOffset = origin - (Vector2)transform.position; // supaya pangkal laser ikut player yang bergerak

            float effectiveRange = GetEffectiveLaserRange(aimOrigin, origin, dir, laserRange, out bool hitWall);

            // Damage diberikan sekali saat laser keluar
            int hitCount = effectiveRange > 0f ? ApplyLaserDamage(origin, dir, effectiveRange) : 0;
            if (sounds != null) sounds.PlayLaser(); // suara laser, tepat saat laser keluar
            LaserFired?.Invoke();

            if (enableGameFeel)
            {
                SpawnSpark(origin, laserSparkColor, 5, 3.8f, 0.14f);
                if (hitWall)
                {
                    Vector2 wallPoint = origin + dir * effectiveRange;
                    SpawnSpark(wallPoint, laserSparkColor, 7, 4f, 0.2f);
                }
                if (hitCount > 0)
                    CombatFeedback.TriggerHitStop(0.032f, 0.08f);
                CombatFeedback.ShakeCamera(hitCount > 0 ? laserHitShakeIntensity : laserShakeIntensity, hitCount > 0 ? 0.14f : 0.09f);
            }

            // ----- 3. Animasi visual laser -----
            float elapsed = 0f;
            while (elapsed < laserDuration)
            {
                float k = Mathf.Clamp01(elapsed / laserDuration);
                float w = laserWidth * laserWidthCurve.Evaluate(k);

                // Pangkal laser mengikuti player yang bergerak, arahnya tetap, tetap terpotong oleh tembok
                Vector2 o = (Vector2)transform.position + muzzleOffset;
                Vector2 a = (Vector2)transform.position + aimOffset;
                float visualRange = GetEffectiveLaserRange(a, o, dir, effectiveRange, out _);
                if (visualRange > 0.001f)
                {
                    EnableLaserVisuals(true);
                    SetLaser(laserLine, o, o + dir * visualRange, w);
                    SetLaser(laserCore, o, o + dir * visualRange, w * coreWidthRatio);
                }
                else
                {
                    HideLaserVisuals();
                }

                elapsed += Time.deltaTime;
                yield return null;
            }

            HideLaserVisuals();
            laserActive = false;
        }

        private int GetWallMask()
        {
            if (laserWallMask.value != 0) return laserWallMask.value;
            int wallLayer = LayerMask.NameToLayer("Wall");
            return wallLayer >= 0 ? (1 << wallLayer) : 0;
        }

        // Hitung jarak maksimum laser dari muzzle sebelum menabrak tembok (dicek dari AimOrigin agar tidak tembus saat menempel tembok).
        private float GetEffectiveLaserRange(Vector2 aimOrigin, Vector2 muzzleOrigin, Vector2 dir, float maxRange, out bool hitWall)
        {
            hitWall = false;
            if (!stopAtWalls || maxRange <= 0f) return Mathf.Max(0f, maxRange);

            int wallMask = GetWallMask();
            if (wallMask == 0) return maxRange;

            float muzzleDist = Mathf.Max(0f, Vector2.Dot(muzzleOrigin - aimOrigin, dir));
            float totalDist = muzzleDist + maxRange;

            var filter = new ContactFilter2D
            {
                useTriggers = false,
                useLayerMask = true,
                layerMask = wallMask
            };

            int count = Physics2D.Raycast(aimOrigin, dir, filter, wallHits, totalDist);
            float closest = totalDist;

            for (int i = 0; i < count; i++)
            {
                var hit = wallHits[i];
                if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
                if (hit.distance < closest)
                {
                    closest = hit.distance;
                    hitWall = true;
                }
            }

            if (!hitWall) return maxRange;
            return Mathf.Clamp(closest - muzzleDist, 0f, maxRange);
        }

        // Hitbox laser = persegi panjang sepanjang laser. Mengenai SEMUA collider yang bersentuhan,
        // termasuk musuh yang menumpuk atau yang sudah menempel di titik keluar laser.
        private int ApplyLaserDamage(Vector2 origin, Vector2 dir, float range)
        {
            Vector2 center = origin + dir * (range * 0.5f);
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            int mask = hitAllLayers ? -1 : laserHitMask.value; // -1 = semua layer
            Collider2D[] cols = Physics2D.OverlapBoxAll(center, new Vector2(range, laserWidth), angle, mask);

            var alreadyHit = new HashSet<IHittable>(); // satu musuh cukup kena sekali walau punya banyak collider
            foreach (var col in cols)
            {
                var target = col.GetComponentInParent<IHittable>();
                if (target != null && alreadyHit.Add(target))
                {
                    if (target is EnemyAI enemy) enemy.OnLaserHit(dir);
                    else if (target is BossAI boss) boss.OnLaserHit(dir);
                    else target.OnLaserHit();

                    if (enableGameFeel)
                    {
                        Vector2 hitPos = col.bounds.center;
                        SpawnSpark(hitPos, laserSparkColor, 10, 5.5f, 0.25f);
                        int layerId = playerSprite != null ? playerSprite.sortingLayerID : 0;
                        int order = playerSprite != null ? playerSprite.sortingOrder + 2 : 5;
                        CombatFeedback.SpawnRingPulse(hitPos, laserSparkColor, 0.12f, 0.72f, 0.2f, layerId, order);
                        if (laserHitEffectPrefab != null)
                            Instantiate(laserHitEffectPrefab, hitPos, Quaternion.identity);
                    }
                }

                if (debugLaser)
                    Debug.Log($"[Laser] kena {col.name} (layer {LayerMask.LayerToName(col.gameObject.layer)}), IHittable? {target != null}");
            }

            if (debugLaser)
            {
                Debug.Log($"[Laser] collider terkena: {cols.Length}, musuh dihancurkan: {alreadyHit.Count}, mask = {laserHitMask.value}, range = {range:0.##}");
                // Daftar SEMUA collider di jalur laser (tanpa filter mask), supaya kelihatan siapa yang terlewat dan kenapa
                Collider2D[] all = Physics2D.OverlapBoxAll(center, new Vector2(range, laserWidth), angle);
                foreach (var c in all)
                {
                    int layer = c.gameObject.layer;
                    bool inMask = ((1 << layer) & laserHitMask.value) != 0;
                    Debug.Log($"[Laser-debug] {c.name} | layer {layer} ({LayerMask.LayerToName(layer)}) | masuk mask? {inMask}");
                }

                Vector2 along = dir * (range * 0.5f);
                Vector2 side = new Vector2(-dir.y, dir.x) * (laserWidth * 0.5f);
                Debug.DrawLine(center - along - side, center + along - side, Color.red, 1f);
                Debug.DrawLine(center + along - side, center + along + side, Color.red, 1f);
                Debug.DrawLine(center + along + side, center - along + side, Color.red, 1f);
                Debug.DrawLine(center - along + side, center - along - side, Color.red, 1f);
            }

            return alreadyHit.Count;
        }

        private void UpdateChargeEffect(float k)
        {
            if (chargeEffect == null) return;
            // Bola energi di titik keluar laser (di panah), membesar selama charge
            chargeEffect.position = MuzzlePosition() + AimDirection() * chargeEffectOffset;
            float eased = k * k; // pelan di awal, cepat di akhir
            chargeEffect.localScale = Vector3.one * (chargeEffectMaxScale * eased);
        }

        private void SetLaser(LineRenderer lr, Vector2 from, Vector2 to, float width)
        {
            if (lr == null) return;
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.startWidth = lr.endWidth = width;
            lr.SetPosition(0, from);
            lr.SetPosition(1, to);
        }

        private void EnableLaserVisuals(bool on)
        {
            if (laserLine != null) laserLine.enabled = on;
            if (laserCore != null) laserCore.enabled = on;
        }

        private void HideLaserVisuals() => EnableLaserVisuals(false);

        // ---------- DEF ----------
        private void HandleShield()
        {
            // Shield tidak bisa dinyalakan saat charge/menembak
            bool wantShield = !laserActive && Input.GetMouseButton(defMouseButton);

            if (wantShield && !IsShielding)
            {
                if (energy.Has(shieldMinEnergyToStart)) SetShield(true);
                else if (Input.GetMouseButtonDown(defMouseButton) && sounds != null) sounds.PlayLowEnergy();
            }

            if (IsShielding)
            {
                if (!wantShield)
                {
                    SetShield(false);
                    return;
                }

                // Shield berputar mengelilingi ArrowPivot, searah panah
                Vector2 aimDir = AimDirection();
                float angle = Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg;
                shieldPivot.position = AimOrigin;
                shieldPivot.rotation = Quaternion.Euler(0f, 0f, angle);
                PlaceShieldBody();

                // Energi terkuras sesuai lama pemakaian
                if (!energy.Drain(shieldDrainPerSecond * Time.deltaTime))
                {
                    SetShield(false);
                    if (sounds != null) sounds.PlayLowEnergy();
                }
            }
        }

        // Letakkan shield di orbit panah. Kalau shieldAutoCenter aktif, titik tengah gambar
        // (bukan titik pivot sprite) yang ditaruh tepat di garis panah.
        private void PlaceShieldBody()
        {
            if (shieldBody == null) return;

            Vector3 target = new Vector3(shieldDistance, 0f, 0f);
            shieldBody.localPosition = target;

            if (!shieldAutoCenter || shieldRenderer == null || shieldRenderer.sprite == null) return;

            Vector3 worldCenter = shieldRenderer.transform.TransformPoint(shieldRenderer.sprite.bounds.center);
            Vector3 localOffset = shieldPivot.InverseTransformVector(worldCenter - shieldBody.position);
            shieldBody.localPosition = target - new Vector3(localOffset.x, localOffset.y, 0f);
        }

        // Mengecek apakah serangan dari sourcePosition masuk dalam sudut perlindungan shield.
        public bool CanShieldBlockFrom(Vector2 sourcePosition)
        {
            if (!IsShielding || shieldPivot == null) return false;
            if (shieldBlockAngle >= 360f) return true;

            Vector2 toSource = sourcePosition - (Vector2)shieldPivot.position;
            if (toSource.sqrMagnitude < 0.0001f) return true;

            float minDot = Mathf.Cos(shieldBlockAngle * 0.5f * Mathf.Deg2Rad);
            return Vector2.Dot(shieldPivot.right, toSource.normalized) >= minDot;
        }

        // Mengecek apakah Dash berada dalam jendela Perfect Timing (untuk gelombang Boss).
        public bool IsPerfectDashing()
        {
            return IsDashing && (Time.time - lastDashTime <= perfectDashWindow);
        }

        // Dipanggil saat shield berhasil menahan peluru (ShieldBlocker) atau serangan (PlayerDeath).
        public void NotifyShieldBlocked(Vector2 contactPosition)
        {
            if (sounds != null) sounds.PlayShieldBlock();
            if (!enableGameFeel) return;

            SpawnSpark(contactPosition, shieldSparkColor, 8, 4.5f, 0.2f);
            CombatFeedback.ShakeCamera(shieldBlockShakeIntensity, 0.09f);
            if (shieldBlockEffectPrefab != null)
                Instantiate(shieldBlockEffectPrefab, contactPosition, Quaternion.identity);

            if (shieldRenderer != null && gameObject.activeInHierarchy)
            {
                if (shieldFlashRoutine != null) StopCoroutine(shieldFlashRoutine);
                shieldFlashRoutine = StartCoroutine(FlashShieldRoutine(Color.white));
            }
        }

        public void NotifyPerfectDodge(Vector2 position)
        {
            if (energy != null && perfectEnergyBonus > 0f)
                energy.Restore(perfectEnergyBonus);

            if (!enableGameFeel) return;

            SpawnSpark(position, perfectSparkColor, 10, 5.2f, 0.22f);
            int layerId = playerSprite != null ? playerSprite.sortingLayerID : 0;
            int order = playerSprite != null ? playerSprite.sortingOrder + 2 : 5;
            CombatFeedback.SpawnRingPulse(position, perfectSparkColor, 0.18f, 1.15f, 0.24f, layerId, order);
            CombatFeedback.TriggerHitStop(0.045f, 0.06f);
            CombatFeedback.ShakeCamera(0.08f, 0.09f);
        }

        private IEnumerator FlashShieldRoutine(Color flashColor)
        {
            shieldRenderer.color = flashColor;
            yield return new WaitForSeconds(0.08f);
            if (shieldRenderer != null) shieldRenderer.color = shieldBaseColor;
            shieldFlashRoutine = null;
        }

        private void SpawnSpark(Vector2 position, Color color, int count, float speed, float lifetime)
        {
            int layerId = playerSprite != null ? playerSprite.sortingLayerID : 0;
            int order = playerSprite != null ? playerSprite.sortingOrder + 2 : 5;
            CombatFeedback.SpawnBurst(position, color, layerId, order, count, speed, lifetime);
        }

        private void SetShield(bool on)
        {
            IsShielding = on;
            energy.regenPaused = on; // regen berhenti selama shield aktif
            if (shieldPivot != null) shieldPivot.gameObject.SetActive(on);
            if (!on && shieldRenderer != null) shieldRenderer.color = shieldBaseColor;
        }

        // Dipanggil PlayerDeath saat mati: hentikan semua skill yang sedang berjalan
        public void ResetState()
        {
            StopAllCoroutines();
            shieldFlashRoutine = null;
            SetShield(false);
            HideLaserVisuals();
            if (chargeEffect != null) chargeEffect.gameObject.SetActive(false);
            laserActive = false;
            IsCharging = false;
            EndDash();
        }

        // Lingkaran jarak shield & sudut blok (cyan), muncul di Scene view saat Player dipilih
        private void OnDrawGizmosSelected()
        {
            if (shieldPivot == null) return;

            var a = aim != null ? aim : GetComponent<AimIndicator>();
            Vector2 origin = a != null ? a.Origin : (Vector2)transform.position;
            float worldRadius = shieldDistance * Mathf.Abs(shieldPivot.lossyScale.x);

            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(origin, worldRadius);

            if (shieldBlockAngle < 360f)
            {
                Vector2 forward = Application.isPlaying ? (Vector2)shieldPivot.right : Vector2.right;
                float halfRad = shieldBlockAngle * 0.5f * Mathf.Deg2Rad;
                Vector2 leftEdge = RotateVector(forward, halfRad);
                Vector2 rightEdge = RotateVector(forward, -halfRad);
                Gizmos.DrawLine(origin, origin + leftEdge * (worldRadius * 1.25f));
                Gizmos.DrawLine(origin, origin + rightEdge * (worldRadius * 1.25f));
            }
        }

        private static Vector2 RotateVector(Vector2 v, float rad)
        {
            float c = Mathf.Cos(rad);
            float s = Mathf.Sin(rad);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        // ---------- DASH ----------
        private void TryDash()
        {
            if (!canDash) return;
            float safeDuration = Mathf.Max(0.01f, dashDuration);
            if (Time.time < lastDashTime + safeDuration + dashCooldown) return;
            float cost = energy.maxEnergy * dashCostPercent / 100f;
            if (!energy.TryConsume(cost))
            {
                if (sounds != null) sounds.PlayLowEnergy();
                return;
            }

            IsDashing = true;
            lastDashTime = Time.time;
            dashVelocity = AimDirection() * (dashDistance / safeDuration);
            dashRemaining = safeDuration;
            if (controller != null) controller.movementLocked = true;

            if (enableGameFeel && dashAfterimageCount > 0)
            {
                afterimageInterval = safeDuration / dashAfterimageCount;
                afterimageTimer = 0f;
                CombatFeedback.SpawnAfterimage(playerSprite, dashAfterimageColor);
                SpawnSpark(transform.position, new Color(0.85f, 0.92f, 1f, 0.75f), 6, 3.2f, 0.18f);
            }
        }

        private void FixedUpdate()
        {
            if (!IsDashing) return;

            if (dashRemaining <= 0f)
            {
                EndDash();
                return;
            }

            if (rb != null) rb.velocity = dashVelocity;
            dashRemaining -= Time.fixedDeltaTime;

            if (enableGameFeel && dashAfterimageCount > 0)
            {
                afterimageTimer += Time.fixedDeltaTime;
                if (afterimageTimer >= afterimageInterval)
                {
                    afterimageTimer -= afterimageInterval;
                    CombatFeedback.SpawnAfterimage(playerSprite, dashAfterimageColor);
                }
            }
        }

        private void EndDash()
        {
            IsDashing = false;
            dashRemaining = 0f;
            dashVelocity = Vector2.zero;
            if (rb != null) rb.velocity = Vector2.zero;
            if (controller != null) controller.movementLocked = false;
        }
    }
}