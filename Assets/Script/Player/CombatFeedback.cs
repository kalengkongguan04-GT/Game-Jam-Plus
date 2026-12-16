using System.Collections;
using UnityEngine;

namespace Cainos.PixelArtTopDown_Basic
{
    // Helper ringan untuk efek game feel (camera shake, spark burst, dan afterimage dash)
    // tanpa membutuhkan prefab atau setup tambahan di Inspector.
    public static class CombatFeedback
    {
        private static Sprite cachedDotSprite;

        public static void ShakeCamera(float intensity, float duration)
        {
            if (intensity <= 0f || duration <= 0f) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            var runner = cam.GetComponent<CameraShakeRunner>();
            if (runner == null) runner = cam.gameObject.AddComponent<CameraShakeRunner>();
            runner.Trigger(intensity, duration);
        }

        public static void SpawnBurst(
            Vector2 position,
            Color color,
            int sortingLayerId,
            int sortingOrder,
            int count = 8,
            float speed = 4.5f,
            float lifetime = 0.25f,
            float size = 0.14f)
        {
            if (count <= 0 || lifetime <= 0f) return;

            var go = new GameObject("FX_SparkBurst");
            go.transform.position = position;
            var burst = go.AddComponent<SparkBurstRunner>();
            burst.Init(GetDotSprite(), color, sortingLayerId, sortingOrder, count, speed, lifetime, size);
        }

        public static void SpawnAfterimage(SpriteRenderer source, Color tint, float duration = 0.18f)
        {
            if (source == null || source.sprite == null || duration <= 0f) return;

            var go = new GameObject("FX_Afterimage");
            go.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            go.transform.localScale = source.transform.lossyScale;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = source.sprite;
            sr.drawMode = source.drawMode;
            if (source.drawMode != SpriteDrawMode.Simple)
            {
                sr.size = source.size;
                sr.adaptiveModeThreshold = source.adaptiveModeThreshold;
                sr.tileMode = source.tileMode;
            }
            sr.flipX = source.flipX;
            sr.flipY = source.flipY;
            sr.sortingLayerID = source.sortingLayerID;
            sr.sortingOrder = source.sortingOrder - 1;
            sr.color = tint;

            var fade = go.AddComponent<SpriteFadeRunner>();
            fade.Init(sr, duration);
        }

        private static Sprite GetDotSprite()
        {
            if (cachedDotSprite != null) return cachedDotSprite;

            const int size = 16;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(1f - dist);
                    alpha *= alpha;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();

            cachedDotSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            cachedDotSprite.hideFlags = HideFlags.HideAndDontSave;
            return cachedDotSprite;
        }

        private sealed class CameraShakeRunner : MonoBehaviour
        {
            private float intensity;
            private float duration;
            private float remaining;
            private Vector3 lastOffset;

            public void Trigger(float newIntensity, float newDuration)
            {
                if (remaining <= 0f || newIntensity >= intensity)
                {
                    intensity = newIntensity;
                    duration = newDuration;
                    remaining = newDuration;
                }
                else
                {
                    remaining = Mathf.Max(remaining, newDuration * 0.5f);
                }
            }

            private void LateUpdate()
            {
                if (lastOffset != Vector3.zero)
                {
                    transform.localPosition -= lastOffset;
                    lastOffset = Vector3.zero;
                }

                if (remaining <= 0f) return;
                if (PauseManager.IsPaused) return;

                remaining -= Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(remaining / Mathf.Max(0.0001f, duration));
                Vector2 offset2D = Random.insideUnitCircle * (intensity * k);
                lastOffset = new Vector3(offset2D.x, offset2D.y, 0f);
                transform.localPosition += lastOffset;
            }

            private void OnDisable()
            {
                if (lastOffset != Vector3.zero)
                {
                    transform.localPosition -= lastOffset;
                    lastOffset = Vector3.zero;
                }
                remaining = 0f;
            }
        }

        private sealed class SparkBurstRunner : MonoBehaviour
        {
            private SpriteRenderer[] renderers;
            private Vector2[] velocities;
            private Color baseColor;
            private float baseSize;
            private float duration;
            private float elapsed;

            public void Init(
                Sprite dot,
                Color color,
                int sortingLayerId,
                int sortingOrder,
                int count,
                float speed,
                float lifetime,
                float size)
            {
                baseColor = color;
                baseSize = size;
                duration = lifetime;
                renderers = new SpriteRenderer[count];
                velocities = new Vector2[count];

                float baseAngle = Random.Range(0f, Mathf.PI * 2f);
                for (int i = 0; i < count; i++)
                {
                    var child = new GameObject("Spark");
                    child.transform.SetParent(transform, false);
                    child.transform.localScale = Vector3.one * size;

                    var sr = child.AddComponent<SpriteRenderer>();
                    sr.sprite = dot;
                    sr.color = color;
                    sr.sortingLayerID = sortingLayerId;
                    sr.sortingOrder = sortingOrder;

                    float angle = baseAngle + (Mathf.PI * 2f * i / count) + Random.Range(-0.25f, 0.25f);
                    float spd = speed * Random.Range(0.6f, 1.25f);
                    velocities[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * spd;
                    renderers[i] = sr;
                }
            }

            private void Update()
            {
                if (PauseManager.IsPaused) return;

                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / duration);
                float damping = 1f - k;
                Color c = baseColor;
                c.a = baseColor.a * (1f - k * k);

                for (int i = 0; i < renderers.Length; i++)
                {
                    var sr = renderers[i];
                    if (sr == null) continue;
                    sr.transform.localPosition += (Vector3)(velocities[i] * (damping * Time.deltaTime));
                    sr.transform.localScale = Vector3.one * (baseSize * Mathf.Lerp(1f, 0.2f, k));
                    sr.color = c;
                }

                if (elapsed >= duration) Destroy(gameObject);
            }
        }

        private sealed class SpriteFadeRunner : MonoBehaviour
        {
            private SpriteRenderer sr;
            private Color startColor;
            private float duration;
            private float elapsed;

            public void Init(SpriteRenderer target, float fadeDuration)
            {
                sr = target;
                startColor = target.color;
                duration = fadeDuration;
            }

            private void Update()
            {
                if (PauseManager.IsPaused) return;

                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / duration);
                if (sr != null)
                {
                    Color c = startColor;
                    c.a = startColor.a * (1f - k);
                    sr.color = c;
                }
                if (elapsed >= duration) Destroy(gameObject);
            }
        }
    }
}
