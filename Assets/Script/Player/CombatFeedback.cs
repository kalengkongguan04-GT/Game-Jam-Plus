using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Cainos.PixelArtTopDown_Basic
{
    // Helper ringan untuk efek game feel (camera shake, spark burst, ring pulse,
    // afterimage dash, hit-stop, dan vignette layar) tanpa setup prefab di Inspector.
    public static class CombatFeedback
    {
        private static Sprite cachedDotSprite;
        private static Sprite cachedRingSprite;
        private static Sprite cachedVignetteSprite;
        private static FeedbackRuntime runtime;

        public static void TriggerHitStop(float duration, float timeScale = 0.06f)
        {
            if (duration <= 0f || PauseManager.IsPaused) return;
            EnsureRuntime().StartHitStop(duration, timeScale);
        }

        public static void FlashScreen(Color color, float duration = 0.32f, float maxAlpha = 0.35f)
        {
            if (duration <= 0f || maxAlpha <= 0f) return;
            EnsureRuntime().TriggerScreenFlash(color, duration, maxAlpha);
        }

        public static void SetPersistentVignette(float intensity, Color color)
        {
            EnsureRuntime().SetPersistentEdge(intensity, color);
        }

        public static void SpawnRingPulse(
            Vector2 position,
            Color color,
            float startRadius = 0.2f,
            float endRadius = 1.05f,
            float duration = 0.22f,
            int sortingLayerId = 0,
            int sortingOrder = 5)
        {
            if (duration <= 0f) return;
            var go = new GameObject("FX_RingPulse");
            go.transform.position = position;
            var ring = go.AddComponent<RingPulseRunner>();
            ring.Init(GetRingSprite(), color, startRadius, endRadius, duration, sortingLayerId, sortingOrder);
        }

        private static FeedbackRuntime EnsureRuntime()
        {
            if (runtime != null) return runtime;
            var go = new GameObject("CombatFeedback_Runtime");
            Object.DontDestroyOnLoad(go);
            runtime = go.AddComponent<FeedbackRuntime>();
            return runtime;
        }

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

        private static Sprite GetRingSprite()
        {
            if (cachedRingSprite != null) return cachedRingSprite;

            const int size = 64;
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
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(dist - 0.82f) / 0.16f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, ring * ring));
                }
            }
            tex.Apply();

            cachedRingSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            cachedRingSprite.hideFlags = HideFlags.HideAndDontSave;
            return cachedRingSprite;
        }

        private static Sprite GetVignetteSprite()
        {
            if (cachedVignetteSprite != null) return cachedVignetteSprite;

            const int size = 128;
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
                    float edge = Mathf.Clamp01((dist - 0.42f) / 0.65f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, edge * edge));
                }
            }
            tex.Apply();

            cachedVignetteSprite = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            cachedVignetteSprite.hideFlags = HideFlags.HideAndDontSave;
            return cachedVignetteSprite;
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

        private sealed class RingPulseRunner : MonoBehaviour
        {
            private SpriteRenderer sr;
            private Color baseColor;
            private float startScale;
            private float endScale;
            private float duration;
            private float elapsed;

            public void Init(
                Sprite ring,
                Color color,
                float startRadius,
                float endRadius,
                float life,
                int sortingLayerId,
                int sortingOrder)
            {
                sr = gameObject.AddComponent<SpriteRenderer>();
                sr.sprite = ring;
                sr.color = color;
                sr.sortingLayerID = sortingLayerId;
                sr.sortingOrder = sortingOrder;

                baseColor = color;
                startScale = Mathf.Max(0.05f, startRadius * 2f);
                endScale = Mathf.Max(startScale, endRadius * 2f);
                duration = life;
                transform.localScale = Vector3.one * startScale;
            }

            private void Update()
            {
                if (PauseManager.IsPaused) return;
                elapsed += Time.deltaTime;
                float k = Mathf.Clamp01(elapsed / Mathf.Max(0.001f, duration));
                float eased = 1f - (1f - k) * (1f - k);
                transform.localScale = Vector3.one * Mathf.Lerp(startScale, endScale, eased);
                if (sr != null)
                {
                    Color c = baseColor;
                    c.a = baseColor.a * (1f - k);
                    sr.color = c;
                }
                if (elapsed >= duration) Destroy(gameObject);
            }
        }

        private sealed class FeedbackRuntime : MonoBehaviour
        {
            private bool hitStopActive;
            private float hitStopUntil;
            private float hitStopScale = 1f;

            private Image flashOverlay;
            private Image persistentOverlay;
            private Color flashColor;
            private float flashMaxAlpha;
            private float flashDuration;
            private float flashRemaining;

            private Color persistentColor;
            private float persistentIntensity;

            private void Awake()
            {
                BuildVignetteUI();
                SceneManager.sceneLoaded += OnSceneLoaded;
            }

            private void OnDestroy()
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
                if (hitStopActive && !PauseManager.IsPaused)
                    Time.timeScale = 1f;
                if (runtime == this) runtime = null;
            }

            private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
            {
                hitStopActive = false;
                flashRemaining = 0f;
                persistentIntensity = 0f;
                if (!PauseManager.IsPaused) Time.timeScale = 1f;
                if (flashOverlay != null) flashOverlay.color = Color.clear;
                if (persistentOverlay != null) persistentOverlay.color = Color.clear;
            }

            public void StartHitStop(float duration, float timeScale)
            {
                if (PauseManager.IsPaused) return;
                hitStopActive = true;
                hitStopScale = Mathf.Clamp(timeScale, 0.01f, 1f);
                hitStopUntil = Mathf.Max(hitStopUntil, Time.unscaledTime + duration);
                Time.timeScale = hitStopScale;
            }

            public void TriggerScreenFlash(Color color, float duration, float maxAlpha)
            {
                flashColor = color;
                flashDuration = duration;
                flashRemaining = duration;
                flashMaxAlpha = maxAlpha;
            }

            public void SetPersistentEdge(float intensity, Color color)
            {
                persistentIntensity = Mathf.Clamp01(intensity);
                persistentColor = color;
            }

            private void Update()
            {
                if (PauseManager.IsPaused)
                {
                    if (hitStopActive)
                    {
                        hitStopActive = false;
                        hitStopUntil = 0f;
                    }
                    if (flashOverlay != null) flashOverlay.color = Color.clear;
                    if (persistentOverlay != null) persistentOverlay.color = Color.clear;
                    return;
                }

                if (hitStopActive)
                {
                    if (Time.unscaledTime >= hitStopUntil)
                    {
                        hitStopActive = false;
                        Time.timeScale = 1f;
                    }
                    else
                    {
                        Time.timeScale = hitStopScale;
                    }
                }

                if (flashOverlay != null)
                {
                    if (flashRemaining > 0f)
                    {
                        flashRemaining = Mathf.Max(0f, flashRemaining - Time.unscaledDeltaTime);
                        float k = Mathf.Clamp01(flashRemaining / Mathf.Max(0.001f, flashDuration));
                        Color c = flashColor;
                        c.a = flashMaxAlpha * k * k;
                        flashOverlay.color = c;
                    }
                    else
                    {
                        flashOverlay.color = Color.clear;
                    }
                }

                if (persistentOverlay != null)
                {
                    if (persistentIntensity > 0.001f)
                    {
                        Color c = persistentColor;
                        c.a = persistentIntensity;
                        persistentOverlay.color = c;
                    }
                    else
                    {
                        persistentOverlay.color = Color.clear;
                    }
                }
            }

            private void BuildVignetteUI()
            {
                var canvasGo = new GameObject("VignetteCanvas");
                canvasGo.transform.SetParent(transform, false);
                var c = canvasGo.AddComponent<Canvas>();
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.sortingOrder = 45;

                persistentOverlay = CreateFullImage("PersistentVignette", canvasGo.transform);
                flashOverlay = CreateFullImage("FlashVignette", canvasGo.transform);
            }

            private static Image CreateFullImage(string name, Transform parent)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                var rt = go.AddComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                var img = go.AddComponent<Image>();
                img.sprite = GetVignetteSprite();
                img.color = Color.clear;
                img.raycastTarget = false;
                return img;
            }
        }
    }
}
