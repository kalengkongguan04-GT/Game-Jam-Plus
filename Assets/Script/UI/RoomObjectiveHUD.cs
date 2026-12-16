using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Cainos.PixelArtTopDown_Basic
{
    // HUD sederhana di pojok kanan atas yang hanya muncul saat player masuk ruangan bermusuh.
    // Setelah ruangan bersih, memunculkan panah kecil melayang menuju pintu keluar / area berikutnya.
    public class RoomObjectiveHUD : MonoBehaviour
    {
        [Header("UI Pojok Kanan Atas")]
        [SerializeField] private Vector2 panelOffset = new Vector2(-32f, -24f);
        [SerializeField] private Vector2 panelSize = new Vector2(185f, 44f);
        [SerializeField] private Color panelBgColor = new Color(0.06f, 0.08f, 0.11f, 0.72f);
        [SerializeField] private float fadeSpeed = 8f;

        [Header("Panah Keluar (Melayang)")]
        [SerializeField] private float exitArrowDuration = 5f;
        [SerializeField] private float arrowDistance = 1.75f;
        [SerializeField] private float arrowBobAmplitude = 0.14f;
        [SerializeField] private float arrowBobSpeed = 5f;
        [SerializeField] private float arrowScale = 0.42f;
        [SerializeField] private Color arrowColor = new Color(0.35f, 1f, 0.65f, 0.95f);

        private Transform player;
        private SpriteRenderer playerSprite;
        private PlayerDeath playerDeath;

        private CanvasGroup panelGroup;
        private TMP_Text counterText;

        private GameObject floatingArrowGo;
        private SpriteRenderer floatingArrowRenderer;
        private Sprite cachedArrowSprite;

        private readonly List<EnemySpawner> activeSpawners = new List<EnemySpawner>();
        private readonly HashSet<EnemySpawner> spawnerSet = new HashSet<EnemySpawner>();
        private RoomLockdown activeLockdown;

        private bool showingExitArrow;
        private float exitArrowTimer;
        private float targetAlpha;

        private void Awake()
        {
            BuildUI();
            BuildFloatingArrow();
        }

        private void Start()
        {
            FindPlayer();
        }

        private void OnDestroy()
        {
            if (floatingArrowGo != null) Destroy(floatingArrowGo);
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

            if (PauseManager.IsPaused || (playerDeath != null && playerDeath.IsDead))
            {
                if (playerDeath != null && playerDeath.IsDead)
                    ResetAll();

                targetAlpha = 0f;
                UpdateAlpha();
                if (floatingArrowGo != null) floatingArrowGo.SetActive(false);
                return;
            }

            UpdateRoomState();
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

        private void UpdateRoomState()
        {
            if (TryFindUnclearedRoomAtPlayer(out RoomLockdown foundLockdown, out EnemySpawner foundSpawner))
            {
                if (showingExitArrow || !IsSameRoom(foundLockdown, foundSpawner))
                    EnterRoom(foundLockdown, foundSpawner);
            }

            if (activeSpawners.Count == 0)
            {
                targetAlpha = 0f;
                return;
            }

            GetCounts(out int remaining, out int total);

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
                counterText.text = $"Musuh: {remaining} / {Mathf.Max(1, total)}";
            }
            else
            {
                // Ruangan baru bersih: sembunyikan kotak counter, munculkan panah kecil melayang ke pintu keluar
                ResetRoomOnly();
                targetAlpha = 0f;
                showingExitArrow = true;
                exitArrowTimer = exitArrowDuration;
            }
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
            if (toTarget.sqrMagnitude < 2.25f) // sudah dekat dengan tujuan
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

            // Memudar pelan di 0.8 detik terakhir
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
                if (!inside || !HasUnclearedSpawner(rl.spawners)) continue;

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

        private static bool HasUnclearedSpawner(List<EnemySpawner> list)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && !list[i].IsCleared) return true;
            return false;
        }

        private bool IsSameRoom(RoomLockdown rl, EnemySpawner sp)
        {
            if (rl != null) return activeLockdown == rl;
            return activeLockdown == null && sp != null && spawnerSet.Contains(sp);
        }

        private bool IsPlayerInsideCurrentRoom()
        {
            Vector2 pos = player.position;
            if (activeLockdown != null && activeLockdown.ContainsPoint(pos)) return true;

            for (int i = 0; i < activeSpawners.Count; i++)
                if (activeSpawners[i] != null && activeSpawners[i].ContainsPoint(pos)) return true;

            return false;
        }

        private void EnterRoom(RoomLockdown rl, EnemySpawner sp)
        {
            ResetRoomOnly();
            showingExitArrow = false;
            activeLockdown = rl;

            if (rl != null && rl.spawners != null)
            {
                for (int i = 0; i < rl.spawners.Count; i++)
                {
                    var s = rl.spawners[i];
                    if (s != null && spawnerSet.Add(s))
                        activeSpawners.Add(s);
                }
            }
            else if (sp != null && spawnerSet.Add(sp))
            {
                activeSpawners.Add(sp);
            }
        }

        private void GetCounts(out int remaining, out int total)
        {
            remaining = 0;
            total = 0;
            for (int i = 0; i < activeSpawners.Count; i++)
            {
                var s = activeSpawners[i];
                if (s == null) continue;
                remaining += s.RemainingCount;
                total += s.TotalCount;
            }
        }

        private void ResetRoomOnly()
        {
            activeLockdown = null;
            activeSpawners.Clear();
            spawnerSet.Clear();
        }

        private void ResetAll()
        {
            ResetRoomOnly();
            showingExitArrow = false;
            exitArrowTimer = 0f;
        }

        private void HideAll()
        {
            targetAlpha = 0f;
            if (panelGroup != null) panelGroup.alpha = 0f;
            if (floatingArrowGo != null) floatingArrowGo.SetActive(false);
        }

        private void UpdateAlpha()
        {
            if (panelGroup == null) return;
            panelGroup.alpha = Mathf.MoveTowards(panelGroup.alpha, targetAlpha, fadeSpeed * Time.deltaTime);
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

            // 3. Portal level berikutnya (jika semua ruangan sudah bersih) atau pintu keluar
            if (!HasAnyUnclearedSpawner())
            {
                if (LevelTransition.All.Count > 0 && LevelTransition.All[0] != null)
                    return LevelTransition.All[0].transform;

                if (RoomDoor.All.Count > 0 && RoomDoor.All[0] != null)
                    return RoomDoor.All[0].transform;
            }

            // 4. Ruangan berikutnya yang masih ada musuhnya
            Transform nearestSpawner = null;
            float bestDist = float.MaxValue;
            Vector2 pPos = player.position;
            for (int i = 0; i < EnemySpawner.All.Count; i++)
            {
                var s = EnemySpawner.All[i];
                if (s == null || s.IsCleared) continue;
                float d = ((Vector2)s.transform.position - pPos).sqrMagnitude;
                if (d < bestDist)
                {
                    bestDist = d;
                    nearestSpawner = s.transform;
                }
            }
            if (nearestSpawner != null) return nearestSpawner;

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

        private static bool HasAnyUnclearedSpawner()
        {
            for (int i = 0; i < EnemySpawner.All.Count; i++)
                if (EnemySpawner.All[i] != null && !EnemySpawner.All[i].IsCleared) return true;
            return false;
        }

        // ---------- UI Sederhana di Pojok Kanan Atas ----------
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

            var panelGo = new GameObject("RoomObjectivePanel");
            panelGo.transform.SetParent(uiParent, false);
            var panelRect = panelGo.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(1f, 1f);
            panelRect.anchorMax = new Vector2(1f, 1f);
            panelRect.pivot = new Vector2(1f, 1f);
            panelRect.anchoredPosition = panelOffset;
            panelRect.sizeDelta = panelSize;

            var bg = panelGo.AddComponent<Image>();
            bg.color = panelBgColor;
            bg.raycastTarget = false;

            panelGroup = panelGo.AddComponent<CanvasGroup>();
            panelGroup.alpha = 0f;
            panelGroup.blocksRaycasts = false;
            panelGroup.interactable = false;

            var textGo = new GameObject("CounterText");
            textGo.transform.SetParent(panelRect, false);
            counterText = textGo.AddComponent<TextMeshProUGUI>();
            counterText.fontSize = 22f;
            counterText.fontStyle = FontStyles.Bold;
            counterText.color = Color.white;
            counterText.alignment = TextAlignmentOptions.Center;
            counterText.enableWordWrapping = false;
            counterText.raycastTarget = false;

            var tr = counterText.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(10f, 4f);
            tr.offsetMax = new Vector2(-10f, -4f);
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
