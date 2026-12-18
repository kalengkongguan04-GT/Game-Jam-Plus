using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Cainos.PixelArtTopDown_Basic
{
    public enum SpawnMode
    {
        Instant,    // semua musuh muncul sekaligus
        Staggered   // musuh muncul satu per satu dengan jeda
    }

    public enum EnemyMixMode
    {
        FixedRatio,      // komposisi pasti sesuai persentase (mis. 10 musuh, 70/30 -> 7 dan 3), urutannya diacak
        WeightedRandom   // tiap musuh diundi sendiri, jadi komposisi bisa bervariasi tiap kali
    }

    public enum WaveSpawnPattern
    {
        Random,    // Acak: muncul di mana saja dalam ruangan
        Side,      // Sisi: semua dari satu dinding
        Pincer,    // Jepit: dari dua dinding berhadapan
        Corner,    // Sudut: dari pojok arena
        Surround,  // Kepung: melingkar di sekitar pemain
        Center     // Tengah: muncul di tengah ruangan (cocok untuk Boss)
    }

    public enum SideDirection
    {
        Auto,
        Top,
        Bottom,
        Left,
        Right
    }

    [System.Serializable]
    public class SpawnEntry
    {
        [Tooltip("Label otomatis (nama prefab + persentase). Tidak perlu diedit.")]
        public string label;
        public GameObject prefab;
        [Tooltip("Bobot relatif. Angka 70 dan 30 berarti 70% dan 30%. Total tidak harus 100.")]
        [Min(0f)] public float weight = 1f;
    }

    [System.Serializable]
    public class SpawnWave
    {
        [HideInInspector] public string label;
        public WaveSpawnPattern pattern = WaveSpawnPattern.Random;
        [Tooltip("Khusus pola Side/Pincer. Auto = pilih sisi terjauh/aman dari player.")]
        public SideDirection side = SideDirection.Auto;
        [Min(0)] public int smallCount = 2;   // K = Kecil (Enemy Mele)
        [Min(0)] public int mediumCount = 0;  // S = Sedang (Enemy Range)
        [Min(0)] public int largeCount = 0;   // B = Besar (Boss)
        [Tooltip("Jeda tambahan (detik) sebelum wave ini muncul (misal jeda dramatis sebelum Boss muncul di tengah map).")]
        [Min(0f)] public float delayBeforeWave = 0f;
        [Tooltip("Detik tunggu maksimal (hanya dipakai jika Wait Until Wave Cleared di spawner dimatikan).")]
        [Min(0f)] public float waitNextWaveSeconds = 5f;
        [Tooltip("Jeda kecil antar mob dalam 1 wave (0 = muncul serentak).")]
        [Min(0f)] public float staggerBetweenSpawns = 0.08f;

        public int TotalMobs => Mathf.Max(0, smallCount) + Mathf.Max(0, mediumCount) + Mathf.Max(0, largeCount);
    }

    // Pasang di objek kosong dengan BoxCollider2D (Is Trigger) yang menutupi area ruangan.
    // Atur ukuran area lewat Size di BoxCollider2D, JANGAN lewat Scale objek.
    [RequireComponent(typeof(BoxCollider2D))]
    public class EnemySpawner : MonoBehaviour
    {
        [Header("Mode Wave (Desain Baru)")]
        [Tooltip("Centang untuk memakai urutan Wave berpola (Acak/Sisi/Jepit/Sudut/Kepung).")]
        public bool useWaves = false;
        [Tooltip("K (Kecil) — biasanya Enemy Mele.")]
        public GameObject smallPrefab;
        [Tooltip("S (Sedang) — biasanya Enemy Range.")]
        public GameObject mediumPrefab;
        [Tooltip("B (Besar) — biasanya Boss.")]
        public GameObject largePrefab;
        public List<SpawnWave> waves = new List<SpawnWave>();
        [Tooltip("true = wave berikutnya baru muncul setelah semua musuh di wave sekarang habis. false = pakai timer Wait Next Wave Seconds.")]
        public bool waitUntilWaveCleared = true;
        [Tooltip("Jeda singkat (detik) setelah wave habis sebelum wave berikutnya muncul (hanya saat Wait Until Wave Cleared aktif).")]
        [Min(0f)] public float delayAfterWaveCleared = 0.6f;
        [Tooltip("(Mode timer saja) true = wave berikutnya langsung muncul jika mob hidup tersisa <= Early Trigger Threshold.")]
        public bool accelerateWhenLowAlive = true;
        [Min(0)] public int earlyTriggerAliveThreshold = 1;
        public float waveStartDelay = 0.5f;
        [Tooltip("Lama lingkaran tanda spawn muncul di lantai sebelum musuh wave keluar.")]
        [Min(0f)] public float waveTelegraphDuration = 0.42f;
        public float wallInset = 1.0f;
        public float surroundRadius = 4.2f;

        [Header("Mode Gerombolan / Horde (Opsional - Stage 4)")]
        [Tooltip("Centang untuk mode gerombolan yang muncul makin lama makin banyak secara acak selama durasi tertentu.")]
        public bool escalatingHorde = false;
        public float hordeDuration = 45f;
        public float hordeWaveInterval = 6f;
        [Min(1)] public int hordeStartCount = 2;
        [Min(0)] public int hordeIncrementPerWave = 1;
        [Range(0f, 1f)] public float hordeMediumChance = 0.35f;
        [Range(0f, 1f)] public float hordeLargeChance = 0f;

        [Header("Musuh (Mode Biasa - Non Wave)")]
        public List<SpawnEntry> enemies = new List<SpawnEntry>();
        public EnemyMixMode mixMode = EnemyMixMode.FixedRatio;
        public int enemyCount = 5;                 // total musuh yang akan di-spawn

        [Header("Lama (satu prefab) - hanya dipakai kalau daftar di atas kosong")]
        public GameObject enemyPrefab;

        [Header("Kapan spawn")]
        public bool spawnOnStart = true;           // spawn saat game mulai
        public bool spawnWhenPlayerEnters = false; // atau tunggu player masuk ruangan (sekali saja)

        [Header("Cara spawn (Mode Biasa)")]
        public SpawnMode spawnMode = SpawnMode.Staggered;
        public float initialDelay = 1f;            // (Staggered) jeda sebelum musuh pertama muncul
        public float minDelayBetweenSpawns = 0.5f; // (Staggered) jeda minimum antar musuh
        public float maxDelayBetweenSpawns = 1.5f; // (Staggered) jeda maksimum, diacak di antara min-max
        [Tooltip("Batas musuh hidup bersamaan dari spawner ini. 0 = tanpa batas. " +
                 "Kalau penuh, musuh berikutnya menunggu sampai ada yang mati.")]
        public int maxAliveAtOnce = 0;

        [Header("Aturan posisi")]
        public float minDistanceBetweenEnemies = 1.5f; // supaya tidak numpuk
        public float minDistanceFromPlayer = 3.5f;     // supaya tidak spawn menempel player
        public float spawnCheckRadius = 0.5f;          // ukuran "badan" musuh saat cek tembok
        public LayerMask obstacleMask;                 // layer Wall / objek penghalang
        public int maxAttemptsPerEnemy = 30;

        // Semua spawner di scene (dipakai sistem respawn)
        public static readonly List<EnemySpawner> All = new List<EnemySpawner>();
        public static event System.Action<EnemySpawner> OnAnySpawnerTriggered;
        public static event System.Action<EnemySpawner, int, int> OnWaveStarted;

        private BoxCollider2D area;
        private Transform player;
        private readonly List<GameObject> spawned = new List<GameObject>();
        private bool hasSpawned;
        private bool spawnFinished; // semua musuh/wave sudah selesai di-spawn
        private int spawnedTotal;
        private int plannedTotal;

        // Jumlah musuh yang masih hidup dari spawner ini (langsung berkurang saat IsDead = true)
        public int AliveCount
        {
            get
            {
                int alive = 0;
                for (int i = spawned.Count - 1; i >= 0; i--)
                {
                    var go = spawned[i];
                    if (go == null)
                    {
                        spawned.RemoveAt(i);
                        continue;
                    }
                    var ai = go.GetComponent<EnemyAI>();
                    if (ai != null && ai.IsDead) continue;
                    var boss = go.GetComponent<BossAI>();
                    if (boss != null && boss.IsDead) continue;
                    alive++;
                }
                return alive;
            }
        }

        // Total musuh tersisa di spawner ini (yang belum di-spawn + yang masih hidup)
        public int RemainingCount
        {
            get
            {
                int alive = AliveCount;
                if (escalatingHorde)
                    return spawnFinished ? alive : Mathf.Max(1, alive);
                int total = TotalCount;
                return hasSpawned
                    ? (spawnFinished ? alive : Mathf.Max(0, total - spawnedTotal) + alive)
                    : total;
            }
        }

        public int TotalCount
        {
            get
            {
                if (escalatingHorde) return Mathf.Max(spawnedTotal, hordeStartCount);
                if (useWaves) return ComputeWaveTotal();
                return enemyCount;
            }
        }

        public bool ContainsPoint(Vector2 worldPos) => area != null && area.OverlapPoint(worldPos);

        private void OnEnable()  { All.Add(this); }
        private void OnDisable() { All.Remove(this); }

        private void Awake()
        {
            area = GetComponent<BoxCollider2D>();
            area.isTrigger = true;

            if (obstacleMask.value == 0)
            {
                int wallLayer = LayerMask.NameToLayer("Wall");
                if (wallLayer >= 0) obstacleMask = 1 << wallLayer;
            }
        }

        // Memperbarui label tiap entri di Inspector
        private void OnValidate()
        {
            float total = 0f;
            foreach (var e in enemies)
                if (e != null && e.prefab != null && e.weight > 0f) total += e.weight;

            foreach (var e in enemies)
            {
                if (e == null) continue;
                string pName = e.prefab != null ? e.prefab.name : "(prefab kosong)";
                float pct = (e.prefab != null && e.weight > 0f && total > 0f) ? e.weight / total * 100f : 0f;
                e.label = $"{pName} - {pct:0.#}%";
            }

            for (int i = 0; i < waves.Count; i++)
            {
                var w = waves[i];
                if (w == null) continue;
                string comp = "";
                if (w.smallCount > 0) comp += $"{w.smallCount}K ";
                if (w.mediumCount > 0) comp += $"{w.mediumCount}S ";
                if (w.largeCount > 0) comp += $"{w.largeCount}B ";
                if (string.IsNullOrEmpty(comp)) comp = "0 ";
                string timing = waitUntilWaveCleared ? "tunggu habis" : $"{w.waitNextWaveSeconds:0.#}s";
                w.label = $"Wave {i + 1}: {comp}{w.pattern} ({timing})";
            }
        }

        private void Start()
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;

            if (spawnWhenPlayerEnters)
            {
                if (player != null && area != null && area.OverlapPoint(player.position))
                    SpawnAll();
            }
            else if (spawnOnStart)
            {
                SpawnAll();
            }
            else
            {
                Debug.LogWarning("[EnemySpawner] Baik Spawn On Start maupun Spawn When Player Enters sama-sama mati, jadi spawner tidak akan jalan otomatis.", this);
            }
        }

        private void Update()
        {
            if (!spawnWhenPlayerEnters || hasSpawned) return;
            if (player == null)
            {
                var p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) player = p.transform;
            }
            if (player != null && area != null && area.OverlapPoint(player.position))
                SpawnAll();
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!spawnWhenPlayerEnters || hasSpawned) return;
            if (other.CompareTag("Player") || (player != null && other.transform.IsChildOf(player)))
            {
                SpawnAll();
                if (hasSpawned) OnAnySpawnerTriggered?.Invoke(this);
            }
        }

        public void SpawnAll()
        {
            if (hasSpawned) return;

            if (escalatingHorde)
            {
                if (smallPrefab == null && mediumPrefab == null && largePrefab == null && GetValidEntries().Count == 0)
                {
                    Debug.LogWarning("[EnemySpawner] Mode Horde aktif tapi belum ada prefab musuh (Small/Medium/Large atau Enemies).", this);
                    return;
                }
                hasSpawned = true;
                StartCoroutine(HordeRoutine());
                return;
            }

            if (useWaves)
            {
                if (waves.Count == 0)
                {
                    Debug.LogWarning("[EnemySpawner] Mode Wave aktif tapi daftar Waves masih kosong.", this);
                    return;
                }

                WarnMissingWavePrefabs();
                plannedTotal = ComputeWaveTotal();
                if (plannedTotal <= 0)
                {
                    Debug.LogWarning("[EnemySpawner] Total mob di Waves = 0. Pastikan Small/Medium/Large Prefab sudah diisi dan count > 0.", this);
                    return;
                }

                hasSpawned = true;
                StartCoroutine(WaveRoutine());
                return;
            }

            if (GetValidEntries().Count == 0)
            {
                Debug.LogWarning("[EnemySpawner] Tidak ada prefab valid. Isi daftar Enemies (prefab + weight lebih dari 0).", this);
                return;
            }

            plannedTotal = enemyCount;
            hasSpawned = true;
            StartCoroutine(SpawnRoutine());
        }

        private void WarnMissingWavePrefabs()
        {
            bool needSmall = false, needMedium = false, needLarge = false;
            for (int i = 0; i < waves.Count; i++)
            {
                var w = waves[i];
                if (w == null) continue;
                if (w.smallCount > 0) needSmall = true;
                if (w.mediumCount > 0) needMedium = true;
                if (w.largeCount > 0) needLarge = true;
            }
            if (needSmall && smallPrefab == null)
                Debug.LogWarning("[EnemySpawner] Ada wave dengan Small Count (K) > 0, tapi Small Prefab belum diisi!", this);
            if (needMedium && mediumPrefab == null)
                Debug.LogWarning("[EnemySpawner] Ada wave dengan Medium Count (S) > 0, tapi Medium Prefab belum diisi!", this);
            if (needLarge && largePrefab == null)
                Debug.LogWarning("[EnemySpawner] Ada wave dengan Large Count (B) > 0, tapi Large Prefab belum diisi!", this);
        }

        // ---------- Sistem respawn ----------
        // Ruangan dianggap "selesai" kalau semua musuh/wave sudah selesai di-spawn dan semuanya sudah mati.
        public bool IsCleared => spawnFinished && AliveCount == 0;

        // Ruangan yang sudah selesai SAAT checkpoint diaktifkan dikunci: tidak ikut reset lagi.
        public bool Committed { get; private set; }

        public void Commit()
        {
            if (IsCleared) Committed = true;
        }

        // Dipanggil Checkpoint: kunci semua ruangan yang sudah bersih
        public static void CommitAllCleared()
        {
            foreach (var s in new List<EnemySpawner>(All))
                if (s != null) s.Commit();
        }

        // Dipanggil PlayerDeath setelah player pindah ke checkpoint: ruangan yang belum dikunci diulang dari awal
        public static void ResetAllUncommitted()
        {
            foreach (var s in new List<EnemySpawner>(All))
                if (s != null) s.ResetSpawner();
        }

        public void ResetSpawner()
        {
            if (Committed) return; // sudah bersih sebelum checkpoint: tetap bersih

            StopAllCoroutines();
            foreach (var e in spawned)
                if (e != null) Destroy(e);
            spawned.Clear();

            hasSpawned = false;
            spawnFinished = false;
            spawnedTotal = 0;

            if (player == null)
            {
                var p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) player = p.transform;
            }

            // Spawn ulang sesuai cara kerja spawner ini
            if (spawnOnStart && !spawnWhenPlayerEnters)
            {
                SpawnAll();
            }
            else if (spawnWhenPlayerEnters && player != null && area.OverlapPoint(player.position))
            {
                // Player respawn di dalam area: OnTriggerEnter tidak akan terpanggil lagi, jadi spawn langsung
                SpawnAll();
            }
        }

        // ---------- Mode Wave ----------
        private int ComputeWaveTotal()
        {
            int sum = 0;
            for (int i = 0; i < waves.Count; i++)
            {
                var w = waves[i];
                if (w == null) continue;
                if (smallPrefab != null) sum += Mathf.Max(0, w.smallCount);
                if (mediumPrefab != null) sum += Mathf.Max(0, w.mediumCount);
                if (largePrefab != null) sum += Mathf.Max(0, w.largeCount);
            }
            return sum;
        }

        private IEnumerator WaveRoutine()
        {
            spawnedTotal = 0;
            if (waveStartDelay > 0f)
                yield return new WaitForSeconds(waveStartDelay);

            for (int wIdx = 0; wIdx < waves.Count; wIdx++)
            {
                var w = waves[wIdx];
                if (w == null) continue;

                if (w.delayBeforeWave > 0f)
                    yield return new WaitForSeconds(w.delayBeforeWave);

                var list = BuildWaveMobList(w);
                SideDirection chosenSide = ResolveSideForWave(w);
                OnWaveStarted?.Invoke(this, wIdx + 1, waves.Count);

                var spawnPositions = new List<Vector2>(list.Count);
                for (int i = 0; i < list.Count; i++)
                {
                    Vector2 pos = FindPatternSpawnPoint(w.pattern, chosenSide, i, list.Count);
                    spawnPositions.Add(pos);
                    if (waveTelegraphDuration > 0f)
                        CombatFeedback.SpawnRingPulse(pos, new Color(1f, 0.36f, 0.28f, 0.85f), 0.78f, 0.16f, waveTelegraphDuration, 0, 2);
                }

                if (waveTelegraphDuration > 0f && list.Count > 0)
                    yield return new WaitForSeconds(waveTelegraphDuration);

                for (int i = 0; i < list.Count; i++)
                {
                    SpawnInstance(list[i], spawnPositions[i]);

                    if (w.staggerBetweenSpawns > 0f && i + 1 < list.Count)
                        yield return new WaitForSeconds(w.staggerBetweenSpawns);
                }

                // Tunggu sebelum wave berikutnya: tunggu musuh habis atau timer sesuai pengaturan
                if (wIdx + 1 < waves.Count)
                {
                    yield return WaitForNextWave(w.waitNextWaveSeconds);
                }
            }

            spawnFinished = true;
        }

        private List<GameObject> BuildWaveMobList(SpawnWave w)
        {
            var list = new List<GameObject>();
            if (w.pattern == WaveSpawnPattern.Center)
            {
                // Boss (B) ditempatkan lebih dulu agar tepat di pusat ruangan
                if (largePrefab != null)
                    for (int i = 0; i < w.largeCount; i++) list.Add(largePrefab);
                if (mediumPrefab != null)
                    for (int i = 0; i < w.mediumCount; i++) list.Add(mediumPrefab);
                if (smallPrefab != null)
                    for (int i = 0; i < w.smallCount; i++) list.Add(smallPrefab);
                return list;
            }

            if (smallPrefab != null)
                for (int i = 0; i < w.smallCount; i++) list.Add(smallPrefab);
            if (mediumPrefab != null)
                for (int i = 0; i < w.mediumCount; i++) list.Add(mediumPrefab);
            if (largePrefab != null)
                for (int i = 0; i < w.largeCount; i++) list.Add(largePrefab);

            // Acak urutan penempatan supaya K/S/B tersebar merata di sisi/sudut/kepung
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
            return list;
        }

        private IEnumerator WaitForNextWave(float maxWait)
        {
            if (waitUntilWaveCleared)
            {
                while (AliveCount > 0)
                    yield return null;

                if (delayAfterWaveCleared > 0f)
                    yield return new WaitForSeconds(delayAfterWaveCleared);

                yield break;
            }

            if (maxWait <= 0f) yield break;

            float elapsed = 0f;
            while (elapsed < maxWait)
            {
                if (accelerateWhenLowAlive && AliveCount <= earlyTriggerAliveThreshold)
                    yield break;

                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        // ---------- Mode Gerombolan (Escalating Horde - Stage 4) ----------
        private IEnumerator HordeRoutine()
        {
            spawnedTotal = 0;
            if (waveStartDelay > 0f)
                yield return new WaitForSeconds(waveStartDelay);

            float hordeElapsed = 0f;
            int waveIdx = 0;

            while (hordeElapsed < hordeDuration)
            {
                int count = hordeStartCount + waveIdx * hordeIncrementPerWave;
                for (int i = 0; i < count; i++)
                {
                    GameObject prefab = PickHordePrefab();
                    if (prefab == null) continue;
                    Vector2 pos = FindPatternSpawnPoint(WaveSpawnPattern.Random, SideDirection.Auto, i, count);
                    SpawnInstance(prefab, pos);
                }

                waveIdx++;
                float wait = 0f;
                while (wait < hordeWaveInterval && hordeElapsed < hordeDuration)
                {
                    if (accelerateWhenLowAlive && AliveCount <= earlyTriggerAliveThreshold)
                        break;

                    float dt = Time.deltaTime;
                    wait += dt;
                    hordeElapsed += dt;
                    yield return null;
                }
            }

            spawnFinished = true;
        }

        private GameObject PickHordePrefab()
        {
            if (largePrefab != null && hordeLargeChance > 0f && Random.value < hordeLargeChance)
                return largePrefab;
            if (mediumPrefab != null && hordeMediumChance > 0f && Random.value < hordeMediumChance)
                return mediumPrefab;
            if (smallPrefab != null) return smallPrefab;
            if (mediumPrefab != null) return mediumPrefab;
            if (largePrefab != null) return largePrefab;

            var entries = GetValidEntries();
            return entries.Count > 0 ? PickWeighted(entries) : null;
        }

        private void SpawnInstance(GameObject prefab, Vector2 pos)
        {
            if (prefab == null) return;
            GameObject instance = Instantiate(prefab, pos, Quaternion.identity);
            var ai = instance.GetComponent<EnemyAI>();
            if (ai != null) ai.spawnedBySpawner = true;
            spawned.Add(instance);
            spawnedTotal++;
            CombatFeedback.SpawnRingPulse(pos, new Color(1f, 0.55f, 0.35f, 0.55f), 0.12f, 0.58f, 0.2f, 0, 2);
        }

        // ---------- 5 Pola Spawn ----------
        private SideDirection ResolveSideForWave(SpawnWave w)
        {
            if (w.side != SideDirection.Auto) return w.side;

            Bounds b = area.bounds;
            Vector2 pPos = player != null ? (Vector2)player.position : (Vector2)b.center;

            if (w.pattern == WaveSpawnPattern.Pincer)
            {
                // Pilih pasangan dinding dengan ruang paling lega
                return b.size.x >= b.size.y ? SideDirection.Left : SideDirection.Top;
            }

            // Pilih dinding terjauh dari player
            float dTop = Mathf.Abs(b.max.y - pPos.y);
            float dBottom = Mathf.Abs(pPos.y - b.min.y);
            float dLeft = Mathf.Abs(pPos.x - b.min.x);
            float dRight = Mathf.Abs(b.max.x - pPos.x);

            float best = dTop;
            SideDirection result = SideDirection.Top;
            if (dBottom > best) { best = dBottom; result = SideDirection.Bottom; }
            if (dLeft > best) { best = dLeft; result = SideDirection.Left; }
            if (dRight > best) { result = SideDirection.Right; }
            return result;
        }

        private Vector2 FindPatternSpawnPoint(WaveSpawnPattern pattern, SideDirection side, int index, int totalInWave)
        {
            Bounds b = area.bounds;
            float minX = b.min.x + Mathf.Min(wallInset, b.extents.x * 0.4f);
            float maxX = b.max.x - Mathf.Min(wallInset, b.extents.x * 0.4f);
            float minY = b.min.y + Mathf.Min(wallInset, b.extents.y * 0.4f);
            float maxY = b.max.y - Mathf.Min(wallInset, b.extents.y * 0.4f);

            if (pattern == WaveSpawnPattern.Random)
            {
                if (TryFindSpawnPoint(out Vector2 randPos)) return randPos;
                return b.center;
            }

            Vector2 ideal = b.center;
            float t = totalInWave <= 1 ? 0.5f : (index + 0.5f) / totalInWave;

            switch (pattern)
            {
                case WaveSpawnPattern.Side:
                    ideal = PointAlongSide(side, t, minX, maxX, minY, maxY);
                    break;

                case WaveSpawnPattern.Pincer:
                    bool horizontalAxis = side == SideDirection.Left || side == SideDirection.Right;
                    bool firstSide = (index % 2) == 0;
                    int halfCount = Mathf.Max(1, (totalInWave + 1) / 2);
                    float subT = ((index / 2) + 0.5f) / halfCount;
                    SideDirection actualSide = horizontalAxis
                        ? (firstSide ? SideDirection.Left : SideDirection.Right)
                        : (firstSide ? SideDirection.Top : SideDirection.Bottom);
                    ideal = PointAlongSide(actualSide, subT, minX, maxX, minY, maxY);
                    break;

                case WaveSpawnPattern.Corner:
                {
                    Vector2[] corners =
                    {
                        new Vector2(minX, maxY),
                        new Vector2(maxX, maxY),
                        new Vector2(minX, minY),
                        new Vector2(maxX, minY)
                    };
                    // Urutkan agar pojok terdekat dengan player tidak dipakai jika masih ada pojok lain
                    Vector2 pPos = player != null ? (Vector2)player.position : (Vector2)b.center;
                    System.Array.Sort(corners, (a, c) =>
                        Vector2.SqrMagnitude(c - pPos).CompareTo(Vector2.SqrMagnitude(a - pPos)));
                    int cIdx = index % Mathf.Min(corners.Length, Mathf.Max(2, totalInWave));
                    Vector2 jitter = new Vector2(Random.Range(-0.45f, 0.45f), Random.Range(-0.45f, 0.45f));
                    ideal = ClampToBounds(corners[cIdx] + jitter, minX, maxX, minY, maxY);
                    break;
                }

                case WaveSpawnPattern.Surround:
                {
                    Vector2 center = player != null ? (Vector2)player.position : (Vector2)b.center;
                    float angle = (Mathf.PI * 2f * index / Mathf.Max(1, totalInWave)) + Random.Range(-0.18f, 0.18f);
                    Vector2 raw = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * surroundRadius;
                    ideal = ClampToBounds(raw, minX, maxX, minY, maxY);
                    break;
                }

                case WaveSpawnPattern.Center:
                {
                    if (totalInWave <= 1 || index == 0)
                    {
                        ideal = b.center;
                    }
                    else
                    {
                        float angle = (Mathf.PI * 2f * (index - 1)) / Mathf.Max(1, totalInWave - 1);
                        Vector2 raw = (Vector2)b.center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 1.8f;
                        ideal = ClampToBounds(raw, minX, maxX, minY, maxY);
                    }
                    break;
                }
            }

            if (TryFindPointNear(ideal, minX, maxX, minY, maxY, out Vector2 valid))
                return valid;

            if (TryFindSpawnPoint(out Vector2 fallback))
                return fallback;

            return ideal;
        }

        private static Vector2 PointAlongSide(SideDirection side, float t, float minX, float maxX, float minY, float maxY)
        {
            float jitter = Random.Range(-0.3f, 0.3f);
            switch (side)
            {
                case SideDirection.Top:
                    return new Vector2(Mathf.Lerp(minX, maxX, t), maxY + jitter * 0.25f);
                case SideDirection.Bottom:
                    return new Vector2(Mathf.Lerp(minX, maxX, t), minY + jitter * 0.25f);
                case SideDirection.Left:
                    return new Vector2(minX + jitter * 0.25f, Mathf.Lerp(minY, maxY, t));
                default:
                    return new Vector2(maxX + jitter * 0.25f, Mathf.Lerp(minY, maxY, t));
            }
        }

        private static Vector2 ClampToBounds(Vector2 p, float minX, float maxX, float minY, float maxY)
        {
            return new Vector2(Mathf.Clamp(p.x, minX, maxX), Mathf.Clamp(p.y, minY, maxY));
        }

        private bool TryFindPointNear(Vector2 target, float minX, float maxX, float minY, float maxY, out Vector2 result)
        {
            for (int attempt = 0; attempt < 16; attempt++)
            {
                float radius = attempt == 0 ? 0f : 0.4f + attempt * 0.2f;
                Vector2 candidate = attempt == 0
                    ? target
                    : ClampToBounds(target + Random.insideUnitCircle * radius, minX, maxX, minY, maxY);

                if (Physics2D.OverlapCircle(candidate, spawnCheckRadius, obstacleMask)) continue;
                if (attempt < 10 && IsTooCloseToExisting(candidate, 0.9f)) continue;

                result = candidate;
                return true;
            }
            result = target;
            return false;
        }

        private bool IsTooCloseToExisting(Vector2 candidate, float minDist)
        {
            float sqr = minDist * minDist;
            for (int i = 0; i < spawned.Count; i++)
            {
                var e = spawned[i];
                if (e == null) continue;
                if (((Vector2)e.transform.position - candidate).sqrMagnitude < sqr) return true;
            }
            return false;
        }

        // ---------- Pemilihan prefab (Mode Biasa) ----------
        private List<SpawnEntry> GetValidEntries()
        {
            var list = new List<SpawnEntry>();
            foreach (var e in enemies)
                if (e != null && e.prefab != null && e.weight > 0f) list.Add(e);

            // Kompatibilitas: kalau daftar kosong tapi slot lama terisi, pakai itu
            if (list.Count == 0 && enemyPrefab != null)
                list.Add(new SpawnEntry { prefab = enemyPrefab, weight = 1f });

            return list;
        }

        private GameObject PickWeighted(List<SpawnEntry> entries)
        {
            float total = 0f;
            foreach (var e in entries) total += e.weight;

            float roll = Random.Range(0f, total);
            float cumulative = 0f;
            foreach (var e in entries)
            {
                cumulative += e.weight;
                if (roll <= cumulative) return e.prefab;
            }
            return entries[entries.Count - 1].prefab;
        }

        // Komposisi pasti: bagi jumlah musuh sesuai persentase (metode sisa terbesar), lalu acak urutannya
        private List<GameObject> BuildFixedPlan(List<SpawnEntry> entries)
        {
            float total = 0f;
            foreach (var e in entries) total += e.weight;

            int n = entries.Count;
            int[] counts = new int[n];
            float[] remainder = new float[n];
            int assigned = 0;

            for (int i = 0; i < n; i++)
            {
                float exact = entries[i].weight / total * enemyCount;
                counts[i] = Mathf.FloorToInt(exact);
                remainder[i] = exact - counts[i];
                assigned += counts[i];
            }

            // Sisa slot diberikan ke entri dengan pecahan terbesar
            while (assigned < enemyCount)
            {
                int best = 0;
                for (int i = 1; i < n; i++)
                    if (remainder[i] > remainder[best]) best = i;
                counts[best]++;
                remainder[best] = -1f;
                assigned++;
            }

            var plan = new List<GameObject>();
            for (int i = 0; i < n; i++)
                for (int c = 0; c < counts[i]; c++)
                    plan.Add(entries[i].prefab);

            // Acak urutan (Fisher-Yates) supaya jenis musuh tidak muncul berkelompok
            for (int i = plan.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (plan[i], plan[j]) = (plan[j], plan[i]);
            }
            return plan;
        }

        // ---------- Proses spawn (Mode Biasa) ----------
        private IEnumerator SpawnRoutine()
        {
            bool staggered = spawnMode == SpawnMode.Staggered;

            var entries = GetValidEntries();
            List<GameObject> plan = mixMode == EnemyMixMode.FixedRatio ? BuildFixedPlan(entries) : null;

            if (staggered && initialDelay > 0f)
                yield return new WaitForSeconds(initialDelay);

            spawnedTotal = 0;
            int consecutiveFails = 0;

            while (spawnedTotal < enemyCount)
            {
                // Kalau sudah penuh, tunggu sampai ada musuh yang mati
                if (maxAliveAtOnce > 0 && AliveCount >= maxAliveAtOnce)
                {
                    yield return new WaitForSeconds(0.25f);
                    continue;
                }

                if (TryFindSpawnPoint(out Vector2 pos))
                {
                    GameObject prefab = plan != null ? plan[spawnedTotal] : PickWeighted(entries);
                    SpawnInstance(prefab, pos);
                    consecutiveFails = 0;

                    if (staggered)
                    {
                        float wait = Random.Range(minDelayBetweenSpawns, Mathf.Max(minDelayBetweenSpawns, maxDelayBetweenSpawns));
                        yield return new WaitForSeconds(wait);
                    }
                }
                else
                {
                    consecutiveFails++;
                    if (consecutiveFails >= 10)
                    {
                        Debug.LogWarning($"[EnemySpawner] Hanya {spawnedTotal} dari {enemyCount} musuh yang muat. " +
                                         "Perbesar area atau kecilkan Min Distance.", this);
                        spawnFinished = true;
                        yield break;
                    }
                    // Mungkin player/musuh sedang menghalangi, coba lagi sebentar lagi
                    yield return new WaitForSeconds(0.3f);
                }
            }

            spawnFinished = true;
        }

        private bool TryFindSpawnPoint(out Vector2 result)
        {
            Bounds b = area.bounds;
            float minX = b.min.x + Mathf.Min(wallInset * 0.5f, b.extents.x * 0.3f);
            float maxX = b.max.x - Mathf.Min(wallInset * 0.5f, b.extents.x * 0.3f);
            float minY = b.min.y + Mathf.Min(wallInset * 0.5f, b.extents.y * 0.3f);
            float maxY = b.max.y - Mathf.Min(wallInset * 0.5f, b.extents.y * 0.3f);

            for (int attempt = 0; attempt < maxAttemptsPerEnemy; attempt++)
            {
                Vector2 candidate = new Vector2(
                    Random.Range(minX, maxX),
                    Random.Range(minY, maxY));

                // 1. Tidak di dalam tembok / objek penghalang
                if (Physics2D.OverlapCircle(candidate, spawnCheckRadius, obstacleMask)) continue;

                // 2. Tidak terlalu dekat player (dilonggarkan di 5 percobaan terakhir)
                if (attempt < maxAttemptsPerEnemy - 5 && player != null && Vector2.Distance(candidate, player.position) < minDistanceFromPlayer) continue;

                // 3. Tidak menumpuk dengan musuh lain yang masih hidup
                if (IsTooCloseToExisting(candidate, minDistanceBetweenEnemies)) continue;

                result = candidate;
                return true;
            }

            result = Vector2.zero;
            return false;
        }

        private void OnDrawGizmos()
        {
            var box = GetComponent<BoxCollider2D>();
            if (box == null) return;
            Gizmos.color = new Color(0f, 1f, 0.3f, 0.9f);
            Gizmos.DrawWireCube(box.bounds.center, box.bounds.size);
        }
    }
}
