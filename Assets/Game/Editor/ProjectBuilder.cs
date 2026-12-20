using System;
using System.IO;
using SkylineSquabble.AI;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Input;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Regenerates every generated asset, the main scene and the build settings, so the project can be
    /// produced from code alone: Unity -batchmode -quit -executeMethod ...ProjectBuilder.RebuildAll
    /// </summary>
    public static class ProjectBuilder
    {
        const string Root = "Assets/Game";
        const string Generated = Root + "/Generated";
        const string MeshesDir = Generated + "/Meshes";
        const string MaterialsDir = Generated + "/Materials";
        const string PrefabsDir = Root + "/Prefabs";
        const string DataDir = Root + "/Data";
        const string ScenesDir = Root + "/Scenes";
        const string ScenePath = ScenesDir + "/Main.unity";
        const string ConfigPath = DataDir + "/GameConfig.asset";
        const string DefenceConfigPath = DataDir + "/DefenceConfig.asset";
        const string KitDir = PrefabsDir + "/Kit";
        const string EventsDir = DataDir + "/Events";
        const string QuestsDir = DataDir + "/Quests";
        const string AchievementsDir = DataDir + "/Achievements";
        const string TrainingConfigPath = DataDir + "/TrainingConfig.asset";
        const string CoursePath = DataDir + "/TrainingCourse.asset";
        const string BootScenePath = ScenesDir + "/Boot.unity";
        const string TrainingScenePath = ScenesDir + "/Training.unity";

        /// <summary>The city's map scene (story 118): the world of a round, loaded for it and let go after. The menu's scene holds none.</summary>
        public const string CityMapSceneName = "MapCity";
        public const string CityMapScenePath = ScenesDir + "/" + CityMapSceneName + ".unity";
        const string ExeName = "SkylineSquabble.exe";

        /// <summary>The name players' builds go by, which also names where Windows keeps their settings and saves.</summary>
        const string ProductName = "Skyline Squabble 3P";

        /// <summary>
        /// The name the test builds go by (2026-11-30). Under the players' name a test run left its window
        /// size and mode for the players' game to open in, and its tests switched that game's screen mode.
        /// </summary>
        const string AutoTestProductName = "Skyline Squabble AutoTest";

        /// <summary>The version every build is stamped with. Shown on the menu and in the error record.</summary>
        public const string GameVersion = "1.0.0";

        /// <summary>The folder the shipping player is built into.</summary>
        public const string ReleaseFolder = "Builds/ThirdPerson";

        /// <summary>The Android package the phone build is installed as.</summary>
        public const string AndroidPackage = "com.skylinesquabble.game";

        /// <summary>Where the phone build is written.</summary>
        public const string AndroidApkPath = "Builds/Android/SkylineSquabble.apk";

        /// <summary>Where the painted application icon is saved.</summary>
        public const string IconPath = Generated + "/AppIcon.png";

        /// <summary>Files that go beside the shipping player: (where they are kept, what they are called there).</summary>
        static readonly (string Source, string Name)[] PackageFiles =
        {
            ("THIRD-PARTY-NOTICES.md", "THIRD-PARTY-NOTICES.md"),
            ("production/releases/package/README.txt", "README.txt")
        };
        const int IgnoreRaycastLayer = 2;

        static RuntimeAnimatorController _monsterController;
        static TerrainData _terrainData;
        static Mesh[] _hatMeshes;

        // Story 095: the marks a hit monster's eyes turn into, from tools/blender/hit_face.py.
        const string HitFaceModel = "HitFace";

        // Story 095 step 2: a tank's cartoon muzzle flash, from tools/blender/tank_fire.py.
        const string TankFireModel = "TankFire";

        // Story 104: the tank shell, a chubby cartoon bullet, from tools/blender/shell.py.
        const string ShellModel = "Shell";
        const float HitMarkWidth = 0.95f;
        const float HitMarkDepth = 0.8f;

        // Joreumi's lids are skin on its body over the top of each eye (monsters.py build_sleepy_eye): a mark on the
        // eye's face is cut by them, so its marks sit out in front of the lids.
        const string LiddedMonster = "Joreumi";
        const float HitMarkDepthOverLids = 1.3f;
        const float HitMarkFlatness = 0.5f;
        static Mesh _hitCross;
        static Mesh _hitSwirl;

        static readonly string[] BuildingTints = { "FFFFFF", "FFE3EE", "DFF3FF", "FFF3C4", "E8E0FF", "DDF7E3" };

        [MenuItem("Skyline Squabble/Rebuild Project Content")]
        public static void RebuildAll()
        {
            EnsureFolders();
            GameConfig config = EnsureConfig();
            Materials materials = EnsureMaterials();
            GameObject session = BuildSessionPrefab(config);
            BuildingView[][] buildings = BuildBuildingPrefabs(config, materials);
            _monsterController = MonsterAnimationBuilder.Build();
            _hatMeshes = System.Array.ConvertAll(ArtFactory.BuildHats(), SaveMesh);
            _hitCross = SaveMesh(PropModels.Load(HitFaceModel, "HitFace_Cross"));
            _hitSwirl = SaveMesh(PropModels.Load(HitFaceModel, "HitFace_Swirl"));
            GameObject[] monsters = BuildMonsterPrefabs(materials);
            MeshRenderer ring = BuildMarkerPrefab("Ring", ArtFactory.BuildRing(), materials.Overlay);
            MeshRenderer dot = BuildMarkerPrefab("Dot", ArtFactory.BuildDot(), materials.Overlay);
            DefenceTank[] tanks = BuildTankPrefabs(materials);
            _terrainData = TerrainBuilder.BuildData(materials.ToonInstanced);
            // The maps (story 080): today the city, the one the layout was always made from.
            config.Maps = new[] { BuildCityMap(config) };
            EditorUtility.SetDirty(config);
            BuildScene(config, materials, session, buildings, monsters, ring, dot, tanks, ScenePath, null);
            BuildMapScene(config, materials, buildings, CityMapScenePath);
            TrainingAssets training = BuildTrainingAssets(config, materials, session);
            BuildScene(training.Config, materials, training.SessionPrefab, buildings, monsters, ring, dot, tanks, TrainingScenePath, training);
            BuildBootScene();
            EditorBuildSettings.scenes = System.Array.ConvertAll(PlayerScenes(), path => new EditorBuildSettingsScene(path, true));
            ConfigurePlayer();
            AssetDatabase.SaveAssets();
            Debug.Log("[ProjectBuilder] Rebuild complete.");
        }

        /// <summary>Overwrites the balance asset with the defaults from code.</summary>
        [MenuItem("Skyline Squabble/Reset Balance To Defaults")]
        public static void ResetConfig()
        {
            GameConfig asset = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
            if (asset != null)
            {
                GameConfig defaults = ScriptableObject.CreateInstance<GameConfig>();
                EditorUtility.CopySerialized(defaults, asset);
                UnityEngine.Object.DestroyImmediate(defaults);
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssets();
            }
        }

        /// <summary>Rebuilds content, then builds the shipping player.</summary>
        public static void RebuildAndBuildRelease()
        {
            ResetConfig();
            RebuildAll();
            ConfigureForPlayers(true);
            BuildPlayer(ReleaseFolder + "/SkylineSquabble3P.exe", BuildOptions.None, Array.Empty<string>());
            foreach ((string Source, string Name) file in PackageFiles)
            {
                // The notices the credits screen points to, and how to play, travel with the game.
                File.Copy(file.Source, ReleaseFolder + "/" + file.Name, true);
            }
        }

        /// <summary>Rebuilds content, then builds the player with the scripted test driver compiled in.</summary>
        public static void RebuildAndBuildAutoTest()
        {
            ResetConfig();
            RebuildAll();
            ConfigureForPlayers(false);
            BuildUnderTestName("Builds/" + AutoTestFolder() + "/" + ExeName, BuildOptions.Development);
        }

        /// <summary>Builds a test player under the test builds' own name, then gives the project the players' name back.</summary>
        static void BuildUnderTestName(string path, BuildOptions options)
        {
            PlayerSettings.productName = AutoTestProductName;
            try
            {
                BuildPlayer(path, options, new[] { "AUTOTEST" });
            }
            finally
            {
                PlayerSettings.productName = ProductName;
                AssetDatabase.SaveAssets();
            }
        }

        /// <summary>
        /// Where the test build goes: "AutoTest", or the folder named after "-autoTestFolder" on the
        /// command line, so two pieces of work in progress can each test a build of their own.
        /// </summary>
        static string AutoTestFolder()
        {
            const string Option = "-autoTestFolder";
            string[] arguments = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(arguments, Option);
            return index >= 0 && index < arguments.Length - 1 ? arguments[index + 1] : "AutoTest";
        }

        /// <summary>Same configuration as the shipping player, with the scripted test driver compiled in.</summary>
        public static void RebuildAndBuildShippingTest()
        {
            ResetConfig();
            RebuildAll();
            ConfigureForPlayers(true);
            BuildUnderTestName("Builds/AutoTestShipping/" + ExeName, BuildOptions.None);
        }

        /// <summary>
        /// Rebuilds content, then builds the phone version as an APK that can be copied to a phone and
        /// installed. Run with -buildTarget Android. The APK is signed with Unity's debug key: it
        /// installs by hand, and a store would refuse it until it is signed with the studio's own.
        /// </summary>
        public static void RebuildAndBuildAndroid()
        {
            ResetConfig();
            RebuildAll();
            ConfigureForPlayers(true);
            ConfigureAndroid();
            BuildPlayer(AndroidApkPath, BuildOptions.None, Array.Empty<string>(), BuildTarget.Android);
        }

        /// <summary>
        /// What differs between a build for players and one for testing
        /// (production/security/security-audit-2026-11-24-full.md).
        /// </summary>
        /// <param name="forPlayers">True for the release builds; false for the quick test build.</param>
        static void ConfigureForPlayers(bool forPlayers)
        {
            // SEC-006: a Windows build for players is compiled to native code. The Mono build ships
            // the game's rules as assemblies any decompiler opens and edits, and in an online match
            // the host's copy of those rules decides the result. Native code is not proof against
            // that, only a good deal more work. The test build stays on Mono, which builds in a
            // fraction of the time; the phone build is native already.
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone,
                forPlayers ? ScriptingImplementation.IL2CPP : ScriptingImplementation.Mono2x);

            // SEC-010: ordinary messages and warnings carry no stack trace in a players' build.
            // Errors and exceptions keep theirs: the error record needs them.
            StackTraceLogType trace = forPlayers ? StackTraceLogType.None : StackTraceLogType.ScriptOnly;
            PlayerSettings.SetStackTraceLogType(LogType.Log, trace);
            PlayerSettings.SetStackTraceLogType(LogType.Warning, trace);
        }

        /// <summary>The phone build's own settings. The desktop builds do not read them.</summary>
        static void ConfigureAndroid()
        {
            UnityEditor.Build.NamedBuildTarget android = UnityEditor.Build.NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(android, AndroidPackage);

            // Phones sold today are 64-bit ARM, which only the IL2CPP backend builds for.
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.forceInternetPermission = true;

            // A phone has one way of showing a game: all of the screen, with the system's bars put away.
            PlayerSettings.Android.startInFullscreen = true;
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.Android.bundleVersionCode = AndroidVersionCode;
            EditorUserBuildSettings.buildAppBundle = false;

            // The plain Activity, not GameActivity: with it the on-screen keyboard brings its own
            // box that shows what is being typed. GameActivity has no such box, and the name plate
            // on the menu lies under the keyboard, so a name was typed blind (story 036).
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;

            // Back arrives as the Escape key, which the game answers itself (it asks before quitting).
            // Android's predictive back is for apps that let the system take them away, and with
            // Run In Background on it has an open fault that closes the app (UUM-159613).
            PlayerSettings.Android.predictiveBackSupport = false;

            // Held sideways, either way up: the stick is under the left thumb and the actions under the right.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        }

        /// <summary>How high a pickup's ring lies: 3 cm over the highest ground layer, the grass of a block at 0.2.</summary>
        const float PickupRingHeight = 0.23f;

        /// <summary>Goes up by one with every phone build handed to anyone, so a newer one installs over an older.</summary>
        const int AndroidVersionCode = 1;

        /// <summary>
        /// The scenes a player is built with. The lobby (story 053) is baked apart by
        /// <see cref="LobbyBaker"/> and goes in once it has been baked; without it the home screen builds
        /// its old stage in code.
        /// </summary>
        static string[] PlayerScenes()
        {
            var scenes = new System.Collections.Generic.List<string> { BootScenePath, ScenePath, TrainingScenePath, CityMapScenePath };
            if (File.Exists(LobbyBaker.ScenePath))
            {
                scenes.Add(LobbyBaker.ScenePath);
            }

            return scenes.ToArray();
        }

        static void BuildPlayer(string path, BuildOptions options, string[] defines, BuildTarget target = BuildTarget.StandaloneWindows64)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = PlayerScenes(),
                locationPathName = path,
                target = target,
                targetGroup = BuildPipeline.GetBuildTargetGroup(target),
                options = options,
                extraScriptingDefines = defines
            });
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new InvalidOperationException("Player build failed: " + report.summary.result);
            }

            Debug.Log("[ProjectBuilder] Built " + path + " (" + report.summary.totalSize + " bytes)");
        }

        struct Materials
        {
            public Material Toon;
            public Material ToonFlat;
            public Material Overlay;

            /// <summary>The overlay seen through what stands before it, fainter there: the aim's ring and dots (story 131).</summary>
            public Material AimOverlay;
            public Material Sky;
            public Material Particle;

            /// <summary>The toon material with GPU instancing on, for the many trees and flowers of the terrain.</summary>
            public Material ToonInstanced;
        }

        static void EnsureFolders()
        {
            foreach (string folder in new[] { Generated, MeshesDir, MaterialsDir, PrefabsDir, DataDir, ScenesDir, KitDir, EventsDir, QuestsDir, AchievementsDir })
            {
                if (!AssetDatabase.IsValidFolder(folder))
                {
                    string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
                    AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
                }
            }
        }

        static GameConfig EnsureConfig()
        {
            GameConfig config = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<GameConfig>();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }

            return config;
        }

        static Materials EnsureMaterials()
        {
            Shader toon = AssetDatabase.LoadAssetAtPath<Shader>(Root + "/Shaders/ToonVertexColor.shader");
            Shader overlay = AssetDatabase.LoadAssetAtPath<Shader>(Root + "/Shaders/UnlitOverlay.shader");
            var materials = new Materials
            {
                Toon = EnsureMaterial("Toon", toon),
                ToonFlat = EnsureMaterial("ToonFlat", toon),
                Overlay = EnsureMaterial("Overlay", overlay),
                AimOverlay = EnsureMaterial("AimOverlay", AssetDatabase.LoadAssetAtPath<Shader>(Root + "/Shaders/UnlitSeeThrough.shader")),
                Sky = EnsureMaterial("Sky", AssetDatabase.LoadAssetAtPath<Shader>(Root + "/Shaders/SkyDome.shader")),
                Particle = EnsureMaterial("Particle", AssetDatabase.LoadAssetAtPath<Shader>(Root + "/Shaders/Particle.shader"))
            };
            materials.Toon.SetColor("_ShadowTint", new Color(0.72f, 0.7f, 0.9f));
            materials.ToonFlat.SetColor("_ShadowTint", new Color(0.8f, 0.79f, 0.94f));
            EditorUtility.SetDirty(materials.Toon);
            materials.ToonFlat.SetFloat("_OutlineWidth", 0f);

            // An outline zero wide draws nothing: its pass is off, so these models are drawn once, not twice.
            materials.ToonFlat.SetShaderPassEnabled(GraphicsQuality.OutlinePass, false);
            EditorUtility.SetDirty(materials.ToonFlat);
            materials.ToonInstanced = EnsureMaterial("ToonInstanced", toon);
            materials.ToonInstanced.SetColor("_ShadowTint", new Color(0.8f, 0.79f, 0.94f));
            materials.ToonInstanced.SetFloat("_OutlineWidth", 0f);
            materials.ToonInstanced.SetShaderPassEnabled(GraphicsQuality.OutlinePass, false);
            materials.ToonInstanced.enableInstancing = true;
            EditorUtility.SetDirty(materials.ToonInstanced);
            return materials;
        }

        static Material EnsureMaterial(string name, Shader shader)
        {
            string path = MaterialsDir + "/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }

            return material;
        }

        static Mesh SaveMesh(Mesh mesh)
        {
            string path = MeshesDir + "/" + mesh.name + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }

            EditorUtility.CopySerialized(mesh, existing);
            return existing;
        }

        static GameObject SavePrefab(GameObject instance, string name)
        {
            string path = PrefabsDir + "/" + name + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, path);
            UnityEngine.Object.DestroyImmediate(instance);
            return prefab;
        }

        static MeshRenderer AddMesh(GameObject target, Mesh mesh, Material material)
        {
            target.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = target.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return renderer;
        }

        /// <summary>
        /// One mark per eye (story 095), a child of the eye so it turns with it: on the middle of the eye's face,
        /// as wide as the eye, pressed flatter so it lies on the face, <paramref name="depth"/> of the way out to the
        /// eye's front. Hidden until a blow shows it.
        /// </summary>
        static GameObject[] HitMarks(Transform[] eyes, Mesh mesh, Material material, string name, float depth)
        {
            var marks = new GameObject[eyes.Length];
            for (int i = 0; i < eyes.Length; i++)
            {
                Bounds eye = eyes[i].GetComponentInChildren<MeshFilter>().sharedMesh.bounds;
                GameObject mark = Part(name + i, eyes[i], new Vector3(eye.center.x, eye.center.y, eye.max.z * depth), mesh, material);
                float width = eye.size.x * HitMarkWidth;
                mark.transform.localScale = new Vector3(width, width, width * HitMarkFlatness);
                mark.SetActive(false);
                marks[i] = mark;
            }

            return marks;
        }

        static GameObject Part(string name, Transform parent, Vector3 localPosition, Mesh mesh, Material material)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            if (mesh != null)
            {
                AddMesh(part, mesh, material);
            }

            return part;
        }

        static GameObject BuildSessionPrefab(GameConfig config)
        {
            var instance = new GameObject("NetSession");
            instance.AddComponent<NetworkObject>();
            instance.AddComponent<NetSession>().Config = config;
            string path = PrefabsDir + "/NetSession.prefab";
            GameObject prefab = SavePrefab(instance, "NetSession");
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            EditorUtility.SetDirty(prefab);
            AssetDatabase.SaveAssets();
            return prefab;
        }

        /// <summary>The Blender file the liftable buildings come from (tools/blender/city_buildings.py, story 092).</summary>
        const string CityBuildingsModel = "CityBuildings";

        /// <summary>Looks per weight class, each a model in <see cref="CityBuildingsModel"/>.</summary>
        const int BuildingLooks = 3;

        /// <summary>
        /// The liftable buildings: per weight class and look, the Blender model (<c>Building_Size_Look</c>) with its
        /// far-away model (<c>_LOD1</c>), and the collision box from <see cref="GameConfig"/>, which the model stands in.
        /// </summary>
        static BuildingView[][] BuildBuildingPrefabs(GameConfig config, Materials materials)
        {
            var prefabs = new BuildingView[3][];
            foreach (BuildingSize size in new[] { BuildingSize.Small, BuildingSize.Medium, BuildingSize.Large })
            {
                BuildingSpec spec = config.SpecOf(size);
                prefabs[(int)size] = new BuildingView[BuildingLooks];
                for (int variant = 0; variant < BuildingLooks; variant++)
                {
                    string model = "Building_" + size + "_" + variant;
                    Mesh mesh = SaveMesh(PropModels.Load(CityBuildingsModel, model));
                    var instance = new GameObject(variant == 0 ? "Building_" + size : "Building_" + size + "_" + variant);
                    MeshRenderer body = AddMesh(instance, mesh, materials.Toon);
                    var hitbox = instance.AddComponent<BoxCollider>();
                    hitbox.center = new Vector3(0f, spec.Height * 0.5f, 0f);
                    hitbox.size = new Vector3(spec.FootprintHalfSize * 2f, spec.Height, spec.FootprintHalfSize * 2f);
                    // Far away the building is drawn without its windows and doors.
                    Mesh lowMesh = SaveMesh(PropModels.Load(CityBuildingsModel, model + "_LOD1"));
                    MeshRenderer low = Part("Low", instance.transform, Vector3.zero, lowMesh, materials.Toon).GetComponent<MeshRenderer>();
                    LODGroup lodGroup = instance.AddComponent<LODGroup>();
                    lodGroup.SetLODs(new[]
                    {
                        new LOD(0.12f, new Renderer[] { body }),
                        new LOD(0.001f, new Renderer[] { low })
                    });
                    lodGroup.RecalculateBounds();

                    BuildingView view = instance.AddComponent<BuildingView>();
                    view.Body = body;
                    view.LowDetail = low;
                    view.Hitbox = hitbox;
                    view.Size = size;
                    prefabs[(int)size][variant] = SavePrefab(instance, instance.name).GetComponent<BuildingView>();
                }
            }

            return prefabs;
        }

        /// <summary>The Blender file the downtown towers are stacked from (story 092 step 2, tools/blender/city_towers.py).</summary>
        const string CityTowersModel = "CityTowers";

        /// <summary>The Blender file of the driving cars, the harbour containers and the fountain (story 092 step 3, tools/blender/city_street.py).</summary>
        const string CityStreetModel = "CityStreet";

        /// <summary>The towers' pieces and their far-away models, ready for the city to stack (<see cref="TowerStack"/>).</summary>
        static TowerModels BuildTowerModels()
        {
            Mesh Load(string piece) => SaveMesh(PropModels.Load(CityTowersModel, piece));
            var models = new TowerModels
            {
                Lobby = Load("Tower_Lobby"),
                LobbyFar = Load("Tower_Lobby_LOD1"),
                Roof = Load("Tower_Roof"),
                RoofFar = Load("Tower_Roof_LOD1"),
                Storeys = new Mesh[TowerStack.MaxTiers * TowerStack.StoreyLooks],
                StoreysFar = new Mesh[TowerStack.MaxTiers * TowerStack.StoreyLooks],
                Bands = new Mesh[TowerStack.MaxTiers],
                BandsFar = new Mesh[TowerStack.MaxTiers],
                Caps = new Mesh[TowerStack.MaxTiers],
                CapsFar = new Mesh[TowerStack.MaxTiers]
            };
            for (int tier = 0; tier < TowerStack.MaxTiers; tier++)
            {
                for (int look = 0; look < TowerStack.StoreyLooks; look++)
                {
                    string storey = "Tower_" + tier + "_Storey_" + look;
                    models.Storeys[(tier * TowerStack.StoreyLooks) + look] = Load(storey);
                    models.StoreysFar[(tier * TowerStack.StoreyLooks) + look] = Load(storey + "_LOD1");
                }

                models.Bands[tier] = Load("Tower_" + tier + "_Band");
                models.BandsFar[tier] = Load("Tower_" + tier + "_Band_LOD1");
                models.Caps[tier] = Load("Tower_" + tier + "_Cap");
                models.CapsFar[tier] = Load("Tower_" + tier + "_Cap_LOD1");
            }

            return models;
        }

        static GameObject[] BuildMonsterPrefabs(Materials materials)
        {
            return new[]
            {
                // Modeled, rigged and animated in Blender: tools/blender/monsters.py exports
                // Assets/Game/Art/Monsters/*.fbx.
                BuildMonsterPrefab("Monster_Mungchi", "Mungchi", 0, materials.Toon),
                BuildMonsterPrefab("Monster_Todol", "Todol", 1, materials.Toon),
                // Story 047: a monster's number is also its own colour's (PlayerColors.OwnColourOf).
                BuildMonsterPrefab("Monster_Joreumi", "Joreumi", 2, materials.Toon),
                BuildMonsterPrefab("Monster_Suyeomi", "Suyeomi", 3, materials.Toon)
            };
        }

        static GameObject BuildMonsterPrefab(string name, string model, int character, Material material)
        {
            // The model's bones are the parts the clips move: the body (carrying the arms, eyes and the
            // hat socket) and a fixed bone per foot with a step bone under it that the walk moves.
            MonsterRig rig = MonsterModels.Instantiate(model, name, material, SaveMesh);
            GameObject root = rig.Root;

            MonsterView view = root.AddComponent<MonsterView>();
            view.Character = character;
            view.Skin = MonsterModels.SkinOf(model);
            view.Body = rig.Body;
            view.ArmLeft = rig.ArmLeft;
            view.ArmRight = rig.ArmRight;
            view.FootLeft = rig.StepLeft;
            view.FootRight = rig.StepRight;
            view.Eyes = rig.Eyes;
            view.Renderers = root.GetComponentsInChildren<Renderer>(true);

            // Made after the renderers are listed: the white flash of the blow is not put on them, so the marks
            // read dark from the first frame.
            float markDepth = model == LiddedMonster ? HitMarkDepthOverLids : HitMarkDepth;
            view.HitCrosses = HitMarks(rig.Eyes, _hitCross, material, "HitCross", markDepth);
            view.HitSwirls = HitMarks(rig.Eyes, _hitSwirl, material, "HitSwirl", markDepth);

            // Hats hang from the socket bone on the head; the chosen one is switched on at runtime.
            Transform socket = rig.HatSocket;
            var hats = new GameObject[_hatMeshes.Length];
            for (int i = 0; i < hats.Length; i++)
            {
                hats[i] = Part(_hatMeshes[i].name, socket, Vector3.zero, _hatMeshes[i], material);
                hats[i].SetActive(false);
            }

            view.HatSocket = socket;
            view.Hats = hats;

            Animator animator = root.GetComponent<Animator>();
            if (animator == null)
            {
                animator = root.AddComponent<Animator>();
            }

            animator.avatar = null;
            animator.runtimeAnimatorController = _monsterController;
            animator.applyRootMotion = false;
            view.Animator = animator;
            MonsterRagdoll ragdoll = root.AddComponent<MonsterRagdoll>();
            ragdoll.View = view;
            view.Ragdoll = ragdoll;
            root.layer = IgnoreRaycastLayer;
            var hitbox = root.AddComponent<SphereCollider>();
            hitbox.center = new Vector3(0f, 1.9f, 0f);
            hitbox.radius = 2.3f;
            view.Hitbox = hitbox;
            return SavePrefab(root, name);
        }

        static DefenceConfig EnsureDefenceConfig()
        {
            DefenceConfig config = AssetDatabase.LoadAssetAtPath<DefenceConfig>(DefenceConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<DefenceConfig>();
                AssetDatabase.CreateAsset(config, DefenceConfigPath);
            }

            return config;
        }

        /// <summary>
        /// The defence tank and two prefab variants of it. The variants are saved from an instance of
        /// the base prefab, so they inherit its parts and override only what makes them different.
        /// </summary>
        static DefenceTank[] BuildTankPrefabs(Materials materials)
        {
            var root = new GameObject("DefenceTank") { layer = 2 };

            // Story 095 step 2: the hull and turret sit on a pivot that a shot rocks (DefenceTank.PlayFire).
            GameObject rig = Part("Rig", root.transform, Vector3.zero, null, null);
            rig.layer = 2;
            Part("Hull", rig.transform, Vector3.zero, SaveMesh(ArtFactory.BuildTankHull()), materials.Toon).layer = 2;
            GameObject turret = Part("Turret", rig.transform, new Vector3(0f, 1.85f, -0.3f), SaveMesh(ArtFactory.BuildTankTurret()), materials.Toon);
            turret.layer = 2;
            GameObject muzzle = Part("Muzzle", turret.transform, new Vector3(0f, 0.55f, 3.6f), null, null);
            GameObject flash = Part("MuzzleFlash", muzzle.transform, Vector3.zero, SaveMesh(PropModels.Load(TankFireModel, "TankFire_Flash")), materials.ToonFlat);
            flash.layer = 2;
            MeshRenderer flashRenderer = flash.GetComponent<MeshRenderer>();
            flashRenderer.shadowCastingMode = ShadowCastingMode.Off;
            flashRenderer.receiveShadows = false;
            flash.SetActive(false);
            GameObject alert = Part("IconAlert", root.transform, new Vector3(0f, 4.6f, 0f), SaveMesh(ArtFactory.BuildIconAlert()), materials.ToonFlat);
            GameObject question = Part("IconQuestion", root.transform, new Vector3(0f, 4.6f, 0f), SaveMesh(ArtFactory.BuildIconQuestion()), materials.ToonFlat);
            foreach (GameObject icon in new[] { alert, question })
            {
                icon.layer = 2;
                MeshRenderer renderer = icon.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                icon.SetActive(false);
            }

            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 1.1f, 0f);
            box.size = new Vector3(3.6f, 2.2f, 5f);
            var body = root.AddComponent<Rigidbody>();
            body.mass = 90f;
            body.isKinematic = true;
            body.angularDamping = 0.5f;
            var agent = root.AddComponent<NavMeshAgent>();
            agent.baseOffset = 0f;
            DefenceTank tank = root.AddComponent<DefenceTank>();
            tank.Agent = agent;
            tank.Body = body;
            tank.Turret = turret.transform;
            tank.Muzzle = muzzle.transform;
            tank.Rig = rig.transform;
            tank.MuzzleFlash = flash;
            tank.IconAlert = alert;
            tank.IconQuestion = question;
            tank.Renderers = new Renderer[] { rig.transform.Find("Hull").GetComponent<MeshRenderer>(), turret.GetComponent<MeshRenderer>() };
            GameObject basePrefab = SavePrefab(root, "DefenceTank");

            var scout = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            scout.name = "DefenceTank_Scout";
            scout.transform.localScale = new Vector3(0.82f, 0.82f, 0.82f);
            DefenceTank scoutTank = scout.GetComponent<DefenceTank>();
            scoutTank.Kind = "Scout";
            scoutTank.SpeedFactor = 1.35f;
            scoutTank.SightFactor = 1.25f;
            scoutTank.DamageFactor = 0.7f;
            scoutTank.Tint = ArtFactory.Hex("BFE3FF");
            GameObject scoutPrefab = SavePrefab(scout, "DefenceTank_Scout");

            var heavy = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            heavy.name = "DefenceTank_Heavy";
            heavy.transform.localScale = new Vector3(1.22f, 1.22f, 1.22f);
            DefenceTank heavyTank = heavy.GetComponent<DefenceTank>();
            heavyTank.Kind = "Heavy";
            heavyTank.SpeedFactor = 0.75f;
            heavyTank.SightFactor = 0.9f;
            heavyTank.DamageFactor = 1.6f;
            heavyTank.Tint = ArtFactory.Hex("FFC9A8");
            GameObject heavyPrefab = SavePrefab(heavy, "DefenceTank_Heavy");

            return new[] { basePrefab.GetComponent<DefenceTank>(), scoutPrefab.GetComponent<DefenceTank>(), heavyPrefab.GetComponent<DefenceTank>() };
        }

        static MeshRenderer BuildMarkerPrefab(string name, Mesh mesh, Material material)
        {
            Mesh saved = SaveMesh(mesh);
            var instance = new GameObject(name);
            MeshRenderer renderer = AddMesh(instance, saved, material);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return SavePrefab(instance, name).GetComponent<MeshRenderer>();
        }

        /// <summary>
        /// The bubble each thing on the ground rises in (story 091): Unity's own sphere (1 m across) with the bubble
        /// shader. A shader effect, so not modelled in Blender.
        /// </summary>
        static MeshRenderer BuildBubblePrefab()
        {
            GameObject instance = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            instance.name = "GroundBubble";
            UnityEngine.Object.DestroyImmediate(instance.GetComponent<Collider>());
            MeshRenderer renderer = instance.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = EnsureMaterial("Bubble", AssetDatabase.LoadAssetAtPath<Shader>(Root + "/Shaders/Bubble.shader"));
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return SavePrefab(instance, "GroundBubble").GetComponent<MeshRenderer>();
        }

        /// <summary>
        /// The news helicopter (story 132): antonmoek's "Low Poly Helicopter" (CC Attribution), prepared from its
        /// unchanged file by <see cref="NewsHelicopterModel"/>, with the camera pod modelled in Blender
        /// (tools/blender/broadcast.py) under its nose and the camera that films the fight inside the pod. The
        /// camera is off: <see cref="NewsHelicopterView"/> switches it on for the frames it draws a picture.
        /// </summary>
        static NewsHelicopter BuildNewsHelicopterPrefab(Material toon)
        {
            NewsHelicopterModel.Parts parts = NewsHelicopterModel.Load();
            var root = new GameObject("NewsHelicopter") { layer = NewsBroadcast.Layer };
            NewsHelicopter helicopter = root.AddComponent<NewsHelicopter>();
            AddSkyPart(root, "Body", Vector3.zero, parts.Body, toon);
            helicopter.MainRotor = AddSkyPart(root, "MainRotor", parts.MainHub, parts.MainRotor, toon);
            helicopter.TailRotor = AddSkyPart(root, "TailRotor", parts.TailHub, parts.TailRotor, toon);
            helicopter.MainAxis = parts.MainAxis;
            helicopter.TailAxis = parts.TailAxis;
            helicopter.Pod = AddSkyPart(root, "Pod", parts.PodPlace, PropModels.Load("Broadcast", "BroadcastPod"), toon);

            // The camera sits at the lens, looking along it. No listener: the game's own camera hears for the scene.
            var cameraObject = new GameObject("FeedCamera") { layer = NewsBroadcast.Layer };
            cameraObject.transform.SetParent(helicopter.Pod, false);
            cameraObject.transform.localPosition = new Vector3(0f, 0f, NewsFeedLens);
            Camera feed = cameraObject.AddComponent<Camera>();
            feed.enabled = false;
            feed.depth = -10f;
            feed.fieldOfView = 30f;
            feed.nearClipPlane = 2f;
            feed.farClipPlane = 900f;
            feed.allowHDR = false;
            feed.allowMSAA = false;
            feed.useOcclusionCulling = false;
            UniversalAdditionalCameraData feedData = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            feedData.renderShadows = false;
            feedData.renderPostProcessing = false;
            feedData.requiresColorOption = CameraOverrideOption.Off;
            feedData.requiresDepthOption = CameraOverrideOption.Off;
            feedData.antialiasing = AntialiasingMode.None;
            feedData.dithering = false;
            helicopter.Feed = feed;
            return SavePrefab(root, "NewsHelicopter").GetComponent<NewsHelicopter>();
        }

        /// <summary>How far out along the pod's lens the camera sits: at its glass (broadcast.py POD_RADIUS * 1.3).</summary>
        const float NewsFeedLens = 0.91f;

        /// <summary>A part of something in the sky: a mesh at a place, no shadow down on the city.</summary>
        static Transform AddSkyPart(GameObject parent, string name, Vector3 place, Mesh mesh, Material material)
        {
            var part = new GameObject(name) { layer = parent.layer };
            part.transform.SetParent(parent.transform, false);
            part.transform.localPosition = place;
            MeshRenderer renderer = AddMesh(part, SaveMesh(mesh), material);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return part.transform;
        }

        /// <summary>
        /// A tower's big screen (story 132): the casing modelled in Blender (tools/blender/broadcast.py) and, inside
        /// its opening, the sheet the helicopter's picture shows on. The sheet is a picture's surface, so it is
        /// made here and not modelled.
        /// </summary>
        static BroadcastScreen BuildBroadcastScreenPrefab(Material toon, Material picture)
        {
            var root = new GameObject("BroadcastScreen") { layer = NewsBroadcast.Layer };
            BroadcastScreen screen = root.AddComponent<BroadcastScreen>();
            var frame = new GameObject("Frame") { layer = NewsBroadcast.Layer };
            frame.transform.SetParent(root.transform, false);
            screen.Frame = AddMesh(frame, SaveMesh(PropModels.Load("Broadcast", "BroadcastFrame")), toon);
            var face = new GameObject("Face") { layer = NewsBroadcast.Layer };
            face.transform.SetParent(root.transform, false);
            face.transform.localPosition = new Vector3(0f, 0f, NewsBroadcast.FaceDepth);
            MeshRenderer faceRenderer = AddMesh(face, SaveMesh(NewsBroadcast.BuildFace()), picture);
            faceRenderer.shadowCastingMode = ShadowCastingMode.Off;
            faceRenderer.receiveShadows = false;
            screen.Face = faceRenderer;
            return SavePrefab(root, "BroadcastScreen").GetComponent<BroadcastScreen>();
        }

        static void BuildScene(
            GameConfig config,
            Materials materials,
            GameObject sessionPrefab,
            BuildingView[][] buildingPrefabs,
            GameObject[] monsterPrefabs,
            MeshRenderer ring,
            MeshRenderer dot,
            DefenceTank[] tankPrefabs,
            string scenePath,
            TrainingAssets training)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ArtFactory.Hex("C9D8F5");
            RenderSettings.skybox = null;

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = ArtFactory.Hex("D6F0FA");
            camera.fieldOfView = 62f;
            camera.nearClipPlane = 0.25f;
            camera.farClipPlane = 2600f;

            // The home screen's podium stands under the monster; only the preview films it.
            camera.cullingMask = ~(1 << PreviewCamera.PodiumLayer);
            UniversalAdditionalCameraData cameraData = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = true;
            cameraObject.AddComponent<AudioListener>();
            GameCamera rig = cameraObject.AddComponent<GameCamera>();
            rig.View = camera;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = ArtFactory.Hex("D6F0FA");
            RenderSettings.fogStartDistance = 170f;
            RenderSettings.fogEndDistance = 1250f;

            var skyObject = new GameObject("Sky");
            var skyFilter = skyObject.AddComponent<MeshFilter>();
            var skyRenderer = skyObject.AddComponent<MeshRenderer>();
            skyRenderer.sharedMaterial = materials.Sky;
            skyRenderer.shadowCastingMode = ShadowCastingMode.Off;
            skyRenderer.receiveShadows = false;
            rig.Sky = skyObject.transform;

            var lightObject = new GameObject("Sun");
            lightObject.transform.rotation = Quaternion.Euler(64f, -35f, 0f);
            var sun = lightObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = ArtFactory.Hex("FFF4DE");
            sun.intensity = 1.2f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 1f;
            lightObject.AddComponent<UniversalAdditionalLightData>();

            // The scene holds the two monsters of the menu and the opening (Mungchi and Todol); the
            // view makes the others of a full room at runtime. Joreumi and Suyeomi (story 047) are
            // only prefabs, not scene monsters, so the opening still has two monsters roaring.
            var monsters = new MonsterView[GameSimulation.MonsterCount];
            for (int i = 0; i < monsters.Length; i++)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(monsterPrefabs[i]);
                Vector2 spawn = config.SpawnOf(i);
                instance.transform.position = new Vector3(spawn.x, 0f, spawn.y);
                monsters[i] = instance.GetComponent<MonsterView>();
            }

            // The menu's scene holds no city (story 118): a round's map is its own scene, loaded for the round and
            // let go after it (BuildMapScene). The training ground keeps its city in its scene.
            CityRuntime city = null;
            if (training != null)
            {
                city = BuildCity(config, materials, buildingPrefabs);
                city.SkyFilter = skyFilter;
                city.Monsters = monsters;
            }

            var viewObject = new GameObject("GameView");
            GameView gameView = viewObject.AddComponent<GameView>();
            gameView.Config = config;
            gameView.MainCamera = camera;
            gameView.CameraRig = rig;
            gameView.Monsters = monsters;
            gameView.CharacterPrefabs = System.Array.ConvertAll(monsterPrefabs, prefab => prefab.GetComponent<MonsterView>());
            gameView.City = city;
            gameView.ToonFlat = materials.ToonFlat;
            gameView.RingPrefab = ring;
            gameView.AimMaterial = materials.AimOverlay;

            // The things that rise from the ground during a match (story 075).
            var groundItemsObject = new GameObject("GroundItems");
            GroundItemsView groundItems = groundItemsObject.AddComponent<GroundItemsView>();
            groundItems.View = gameView;
            // The snacks are modelled in Blender (tools/blender/snacks.py, story 127): one for each size.
            groundItems.SnackPrefabs = System.Array.ConvertAll(GroundItemsView.SnackModels, model => BuildMarkerPrefab("Ground" + model, PropModels.Load(model), materials.Toon));
            groundItems.RingPrefab = ring;
            // The toys are modelled in Blender (tools/blender/special_props.py).
            MeshRenderer hammer = BuildMarkerPrefab("GroundHammer", PropModels.Load("ToyHammer"), materials.Toon);
            MeshRenderer waterGun = BuildMarkerPrefab("GroundWaterGun", PropModels.Load("ToyWaterGun"), materials.Toon);
            groundItems.HammerPrefab = hammer;
            groundItems.WaterGunPrefab = waterGun;

            // The Ferris wheel ticket (story 087), modelled in Blender too.
            groundItems.TicketPrefab = BuildMarkerPrefab("GroundTicket", PropModels.Load("WheelTicket"), materials.Toon);
            groundItems.BubblePrefab = BuildBubblePrefab();
            gameView.GroundItems = groundItems;

            // The weapons in hand and their water shots (story 076).
            var heldWeaponsObject = new GameObject("HeldWeapons");
            HeldWeaponsView heldWeapons = heldWeaponsObject.AddComponent<HeldWeaponsView>();
            heldWeapons.View = gameView;
            heldWeapons.HammerPrefab = hammer;
            heldWeapons.WaterGunPrefab = waterGun;
            heldWeapons.DropPrefab = BuildMarkerPrefab("WaterDrop", ArtFactory.BuildWaterDrop(), materials.Toon);
            gameView.HeldWeapons = heldWeapons;

            // The Ferris wheel off its stand (story 078).
            var wheelViewObject = new GameObject("FerrisWheelView");
            FerrisWheelView wheelView = wheelViewObject.AddComponent<FerrisWheelView>();
            wheelView.View = gameView;
            gameView.Wheel = wheelView;

            // The news helicopter and the towers' big screens (story 132): our teammate's helicopter camera, in the game.
            var newsObject = new GameObject("NewsHelicopterView");
            NewsHelicopterView news = newsObject.AddComponent<NewsHelicopterView>();
            news.View = gameView;
            news.HelicopterPrefab = BuildNewsHelicopterPrefab(materials.Toon);
            news.ScreenMaterial = EnsureMaterial("BroadcastScreen", AssetDatabase.LoadAssetAtPath<Shader>(Root + "/Shaders/BroadcastScreen.shader"));
            news.ScreenPrefab = BuildBroadcastScreenPrefab(materials.Toon, news.ScreenMaterial);
            gameView.News = news;

            // The sea sweeping in as a great wave, the world border, and its next line (story 084).
            var seaObject = new GameObject("Sea");
            SeaView seaView = seaObject.AddComponent<SeaView>();
            seaView.View = gameView;
            seaView.WaterMaterial = materials.Overlay;
            seaView.WaveMaterial = EnsureMaterial("SeaWave", AssetDatabase.LoadAssetAtPath<Shader>(Root + "/Shaders/SeaWave.shader"));
            gameView.Sea = seaView;
            gameView.DotPrefab = dot;

            // The network manager is made at run time and shared by every scene; see SessionLauncher.
            var systems = new GameObject("GameSystems");
            SessionLauncher launcher = systems.AddComponent<SessionLauncher>();
            launcher.SessionPrefab = sessionPrefab;
            LocalPlayerInput input = systems.AddComponent<LocalPlayerInput>();
            input.Assist = EnsureAsset<AimAssistSettings>(DataDir + "/AimAssist.asset");
            GameFlow flow = systems.AddComponent<GameFlow>();
            flow.Config = config;
            flow.View = gameView;
            flow.LocalInput = input;
            gameView.LocalInput = input;
            flow.Launcher = launcher;

            // The online random match (story 088); its services are Unity's, set up when the game starts.
            flow.Matchmaker = systems.AddComponent<OnlineMatchmaker>();

            // A round's map is loaded for it (story 118); the training ground's is part of its scene.
            if (training == null)
            {
                MapLoader maps = systems.AddComponent<MapLoader>();
                maps.Config = config;
                maps.View = gameView;
                flow.Maps = maps;
            }

            // The first-run tutorial (story 079).
            TutorialDirector tutorial = systems.AddComponent<TutorialDirector>();
            tutorial.Flow = flow;
            tutorial.View = gameView;
            flow.Tutorial = tutorial;

            var feedbackObject = new GameObject("Feedback");
            AudioDirector audio = feedbackObject.AddComponent<AudioDirector>();
            audio.Bank = SoundBankBuilder.Build(DataDir + "/SoundBank.asset");
            FeedbackDirector feedback = feedbackObject.AddComponent<FeedbackDirector>();
            feedback.View = gameView;
            feedback.CameraRig = rig;
            feedback.Audio = audio;
            groundItems.Audio = audio;
            heldWeapons.Audio = audio;
            wheelView.Audio = audio;
            seaView.Audio = audio;
            feedback.DebrisPrefab = BuildMarkerPrefab("Debris", ArtFactory.BuildDebris(), materials.Toon);
            feedback.PuffPrefab = BuildMarkerPrefab("Puff", ArtFactory.BuildPuff(), materials.ToonFlat);
            feedback.WavePrefab = ring;

            var particleObject = new GameObject("Particles");
            ParticleFx particles = particleObject.AddComponent<ParticleFx>();
            particles.ParticleMaterial = materials.Particle;
            feedback.Particles = particles;
            groundItems.Particles = particles;
            heldWeapons.Particles = particles;
            wheelView.Particles = particles;
            seaView.Particles = particles;

            var volumeObject = new GameObject("PostVolume");
            Volume volume = volumeObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = BuildPostProfile();

            var environmentObject = new GameObject("Environment");
            WindZone wind = environmentObject.AddComponent<WindZone>();
            wind.mode = WindZoneMode.Directional;
            EnvironmentDirector environment = environmentObject.AddComponent<EnvironmentDirector>();
            environment.View = gameView;
            // None in the menu's scene: the director takes the map's when one is loaded (story 118).
            environment.City = city;
            environment.Sun = sun;
            environment.MainCamera = camera;
            environment.Particles = particles;
            environment.Audio = audio;
            environment.Wind = wind;
            gameView.Environment = environment;

            // The land around the city, and the lookout on its highest island: with the map, where the scene holds one.
            Vector3 lookoutBase = LookoutBase();
            if (training != null)
            {
                BuildLand(materials);
            }

            var previewObject = new GameObject("PreviewCamera");
            Camera previewCamera = previewObject.AddComponent<Camera>();
            previewCamera.fieldOfView = 38f;
            previewCamera.nearClipPlane = 0.3f;
            previewCamera.farClipPlane = 900f;
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.backgroundColor = ArtFactory.Hex("D6F0FA");
            previewCamera.cullingMask = ~(1 << 5);
            previewCamera.depth = -6f;
            UniversalAdditionalCameraData previewData = previewObject.AddComponent<UniversalAdditionalCameraData>();
            previewData.renderPostProcessing = false;
            PreviewCamera preview = previewObject.AddComponent<PreviewCamera>();
            preview.Target = monsters[0];
            gameView.Preview = preview;

            // Story 049: the podium the home screen's monster stands on, modelled in Blender
            // (tools/blender/podium.py). The preview stands it under the monster's feet while it cuts out.
            var podiumObject = new GameObject("PreviewPodium") { layer = PreviewCamera.PodiumLayer };
            podiumObject.AddComponent<MeshFilter>().sharedMesh = SaveMesh(PodiumModel.Load());
            MeshRenderer podiumRenderer = podiumObject.AddComponent<MeshRenderer>();
            podiumRenderer.sharedMaterial = materials.Toon;
            podiumObject.SetActive(false);
            preview.Podium = podiumRenderer;

            GraphicsQuality graphics = systems.AddComponent<GraphicsQuality>();
            graphics.MainCamera = cameraData;
            graphics.PostVolume = volume;
            graphics.Environment = environment;
            graphics.Particles = particles;
            flow.Graphics = graphics;
            news.Quality = graphics;

            var uiObject = new GameObject("GameUI");
            GameUI gameUi = uiObject.AddComponent<GameUI>();
            gameUi.Flow = flow;
            flow.Audio = audio;
            gameUi.Audio = audio;

            if (training == null)
            {
                // The defence force belongs to matches. The training ground has none (story 125 took the tutorial's
                // tank step away, the one thing it was there for).
                var defenceObject = new GameObject("DefenceForce");
                DefenceForce defence = defenceObject.AddComponent<DefenceForce>();
                defence.Flow = flow;
                defence.Game = config;
                defence.Config = EnsureDefenceConfig();
                defence.TankPrefabs = tankPrefabs;
                defence.Particles = particles;
                defence.Audio = audio;

                // Both shells, the patrol's and a monster's: the cartoon bullet made in Blender, outlined (story 104).
                defence.ShellPrefab = BuildMarkerPrefab("Shell", PropModels.Load(ShellModel), materials.Toon);
                defence.MarkerPrefab = ring;
                defence.RubblePrefab = BuildMarkerPrefab("Rubble", ArtFactory.BuildRubble(), materials.Toon);
                defence.LineMaterial = materials.Overlay;
                flow.Defence = defence;

                flow.Cutscene = CutsceneBuilder.Build(flow, camera, rig, skyObject.transform, monsters, particles, audio, lookoutBase);
            }
            else
            {
                flow.TrainingScene = true;
                var trainingObject = new GameObject("Training");
                TrainingDirector director = trainingObject.AddComponent<TrainingDirector>();
                director.Flow = flow;
                director.Quests = training.Quests;
                director.DeviceChanged = training.DeviceChanged;
                director.CheckpointReached = training.CheckpointReached;
                director.ItemPickedUp = training.ItemPickedUp;
                director.ItemUsed = training.ItemUsed;
                director.QuestAdvanced = training.QuestAdvanced;
                director.TrainingCompleted = training.TrainingCompleted;
                director.ProgressSaved = training.ProgressSaved;
                director.Toast = training.Toast;
                flow.Training = director;
                gameUi.Training = director;

                CourseView course = trainingObject.AddComponent<CourseView>();
                course.Flow = flow;
                course.Course = training.Course;
                course.FenceSection = training.FenceSection;
                course.FenceSectionAlternate = training.FenceAlternate;
                course.Gate = training.Gate;
                course.LockedGate = training.LockedGate;
                course.Plate = training.Plate;
                course.LatchPlate = training.LatchPlate;
                course.Raft = training.Raft;
                course.Water = training.Water;
                course.Checkpoint = training.Checkpoint;
                course.Pickups = training.Pickups;

                // Wired in the scene, not in code: reaching a checkpoint and using an item each play a sound.
                IntEventListener checkpointSound = feedbackObject.AddComponent<IntEventListener>();
                checkpointSound.Channel = training.CheckpointReached;
                UnityEventTools.AddIntPersistentListener(checkpointSound.Response, audio.PlayCueNumber, (int)AudioDirector.Cue.Regrow);
                IntEventListener itemSound = feedbackObject.AddComponent<IntEventListener>();
                itemSound.Channel = training.ItemUsed;
                UnityEventTools.AddIntPersistentListener(itemSound.Response, audio.PlayCueNumber, (int)AudioDirector.Cue.UiToggle);
            }

            EditorSceneManager.SaveScene(scene, scenePath);
        }

        /// <summary>
        /// The city's object, as a scene holds it before play: its models, prefabs and the team's dressing prefab.
        /// Whoever draws it gives it the sky and the monsters.
        /// </summary>
        static CityRuntime BuildCity(GameConfig config, Materials materials, BuildingView[][] buildingPrefabs)
        {
            var cityObject = new GameObject("City");
            CityRuntime city = cityObject.AddComponent<CityRuntime>();
            city.Config = config;
            city.Toon = materials.Toon;
            city.FerrisStandMesh = SaveMesh(PropModels.Load("FerrisStand"));
            city.FerrisWheelMesh = SaveMesh(PropModels.Load("FerrisWheel"));
            city.ToonFlat = materials.ToonFlat;
            city.Traffic = cityObject.AddComponent<TrafficSystem>();
            city.SmallPrefabs = buildingPrefabs[(int)BuildingSize.Small];
            city.MediumPrefabs = buildingPrefabs[(int)BuildingSize.Medium];
            city.LargePrefabs = buildingPrefabs[(int)BuildingSize.Large];
            city.BuildingTints = System.Array.ConvertAll(BuildingTints, ArtFactory.Hex);
            city.Towers = BuildTowerModels();
            city.CarModel = SaveMesh(PropModels.Load(CityStreetModel, "Street_Car"));
            city.ContainerModel = SaveMesh(PropModels.Load(CityStreetModel, "Street_Container"));
            city.FountainModel = SaveMesh(PropModels.Load(CityStreetModel, "Street_Fountain"));

            // The ground and street dressing (story 061): the team's prefab, placed as it is. Baked from code
            // only when it is missing; a rebuild never changes what is in it.
            GameObject dressingPrefab = CityDressingBaker.EnsureBaked(config, materials.Toon, materials.ToonFlat);

            // The pond's model goes onto its Decor prefab (story 128): the dressing's ponds are instances of it,
            // so they keep the places the team gave them.
            PondModel.Apply(materials.Toon);
            var dressing = (GameObject)PrefabUtility.InstantiatePrefab(dressingPrefab);
            dressing.transform.SetParent(cityObject.transform, false);
            city.Dressing = dressing.transform;
            return city;
        }

        /// <summary>Where the lookout stands, on the highest island of the land around the city.</summary>
        static Vector3 LookoutBase()
        {
            Vector2 spot = TerrainBuilder.LookoutSpot;
            return new Vector3(spot.x, TerrainBuilder.HeightAt(spot.x, spot.y) - 0.6f, spot.y);
        }

        /// <summary>The land around the city, and the lookout modelled with ProBuilder on its highest island.</summary>
        static void BuildLand(Materials materials)
        {
            TerrainBuilder.AddToScene(_terrainData);
            GameObject lookout = LandmarkBuilder.Build(materials.Toon);
            lookout.transform.position = LookoutBase();
            lookout.transform.rotation = Quaternion.Euler(0f, 48f, 0f);
        }

        /// <summary>
        /// A map's own scene (story 118): the city with its traffic and dressing, the land around it and the lookout.
        /// It is loaded on top of the menu's scene for a round, where <see cref="MapLoader"/> hands its city to the
        /// view, and unloaded after: nothing in it is in memory while nobody plays on it.
        /// </summary>
        static void BuildMapScene(GameConfig config, Materials materials, BuildingView[][] buildingPrefabs, string scenePath)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CityRuntime city = BuildCity(config, materials, buildingPrefabs);
            BuildLand(materials);
            var mapObject = new GameObject("Map");
            mapObject.AddComponent<MapScene>().City = city;
            EditorSceneManager.SaveScene(scene, scenePath);
        }

        /// <summary>The first scene: the object that outlives scenes, and the loader that fetches the menu.</summary>
        static void BuildBootScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cameraObject = new GameObject("BootCamera");
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = ArtFactory.Hex("2A254A");
            camera.cullingMask = 0;
            cameraObject.AddComponent<AudioListener>();
            AppSession app = new GameObject("AppSession").AddComponent<AppSession>();
            app.AchievementList = BuildAchievements();

            // The map is chosen on the shared settings before each world is built (story 080).
            app.Config = AssetDatabase.LoadAssetAtPath<GameConfig>(ConfigPath);
            new GameObject("Boot").AddComponent<BootLoader>();
            EditorSceneManager.SaveScene(scene, BootScenePath);
        }

        /// <summary>Everything the training scene needs that the match scene does not.</summary>
        sealed class TrainingAssets
        {
            public GameConfig Config;
            public CourseLayout Course;
            public QuestLine Quests;
            public GameObject SessionPrefab;
            public KitPiece FenceSection;
            public KitPiece FenceAlternate;
            public KitPiece Gate;
            public KitPiece LockedGate;
            public KitPiece Plate;
            public KitPiece LatchPlate;
            public KitPiece Raft;
            public KitPiece Water;
            public KitPiece Checkpoint;
            public KitPiece[] Pickups;
            public IntEventChannel DeviceChanged;
            public IntEventChannel CheckpointReached;
            public IntEventChannel ItemPickedUp;
            public IntEventChannel ItemUsed;
            public IntEventChannel QuestAdvanced;
            public VoidEventChannel TrainingCompleted;
            public VoidEventChannel ProgressSaved;
            public TextEventChannel Toast;
        }

        /// <summary>The city's map definition (story 080): the seed and size the city was always built with, its Ferris wheel and dressing.</summary>
        static MapDefinition BuildCityMap(GameConfig config)
        {
            MapDefinition city = EnsureAsset<MapDefinition>(DataDir + "/MapCity.asset");
            city.Id = "city";
            city.NameKo = "도시";
            city.NameEn = "City";
            city.Layout = MapLayoutKind.City;
            city.Seed = config.CitySeed;
            city.ArenaHalfSize = config.ArenaHalfSize;
            city.FerrisWheel = true;
            city.SceneName = CityMapSceneName;
            EditorUtility.SetDirty(city);
            return city;
        }

        static T EnsureAsset<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }

            EditorUtility.SetDirty(asset);
            return asset;
        }

        static TrainingAssets BuildTrainingAssets(GameConfig config, Materials materials, GameObject sessionPrefab)
        {
            var assets = new TrainingAssets
            {
                Course = BuildCourse(),
                DeviceChanged = EnsureAsset<IntEventChannel>(EventsDir + "/DeviceChanged.asset"),
                CheckpointReached = EnsureAsset<IntEventChannel>(EventsDir + "/CheckpointReached.asset"),
                ItemPickedUp = EnsureAsset<IntEventChannel>(EventsDir + "/ItemPickedUp.asset"),
                ItemUsed = EnsureAsset<IntEventChannel>(EventsDir + "/ItemUsed.asset"),
                QuestAdvanced = EnsureAsset<IntEventChannel>(EventsDir + "/QuestAdvanced.asset"),
                TrainingCompleted = EnsureAsset<VoidEventChannel>(EventsDir + "/TrainingCompleted.asset"),
                ProgressSaved = EnsureAsset<VoidEventChannel>(EventsDir + "/ProgressSaved.asset"),
                Toast = EnsureAsset<TextEventChannel>(EventsDir + "/Toast.asset")
            };

            // The training rules are the match rules with a course on top, so they are copied each time.
            GameConfig trainingConfig = EnsureAsset<GameConfig>(TrainingConfigPath);
            EditorUtility.CopySerialized(config, trainingConfig);
            trainingConfig.Course = assets.Course;
            trainingConfig.Endless = true;
            trainingConfig.TrainingDummy = true;

            // The course has its own snacks; nothing rises from the ground there (story 075).
            trainingConfig.GroundItems = false;

            // The training ground's Ferris wheel only turns (story 078), no sea rises there (story 084) and no
            // one rages (story 086).
            trainingConfig.FerrisWheel = false;
            trainingConfig.SeaZone = false;
            trainingConfig.Rage = false;
            trainingConfig.StartHealth = 80f;
            EditorUtility.SetDirty(trainingConfig);
            assets.Config = trainingConfig;
            assets.Quests = BuildQuests();

            var session = (GameObject)PrefabUtility.InstantiatePrefab(sessionPrefab);
            session.name = "NetSession_Training";
            session.GetComponent<NetSession>().Config = trainingConfig;
            string sessionPath = PrefabsDir + "/NetSession_Training.prefab";
            SavePrefab(session, "NetSession_Training");
            AssetDatabase.ImportAsset(sessionPath, ImportAssetOptions.ForceUpdate);
            assets.SessionPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(sessionPath);
            EditorUtility.SetDirty(assets.SessionPrefab);

            BuildKit(assets, materials);
            AssetDatabase.SaveAssets();
            return assets;
        }

        static DeviceSpec Round(DeviceKind kind, string name, float x, float z, float radius)
        {
            return new DeviceSpec { Kind = kind, Name = name, Position = new Vector2(x, z), HalfSize = new Vector2(radius, radius), Link = -1 };
        }

        static StaticBlocker Fence(float x, float z, float halfX, float halfZ)
        {
            return new StaticBlocker { Center = new Vector2(x, z), HalfSize = new Vector2(halfX, halfZ), Height = 3.4f, Kind = BlockerKind.Fence };
        }

        /// <summary>
        /// The training course, laid over the big park: a fenced yard in three rooms. West room: start,
        /// practice buildings, the dummy and a pressure plate. South-east room, through the plate's gate:
        /// a key and a snack. North-east room, across the water by raft through the locked gate: the trophy.
        /// Checkpoints are listed in the order they are met.
        /// </summary>
        static CourseLayout BuildCourse()
        {
            CourseLayout course = EnsureAsset<CourseLayout>(CoursePath);
            course.Spawns = new[] { new Vector2(82f, 34f), new Vector2(72f, 62f) };
            course.ClosedRoadsX = new[] { 100f };
            course.ClosedRoadsZ = new[] { 60f };
            course.ClearBlocks = new[] { new Vector2Int(6, 5), new Vector2Int(7, 5), new Vector2Int(6, 6), new Vector2Int(7, 6) };
            course.ExtraBuildings = new[]
            {
                new BuildingPlacement(70f, 44f, BuildingSize.Small) { TintIndex = 1 },
                new BuildingPlacement(92f, 66f, BuildingSize.Small) { TintIndex = 3, Variant = 1 },
                new BuildingPlacement(72f, 84f, BuildingSize.Medium) { TintIndex = 2 }
            };
            course.Fences = new[]
            {
                Fence(64f, 60f, 0.5f, 36.5f),
                Fence(136f, 60f, 0.5f, 36.5f),
                Fence(100f, 24f, 36.5f, 0.5f),
                Fence(100f, 96f, 36.5f, 0.5f),
                Fence(100f, 29.25f, 0.5f, 4.75f),
                Fence(100f, 70.75f, 0.5f, 24.75f),
                Fence(102.25f, 55f, 1.75f, 0.5f),
                Fence(125.75f, 55f, 9.75f, 0.5f),
                Fence(110.25f, 65f, 9.75f, 0.5f),
                Fence(133.75f, 65f, 1.75f, 0.5f)
            };

            DeviceSpec plate = Round(DeviceKind.Switch, "plate", 86f, 84f, 3.6f);
            plate.Latch = true;
            var gate = new DeviceSpec { Kind = DeviceKind.Door, Name = "gate", Position = new Vector2(100f, 40f), HalfSize = new Vector2(0.5f, 6f), Link = 1, Speed = 0.8f };
            DeviceSpec key = Round(DeviceKind.Pickup, "key", 128f, 30f, 3.5f);
            key.Item = ItemKind.Key;
            DeviceSpec snack = Round(DeviceKind.Pickup, "snack", 126f, 47f, 3.5f);
            snack.Item = ItemKind.Snack;
            var lockedGate = new DeviceSpec { Kind = DeviceKind.Door, Name = "locked-gate", Position = new Vector2(110f, 55f), HalfSize = new Vector2(6f, 0.5f), Link = -1, Locked = true, Speed = 0.8f };
            var moat = new DeviceSpec { Kind = DeviceKind.Moat, Name = "moat", Position = new Vector2(118f, 60f), HalfSize = new Vector2(17.5f, 4.4f), Link = -1 };
            var raft = new DeviceSpec
            {
                Kind = DeviceKind.Platform, Name = "raft", Position = new Vector2(110f, 60f), HalfSize = new Vector2(4.3f, 4.5f), Link = -1,
                PathEnd = new Vector2(126f, 60f), Speed = 5f, PauseSeconds = 2.5f
            };
            DeviceSpec trophy = Round(DeviceKind.Pickup, "trophy", 129f, 88f, 3.5f);
            trophy.Item = ItemKind.Trophy;

            course.Devices = new[]
            {
                Round(DeviceKind.Checkpoint, "start", 82f, 34f, 4.5f),
                plate,
                gate,
                Round(DeviceKind.Checkpoint, "gate-checkpoint", 110f, 40f, 4.5f),
                key,
                snack,
                lockedGate,
                moat,
                raft,
                Round(DeviceKind.Checkpoint, "far-bank", 129f, 73f, 4.5f),
                trophy
            };
            EditorUtility.SetDirty(course);
            return course;
        }

        static QuestObjective Objective(string text, string english, SimEventKind kind, int count = 1)
        {
            return new QuestObjective { Text = text, TextEnglish = english, Event = kind, Count = count, Item = -1, DeviceValue = -1f, Device = string.Empty };
        }

        static QuestDefinition Quest(string file, string title, string titleEnglish, string hint, string hintEnglish, params QuestObjective[] objectives)
        {
            QuestDefinition quest = EnsureAsset<QuestDefinition>(QuestsDir + "/" + file + ".asset");
            quest.Title = title;
            quest.TitleEnglish = titleEnglish;
            quest.Hint = hint;
            quest.HintEnglish = hintEnglish;
            quest.Objectives = objectives;
            EditorUtility.SetDirty(quest);
            return quest;
        }

        /// <summary>Where the achievement list is saved, for tests.</summary>
        public const string AchievementListPath = AchievementsDir + "/Achievements.asset";

        static AchievementDefinition Achievement(string id, AchievementKind kind, int target, string title, string titleEnglish, string description, string descriptionEnglish)
        {
            AchievementDefinition achievement = EnsureAsset<AchievementDefinition>(AchievementsDir + "/" + id + ".asset");
            achievement.Id = id;
            achievement.Kind = kind;
            achievement.Target = target;
            achievement.Title = title;
            achievement.TitleEnglish = titleEnglish;
            achievement.Description = description;
            achievement.DescriptionEnglish = descriptionEnglish;
            EditorUtility.SetDirty(achievement);
            return achievement;
        }

        /// <summary>The achievements (story 028). The ids are what a store's achievements would be called.</summary>
        static AchievementList BuildAchievements()
        {
            AchievementList list = EnsureAsset<AchievementList>(AchievementListPath);
            list.Items = new[]
            {
                Achievement("first_win", AchievementKind.RoundsWon, 1, "첫 승리", "First Win", "대전에서 한 판 이기기", "Win a round"),
                Achievement("set_winner", AchievementKind.SetsWon, 1, "세트 승자", "Set Winner", "먼저 2판을 이겨 세트 따내기", "Take a set by winning 2 rounds"),
                Achievement("untouched", AchievementKind.PerfectRounds, 1, "흠집 하나 없이", "Not a Scratch", "체력을 잃지 않고 한 판 이기기", "Win a round at full health"),
                Achievement("big_one", AchievementKind.LargeThrowHits, 1, "큰 것 한 방", "The Big One", "큰 건물을 던져 맞히기", "Hit with a large building"),
                Achievement("demolition", AchievementKind.ThrowHits, 25, "철거 전문가", "Demolition Expert", "던진 건물 25번 맞히기", "Land 25 thrown buildings"),
                Achievement("slapper", AchievementKind.Slaps, 20, "따귀 장인", "Slap Artist", "따귀 20번 맞히기", "Land 20 slaps"),
                Achievement("hard_win", AchievementKind.HardWins, 1, "강적 격파", "Giant Slayer", "어려움 난이도의 AI 이기기", "Beat the hard AI in a round"),
                Achievement("graduate", AchievementKind.TrainingFinished, 1, "훈련 수료", "Graduate", "훈련장 끝까지 마치기", "Finish the training ground")
            };
            EditorUtility.SetDirty(list);
            return list;
        }

        static QuestLine BuildQuests()
        {
            QuestObjective hit = Objective("건물을 던져 허수아비 맞히기", "Hit the dummy with a building", SimEventKind.ThrowLanded);
            hit.MustHitOpponent = true;
            QuestObjective pressPlate = Objective("발판 밟기", "Step on the plate", SimEventKind.DeviceChanged);
            pressPlate.Device = "plate";
            pressPlate.DeviceValue = 1f;
            QuestObjective passGate = Objective("열린 문 지나가기", "Go through the open gate", SimEventKind.CheckpointReached);
            passGate.Device = "gate-checkpoint";
            QuestObjective takeKey = Objective("열쇠 줍기", "Pick up the key", SimEventKind.PickupTaken);
            takeKey.Item = (int)ItemKind.Key;
            QuestObjective eatSnack = Objective("간식 먹기", "Eat the snack", SimEventKind.ItemUsed);
            eatSnack.Item = (int)ItemKind.Snack;
            QuestObjective unlock = Objective("잠긴 문 열기", "Open the locked gate", SimEventKind.DeviceChanged);
            unlock.Device = "locked-gate";
            unlock.DeviceValue = 2f;
            QuestObjective cross = Objective("뗏목으로 물 건너기", "Cross the water on the raft", SimEventKind.CheckpointReached);
            cross.Device = "far-bank";
            QuestObjective takeTrophy = Objective("트로피 줍기", "Pick up the trophy", SimEventKind.PickupTaken);
            takeTrophy.Item = (int)ItemKind.Trophy;

            QuestLine line = EnsureAsset<QuestLine>(QuestsDir + "/TrainingQuests.asset");
            line.Quests = new[]
            {
                Quest("Quest1_WarmUp", "몸 풀기", "Warm Up", "{Jump} 점프  ·  {Dash} 대시", "{Jump} Jump  ·  {Dash} Dash",
                    Objective("점프하기", "Jump", SimEventKind.Jumped, 3), Objective("대시하기", "Dash", SimEventKind.Dashed, 2)),
                Quest("Quest2_Fight", "던지고 때리기", "Throw and Slap", "{Action} 건물을 뽑아 던지고, 가까이서는 때려요", "{Action} Pull up a building and throw it; up close, slap",
                    hit, Objective("허수아비 때리기", "Slap the dummy", SimEventKind.Slapped)),
                Quest("Quest3_Gate", "발판과 문", "Plate and Gate", "북쪽 발판을 밟으면 동쪽 문이 열려요", "The plate to the north opens the gate to the east",
                    pressPlate, passGate),
                Quest("Quest4_Items", "줍고 쓰기", "Pick Up and Use", "{UseItem} 간식을 먹으면 체력이 돌아와요", "{UseItem} Eating a snack restores health",
                    takeKey, eatSnack),
                Quest("Quest5_Water", "물 건너기", "Across the Water", "열쇠를 들고 잠긴 문으로. 뗏목이 오면 올라타요", "Take the key to the locked gate. Board the raft when it comes",
                    unlock, cross),
                Quest("Quest6_Finish", "마무리", "Finish", "대관람차 옆의 트로피를 주우세요", "Pick up the trophy beside the Ferris wheel",
                    takeTrophy)
            };
            EditorUtility.SetDirty(line);
            return line;
        }

        static KitPiece SaveKit(GameObject root, string name)
        {
            return SavePrefab(root, "Kit/" + name).GetComponent<KitPiece>();
        }

        /// <summary>Saves a prefab variant: an instance of the base piece with a few values changed.</summary>
        static KitPiece KitVariant(KitPiece basePiece, string name, Action<KitPiece> change)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(basePiece.gameObject);
            instance.name = name;
            change(instance.GetComponent<KitPiece>());
            return SaveKit(instance, name);
        }

        /// <summary>
        /// The course-building kit. Each piece is a small prefab; the pieces that come in two kinds (plain
        /// and striped fence, gate and locked gate, hold and latch plate, the three items) are prefab
        /// variants of one base, so a change to the base reaches all of them.
        /// </summary>
        static void BuildKit(TrainingAssets assets, Materials materials)
        {
            var fence = new GameObject("Kit_FenceSection");
            KitPiece fencePiece = fence.AddComponent<KitPiece>();
            fencePiece.Indicator = AddMesh(fence, SaveMesh(ArtFactory.BuildFenceSection()), materials.Toon);
            assets.FenceSection = SaveKit(fence, "Kit_FenceSection");
            assets.FenceAlternate = KitVariant(assets.FenceSection, "Kit_FenceSection_Striped", piece => piece.IdleColor = ArtFactory.Hex("FF9E9E"));

            var gate = new GameObject("Kit_Gate");
            GameObject leaf = Part("Leaf", gate.transform, Vector3.zero, SaveMesh(ArtFactory.BuildKitBlock("KitGateLeaf", "8FA3C8")), materials.Toon);
            Mesh postMesh = SaveMesh(ArtFactory.BuildGatePost());
            GameObject postA = Part("PostA", gate.transform, Vector3.zero, postMesh, materials.Toon);
            GameObject postB = Part("PostB", gate.transform, Vector3.zero, postMesh, materials.Toon);
            GameObject padlock = Part("Lock", gate.transform, new Vector3(0f, 3.2f, 0f), SaveMesh(ArtFactory.BuildPadlock()), materials.Toon);
            padlock.SetActive(false);
            KitPiece gatePiece = gate.AddComponent<KitPiece>();
            gatePiece.Moving = leaf.transform;
            gatePiece.Ends = new[] { postA.transform, postB.transform };
            gatePiece.Indicator = leaf.GetComponent<MeshRenderer>();
            gatePiece.LockMark = padlock;
            gatePiece.ActiveColor = ArtFactory.Hex("A8F0C0");
            assets.Gate = SaveKit(gate, "Kit_Gate");
            assets.LockedGate = KitVariant(assets.Gate, "Kit_Gate_Locked", piece =>
            {
                piece.IdleColor = ArtFactory.Hex("FFD9A0");
                piece.LockMark.SetActive(true);
            });

            var plate = new GameObject("Kit_Plate");
            Part("Base", plate.transform, Vector3.zero, SaveMesh(ArtFactory.BuildPlateBase()), materials.Toon);
            GameObject top = Part("Top", plate.transform, Vector3.zero, SaveMesh(ArtFactory.BuildPlateTop()), materials.Toon);
            KitPiece platePiece = plate.AddComponent<KitPiece>();
            platePiece.Moving = top.transform;
            platePiece.Indicator = top.GetComponent<MeshRenderer>();
            platePiece.IdleColor = ArtFactory.Hex("FFE08A");
            platePiece.ActiveColor = ArtFactory.Hex("7FE0A0");
            platePiece.Travel = 0.28f;
            assets.Plate = SaveKit(plate, "Kit_Plate");
            assets.LatchPlate = KitVariant(assets.Plate, "Kit_Plate_Latch", piece => piece.IdleColor = ArtFactory.Hex("FF9E9E"));

            var raft = new GameObject("Kit_Raft");
            raft.AddComponent<KitPiece>();
            AddMesh(raft, SaveMesh(ArtFactory.BuildKitBlock("KitRaft", "B98A5A")), materials.Toon);
            assets.Raft = SaveKit(raft, "Kit_Raft");

            var water = new GameObject("Kit_Water");
            water.AddComponent<KitPiece>();
            MeshRenderer waterRenderer = AddMesh(water, SaveMesh(ArtFactory.BuildWater()), materials.ToonFlat);
            waterRenderer.shadowCastingMode = ShadowCastingMode.Off;
            assets.Water = SaveKit(water, "Kit_Water");

            var checkpoint = new GameObject("Kit_Checkpoint");
            AddMesh(checkpoint, SaveMesh(ArtFactory.BuildCheckpointPole()), materials.Toon);
            GameObject flag = Part("Flag", checkpoint.transform, new Vector3(0.15f, 6.9f, 0f), SaveMesh(ArtFactory.BuildCheckpointFlag()), materials.Toon);
            KitPiece checkpointPiece = checkpoint.AddComponent<KitPiece>();
            checkpointPiece.Indicator = flag.GetComponent<MeshRenderer>();
            checkpointPiece.ActiveColor = ArtFactory.Hex("6FE08A");
            assets.Checkpoint = SaveKit(checkpoint, "Kit_Checkpoint");

            var pickup = new GameObject("Kit_Pickup");
            // Clear of every ground layer: at 0.14 it lay in the pavement's own plane and z-fought (story 036).
            MeshRenderer ringRenderer = Part("Ring", pickup.transform, new Vector3(0f, PickupRingHeight, 0f), SaveMesh(ArtFactory.BuildPickupRing()), materials.ToonFlat).GetComponent<MeshRenderer>();
            ringRenderer.shadowCastingMode = ShadowCastingMode.Off;
            GameObject item = Part("Item", pickup.transform, new Vector3(0f, 2.8f, 0f), SaveMesh(ArtFactory.BuildItemKey()), materials.Toon);
            KitPiece pickupPiece = pickup.AddComponent<KitPiece>();
            pickupPiece.Moving = item.transform;
            pickupPiece.SpinSpeed = 110f;
            KitPiece keyPiece = SaveKit(pickup, "Kit_Pickup");
            // The course's snack is a match's small one: the donut (story 127).
            Mesh snackMesh = SaveMesh(PropModels.Load(GroundItemsView.SnackModels[0]));
            Mesh trophyMesh = SaveMesh(ArtFactory.BuildItemTrophy());
            KitPiece snackPiece = KitVariant(keyPiece, "Kit_Pickup_Snack", piece => piece.Moving.GetComponent<MeshFilter>().sharedMesh = snackMesh);
            KitPiece trophyPiece = KitVariant(keyPiece, "Kit_Pickup_Trophy", piece =>
            {
                piece.Moving.GetComponent<MeshFilter>().sharedMesh = trophyMesh;
                piece.Moving.localScale = new Vector3(1.4f, 1.4f, 1.4f);
            });
            assets.Pickups = new[] { keyPiece, snackPiece, trophyPiece };
        }

        /// <summary>The post-processing look: soft bloom on bright lights, a light vignette, a little colour.</summary>
        static VolumeProfile BuildPostProfile()
        {
            const string path = DataDir + "/PostProfile.asset";
            AssetDatabase.DeleteAsset(path);
            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            Bloom bloom = profile.Add<Bloom>(false);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.7f);
            bloom.scatter.Override(0.62f);

            Vignette vignette = profile.Add<Vignette>(false);
            vignette.intensity.Override(0.13f);
            vignette.smoothness.Override(0.45f);

            // The pipeline's default profile tone-maps; this game's flat pastel colours must stay as authored.
            Tonemapping tonemapping = profile.Add<Tonemapping>(false);
            tonemapping.mode.Override(TonemappingMode.None);

            MotionBlur motionBlur = profile.Add<MotionBlur>(false);
            motionBlur.intensity.Override(0f);

            ColorAdjustments color = profile.Add<ColorAdjustments>(false);
            color.contrast.Override(5f);
            color.saturation.Override(7f);

            foreach (VolumeComponent component in profile.components)
            {
                component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(component, profile);
            }

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        static void ConfigurePlayer()
        {
            PlayerSettings.productName = ProductName;
            PlayerSettings.companyName = "Skyline Squabble Team";
            PlayerSettings.bundleVersion = GameVersion;
            Texture2D icon = IconBuilder.Build(IconPath);
            PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            PlayerSettings.runInBackground = true;
            PlayerSettings.visibleInBackground = true;
            PlayerSettings.forceSingleInstance = false;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultIsNativeResolution = false;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;

            for (int level = 0; level < QualitySettings.names.Length; level++)
            {
                if (QualitySettings.GetRenderPipelineAssetAt(level) is UniversalRenderPipelineAsset pipeline)
                {
                    pipeline.shadowDistance = 150f;
                    pipeline.msaaSampleCount = 4;

                    // No shader of the game reads the picture or the depth behind what it draws, so neither is
                    // copied out every frame for nobody (measured 2026-12-07).
                    pipeline.supportsCameraOpaqueTexture = false;
                    pipeline.supportsCameraDepthTexture = false;
                    EditorUtility.SetDirty(pipeline);
                }
            }

            ConfigureRenderers();
        }

        /// <summary>
        /// Sets up every renderer for the toon shader: the outlines of all models are drawn together after their
        /// lit passes (the shader's "ToonOutline" pass, see the shader), and the screen-space ambient occlusion,
        /// which the toon shader never reads but which drew the whole scene once more for its normals, is off.
        /// </summary>
        static void ConfigureRenderers()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets/Settings" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                RenderObjects outline = null;
                foreach (ScriptableRendererFeature feature in data.rendererFeatures)
                {
                    if (feature == null)
                    {
                        continue;
                    }

                    if (feature.GetType().Name == "ScreenSpaceAmbientOcclusion")
                    {
                        feature.SetActive(false);
                        EditorUtility.SetDirty(feature);
                    }
                    else if (feature is RenderObjects found && feature.name == GraphicsQuality.OutlinePass)
                    {
                        outline = found;
                    }
                }

                if (outline == null)
                {
                    outline = ScriptableObject.CreateInstance<RenderObjects>();
                    outline.name = GraphicsQuality.OutlinePass;
                    AssetDatabase.AddObjectToAsset(outline, data);
                    data.rendererFeatures.Add(outline);
                }

                outline.settings.passTag = GraphicsQuality.OutlinePass;
                outline.settings.Event = RenderPassEvent.AfterRenderingOpaques;
                outline.settings.filterSettings.RenderQueueType = RenderQueueType.Opaque;
                outline.settings.filterSettings.LayerMask = ~0;
                outline.settings.filterSettings.PassNames = new[] { GraphicsQuality.OutlinePass };
                outline.settings.overrideMode = RenderObjects.RenderObjectsSettings.OverrideMaterialMode.None;
                outline.settings.overrideDepthState = false;
                outline.settings.cameraSettings.overrideCamera = false;
                outline.SetActive(true);
                EditorUtility.SetDirty(outline);

                // The renderer keeps each feature's id beside the list; it rebuilds the ids when the counts differ.
                typeof(ScriptableRendererData).GetMethod("ValidateRendererFeatures", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(data, null);
                data.SetDirty();
                EditorUtility.SetDirty(data);
                Debug.Log("[ProjectBuilder] renderer " + path + ": " + data.rendererFeatures.Count + " features, outline pass set");
            }

            AssetDatabase.SaveAssets();
        }
    }
}
