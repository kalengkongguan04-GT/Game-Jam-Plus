using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Cainos.PixelArtTopDown_Basic
{
    // Satu kunci yang dihasilkan oleh satu (atau beberapa) ruangan.
    [System.Serializable]
    public class KeyDrop
    {
        public string label = "Kunci";
        [Tooltip("Spawner ruangan penghasil kunci ini. Kunci muncul saat SEMUA spawner di daftar ini sudah bersih.")]
        public List<EnemySpawner> spawners = new List<EnemySpawner>();
        [Tooltip("Prefab kunci untuk ruangan ini (harus punya KeyPickup).")]
        public GameObject keyPrefab;
        [Tooltip("ALTERNATIF: kunci yang sudah ditaruh di scene (disembunyikan sampai ruangan bersih). Kosongkan kalau pakai Key Prefab.")]
        public GameObject sceneKey;
        [Tooltip("Tempat kunci muncul. Taruh di dalam ruangan yang bisa dijangkau. Kosong = di posisi pintu.")]
        public Transform spawnPoint;

        // Status saat game berjalan
        [HideInInspector] public bool spawned;
        [HideInInspector] public bool collected;
        [HideInInspector] public GameObject instance;
    }

    // Pasang di objek pintu.
    // Tiap kunci di daftar Key Drops muncul begitu RUANGANNYA bersih (tidak perlu menunggu ruangan lain).
    // Pintu terbuka setelah SEMUA kunci terkumpul dan player mendekat.
    //
    // Satu ruangan, satu kunci   : isi satu Key Drop.
    // Satu ruangan, banyak kunci : isi beberapa Key Drop dengan spawner yang sama.
    // Banyak ruangan             : satu Key Drop per ruangan, masing-masing dengan spawner dan titik muncul sendiri.
    //
    // Pintu butuh Collider2D SOLID (bukan trigger) yang menghalangi jalan. Collider ini dimatikan saat pintu terbuka.
    public class RoomDoor : MonoBehaviour
    {
        [Header("Kunci (satu per ruangan)")]
        public List<KeyDrop> keyDrops = new List<KeyDrop>();

        [Header("Pintu")]
        public Collider2D doorCollider;   // collider penghalang (kalau kosong, cari otomatis di objek ini)
        public GameObject closedVisual;   // opsional: tampilan pintu tertutup
        public GameObject openVisual;     // opsional: tampilan pintu terbuka
        public float openRadius = 1.5f;   // jarak player ke pintu supaya bisa membuka
        public bool requireInteractKey = false; // true = harus tekan tombol interact, false = otomatis terbuka
        public KeyCode interactKey = KeyCode.E;

        [Header("Event (SFX, efek, dll)")]
        public UnityEvent onKeySpawned;      // tiap kali satu kunci muncul
        public UnityEvent onKeyCollected;    // tiap kali satu kunci diambil
        public UnityEvent onAllKeysCollected;
        public UnityEvent onDoorOpened;

        // (terkumpul, dibutuhkan): dipakai UI penghitung kunci
        public event System.Action<int, int> OnKeysChanged;

        public int KeysCollected
        {
            get
            {
                int n = 0;
                foreach (var d in keyDrops) if (d != null && d.collected) n++;
                return n;
            }
        }

        public int KeysRequired
        {
            get
            {
                int n = 0;
                foreach (var d in keyDrops)
                    if (d != null && (d.keyPrefab != null || d.sceneKey != null)) n++;
                return n;
            }
        }

        public bool HasKey => KeysRequired > 0 && KeysCollected >= KeysRequired;
        public bool IsOpen { get; private set; }
        public static readonly List<RoomDoor> All = new List<RoomDoor>();

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        // true selama ada kunci yang sudah muncul dan pintu belum terbuka (dipakai KeyPickup)
        public bool KeyAvailable
        {
            get
            {
                if (IsOpen) return false;
                foreach (var d in keyDrops)
                    if (d != null && d.spawned) return true;
                return false;
            }
        }

        private Transform player;

        private void Awake()
        {
            if (doorCollider == null) doorCollider = GetComponent<Collider2D>();

            foreach (var d in keyDrops)
            {
                if (d == null) continue;
                d.spawned = false;
                d.collected = false;
                d.instance = null;
                if (d.sceneKey != null) d.sceneKey.SetActive(false); // sembunyikan total sampai ruangannya bersih
            }

            if (keyDrops.Count == 0)
                Debug.LogWarning("[RoomDoor] Daftar Key Drops masih kosong, pintu ini tidak akan pernah terbuka.", this);

            if (openVisual != null) openVisual.SetActive(false);
            if (closedVisual != null) closedVisual.SetActive(true);
        }

        private void Start()
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
            OnKeysChanged?.Invoke(KeysCollected, KeysRequired);
        }

        private void Update()
        {
            if (IsOpen) return;

            foreach (var d in keyDrops)
            {
                if (d == null) continue;
                bool cleared = IsCleared(d);

                if (cleared && !d.spawned)
                {
                    SpawnDrop(d);
                }
                else if (!cleared && d.spawned)
                {
                    // Player mati dan ruangan ini di-reset: musuh muncul lagi, kunci ruangan ini dibatalkan
                    ResetDrop(d);
                }
            }

            if (HasKey) TryOpen();
        }

        private static bool IsCleared(KeyDrop d)
        {
            if (d.spawners == null || d.spawners.Count == 0) return false;
            foreach (var s in d.spawners)
                if (s == null || !s.IsCleared) return false;
            return true;
        }

        private void SpawnDrop(KeyDrop d)
        {
            d.spawned = true;

            if (d.sceneKey != null)
            {
                d.instance = d.sceneKey;
                d.sceneKey.SetActive(true);
            }
            else if (d.keyPrefab != null)
            {
                Vector3 pos = d.spawnPoint != null ? d.spawnPoint.position : transform.position;
                d.instance = Instantiate(d.keyPrefab, pos, Quaternion.identity);
            }
            else
            {
                Debug.LogWarning($"[RoomDoor] Key Drop \"{d.label}\" belum punya Key Prefab atau Scene Key.", this);
                return;
            }

            var pickup = d.instance.GetComponentInChildren<KeyPickup>();
            if (pickup != null) pickup.door = this;
            else Debug.LogWarning($"[RoomDoor] Kunci \"{d.label}\" tidak punya script KeyPickup.", d.instance);

            onKeySpawned.Invoke();
            OnKeysChanged?.Invoke(KeysCollected, KeysRequired);
        }

        private void ResetDrop(KeyDrop d)
        {
            if (d.instance != null)
            {
                if (d.instance == d.sceneKey) d.sceneKey.SetActive(false);
                else Destroy(d.instance);
            }
            d.instance = null;
            d.spawned = false;
            d.collected = false;
            OnKeysChanged?.Invoke(KeysCollected, KeysRequired);
        }

        // Dipanggil KeyPickup saat satu kunci diambil. "key" = objek kunci yang diambil.
        public void CollectKey(GameObject key)
        {
            if (key == null) return;

            KeyDrop found = null;
            foreach (var d in keyDrops)
            {
                if (d == null || d.collected || d.instance == null) continue;
                if (key == d.instance || key.transform.IsChildOf(d.instance.transform)) { found = d; break; }
            }
            if (found == null) return;

            found.collected = true;
            onKeyCollected.Invoke();
            OnKeysChanged?.Invoke(KeysCollected, KeysRequired);

            if (HasKey) onAllKeysCollected.Invoke();
        }

        private void TryOpen()
        {
            if (player == null)
            {
                var p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) player = p.transform;
                else return;
            }

            if (Vector2.Distance(player.position, transform.position) > openRadius) return;
            if (requireInteractKey && !Input.GetKeyDown(interactKey)) return;

            Open();
        }

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;

            if (doorCollider != null) doorCollider.enabled = false;
            if (closedVisual != null) closedVisual.SetActive(false);
            if (openVisual != null) openVisual.SetActive(true);

            // Kunci status ruangan: kalau player mati setelah pintu terbuka, musuh tidak muncul lagi
            foreach (var d in keyDrops)
                if (d != null)
                    foreach (var s in d.spawners)
                        if (s != null) s.Commit();

            onDoorOpened.Invoke();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, openRadius);

            Gizmos.color = Color.cyan;
            foreach (var d in keyDrops)
                if (d != null && d.spawnPoint != null) Gizmos.DrawWireSphere(d.spawnPoint.position, 0.3f);
        }
    }
}