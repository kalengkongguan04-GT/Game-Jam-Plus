using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Cainos.PixelArtTopDown_Basic
{
    // Pasang di objek kosong dengan BoxCollider2D yang menutupi ruangan (ukuran lewat Size, bukan Scale).
    // Saat player masuk ke ruangan dan musuhnya belum habis, semua Barriers (gerbang/tembok penutup pintu masuk)
    // diaktifkan sehingga player tidak bisa keluar. Saat semua musuh mati, Barriers dimatikan lagi.
    //
    // Kalau player mati di dalam ruangan, gerbang tetap tertutup selama layar mati, lalu otomatis terbuka
    // begitu player dipindah ke checkpoint di luar ruangan (dan tertutup lagi kalau masuk lagi).
    [RequireComponent(typeof(BoxCollider2D))]
    public class RoomLockdown : MonoBehaviour
    {
        [Header("Ruangan")]
        [Tooltip("Spawner di ruangan ini. Gerbang terkunci selama salah satunya belum selesai (belum bersih).")]
        public List<EnemySpawner> spawners = new List<EnemySpawner>();
        [Tooltip("Musuh manual yang ditaruh langsung di ruangan ini (tanpa spawner).")]
        public List<EnemyAI> manualEnemies = new List<EnemyAI>();
        [Tooltip("Boss yang ada di ruangan ini (opsional).")]
        public List<BossAI> bosses = new List<BossAI>();
        [Tooltip("true = otomatis mendeteksi musuh/boss manual yang berada di dalam area ruangan saat Start.")]
        public bool autoDetectManualEnemies = true;

        [Header("Gerbang")]
        [Tooltip("Objek penutup pintu masuk (sprite + collider SOLID). Dinyalakan saat terkunci, dimatikan saat terbuka.")]
        public List<GameObject> barriers = new List<GameObject>();
        [Tooltip("Player baru dikunci kalau sudah masuk sejauh ini dari tepi area, supaya gerbang tidak menutup tepat di atas player.")]
        public float entryMargin = 1.5f;

        [Header("Timer Ruangan (Level 2 & 3)")]
        [Tooltip("Aktifkan countdown khusus ruangan ini (cocok untuk Level 2 & 3 dengan 1 scene = banyak stage).")]
        public bool useCountdown = false;
        [Tooltip("Durasi countdown ruangan ini dalam detik (misal Level 2: 50/55/60, Level 3: 75/110).")]
        public float countdownSeconds = 60f;

        [Header("Event (SFX, efek, dll)")]
        public UnityEvent onLock;
        public UnityEvent onUnlock;
        [Tooltip("Dipanggil HANYA saat seluruh musuh/wave di ruangan ini benar-benar habis (bukan saat reset/respawn). Cocok untuk Portal / EndingScreen.")]
        public UnityEvent onRoomCleared;

        public bool IsLocked { get; private set; }
        public static readonly List<RoomLockdown> All = new List<RoomLockdown>();
        public static event System.Action<RoomLockdown> OnAnyRoomLocked;

        private BoxCollider2D area;
        private Transform player;
        private PlayerDeath death;
        private bool wasDead;
        private int initialManualTotal;

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        public bool ContainsPoint(Vector2 worldPos) => area != null && area.OverlapPoint(worldPos);

        public void GetEnemyCounts(out int remaining, out int total)
        {
            remaining = 0;
            total = 0;

            for (int i = 0; i < spawners.Count; i++)
            {
                var s = spawners[i];
                if (s == null) continue;
                remaining += s.RemainingCount;
                total += s.TotalCount;
            }

            int manualAlive = 0;
            for (int i = 0; i < manualEnemies.Count; i++)
                if (manualEnemies[i] != null && !manualEnemies[i].IsDead) manualAlive++;

            int bossAlive = 0;
            for (int i = 0; i < bosses.Count; i++)
                if (bosses[i] != null && !bosses[i].IsDead) bossAlive++;

            remaining += manualAlive + bossAlive;
            total += Mathf.Max(initialManualTotal, manualAlive + bossAlive);
        }

        public bool HasAnyRemainingEnemies()
        {
            for (int i = 0; i < spawners.Count; i++)
                if (spawners[i] != null && !spawners[i].IsCleared) return true;

            GetEnemyCounts(out int remaining, out _);
            return remaining > 0;
        }

        private void Awake()
        {
            area = GetComponent<BoxCollider2D>();
            area.isTrigger = true;
            SetBarriers(false);

            Vector3 sc = transform.lossyScale;
            if (Mathf.Abs(sc.x - 1f) > 0.01f || Mathf.Abs(sc.y - 1f) > 0.01f)
                Debug.LogWarning("[RoomLockdown] Scale objek ini bukan 1. Atur ukuran area lewat Size di BoxCollider2D, jangan lewat Scale " +
                                 "(Scale juga ikut memperbesar gerbang yang jadi child-nya).", this);

            if (area.bounds.size.x < entryMargin * 2f || area.bounds.size.y < entryMargin * 2f)
                Debug.LogWarning("[RoomLockdown] Area lebih kecil dari Entry Margin x 2. Perbesar Size area sampai menutupi seluruh ruangan, " +
                                 "atau kecilkan Entry Margin.", this);
        }

        private void Start()
        {
            if (autoDetectManualEnemies && area != null)
            {
                for (int i = 0; i < EnemyAI.All.Count; i++)
                {
                    var e = EnemyAI.All[i];
                    if (e == null || e.spawnedBySpawner || manualEnemies.Contains(e)) continue;
                    if (area.OverlapPoint(e.transform.position))
                        manualEnemies.Add(e);
                }

                for (int i = 0; i < BossAI.All.Count; i++)
                {
                    var b = BossAI.All[i];
                    if (b == null || bosses.Contains(b)) continue;
                    if (area.OverlapPoint(b.transform.position))
                        bosses.Add(b);
                }
            }

            initialManualTotal = 0;
            for (int i = 0; i < manualEnemies.Count; i++)
                if (manualEnemies[i] != null) initialManualTotal++;
            for (int i = 0; i < bosses.Count; i++)
                if (bosses[i] != null) initialManualTotal++;
        }

        private void Update()
        {
            if (player == null)
            {
                var p = GameObject.FindGameObjectWithTag("Player");
                if (p == null) return;
                player = p.transform;
                death = p.GetComponentInParent<PlayerDeath>();
            }

            if (!IsLocked)
            {
                if (RoomActive() && InsideInner()) Lock();
            }
            else
            {
                bool dead = death != null && death.IsDead;
                bool justRespawned = wasDead && !dead;
                wasDead = dead;

                if (!RoomActive())
                {
                    Unlock(true); // semua musuh mati
                }
                else if (justRespawned && !InsideInner())
                {
                    // Baru respawn dan tidak berada di area dalam ruangan (mis. checkpoint di luar atau di tepi pintu masuk)
                    Unlock(false);
                }
                else if (!dead && !area.OverlapPoint(player.position))
                {
                    Unlock(false); // pengaman: player ada di luar area sama sekali
                }
            }
        }

        // Ruangan "aktif" = ada spawner atau musuh manual/boss yang belum selesai
        private bool RoomActive() => HasAnyRemainingEnemies();

        // Area dalam: area ruangan dikurangi entryMargin di tiap sisi
        private bool InsideInner()
        {
            Bounds b = area.bounds;
            float margin = EffectiveMargin(b);
            Vector2 half = (Vector2)b.extents - Vector2.one * margin;

            Vector2 d = (Vector2)player.position - (Vector2)b.center;
            return Mathf.Abs(d.x) <= half.x && Mathf.Abs(d.y) <= half.y;
        }

        // Margin dibatasi setengah sisi terkecil area, supaya area dalam tidak pernah habis
        // (area kecil tidak lagi membuat player terkunci begitu menyentuhnya)
        private float EffectiveMargin(Bounds b)
        {
            return Mathf.Min(entryMargin, Mathf.Min(b.extents.x, b.extents.y) * 0.5f);
        }

        private void Lock()
        {
            IsLocked = true;
            wasDead = death != null && death.IsDead;
            SetBarriers(true);
            onLock.Invoke();
            OnAnyRoomLocked?.Invoke(this);
        }

        private void Unlock(bool cleared)
        {
            IsLocked = false;
            SetBarriers(false);
            onUnlock.Invoke();
            if (cleared) onRoomCleared.Invoke();
        }

        private void SetBarriers(bool on)
        {
            foreach (var b in barriers)
                if (b != null) b.SetActive(on);
        }

        private void OnDrawGizmos()
        {
            var box = GetComponent<BoxCollider2D>();
            if (box == null) return;

            // Area ruangan (merah)
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.9f);
            Gizmos.DrawWireCube(box.bounds.center, box.bounds.size);

            // Area dalam tempat player dikunci (kuning)
            float m = EffectiveMargin(box.bounds);
            Vector3 inner = box.bounds.size - new Vector3(m * 2f, m * 2f, 0f);
            Gizmos.color = new Color(1f, 0.9f, 0.2f, 0.9f);
            Gizmos.DrawWireCube(box.bounds.center, inner);
        }
    }
}