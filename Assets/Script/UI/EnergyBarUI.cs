using UnityEngine;
using UnityEngine.UI;

namespace Cainos.PixelArtTopDown_Basic
{
    // Pasang di Slider (UI). Isi referensi PlayerEnergy.
    [RequireComponent(typeof(Slider))]
    public class EnergyBarUI : MonoBehaviour
    {
        public PlayerEnergy energy;
        private Slider slider;

        private void Awake()
        {
            slider = GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
        }

        private void OnEnable()
        {
            BindEnergy();
        }

        private void Start()
        {
            BindEnergy();
        }

        private void OnDisable()
        {
            if (energy != null) energy.OnEnergyChanged -= Refresh;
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