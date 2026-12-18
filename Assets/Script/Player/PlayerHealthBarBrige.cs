using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Cainos.PixelArtTopDown_Basic
{
    public class PlayerHealthBarBridge : MonoBehaviour
    {
        [Header("Referensi")]
        public PlayerDeath playerDeath;
        public Slider healthSlider;      // Opsional (kalau pakai UI Slider)
        public Image fillImage;          // Bar utama yang berkurang saat kena hit
        public Image trailImage;         // Opsional: efek sisa bar yang nyusul pelan
        public TMP_Text hpText;          // Opsional: misal "3 / 3"

        [Header("Animasi")]
        public float fillSpeed = 14f;
        public float trailSpeed = 2.5f;
        public bool useDynamicColor = false; // Matikan biar warna pixel art asli tetap terjaga
        public Color fullColor = new Color(0.92f, 0.24f, 0.45f, 1f);
        public Color midColor = new Color(0.98f, 0.76f, 0.22f, 1f);
        public Color lowColor = new Color(0.92f, 0.24f, 0.28f, 1f);

        private float targetRatio = 1f;
        private float currentRatio = 1f;
        private float trailRatio = 1f;

        private void Awake()
        {
            if (playerDeath == null)
                playerDeath = FindObjectOfType<PlayerDeath>();
        }

        private void OnEnable()
        {
            if (playerDeath == null) return;
            playerDeath.OnHealthChanged += OnHealthChanged;
            SyncImmediate(playerDeath.CurrentHp, playerDeath.MaxHp);
        }

        private void OnDisable()
        {
            if (playerDeath == null) return;
            playerDeath.OnHealthChanged -= OnHealthChanged;
        }

        private void OnHealthChanged(int currentHp, int maxHp)
        {
            float safeMax = Mathf.Max(1, maxHp);
            targetRatio = Mathf.Clamp01(currentHp / safeMax);

            if (healthSlider != null)
            {
                healthSlider.minValue = 0f;
                healthSlider.maxValue = safeMax;
                healthSlider.value = currentHp;
            }

            if (hpText != null)
                hpText.text = $"{currentHp} / {maxHp}";
        }

        private void SyncImmediate(int currentHp, int maxHp)
        {
            OnHealthChanged(currentHp, maxHp);
            currentRatio = targetRatio;
            trailRatio = targetRatio;
            ApplyVisuals();
        }

        private void Update()
        {
            if (playerDeath == null) return;

            gameObject.SetActive(playerDeath.useHealthSystem);

            currentRatio = Mathf.MoveTowards(currentRatio, targetRatio, fillSpeed * Time.unscaledDeltaTime);

            if (trailRatio > currentRatio)
                trailRatio = Mathf.MoveTowards(trailRatio, currentRatio, trailSpeed * Time.unscaledDeltaTime);
            else
                trailRatio = currentRatio;

            ApplyVisuals();
        }

        private void ApplyVisuals()
        {
            if (fillImage != null)
            {
                fillImage.fillAmount = currentRatio;

                if (useDynamicColor)
                {
                    fillImage.color = currentRatio > 0.5f
                        ? Color.Lerp(midColor, fullColor, (currentRatio - 0.5f) * 2f)
                        : Color.Lerp(lowColor, midColor, currentRatio * 2f);
                }
            }

            if (trailImage != null)
                trailImage.fillAmount = trailRatio;
        }
    }
}