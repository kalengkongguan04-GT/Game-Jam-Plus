using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;

namespace Cainos.PixelArtTopDown_Basic
{
    public static class PostProcessingSetup
    {
        private const string ProfileDir = "Assets/Materials/PostProcessing";
        private const string ProfilePath = "Assets/Materials/PostProcessing/DungeonPostProfile.asset";
        private const string PlayerPrefabPath = "Assets/Prefab/Player/===Player Component===.prefab";
        private const string ResourcesPath = "Packages/com.unity.postprocessing/PostProcessing/PostProcessResources.asset";

        [MenuItem("Tools/Setup Post Processing (Global)")]
        public static void Setup()
        {
            if (!Directory.Exists(ProfileDir))
            {
                Directory.CreateDirectory(ProfileDir);
                AssetDatabase.Refresh();
            }

            PostProcessProfile profile = AssetDatabase.LoadAssetAtPath<PostProcessProfile>(ProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<PostProcessProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }

            // 1. Bloom: bikin laser, percikan spark, peluru, dan gelombang Boss bersinar
            var bloom = GetOrAddEffect<Bloom>(profile);
            bloom.enabled.Override(true);
            bloom.intensity.Override(0.65f);
            bloom.threshold.Override(0.95f);
            bloom.softKnee.Override(0.55f);
            bloom.diffusion.Override(6.5f);
            bloom.fastMode.Override(false);

            // 2. Vignette: gelapkan tipis sudut layar agar fokus ke tengah arena
            var vignette = GetOrAddEffect<Vignette>(profile);
            vignette.enabled.Override(true);
            vignette.mode.Override(VignetteMode.Classic);
            vignette.color.Override(new Color(0.03f, 0.05f, 0.1f, 1f));
            vignette.intensity.Override(0.26f);
            vignette.smoothness.Override(0.45f);
            vignette.roundness.Override(1f);

            // 3. Color Grading: kontras & saturasi tipis supaya warna karakter dan efek menonjol
            var color = GetOrAddEffect<ColorGrading>(profile);
            color.enabled.Override(true);
            color.gradingMode.Override(GradingMode.HighDefinitionRange);
            color.tonemapper.Override(Tonemapper.None);
            color.contrast.Override(10f);
            color.saturation.Override(8f);
            color.temperature.Override(-4f);

            // 4. Chromatic Aberration: sangat tipis supaya tepi efek energi lebih hidup tanpa mengaburkan sprite
            var chroma = GetOrAddEffect<ChromaticAberration>(profile);
            chroma.enabled.Override(true);
            chroma.intensity.Override(0.045f);
            chroma.fastMode.Override(true);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            // 5. Pasang PostProcessLayer di Main Camera & Global PostProcess Volume di ===Player Component===.prefab
            if (File.Exists(PlayerPrefabPath))
            {
                GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
                try
                {
                    Camera cam = root.GetComponentInChildren<Camera>(true);
                    if (cam != null)
                    {
                        cam.allowHDR = true;
                        var resources = AssetDatabase.LoadAssetAtPath<PostProcessResources>(ResourcesPath);
                        var ppl = cam.GetComponent<PostProcessLayer>();
                        if (ppl == null) ppl = cam.gameObject.AddComponent<PostProcessLayer>();

                        if (resources != null) ppl.Init(resources);
                        ppl.volumeTrigger = cam.transform;
                        ppl.volumeLayer = 1 << 0; // Default layer
                        ppl.antialiasingMode = PostProcessLayer.Antialiasing.None;
                        ppl.stopNaNPropagation = true;
                        EditorUtility.SetDirty(cam.gameObject);
                    }

                    Transform volTf = root.transform.Find("Global PostProcess Volume");
                    GameObject volGo = volTf != null ? volTf.gameObject : new GameObject("Global PostProcess Volume");
                    if (volTf == null) volGo.transform.SetParent(root.transform, false);
                    volGo.layer = 0; // Default layer

                    var vol = volGo.GetComponent<PostProcessVolume>();
                    if (vol == null) vol = volGo.AddComponent<PostProcessVolume>();
                    vol.isGlobal = true;
                    vol.priority = 1f;
                    vol.weight = 1f;
                    vol.sharedProfile = profile;
                    EditorUtility.SetDirty(volGo);

                    PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[PostProcessingSetup] DungeonPostProfile & ===Player Component===.prefab berhasil di-setup!");
        }

        private static T GetOrAddEffect<T>(PostProcessProfile profile) where T : PostProcessEffectSettings
        {
            T effect;
            if (!profile.TryGetSettings(out effect) || effect == null)
            {
                effect = profile.AddSettings<T>();
                effect.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(effect, profile);
            }
            effect.active = true;
            return effect;
        }
    }
}
