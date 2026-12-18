using UnityEngine;
using UnityEngine.UI;

namespace Cainos.PixelArtTopDown_Basic
{
    // Pasang di Slider (UI). Isi referensi PlayerEnergy.
    [RequireComponent(typeof(Slider))]
    public class EnergyBarUI : MonoBehaviour
    {
        public PlayerEnergy energy;
        [Header("Feedback Energi Kurang")]
        public Color lowEnergyFlashColor = new Color(1f, 0.25f, 0.25f, 1f);
        public float shakeMagnitude = 6f;
        public float shakeDuration = 0.24f;

        private Slider slider;
        private RectTransform rectTransform;
        private Image fillImage;
        private Color baseFillColor = Color.white;
        private Vector2 baseAnchoredPos;
        private bool hasBasePos;
        private float feedbackRemaining;

        private void Awake()
        {
            slider = GetComponent<Slider>();
            rectTransform = GetComponent<RectTransform>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            CacheFillImage();
            if (rectTransform != null)
            {
                baseAnchoredPos = rectTransform.anchoredPosition;
                hasBasePos = true;
            }
        }

        private void CacheFillImage()
        {
            if (slider != null && slider.fillRect != null)
            {
                fillImage = slider.fillRect.GetComponent<Image>();
                if (fillImage != null) baseFillColor = fillImage.color;
            }
        }

        private void OnEnable()
        {
            BindEnergy();
            SkillSounds.OnLowEnergyPlayed += HandleLowEnergyFeedback;
        }

        private void Start()
        {
            BindEnergy();
        }

        private void OnDisable()
        {
            SkillSounds.OnLowEnergyPlayed -= HandleLowEnergyFeedback;
            if (energy != null) energy.OnEnergyChanged -= Refresh;
            feedbackRemaining = 0f;
            if (rectTransform != null && hasBasePos) rectTransform.anchoredPosition = baseAnchoredPos;
            if (fillImage != null) fillImage.color = baseFillColor;
        }

        private void HandleLowEnergyFeedback()
        {
            if (!gameObject.activeInHierarchy || shakeDuration <= 0f) return;
            if (fillImage == null) CacheFillImage();
            if (rectTransform != null && !hasBasePos)
            {
                baseAnchoredPos = rectTransform.anchoredPosition;
                hasBasePos = true;
            }
            feedbackRemaining = shakeDuration;
        }

        private void Update()
        {
            if (feedbackRemaining <= 0f) return;

            feedbackRemaining = Mathf.Max(0f, feedbackRemaining - Time.unscaledDeltaTime);
            float k = shakeDuration > 0f ? Mathf.Clamp01(feedbackRemaining / shakeDuration) : 0f;

            if (rectTransform != null && hasBasePos)
            {
                float x = Mathf.Sin(Time.unscaledTime * 55f) * shakeMagnitude * k;
                float y = Mathf.Cos(Time.unscaledTime * 42f) * (shakeMagnitude * 0.35f) * k;
                rectTransform.anchoredPosition = baseAnchoredPos + new Vector2(x, y);
            }

            if (fillImage != null)
            {
                fillImage.color = Color.Lerp(baseFillColor, lowEnergyFlashColor, k);
            }

            if (feedbackRemaining <= 0f)
            {
                if (rectTransform != null && hasBasePos) rectTransform.anchoredPosition = baseAnchoredPos;
                if (fillImage != null) fillImage.color = baseFillColor;
            }
        }

        private void BindEnergy()
        {
            if (energy == null)
            {
                var p = GameObject.FindGameObjectWithTag("Player");
                if (p != null) energy = p.GetComponent<PlayerEnergy>();
                if (energy == null) energy = FindObjectOfType<PlayerEnergy>();
            }

            if (energy == null || slider == null) return;

            energy.OnEnergyChanged -= Refresh;
            energy.OnEnergyChanged += Refresh;
            Refresh(energy.Current, energy.maxEnergy);
        }

        private void Refresh(float current, float max)
        {
            if (slider == null) return;
            slider.value = max > 0f ? current / max : 0f;
        }
    }
}