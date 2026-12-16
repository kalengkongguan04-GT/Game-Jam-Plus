using System.Collections.Generic;
using UnityEngine;

namespace Cainos.PixelArtTopDown_Basic
{
    // Gelombang serangan Boss: cincin melingkar (BossShockwaveRing) & proyektil gelombang (BossShockwaveProjectile).
    public static class BossShockwave
    {
        private static readonly List<GameObject> ActiveWaves = new List<GameObject>();
        private static Sprite cachedCrescentSprite;
        private static Material cachedLineMaterial;

        public static void Register(GameObject go)
        {
            if (go != null) ActiveWaves.Add(go);
        }

        public static void Unregister(GameObject go)
        {
            ActiveWaves.Remove(go);
        }

        public static void CleanupAll()
        {
            for (int i = ActiveWaves.Count - 1; i >= 0; i--)
            {
                if (ActiveWaves[i] != null) Object.Destroy(ActiveWaves[i]);
            }
            ActiveWaves.Clear();
        }

        public static void SpawnRing(
            Vector2 center,
            float startRadius,
            float maxRadius,
            float expandSpeed,
            Color color,
            int sortingLayerId,
            int sortingOrder,
            bool dashCanDodge = true,
            bool shieldCanBlock = false)
        {
            var go = new GameObject("FX_BossShockwaveRing");
            go.transform.position = center;
            var ring = go.AddComponent<BossShockwaveRing>();
            ring.Init(center, startRadius, maxRadius, expandSpeed, color, sortingLayerId, sortingOrder, dashCanDodge, shieldCanBlock);
        }

        public static void SpawnProjectile(
            Vector2 origin,
            Vector2 dir,
            float speed,
            float lifetime,
            Color color,
            LayerMask obstacleMask,
            int sortingLayerId,
            int sortingOrder,
            bool dashCanDodge = true,
            bool shieldCanBlock = true)
        {
            var go = new GameObject("BossShockwaveWave");
            go.transform.position = origin;
            var proj = go.AddComponent<BossShockwaveProjectile>();
            proj.Init(dir.normalized, speed, lifetime, color, obstacleMask, sortingLayerId, sortingOrder, dashCanDodge, shieldCanBlock);
        }

        internal static Material GetLineMaterial()
        {
            if (cachedLineMaterial != null) return cachedLineMaterial;
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                cachedLineMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            return cachedLineMaterial;
        }

        internal static Sprite GetCrescentSprite()
        {
            if (cachedCrescentSprite != null) return cachedCrescentSprite;

            const int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            // Bentuk bulan sabit menghadap ke kanan (+X)
            for (int y = 0; y < size; y++)
            {
                float ny = (y / (float)(size - 1)) * 2f - 1f; // -1..1
                for (int x = 0; x < size; x++)
                {
                    float nx = (x / (float)(size - 1)) * 2f - 1f; // -1..1
                    float rOuter = Mathf.Sqrt((nx + 0.15f) * (nx + 0.15f) + ny * ny);
                    float rInner = Mathf.Sqrt((nx + 0.55f) * (nx + 0.55f) + ny * ny);
                    bool inside = nx > -0.25f && rOuter <= 0.92f && rInner >= 0.65f;
                    float edge = inside ? Mathf.Clamp01(1f - Mathf.Abs(rOuter - 0.8f) * 3f) : 0f;
                    tex.SetPixel(x, y, inside ? new Color(1f, 1f, 1f, Mathf.Max(0.35f, edge)) : Color.clear);
                }
            }
            tex.Apply();

            cachedCrescentSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            cachedCrescentSprite.hideFlags = HideFlags.HideAndDontSave;
            return cachedCrescentSprite;
        }
    }

    public sealed class BossShockwaveRing : MonoBehaviour
    {
        private const int Segments = 40;
        private const float HitBand = 0.38f;

        private LineRenderer lr;
        private Vector2 center;
        private float radius;
        private float maxRadius;
        private float expandSpeed;
        private Color baseColor;
        private bool dashCanDodge;
        private bool shieldCanBlock;
        private bool hasHitPlayer;
        private Transform player;
        private PlayerDeath playerDeath;

        public void Init(
            Vector2 centerPos,
            float startRadius,
            float maxRad,
            float speed,
            Color color,
            int sortingLayerId,
            int sortingOrder,
            bool canDashDodge,
            bool canShieldBlock)
        {
            center = centerPos;
            radius = startRadius;
            maxRadius = Mathf.Max(startRadius + 0.5f, maxRad);
            expandSpeed = Mathf.Max(0.5f, speed);
            baseColor = color;
            dashCanDodge = canDashDodge;
            shieldCanBlock = canShieldBlock;

            lr = gameObject.AddComponent<LineRenderer>();
            lr.loop = true;
            lr.useWorldSpace = true;
            lr.positionCount = Segments;
            lr.sharedMaterial = BossShockwave.GetLineMaterial();
            lr.sortingLayerID = sortingLayerId;
            lr.sortingOrder = sortingOrder;
            lr.startWidth = lr.endWidth = 0.24f;
            lr.startColor = lr.endColor = color;

            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null)
            {
                player = p.transform;
                playerDeath = p.GetComponentInParent<PlayerDeath>();
            }

