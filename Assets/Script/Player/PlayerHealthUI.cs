using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class PlayerHealthUI : MonoBehaviour
{
    [Header("Health Settings")]
    public float maxHealth = 100f;
    public float currentHealth;

    [Header("UI References")]
    public Slider healthSlider;
    public Image fillImage; // Image di dalam Slider -> Fill Area -> Fill
    public TextMeshProUGUI healthText; // Opsional, untuk menampilkan angka "100 / 100"

    [Header("Colors")]
    public Gradient healthGradient; // Atur di Inspector: Merah (0%), Kuning (50%), Hijau (100%)

    private void Start()
    {
        currentHealth = maxHealth;
        if (healthSlider != null)
        {
            healthSlider.maxValue = maxHealth;
            healthSlider.value = currentHealth;
        }
        UpdateUI();
    }

    public void TakeDamage(float damage)
    {
        currentHealth = Mathf.Clamp(currentHealth - damage, 0f, maxHealth);
        UpdateUI();

        if (currentHealth <= 0f)
        {
            Debug.Log("Player Mati!");
            // Tambahkan logika Game Over di sini
        }
    }

    public void Heal(float amount)
    {
        currentHealth = Mathf.Clamp(currentHealth + amount, 0f, maxHealth);
        UpdateUI();
    }

    private void UpdateUI()
    {
        if (healthSlider != null)
        {
            healthSlider.value = currentHealth;
        }

        if (fillImage != null)
        {
            fillImage.color = healthGradient.Evaluate(healthSlider.normalizedValue);
        }

        if (healthText != null)
        {
            healthText.text = $"{Mathf.CeilToInt(currentHealth)} / {Mathf.CeilToInt(maxHealth)}";
        }
    }
}