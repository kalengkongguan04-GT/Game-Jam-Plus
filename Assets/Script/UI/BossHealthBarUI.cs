using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Cainos.PixelArtTopDown_Basic
{
    // Bar HP Boss sederhana di bagian bawah layar, otomatis muncul saat Boss aktif.
    public class BossHealthBarUI : MonoBehaviour
    {
        [SerializeField] private string bossTitle = "BOSS";
        [SerializeField] private Vector2 panelOffset = new Vector2(0f, 32f);
        [SerializeField] private Vector2 panelSize = new Vector2(460f, 28f);
        [SerializeField] private Color fillColor = new Color(0.92f, 0.22f, 0.25f, 1f);
        [SerializeField] private Color trailColor = new Color(1f, 0.72f, 0.4f, 0.9f);
        [SerializeField] private float fadeSpeed = 8f;

        private CanvasGroup group;
        private RectTransform barRect;
        private Image fillImage;
        private Image trailImage;
        private TMP_Text labelText;
        private float targetFill = 1f;
        private float targetAlpha;
        private bool wasEngaged;
        private int lastCurHp = -1;
        private float popScale = 1f;
        private float hitFlashRemaining;

        private static Sprite cachedSolidSprite;

        private void Awake()
        {
            BuildUI();
        }

        private void Update()
        {
            if (PauseManager.IsPaused)
            {
                targetAlpha = 0f;
                UpdateVisuals();
                return;
            }

            int activeCount = 0;
            int totalCur = 0;
            int totalMax = 0;
            bool anyEngaged = false;

            for (int i = 0; i < BossAI.All.Count; i++)
            {
                var b = BossAI.All[i];
                if (b == null || b.IsDead) continue;

                activeCount++;
                totalCur += b.CurrentHp;
                totalMax += Mathf.Max(1, b.MaxHp);
                if (b.IsChasing || b.CurrentHp < b.MaxHp) anyEngaged = true;
            }

            if (activeCount > 0 && anyEngaged)
            {
                if (!wasEngaged)
                {
                    wasEngaged = true;
                    popScale = 1.12f;
                    CombatFeedback.ShakeCamera(0.14f, 0.22f);
                }
                if (lastCurHp >= 0 && totalCur < lastCurHp)
                {
                    popScale = Mathf.Max(popScale, 1.07f);
                    hitFlashRemaining = 0.14f;
                }
                lastCurHp = totalCur;

                targetAlpha = 1f;
                int max = Mathf.Max(1, totalMax);
                targetFill = Mathf.Clamp01((float)totalCur / max);
                string title = activeCount > 1 ? $"{bossTitle} x{activeCount}" : bossTitle;
                labelText.text = $"{title}  {totalCur} / {max}";
            }
            else
            {
                wasEngaged = false;
                lastCurHp = -1;
                targetAlpha = 0f;
            }

            UpdateVisuals();
        }

        private void UpdateVisuals()
        {
            if (group != null)
                group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, fadeSpeed * Time.deltaTime);

            if (barRect != null)
            {
                popScale = Mathf.MoveTowards(popScale, 1f, 1.2f * Time.deltaTime);
                barRect.localScale = Vector3.one * popScale;
            }

            if (fillImage != null)
            {
                fillImage.fillAmount = Mathf.Lerp(fillImage.fillAmount, targetFill, 14f * Time.deltaTime);
                if (hitFlashRemaining > 0f)
                {
                    hitFlashRemaining = Mathf.Max(0f, hitFlashRemaining - Time.deltaTime);
                    fillImage.color = Color.Lerp(fillColor, Color.white, hitFlashRemaining / 0.14f);
                }
                else
                {
                    fillImage.color = fillColor;
                }
            }

            if (trailImage != null)
                trailImage.fillAmount = Mathf.MoveTowards(trailImage.fillAmount, targetFill, 0.45f * Time.deltaTime);
        }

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
                var canvasGo = new GameObject("BossHealthCanvas");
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

            var root = new GameObject("BossHealthBar");
            root.transform.SetParent(uiParent, false);
            var rect = root.AddComponent<RectTransform>();
            barRect = rect;
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = panelOffset;
            rect.sizeDelta = panelSize;

            var bg = root.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.08f, 0.11f, 0.85f);
            bg.raycastTarget = false;

            group = root.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = false;
            group.interactable = false;

            trailImage = CreateBarImage("Trail", rect, trailColor);
            fillImage = CreateBarImage("Fill", rect, fillColor);

            var txtGo = new GameObject("Label");
            txtGo.transform.SetParent(rect, false);
            labelText = txtGo.AddComponent<TextMeshProUGUI>();
            labelText.fontSize = 18f;
            labelText.fontStyle = FontStyles.Bold;
            labelText.color = Color.white;
            labelText.alignment = TextAlignmentOptions.Center;
            labelText.raycastTarget = false;

            var tr = labelText.rectTransform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = Vector2.zero;
            tr.offsetMax = Vector2.zero;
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
