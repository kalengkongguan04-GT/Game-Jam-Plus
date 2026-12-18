using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Cainos.PixelArtTopDown_Basic
{
    public enum StageTimerMode
    {
        Stopwatch,  // Mengejar waktu (makin cepat makin besar skor)
        Countdown   // Dikejar waktu (waktu habis = gagal/respawn)
    }

    // HUD Tengah-Atas: Timer stage + Enemy Count (muncul saat berada di ruangan bermusuh).
    // Setelah ruangan bersih, memunculkan panah kecil melayang menuju pintu keluar / area berikutnya.
    public class RoomObjectiveHUD : MonoBehaviour
    {
        public static RoomObjectiveHUD Instance { get; private set; }

        [Header("Timer (Atas-Tengah)")]
        [SerializeField] private bool showTimer = false;
        [SerializeField] private StageTimerMode timerMode = StageTimerMode.Countdown;
        [Tooltip("Jika true dan scene memiliki RoomLockdown ber-countdown, timer hanya muncul & berjalan saat di dalam ruangan.")]
        [SerializeField] private bool perRoomCountdownOnly = true;
        [SerializeField] private float countdownSeconds = 90f;
        [SerializeField] private bool killPlayerOnTimeout = true;
        [SerializeField] private int baseScore = 1000;
        [SerializeField] private int scoreLossPerSecond = 5;
        [SerializeField] private int minScore = 100;
        [SerializeField] private bool showLiveScoreInStopwatch = false;
        [SerializeField] private Vector2 timerOffset = new Vector2(0f, -18f);
        [SerializeField] private Vector2 timerSize = new Vector2(135f, 38f);
        [SerializeField] private Color timerWarningColor = new Color(1f, 0.35f, 0.32f, 1f);
        [Tooltip("Sisa detik countdown untuk mulai memutar BGM Rush.")]
        [SerializeField] private float rushBgmThresholdSeconds = 10f;

        [Header("UI Enemy Count (Atas-Tengah)")]
        [SerializeField] private Vector2 panelOffset = new Vector2(0f, -62f);
        [SerializeField] private Vector2 panelSize = new Vector2(210f, 40f);
        [SerializeField] private Color panelBgColor = new Color(0.06f, 0.08f, 0.11f, 0.72f);
        [SerializeField] private float fadeSpeed = 8f;
        [Tooltip("Jika scene tidak memakai RoomLockdown/EnemySpawner sama sekali, hitung semua musuh & boss aktif di scene.")]
        [SerializeField] private bool countSceneEnemiesWhenNoRoom = true;

        [Header("Panah Keluar (Melayang)")]
        [SerializeField] private float exitArrowDuration = 5f;
        [SerializeField] private float arrowDistance = 1.75f;
        [SerializeField] private float arrowBobAmplitude = 0.14f;
        [SerializeField] private float arrowBobSpeed = 5f;
        [SerializeField] private float arrowScale = 0.42f;
        [SerializeField] private Color arrowColor = new Color(0.35f, 1f, 0.65f, 0.95f);

        public float ElapsedSeconds { get; private set; }
        public float RemainingSeconds { get; private set; }
        public int CurrentScore => Mathf.Max(minScore, baseScore - Mathf.FloorToInt(ElapsedSeconds) * scoreLossPerSecond);
        public bool TimerStopped { get; private set; }

        private Transform player;
        private SpriteRenderer playerSprite;
        private PlayerDeath playerDeath;
        private EndingScreen endingScreen;

        private CanvasGroup timerGroup;
        private TMP_Text timerText;

        private CanvasGroup panelGroup;
        private TMP_Text counterText;

        private CanvasGroup bannerGroup;
        private TMP_Text bannerText;
        private float bannerRemaining;
        private float bannerTotalDuration = 1.6f;

        private GameObject floatingArrowGo;
        private SpriteRenderer floatingArrowRenderer;
        private Sprite cachedArrowSprite;

        private RoomLockdown activeLockdown;
        private EnemySpawner activeSpawner;
        private bool trackingSceneFallback;
        private int sceneInitialTotal;

        private bool showingExitArrow;
        private float exitArrowTimer;
        private float targetAlpha;
        private bool timeoutTriggered;
        private bool wasPlayerDead;

        private bool roomCountdownActive;
        private float roomCountdownRemaining;
        private bool roomTimeoutTriggered;

        private void Awake()
        {
            Instance = this;
            ResetTimer();
            BuildUI();
            BuildFloatingArrow();
        }

        private void Start()
        {
            FindPlayer();
            endingScreen = FindObjectOfType<EndingScreen>();
        }

        private void OnEnable()
        {
            EnemySpawner.OnWaveStarted += HandleWaveStarted;
        }

        private void OnDisable()
        {
            EnemySpawner.OnWaveStarted -= HandleWaveStarted;
        }

        private void OnDestroy()
        {
            if (AudioManager.Instance != null) AudioManager.Instance.SetRushMode(false);
            if (Instance == this) Instance = null;
            if (floatingArrowGo != null) Destroy(floatingArrowGo);
        }

        public void StopTimer() => TimerStopped = true;

        public void ResetTimer()
        {
            ElapsedSeconds = 0f;
            RemainingSeconds = Mathf.Max(1f, countdownSeconds);
            TimerStopped = false;
            timeoutTriggered = false;
            // AudioManager.Instance?.SetRushMode(false);
        }

        private void Update()
        {
            if (player == null)
            {
                FindPlayer();
                if (player == null)
                {
                    HideAll();
                    return;
                }
            }

            bool isDead = playerDeath != null && playerDeath.IsDead;
            bool justRespawned = wasPlayerDead && !isDead;
            wasPlayerDead = isDead;

            if (justRespawned && timerMode == StageTimerMode.Countdown)
                ResetTimer();

            if (PauseManager.IsPaused || isDead)
            {
                if (isDead) ResetAll();
                if (AudioManager.Instance != null) AudioManager.Instance.SetRushMode(false);

                SetTimerVisible(false);
                targetAlpha = 0f;
                UpdateAlpha();
                if (floatingArrowGo != null) floatingArrowGo.SetActive(false);
                return;
            }

            UpdateRoomState();
            UpdateTimer();
            UpdateRushMusic();
            UpdateAlpha();
            UpdateFloatingArrow();
        }

        private void FindPlayer()
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p == null) return;
            player = p.transform;
            playerSprite = p.GetComponent<SpriteRenderer>();
            playerDeath = p.GetComponentInParent<PlayerDeath>();
        }

        private void UpdateTimer()
        {
            if (!showTimer)
            {
                SetTimerVisible(false);
                return;
            }

            if (perRoomCountdownOnly && !roomCountdownActive && HasAnyRoomCountdown())
            {
                SetTimerVisible(false);
                if (timerText != null) timerText.transform.localScale = Vector3.one;
                return;
            }

            if (endingScreen != null && endingScreen.IsShowing)
                TimerStopped = true;

            SetTimerVisible(true);

            if (!TimerStopped)
            {
                if (roomCountdownActive)
                {
                    roomCountdownRemaining = Mathf.Max(0f, roomCountdownRemaining - Time.deltaTime);
                    if (roomCountdownRemaining <= 0f && !roomTimeoutTriggered)
                    {
                        roomTimeoutTriggered = true;
                        if (killPlayerOnTimeout && playerDeath != null)
                            playerDeath.Die();
                    }
                }
                else if (timerMode == StageTimerMode.Stopwatch)
                {
                    ElapsedSeconds += Time.deltaTime;
                }
                else
                {
                    RemainingSeconds = Mathf.Max(0f, RemainingSeconds - Time.deltaTime);
                    // AudioManager.Instance?.SetRushMode(RemainingSeconds > 0f && RemainingSeconds <= 30f);

                    if (RemainingSeconds <= 0f && !timeoutTriggered)
                    {
                        timeoutTriggered = true;
                        // AudioManager.Instance?.SetRushMode(false);
                        if (killPlayerOnTimeout && playerDeath != null)
                            playerDeath.Die();
                    }
                }
            }

            if (timerText == null) return;

            if (roomCountdownActive)
            {
                timerText.text = FormatTime(roomCountdownRemaining);
                timerText.color = roomCountdownRemaining <= 15f ? timerWarningColor : Color.white;
            }
            else if (timerMode == StageTimerMode.Stopwatch)
            {
                string timeStr = FormatTime(ElapsedSeconds);
                timerText.text = showLiveScoreInStopwatch ? $"{timeStr}  |  {CurrentScore}" : timeStr;
                timerText.color = Color.white;
            }
            else
            {
                timerText.text = FormatTime(RemainingSeconds);
                timerText.color = RemainingSeconds <= 15f ? timerWarningColor : Color.white;
            }

            bool rushPulse = showTimer && !TimerStopped && (
                (roomCountdownActive && roomCountdownRemaining > 0f && roomCountdownRemaining <= rushBgmThresholdSeconds) ||
                (!roomCountdownActive && timerMode == StageTimerMode.Countdown && RemainingSeconds > 0f && RemainingSeconds <= rushBgmThresholdSeconds));
            if (rushPulse)
            {
                float s = 1f + 0.14f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f));
                timerText.transform.localScale = Vector3.one * s;
            }
            else
            {
                timerText.transform.localScale = Vector3.one;
            }
        }

        private static bool HasAnyRoomCountdown()
        {
            for (int i = 0; i < RoomLockdown.All.Count; i++)
            {
                var rl = RoomLockdown.All[i];
                if (rl != null && rl.useCountdown) return true;
            }
            return false;
        }

        private void UpdateRushMusic()
        {
            if (AudioManager.Instance == null) return;

            bool rush = false;
            if (showTimer && !TimerStopped)
            {
                if (roomCountdownActive)
                    rush = roomCountdownRemaining > 0f && roomCountdownRemaining <= rushBgmThresholdSeconds;
                else if (!perRoomCountdownOnly || !HasAnyRoomCountdown())
                {
                    if (timerMode == StageTimerMode.Countdown)
                        rush = RemainingSeconds > 0f && RemainingSeconds <= rushBgmThresholdSeconds;
                }
            }

            AudioManager.Instance.SetRushMode(rush);
        }

        private static string FormatTime(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int mins = total / 60;
            int secs = total % 60;
            return $"{mins:00}:{secs:00}";
        }

        private void SetTimerVisible(bool visible)
        {
            if (timerGroup == null) return;
            float target = visible ? 1f : 0f;
            timerGroup.alpha = Mathf.MoveTowards(timerGroup.alpha, target, fadeSpeed * Time.unscaledDeltaTime);
        }

        private void UpdateRoomState()
        {
            if (counterText == null) return;

            bool hasRoomsInScene = RoomLockdown.All.Count > 0 || EnemySpawner.All.Count > 0;

            if (hasRoomsInScene)
            {
                trackingSceneFallback = false;
                if (TryFindUnclearedRoomAtPlayer(out RoomLockdown foundLockdown, out EnemySpawner foundSpawner))
                {
                    if (showingExitArrow || !IsSameRoom(foundLockdown, foundSpawner))
                        EnterRoom(foundLockdown, foundSpawner);
                }

                if (activeLockdown == null && activeSpawner == null)
                {
                    targetAlpha = 0f;
                    return;
                }

                GetCurrentCounts(out int remaining, out int total);
                if (remaining > 0)
                {
                    if (activeLockdown == null || !activeLockdown.IsLocked)
                    {
                        if (!IsPlayerInsideCurrentRoom())
                        {
                            ResetRoomOnly();
                            targetAlpha = 0f;
                            return;
                        }
                    }

                    showingExitArrow = false;
                    targetAlpha = 1f;
                    counterText.text = IsCurrentRoomEscalatingHorde()
                        ? $"Gerombolan: {remaining}"
                        : $"Musuh: {remaining} / {Mathf.Max(1, total)}";
                }
                else
                {
                    ResetRoomOnly();
                    targetAlpha = 0f;
                    showingExitArrow = true;
                    exitArrowTimer = exitArrowDuration;
                    ShowBanner("AREA AMAN", arrowColor, 2.0f);
                }
            }
            else if (countSceneEnemiesWhenNoRoom)
            {
                int alive = CountAllSceneEnemies();
                if (alive > 0)
                {
                    if (!trackingSceneFallback)
                    {
                        trackingSceneFallback = true;
                        sceneInitialTotal = alive;
                    }
                    else if (alive > sceneInitialTotal)
                    {
                        sceneInitialTotal = alive;
                    }

                    showingExitArrow = false;
                    targetAlpha = 1f;
                    counterText.text = $"Musuh: {alive} / {Mathf.Max(1, sceneInitialTotal)}";
                }
                else
                {
                    if (trackingSceneFallback)
                    {
                        trackingSceneFallback = false;
                        sceneInitialTotal = 0;
                        showingExitArrow = true;
                        exitArrowTimer = exitArrowDuration;
                        ShowBanner("AREA AMAN", arrowColor, 2.0f);
                    }
                    targetAlpha = 0f;
                }
            }
            else
            {
                targetAlpha = 0f;
            }
        }

        private static int CountAllSceneEnemies()
        {
            int count = 0;
            for (int i = 0; i < EnemyAI.All.Count; i++)
                if (EnemyAI.All[i] != null && !EnemyAI.All[i].IsDead) count++;
            for (int i = 0; i < BossAI.All.Count; i++)
                if (BossAI.All[i] != null && !BossAI.All[i].IsDead) count++;
            return count;
        }

        private void UpdateFloatingArrow()
        {
            if (floatingArrowGo == null) return;

            if (!showingExitArrow)
            {
                if (floatingArrowGo.activeSelf) floatingArrowGo.SetActive(false);
                return;
            }

            exitArrowTimer -= Time.deltaTime;
            Transform target = ResolveExitTarget();
            if (exitArrowTimer <= 0f || target == null)
            {
                showingExitArrow = false;
                floatingArrowGo.SetActive(false);
                return;
            }

            Vector2 toTarget = (Vector2)target.position - (Vector2)player.position;
            if (toTarget.sqrMagnitude < 2.25f)
            {
                showingExitArrow = false;
                floatingArrowGo.SetActive(false);
                return;
            }

            Vector2 dir = toTarget.normalized;
            float bob = Mathf.Sin(Time.time * arrowBobSpeed) * arrowBobAmplitude;
            Vector2 pos = (Vector2)player.position + dir * (arrowDistance + bob);

            floatingArrowGo.transform.position = new Vector3(pos.x, pos.y, player.position.z);
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            floatingArrowGo.transform.rotation = Quaternion.Euler(0f, 0f, angle);
            floatingArrowGo.transform.localScale = Vector3.one * arrowScale;

            if (playerSprite != null)
            {
                floatingArrowRenderer.sortingLayerID = playerSprite.sortingLayerID;
                floatingArrowRenderer.sortingOrder = playerSprite.sortingOrder + 5;
            }

            Color c = arrowColor;
            if (exitArrowTimer < 0.8f) c.a *= Mathf.Clamp01(exitArrowTimer / 0.8f);
            floatingArrowRenderer.color = c;

            if (!floatingArrowGo.activeSelf) floatingArrowGo.SetActive(true);
        }

        private bool TryFindUnclearedRoomAtPlayer(out RoomLockdown foundLockdown, out EnemySpawner foundSpawner)
        {
            Vector2 pos = player.position;

            for (int i = 0; i < RoomLockdown.All.Count; i++)
            {
                var rl = RoomLockdown.All[i];
                if (rl == null || !rl.isActiveAndEnabled) continue;

                bool inside = rl.IsLocked || rl.ContainsPoint(pos);
                if (!inside || !rl.HasAnyRemainingEnemies()) continue;

                foundLockdown = rl;
                foundSpawner = null;
                return true;
            }

            for (int i = 0; i < EnemySpawner.All.Count; i++)
            {
                var sp = EnemySpawner.All[i];
                if (sp == null || !sp.isActiveAndEnabled || sp.IsCleared) continue;
                if (!sp.ContainsPoint(pos)) continue;

                foundLockdown = null;
                foundSpawner = sp;
                return true;
            }

            foundLockdown = null;
            foundSpawner = null;
            return false;
        }

        private bool IsSameRoom(RoomLockdown rl, EnemySpawner sp)
        {
            if (rl != null) return activeLockdown == rl;
            return activeLockdown == null && activeSpawner == sp;
        }

        private bool IsPlayerInsideCurrentRoom()
        {
            Vector2 pos = player.position;
            if (activeLockdown != null) return activeLockdown.ContainsPoint(pos);
            if (activeSpawner != null) return activeSpawner.ContainsPoint(pos);
            return false;
        }

        private void EnterRoom(RoomLockdown rl, EnemySpawner sp)
        {
            ResetRoomOnly();
            showingExitArrow = false;
            activeLockdown = rl;
            activeSpawner = sp;

            if (rl != null && rl.useCountdown)
            {
                roomCountdownActive = true;
                roomCountdownRemaining = Mathf.Max(1f, rl.countdownSeconds);
                roomTimeoutTriggered = false;
            }
        }

        private bool IsCurrentRoomEscalatingHorde()
        {
            if (activeSpawner != null && activeSpawner.escalatingHorde) return true;
            if (activeLockdown == null) return false;
            for (int i = 0; i < activeLockdown.spawners.Count; i++)
            {
                var sp = activeLockdown.spawners[i];
                if (sp != null && sp.escalatingHorde && !sp.IsCleared) return true;
            }
            return false;
        }

        private void GetCurrentCounts(out int remaining, out int total)
        {
            if (activeLockdown != null)
            {
                activeLockdown.GetEnemyCounts(out remaining, out total);
                return;
            }

            if (activeSpawner != null)
            {
                remaining = activeSpawner.RemainingCount;
                total = activeSpawner.TotalCount;
                return;
            }

            remaining = 0;
            total = 0;
        }

        private void ResetRoomOnly()
        {
            activeLockdown = null;
            activeSpawner = null;
            roomCountdownActive = false;
            roomCountdownRemaining = 0f;
            roomTimeoutTriggered = false;
        }

        private void ResetAll()
        {
            ResetRoomOnly();
            trackingSceneFallback = false;
            sceneInitialTotal = 0;
            showingExitArrow = false;
            exitArrowTimer = 0f;
        }

        private void HandleWaveStarted(EnemySpawner spawner, int waveIndex, int totalWaves)
        {
            if (spawner == null || totalWaves <= 1) return;
            bool matchesRoom = activeSpawner == spawner ||
                               (activeLockdown != null && activeLockdown.spawners != null && activeLockdown.spawners.Contains(spawner));
            if (matchesRoom)
                ShowBanner($"WAVE {waveIndex} / {totalWaves}", new Color(1f, 0.86f, 0.35f, 1f), 1.65f);
        }

        private void ShowBanner(string message, Color color, float duration)
        {
            if (bannerText == null || bannerGroup == null) return;
            bannerText.text = message;
            bannerText.color = color;
            bannerTotalDuration = Mathf.Max(0.2f, duration);
            bannerRemaining = bannerTotalDuration;
            bannerGroup.transform.localScale = Vector3.one * 1.15f;
        }

        private void HideAll()
        {
            if (timerGroup != null) timerGroup.alpha = 0f;
            targetAlpha = 0f;
            if (panelGroup != null) panelGroup.alpha = 0f;
            bannerRemaining = 0f;
            if (bannerGroup != null) bannerGroup.alpha = 0f;
            if (floatingArrowGo != null) floatingArrowGo.SetActive(false);
        }

        private void UpdateAlpha()
        {
            if (panelGroup != null)
                panelGroup.alpha = Mathf.MoveTowards(panelGroup.alpha, targetAlpha, fadeSpeed * Time.deltaTime);

            if (bannerGroup != null)
            {
                if (bannerRemaining > 0f)
                {
                    bannerRemaining = Mathf.Max(0f, bannerRemaining - Time.deltaTime);
                    float k = Mathf.Clamp01(bannerRemaining / Mathf.Max(0.01f, bannerTotalDuration));
                    bannerGroup.alpha = Mathf.Clamp01(k * 3.5f);
                    bannerGroup.transform.localScale = Vector3.Lerp(bannerGroup.transform.localScale, Vector3.one, 10f * Time.deltaTime);
                }
                else
                {
                    bannerGroup.alpha = 0f;
                }
            }
        }

        private Transform ResolveExitTarget()
        {
            // 1. Kunci yang baru muncul & belum diambil
            var key = FindNearestActiveKey();
            if (key != null) return key.transform;

            // 2. Pintu keluar yang sudah punya semua kuncinya
            for (int i = 0; i < RoomDoor.All.Count; i++)
            {
                var d = RoomDoor.All[i];
                if (d != null && !d.IsOpen && d.HasKey) return d.transform;
            }

            // 3. Portal level berikutnya (jika semua ruangan/musuh sudah bersih)
            if (!HasAnyUnclearedEnemyInScene())
            {
                if (LevelTransition.All.Count > 0 && LevelTransition.All[0] != null)
                    return LevelTransition.All[0].transform;

                if (RoomDoor.All.Count > 0 && RoomDoor.All[0] != null)
                    return RoomDoor.All[0].transform;
            }

            // 4. Ruangan berikutnya yang masih ada musuhnya
            Transform nearestRoom = null;
            float bestDist = float.MaxValue;
            Vector2 pPos = player.position;

            for (int i = 0; i < RoomLockdown.All.Count; i++)
            {
                var rl = RoomLockdown.All[i];
                if (rl == null || !rl.HasAnyRemainingEnemies()) continue;
                float d = ((Vector2)rl.transform.position - pPos).sqrMagnitude;
                if (d < bestDist) { bestDist = d; nearestRoom = rl.transform; }
            }

            for (int i = 0; i < EnemySpawner.All.Count; i++)
            {
                var s = EnemySpawner.All[i];
                if (s == null || s.IsCleared) continue;
                float d = ((Vector2)s.transform.position - pPos).sqrMagnitude;
                if (d < bestDist) { bestDist = d; nearestRoom = s.transform; }
            }
            if (nearestRoom != null) return nearestRoom;

            if (LevelTransition.All.Count > 0 && LevelTransition.All[0] != null)
                return LevelTransition.All[0].transform;

            return null;
        }

        private KeyPickup FindNearestActiveKey()
        {
            KeyPickup best = null;
            float bestDist = float.MaxValue;
            Vector2 pPos = player.position;

            for (int i = 0; i < KeyPickup.All.Count; i++)
            {
                var k = KeyPickup.All[i];
                if (k == null || !k.gameObject.activeInHierarchy) continue;
                if (k.door != null && !k.door.KeyAvailable) continue;

                float d = ((Vector2)k.transform.position - pPos).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    best = k;
                }
            }
            return best;
        }

        private static bool HasAnyUnclearedEnemyInScene()
        {
            for (int i = 0; i < RoomLockdown.All.Count; i++)
                if (RoomLockdown.All[i] != null && RoomLockdown.All[i].HasAnyRemainingEnemies()) return true;
            for (int i = 0; i < EnemySpawner.All.Count; i++)
                if (EnemySpawner.All[i] != null && !EnemySpawner.All[i].IsCleared) return true;
            return CountAllSceneEnemies() > 0;
        }

        // ---------- UI Sederhana di Atas-Tengah (Timer + Enemy Count) ----------
        private void BuildUI()
        {
            Canvas parentCanvas = GetComponentInParent<Canvas>();
            Transform uiParent;

            if (parentCanvas != null)
            {
                uiParent = parentCanvas.transform;
            }
            else
            {
                var canvasGo = new GameObject("RoomObjectiveCanvas");
                canvasGo.transform.SetParent(transform, false);
                var c = canvasGo.AddComponent<Canvas>();
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.sortingOrder = 50;
                var scaler = canvasGo.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                uiParent = canvasGo.transform;
            }

            // 1. Timer Panel
            Vector2 tSize = showLiveScoreInStopwatch && timerMode == StageTimerMode.Stopwatch
                ? new Vector2(Mathf.Max(timerSize.x, 195f), timerSize.y)
                : timerSize;
            BuildTopCenterBox(uiParent, "StageTimerPanel", timerOffset, tSize, 18f, out timerGroup, out timerText);
            timerGroup.alpha = showTimer ? 1f : 0f;

            // 2. Enemy Count Panel (tepat di bawah Timer jika Timer aktif)
            Vector2 countPos = showTimer ? panelOffset : new Vector2(panelOffset.x, -24f);
            BuildTopCenterBox(uiParent, "RoomObjectivePanel", countPos, panelSize, 18f, out panelGroup, out counterText);

            // 3. Banner singkat Wave / Area Aman (tepat di bawah Enemy Count)
            Vector2 bannerPos = countPos + new Vector2(0f, -48f);
            BuildTopCenterBox(uiParent, "RoomBannerPanel", bannerPos, new Vector2(230f, 34f), 17f, out bannerGroup, out bannerText);
        }

        private void BuildTopCenterBox(
            Transform uiParent,
            string name,
            Vector2 offset,
            Vector2 size,
            float fontSize,
            out CanvasGroup group,
            out TMP_Text label)
        {
            var panelGo = new GameObject(name);
            panelGo.transform.SetParent(uiParent, false);
            var panelRect = panelGo.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 1f);
            panelRect.anchorMax = new Vector2(0.5f, 1f);
            panelRect.pivot = new Vector2(0.5f, 1f);
            panelRect.anchoredPosition = offset;
            panelRect.sizeDelta = size;

            var bg = panelGo.AddComponent<Image>();
            bg.color = panelBgColor;
            bg.raycastTarget = false;

            group = panelGo.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(panelRect, false);
            label = textGo.AddComponent<TextMeshProUGUI>();
            label.fontSize = fontSize;
            label.fontStyle = FontStyles.Bold;
            label.color = Color.white;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.raycastTarget = false;

            var tr = label.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(12f, 5f);
            tr.offsetMax = new Vector2(-12f, -5f);
        }

        // ---------- Panah Kecil Melayang di Dunia ----------
        private void BuildFloatingArrow()
        {
            floatingArrowGo = new GameObject("FX_ExitArrow");
            floatingArrowRenderer = floatingArrowGo.AddComponent<SpriteRenderer>();
            floatingArrowRenderer.sprite = GetArrowSprite();
            floatingArrowRenderer.color = arrowColor;
            floatingArrowGo.SetActive(false);
        }

        private Sprite GetArrowSprite()
        {
            if (cachedArrowSprite != null) return cachedArrowSprite;

            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            // Bentuk panah sederhana menunjuk ke kanan (+X)
            for (int y = 0; y < s; y++)
            {
                float ny = (y / (float)(s - 1)) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = x / (float)(s - 1);
                    bool inShaft = nx >= 0.1f && nx <= 0.56f && Mathf.Abs(ny) <= 0.18f;
                    bool inHead = nx >= 0.44f && nx <= 0.92f && Mathf.Abs(ny) <= (0.92f - nx) * 1.65f;
                    tex.SetPixel(x, y, (inShaft || inHead) ? Color.white : Color.clear);
                }
            }
            tex.Apply();

            cachedArrowSprite = Sprite.Create(tex, new Rect(0f, 0f, s, s), new Vector2(0.5f, 0.5f), s);
            cachedArrowSprite.hideFlags = HideFlags.HideAndDontSave;
            return cachedArrowSprite;
        }
    }
}