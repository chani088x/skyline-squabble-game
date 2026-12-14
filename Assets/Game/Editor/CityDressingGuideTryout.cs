using System.IO;
using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// Story 061, a one-off: follows docs/city-dressing-guide.md's "Make a new piece (a bench)" step by step
    /// on a copy of the dressing (the real prefab is the team's), checks the bench, builds the city with it
    /// the way the game does and renders the result. Everything it makes is deleted at the end.
    /// Run: Unity -batchmode -quit -executeMethod SkylineSquabble.EditorTools.CityDressingGuideTryout.Run
    /// </summary>
    public static class CityDressingGuideTryout
    {
        const string TryDir = "Assets/GuideTryout";
        const string BenchPrefab = CityDressingBaker.DecorDir + "/Bench.prefab";
        const string Out = "production/qa/evidence/story-061-city-dressing/guide-tryout";
        static readonly Color Wood = new Color32(0xC9, 0x8B, 0x5B, 0xFF);
        static readonly Color Iron = new Color32(0x4A, 0x4F, 0x63, 0xFF);

        public static void Run()
        {
            Directory.CreateDirectory(Out);
            AssetDatabase.CreateFolder("Assets", "GuideTryout");
            try
            {
                Follow();
            }
            finally
            {
                AssetDatabase.DeleteAsset(BenchPrefab);
                AssetDatabase.DeleteAsset(TryDir);
                AssetDatabase.Refresh();
            }
        }

        static void Follow()
        {
            // 1. The bench's model: pivot on the ground, in metres, coloured with vertex colours, readable.
            var shape = new MeshBuilder();
            shape.AddBox(new Vector3(0f, 0.45f, 0f), new Vector3(1.8f, 0.08f, 0.5f), Wood);
            shape.AddBox(new Vector3(0f, 0.8f, -0.24f), new Vector3(1.8f, 0.36f, 0.06f), Wood);
            foreach (float x in new[] { -0.75f, 0.75f })
            {
                shape.AddBox(new Vector3(x, 0.22f, 0f), new Vector3(0.08f, 0.44f, 0.44f), Iron);
                shape.AddBox(new Vector3(x, 0.7f, -0.24f), new Vector3(0.08f, 0.5f, 0.06f), Iron);
            }

            Mesh mesh = shape.ToMesh("Bench");
            AssetDatabase.CreateAsset(mesh, TryDir + "/Bench.asset");
            Log("1. bench model saved, readable: " + mesh.isReadable + ", vertex colours: " + (mesh.colors32.Length == mesh.vertexCount));

            // 2-4. An object with the model, the outlined toon material, no collider.
            Material toon = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Generated/Materials/Toon.mat");
            var bench = new GameObject("Bench");
            bench.AddComponent<MeshFilter>().sharedMesh = mesh;
            bench.AddComponent<MeshRenderer>().sharedMaterial = toon;

            // 5. Made a prefab in Decor.
            GameObject benchPrefab = PrefabUtility.SaveAsPrefabAsset(bench, BenchPrefab);
            Object.DestroyImmediate(bench);
            Log("5. " + BenchPrefab + " made");

            // 6. Placed in a copy of the dressing, in the plaza's block, facing the fountain from its east side.
            string copyPath = TryDir + "/CityDressing.prefab";
            AssetDatabase.CopyAsset(CityDressingBaker.PrefabPath, copyPath);
            GameObject contents = PrefabUtility.LoadPrefabContents(copyPath);
            Transform block = FindBlock(contents.transform, "Plaza");
            string blockPath = block.parent.name + "/" + block.name;
            var placed = (GameObject)PrefabUtility.InstantiatePrefab(benchPrefab, block);
            placed.transform.SetLocalPositionAndRotation(new Vector3(8.5f, 0.2f, -1.5f), Quaternion.Euler(0f, 90f, 0f));
            PrefabUtility.SaveAsPrefabAsset(contents, copyPath);
            PrefabUtility.UnloadPrefabContents(contents);
            GameObject copy = AssetDatabase.LoadAssetAtPath<GameObject>(copyPath);
            Log("6. bench placed in " + blockPath + "; the check finds " + CityDressingBaker.Check(copy).Count + " pieces in the way");

            // The same bench dropped on a building lot is caught.
            contents = PrefabUtility.LoadPrefabContents(copyPath);
            Transform misplaced = contents.GetComponentInChildren<CityDressing>().transform.Find(blockPath + "/Bench");
            var lot = AssetDatabase.LoadAssetAtPath<SkylineSquabble.Gameplay.GameConfig>("Assets/Game/Data/GameConfig.asset").BuildLayout()[0];
            misplaced.position = new Vector3(lot.Position.x, 0.2f, lot.Position.y);
            PrefabUtility.SaveAsPrefabAsset(contents, TryDir + "/Misplaced.prefab");
            PrefabUtility.UnloadPrefabContents(contents);
            foreach (string problem in CityDressingBaker.Check(AssetDatabase.LoadAssetAtPath<GameObject>(TryDir + "/Misplaced.prefab")))
            {
                Log("   on a building lot: " + problem);
            }

            // 7. "Check it in the game": the main scene's city built with the copy, as the lobby bake builds it.
            EditorSceneManager.OpenScene(ProjectBuilder.CityMapScenePath, OpenSceneMode.Single);
            CityRuntime city = Object.FindFirstObjectByType<CityRuntime>();
            Object.DestroyImmediate(city.Dressing.gameObject);
            var dressing = (GameObject)PrefabUtility.InstantiatePrefab(copy, city.transform);
            city.Dressing = dressing.transform;
            city.LookOnly = true;
            city.ClearArea = Rect.zero;
            city.Build();
            MeshRenderer benchRenderer = dressing.GetComponentsInChildren<MeshRenderer>(true)[0];
            foreach (MeshRenderer renderer in dressing.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.name == "Bench")
                {
                    benchRenderer = renderer;
                }
            }

            Log("7. built: the bench was merged into its area's mesh: " + !benchRenderer.enabled);
            Camera camera = Camera.main;
            Vector3 eye = new Vector3(14f, 3.2f, 4f);
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(8.5f, 0.6f, -1.5f) - eye));
            Render(camera, Out + "/bench-in-the-plaza.png");
            eye = new Vector3(30f, 22f, 26f);
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(6f, 0f, -1f) - eye));
            Render(camera, Out + "/bench-in-the-plaza-wide.png");
        }

        static Transform FindBlock(Transform root, string district)
        {
            Transform group = root.Find(district);
            return group.GetChild(0);
        }

        static void Render(Camera camera, string path)
        {
            var target = new RenderTexture(1280, 720, 24);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            var picture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            picture.Apply();
            File.WriteAllBytes(path, picture.EncodeToPNG());
            RenderTexture.active = null;
            camera.targetTexture = null;
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(picture);
            Log("   rendered " + path);
        }

        static void Log(string line)
        {
            Debug.Log("[GuideTryout] " + line);
        }
    }
}
