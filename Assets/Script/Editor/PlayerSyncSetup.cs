using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Cainos.PixelArtTopDown_Basic
{
    public static class PlayerSyncSetup
    {
        private const string PlayerPrefabPath = "Assets/Prefab/Player/===Player Component===.prefab";
        private static readonly string[] PausePrefabPaths =
        {
            "Assets/Prefab/UI/PauseCanvas 1.prefab",
            "Assets/Prefab/Legacy/Scene/PauseMenu.prefab",
            "Assets/Prefab/UI/Energy_UI.prefab"
        };

        private const string MoveGuidePath = "Assets/UI/UI_Image/Asset 1.png";
        private const string DashGuidePath = "Assets/UI/UI_Image/Asset 3.png";
        private const string CombatGuidePath = "Assets/UI/UI_Image/Asset 4.png";

        private static readonly string[] ScenePaths =
        {
            "Assets/Scene/Main Game#1.unity",
            "Assets/Scene/Main Game#2.unity",
            "Assets/Scene/Main Game#3.unity"
        };

        [MenuItem("Tools/Sync Player Component From Level 1")]
        public static void SyncFromLevel1()
        {
            if (!File.Exists(PlayerPrefabPath))
            {
                Debug.LogError("[PlayerSyncSetup] Prefab tidak ditemukan: " + PlayerPrefabPath);
                return;
            }

            Sprite moveSprite = AssetDatabase.LoadAssetAtPath<Sprite>(MoveGuidePath);
            Sprite combatSprite = AssetDatabase.LoadAssetAtPath<Sprite>(CombatGuidePath);
            Sprite dashSprite = AssetDatabase.LoadAssetAtPath<Sprite>(DashGuidePath);

            Scene current = SceneManager.GetActiveScene();
            string originalScenePath = current.path;
            if (current.IsValid() && current.isDirty && !string.IsNullOrEmpty(originalScenePath))
                EditorSceneManager.SaveScene(current);

            // 1. Update ===Player Component===.prefab dengan setting canonical Level 1
            //    (default useHealthSystem = false untuk Level 1 & 2, canDash = true untuk Level 2 & 3)
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                var death = prefabRoot.GetComponentInChildren<PlayerDeath>(true);
                if (death != null)
                {
                    death.useHealthSystem = false;
                    death.godMode = false;
                }

                var energy = prefabRoot.GetComponentInChildren<PlayerEnergy>(true);
                if (energy != null)
                {
                    energy.infinite = false;
                }

                var skills = prefabRoot.GetComponentInChildren<PlayerSkills>(true);
                if (skills != null)
                {
                    skills.laserRange = 8f;
                    skills.laserWidth = 2f;
                    skills.dashDistance = 2f;
                    skills.chargeEffectOffset = 0.5f;
                    skills.chargeEffectMaxScale = 1.3f;
                    skills.canDash = true;
                    if (skills.chargeEffect != null)
                        skills.chargeEffect.localScale = new Vector3(1.4508f, 1.4508f, 1.4508f);
                }

                var aim = prefabRoot.GetComponentInChildren<AimIndicator>(true);
                if (aim != null)
                {
                    aim.hideCursor = false;
                    aim.confineCursorToWindow = false;
                    aim.showCursorWhenPaused = true;
                }

                var cam = prefabRoot.GetComponentInChildren<Camera>(true);
                if (cam != null)
                {
                    cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                }

                PrefabUtility.SaveAsPrefabAsset(prefabRoot, PlayerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }

            // 2. Pasang gambar tutorial kecil (pojok kanan atas saat ESC) pada PauseManager prefabs
            foreach (string pausePath in PausePrefabPaths)
            {
                if (!File.Exists(pausePath)) continue;
                GameObject pRoot = PrefabUtility.LoadPrefabContents(pausePath);
                try
                {
                    bool changed = false;
                    foreach (var pm in pRoot.GetComponentsInChildren<PauseManager>(true))
                    {
                        var so = new SerializedObject(pm);
                        SetBoolProp(so, "showControlsGuide", true);
                        SetObjectProp(so, "moveGuideSprite", moveSprite);
                        SetObjectProp(so, "combatGuideSprite", combatSprite);
                        SetObjectProp(so, "dashGuideSprite", dashSprite);
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(pm);
                        changed = true;
                    }
                    if (changed) PrefabUtility.SaveAsPrefabAsset(pRoot, pausePath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(pRoot);
                }
            }

            // 3. Sinkronkan Level 1, Level 2, Level 3
            foreach (string scenePath in ScenePaths)
            {
                if (!File.Exists(scenePath)) continue;

                Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                bool isLevel1 = scenePath.EndsWith("Main Game#1.unity");
                bool isLevel2 = scenePath.EndsWith("Main Game#2.unity");
                bool isLevel3 = scenePath.EndsWith("Main Game#3.unity");

                GameObject playerInstance = FindPlayerComponentInScene(scene);
                if (playerInstance != null)
                {
                    Vector3 spawnPos = playerInstance.transform.localPosition;
                    Quaternion spawnRot = playerInstance.transform.localRotation;

                    PrefabUtility.RevertPrefabInstance(playerInstance, InteractionMode.AutomatedAction);

                    playerInstance.transform.localPosition = spawnPos;
                    playerInstance.transform.localRotation = spawnRot;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(playerInstance.transform);

                    var death = playerInstance.GetComponentInChildren<PlayerDeath>(true);
                    if (death != null)
                    {
                        death.useHealthSystem = isLevel3; // HP System hanya di Level 3
                        PrefabUtility.RecordPrefabInstancePropertyModifications(death);
                    }

                    var skills = playerInstance.GetComponentInChildren<PlayerSkills>(true);
                    if (skills != null)
                    {
                        skills.canDash = !isLevel1; // Dash terbuka mulai Level 2
                        LineRenderer outerLaser = FindLaserLineLuar(scene);
                        if (outerLaser != null) skills.laserLine = outerLaser;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(skills);
                    }
                }

                ConfigureSceneGuides(scene, isLevel1, isLevel2, isLevel3, moveSprite, combatSprite, dashSprite);
                ConfigureSceneTimers(scene, isLevel1, isLevel2, isLevel3);

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("[PlayerSyncSetup] Synced " + scenePath);
            }

            if (!string.IsNullOrEmpty(originalScenePath) && File.Exists(originalScenePath))
                EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[PlayerSyncSetup] Selesai sinkronisasi Player, HP System (Level 3), Dash (Level 2-3), Guider & ESC Tutorial!");
        }

        private static void ConfigureSceneTimers(Scene scene, bool isLevel1, bool isLevel2, bool isLevel3)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (var hud in root.GetComponentsInChildren<RoomObjectiveHUD>(true))
                {
                    var so = new SerializedObject(hud);
                    SetBoolProp(so, "showTimer", !isLevel1);
                    var modeProp = so.FindProperty("timerMode");
                    if (modeProp != null) modeProp.enumValueIndex = (int)StageTimerMode.Countdown;
                    SetBoolProp(so, "perRoomCountdownOnly", true);
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(hud);
                }

                foreach (var rl in root.GetComponentsInChildren<RoomLockdown>(true))
                {
                    if (isLevel1)
                    {
                        rl.useCountdown = false;
                    }
                    else if (isLevel2)
                    {
                        rl.useCountdown = true;
                        rl.countdownSeconds = 180f; // 3 menit per ruangan
                    }
                    else if (isLevel3)
                    {
                        rl.useCountdown = true;
                        rl.countdownSeconds = IsBossRoom(rl) ? 360f : 180f; // 6 menit area Boss, 3 menit ruangan biasa
                    }
                    EditorUtility.SetDirty(rl);
                }
            }
        }

        private static bool IsBossRoom(RoomLockdown rl)
        {
            if (rl == null) return false;
            if (rl.bosses != null && rl.bosses.Count > 0) return true;
            if (rl.spawners != null)
            {
                foreach (var sp in rl.spawners)
                {
                    if (sp == null) continue;
                    if (sp.hordeLargeChance > 0f) return true;
                    if (sp.waves != null)
                    {
                        foreach (var w in sp.waves)
                            if (w != null && w.largeCount > 0) return true;
                    }
                }
            }
            string n = rl.gameObject.name.ToLowerInvariant();
            return n.Contains("boss") || n.Contains("stage2");
        }

        private static void ConfigureSceneGuides(
            Scene scene,
            bool isLevel1,
            bool isLevel2,
            bool isLevel3,
            Sprite moveSprite,
            Sprite combatSprite,
            Sprite dashSprite)
        {
            if (isLevel1)
            {
                var gt = FindGuiderByName(scene, "GuiderTrigger_Stage1");
                if (gt != null)
                {
                    gt.guiderText = string.Empty;
                    gt.sequence = new List<GuiderStep>
                    {
                        new GuiderStep
                        {
                            text = "Welcome to your first mission. Defeat all enemies to unlock each room.",
                            duration = 5f,
                            untilStageCleared = false,
                            hideOnCombatRoomTrigger = false,
                            image = null
                        },
                        new GuiderStep
                        {
                            text = "Move with WASD. (Press ESC anytime to view the controls guide)",
                            duration = 7f,
                            untilStageCleared = false,
                            hideOnCombatRoomTrigger = false,
                            image = moveSprite
                        },
                        new GuiderStep
                        {
                            text = "Left-Click to fire Laser and Right-Click to raise Shield!",
                            duration = 15f,
                            untilStageCleared = true,
                            hideOnCombatRoomTrigger = false,
                            image = combatSprite
                        }
                    };
                    gt.triggerOnStart = true;
                    EditorUtility.SetDirty(gt);
                }
            }
            else if (isLevel2)
            {
                var gt = FindGuiderByName(scene, "GuiderTrigger_Level2Start");
                if (gt == null) gt = FindStartGuider(scene);
                if (gt == null)
                {
                    var go = new GameObject("GuiderTrigger_Level2Start");
                    gt = go.AddComponent<GuiderTrigger>();
                }
                gt.sequence.Clear();
                gt.guiderText = "New ability unlocked! Press E to Dash and dodge enemy attacks! Watch the countdown timer!";
                gt.guiderImage = dashSprite;
                gt.displayDuration = 12f;
                gt.hideOnCombatRoomTrigger = false;
                gt.triggerOnce = true;
                gt.triggerOnStart = true;
                gt.startDelay = 0.5f;
                EditorUtility.SetDirty(gt);
            }
            else if (isLevel3)
            {
                var gt = FindStartGuider(scene);
                if (gt != null)
                {
                    gt.guiderText = string.Empty;
                    gt.sequence = new List<GuiderStep>
                    {
                        new GuiderStep
                        {
                            text = "HP System online (3 HP)! You can now survive up to 3 hits.",
                            duration = 5.5f,
                            untilStageCleared = false,
                            hideOnCombatRoomTrigger = false,
                            image = null
                        },
                        new GuiderStep
                        {
                            text = "A powerful Boss awaits. Block shockwaves with Shield or time your E Dash carefully!",
                            duration = 10f,
                            untilStageCleared = false,
                            hideOnCombatRoomTrigger = false,
                            image = null
                        }
                    };
                    gt.triggerOnStart = true;
                    gt.triggerOnce = true;
                    EditorUtility.SetDirty(gt);
                }
            }
        }

        private static GuiderTrigger FindGuiderByName(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == name) return root.GetComponent<GuiderTrigger>();
                foreach (var gt in root.GetComponentsInChildren<GuiderTrigger>(true))
                    if (gt != null && gt.gameObject.name == name) return gt;
            }
            return null;
        }

        private static GuiderTrigger FindStartGuider(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (var gt in root.GetComponentsInChildren<GuiderTrigger>(true))
                    if (gt != null && gt.triggerOnStart) return gt;
            }
            return null;
        }

        private static void SetBoolProp(SerializedObject so, string propName, bool val)
        {
            var p = so.FindProperty(propName);
            if (p != null) p.boolValue = val;
        }

        private static void SetObjectProp(SerializedObject so, string propName, Object obj)
        {
            var p = so.FindProperty(propName);
            if (p != null) p.objectReferenceValue = obj;
        }

        private static GameObject FindPlayerComponentInScene(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "===Player Component===")
                    return root;
                var nested = root.transform.Find("===Player Component===");
                if (nested != null) return nested.gameObject;
            }
            return null;
        }

        private static LineRenderer FindLaserLineLuar(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (LineRenderer lr in root.GetComponentsInChildren<LineRenderer>(true))
                {
                    if (lr != null && lr.gameObject.name == "LaserLineLUAR")
                        return lr;
                }
            }
            return null;
        }

        [MenuItem("Tools/Setup Level 2 Portal")]
        public static void SetupLevel2Portal()
        {
            const string level2Path = "Assets/Scene/Main Game#2.unity";
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != level2Path)
                scene = EditorSceneManager.OpenScene(level2Path, OpenSceneMode.Single);

            RoomLockdown stage4Lockdown = null;
            LevelTransition existingPortal = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (stage4Lockdown == null && root.name == "Lockdown_L2_Stage4")
                    stage4Lockdown = root.GetComponent<RoomLockdown>();
                if (existingPortal == null)
                    existingPortal = root.GetComponentInChildren<LevelTransition>(true);
            }

            if (stage4Lockdown == null)
            {
                Debug.LogError("[SetupLevel2Portal] Lockdown_L2_Stage4 tidak ditemukan di Main Game#2!");
                return;
            }

            GameObject portalObj = existingPortal != null ? existingPortal.gameObject : new GameObject("Portal_Level3");
            if (existingPortal == null)
                SceneManager.MoveGameObjectToScene(portalObj, scene);

            portalObj.name = "Portal_Level3";
            portalObj.transform.position = new Vector3(195.5f, -7.67f, 0f);
            portalObj.transform.rotation = Quaternion.identity;
            portalObj.transform.localScale = Vector3.one;

            BoxCollider2D box = portalObj.GetComponent<BoxCollider2D>();
            if (box == null) box = portalObj.AddComponent<BoxCollider2D>();
            box.isTrigger = true;
            box.offset = Vector2.zero;
            box.size = new Vector2(1.4f, 2.4f);

            LevelTransition portal = portalObj.GetComponent<LevelTransition>();
            if (portal == null) portal = portalObj.AddComponent<LevelTransition>();

            Transform visualTf = portalObj.transform.Find("PortalVisual");
            GameObject visualObj = visualTf != null ? visualTf.gameObject : new GameObject("PortalVisual");
            visualObj.transform.SetParent(portalObj.transform, false);
            visualObj.transform.localPosition = new Vector3(0.25f, 0f, 0f);
            visualObj.transform.localRotation = Quaternion.identity;
            visualObj.transform.localScale = new Vector3(0.45f, 1.75f, 1f);

            SpriteRenderer sr = visualObj.GetComponent<SpriteRenderer>();
            if (sr == null) sr = visualObj.AddComponent<SpriteRenderer>();
            Sprite gateSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/Assets/Laser Wall Side.png");
            if (gateSprite != null) sr.sprite = gateSprite;
            sr.color = new Color(0.15f, 1f, 0.75f, 0.9f);
            sr.sortingLayerName = "Layer 2";
            sr.sortingOrder = 6;
            visualObj.SetActive(false);

            SerializedObject portalSo = new SerializedObject(portal);
            var spNext = portalSo.FindProperty("nextSceneName");
            if (spNext != null) spNext.stringValue = "Main Game#3";
            var spTag = portalSo.FindProperty("playerTag");
            if (spTag != null) spTag.stringValue = "Player";
            var spLocked = portalSo.FindProperty("startLocked");
            if (spLocked != null) spLocked.boolValue = true;
            var spDelay = portalSo.FindProperty("delay");
            if (spDelay != null) spDelay.floatValue = 0f;
            var spVisual = portalSo.FindProperty("unlockedVisual");
            if (spVisual != null) spVisual.objectReferenceValue = visualObj;
            portalSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(portal);

            // Bersihkan listener lama di onUnlock dan pasang Portal_Level3.Unlock() ke onRoomCleared
            for (int i = stage4Lockdown.onUnlock.GetPersistentEventCount() - 1; i >= 0; i--)
                UnityEventTools.RemovePersistentListener(stage4Lockdown.onUnlock, i);
            for (int i = stage4Lockdown.onRoomCleared.GetPersistentEventCount() - 1; i >= 0; i--)
                UnityEventTools.RemovePersistentListener(stage4Lockdown.onRoomCleared, i);

            UnityEventTools.AddPersistentListener(stage4Lockdown.onRoomCleared, portal.Unlock);
            EditorUtility.SetDirty(stage4Lockdown);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[SetupLevel2Portal] Portal_Level3 terpasang & terhubung ke Lockdown_L2_Stage4.onRoomCleared -> Main Game#3.");
        }
    }
}
