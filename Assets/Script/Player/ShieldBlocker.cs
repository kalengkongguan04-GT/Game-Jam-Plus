using UnityEngine;
using UnityEngine.Events;

namespace Cainos.PixelArtTopDown_Basic
{
    // Pasang di child "Shield" (Collider2D dengan Is Trigger dicentang).
    // Peluru musuh harus ber-tag sesuai projectileTag dan punya Rigidbody2D.
    public class ShieldBlocker : MonoBehaviour
    {
        public string projectileTag = "EnemyProjectile";
        public UnityEvent onProjectileBlocked;

        private PlayerSkills skills;

        private void Awake()
        {
            skills = GetComponentInParent<PlayerSkills>();
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!other.CompareTag(projectileTag)) return;

            if (skills != null)
            {
                Vector2 hitPos = other.ClosestPoint(transform.position);
                skills.NotifyShieldBlocked(hitPos);
            }
            onProjectileBlocked?.Invoke();
            Destroy(other.gameObject);
        }
    }
}