            BossShockwave.Register(gameObject);
            UpdateRingVisual();
        }

        private void OnDestroy()
        {
            BossShockwave.Unregister(gameObject);
        }

        private void Update()
        {
            if (PauseManager.IsPaused) return;

            radius += expandSpeed * Time.deltaTime;
            if (radius >= maxRadius)
            {
                Destroy(gameObject);
                return;
            }

            UpdateRingVisual();
            CheckPlayerHit();
        }

        private void UpdateRingVisual()
        {
            float progress = Mathf.Clamp01(radius / maxRadius);
            float width = Mathf.Lerp(0.28f, 0.08f, progress);
            Color c = baseColor;
            c.a = baseColor.a * (1f - progress * 0.85f);

            lr.startWidth = lr.endWidth = width;
            lr.startColor = lr.endColor = c;

            float step = (Mathf.PI * 2f) / Segments;
            for (int i = 0; i < Segments; i++)
            {
                float a = i * step;
                lr.SetPosition(i, new Vector3(center.x + Mathf.Cos(a) * radius, center.y + Mathf.Sin(a) * radius, 0f));
            }
        }

        private void CheckPlayerHit()
        {
            if (hasHitPlayer || player == null || playerDeath == null) return;

            float dist = Vector2.Distance(center, player.position);
            if (Mathf.Abs(dist - radius) <= HitBand)
            {
                hasHitPlayer = true;
                playerDeath.TryHit(center, dashCanDodge, shieldCanBlock, true, true);
            }
        }
    }

    public sealed class BossShockwaveProjectile : MonoBehaviour
    {
        private Rigidbody2D rb;
        private SpriteRenderer sr;
        private LayerMask obstacleMask;
        private Color impactColor;
        private bool dashCanDodge;
        private bool shieldCanBlock;
        private float lifeRemaining;

        public void Init(
            Vector2 dir,
            float speed,
            float lifetime,
            Color color,
            LayerMask wallMask,
            int sortingLayerId,
            int sortingOrder,
            bool canDashDodge,
            bool canShieldBlock)
        {
            obstacleMask = wallMask;
            impactColor = color;
            dashCanDodge = canDashDodge;
            shieldCanBlock = canShieldBlock;
            lifeRemaining = lifetime;

            sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = BossShockwave.GetCrescentSprite();
            sr.color = color;
            sr.sortingLayerID = sortingLayerId;
            sr.sortingOrder = sortingOrder;
            transform.localScale = new Vector3(1.1f, 1.35f, 1f);

            var col = gameObject.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.3f;

            rb = gameObject.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.velocity = dir * speed;

            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);

            BossShockwave.Register(gameObject);
        }

        private void OnDestroy()
        {
            BossShockwave.Unregister(gameObject);
        }

        private void Update()
        {
            if (PauseManager.IsPaused) return;
            lifeRemaining -= Time.deltaTime;
            if (lifeRemaining <= 0f) Destroy(gameObject);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            var shield = other.GetComponent<ShieldBlocker>();
            if (shield != null)
            {
                if (shieldCanBlock)
                {
                    var skills = other.GetComponentInParent<PlayerSkills>();
                    if (skills != null) skills.NotifyShieldBlocked(other.ClosestPoint(transform.position));
                    Destroy(gameObject);
                }
                return;
            }

            if (other.CompareTag("Player"))
            {
                var death = other.GetComponentInParent<PlayerDeath>();
                if (death != null && death.TryHit(transform.position, dashCanDodge, shieldCanBlock, false, true))
                    SpawnImpact(other.ClosestPoint(transform.position));
                Destroy(gameObject);
                return;
            }

            if (((1 << other.gameObject.layer) & obstacleMask.value) != 0)
            {
                SpawnImpact(other.ClosestPoint(transform.position));
                Destroy(gameObject);
            }
        }

        private void SpawnImpact(Vector2 pos)
        {
            int layerId = sr != null ? sr.sortingLayerID : 0;
            int order = sr != null ? sr.sortingOrder + 1 : 4;
            CombatFeedback.SpawnBurst(pos, impactColor, layerId, order, 6, 3.8f, 0.2f, 0.12f);
        }
    }
}
