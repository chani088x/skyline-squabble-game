using System;
using System.Collections.Generic;
using SkylineSquabble.Presentation;
using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.EditorTools
{
    /// <summary>The bones and parts of one rigged monster, ready to be made into a prefab.</summary>
    public struct MonsterRig
    {
        /// <summary>The model's root: the armature, with the body bone and the two foot bones under it.</summary>
        public GameObject Root;
        public Transform Body;
        public Transform ArmLeft;
        public Transform ArmRight;

        /// <summary>The step bones the walk moves; each foot mesh rides one.</summary>
        public Transform StepLeft;
        public Transform StepRight;
        public Transform[] Eyes;
        public Transform HatSocket;
    }

    /// <summary>
    /// The monsters modeled, rigged and animated in Blender (<c>tools/blender/monsters.py</c>, source
    /// file <c>art/monsters/monsters.blend</c>). Each FBX holds an armature whose bones the game moves
    /// (Body, ArmLeft, ArmRight, FootLeft/StepLeft, FootRight/StepRight, HatSocket), the mesh parts
    /// riding those bones, and every animation clip. Every monster shares the bone names, so one set
    /// of clips drives them all.
    /// </summary>
    public static class MonsterModels
    {
        /// <summary>Where the exported monster FBX files live.</summary>
        public const string Folder = "Assets/Game/Art/Monsters";

        /// <summary>The model whose clips the shared Animator controller uses.</summary>
        public const string ClipSource = "Mungchi";

        /// <summary>
        /// Every clip the controller uses: whether it loops, and the animation events it fires, at a
        /// share of the clip's length. Names match the actions in the Blender file.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, (bool Loop, (string Function, float Phase)[] Events)> Clips =
            new Dictionary<string, (bool, (string, float)[])>
            {
                ["Idle"] = (true, new (string, float)[0]),
                ["WalkForward"] = (true, Footsteps()),
                ["WalkBack"] = (true, Footsteps()),
                ["StrafeLeft"] = (true, Footsteps()),
                ["StrafeRight"] = (true, Footsteps()),
                ["Dash"] = (true, new (string, float)[0]),
                ["Heave"] = (true, new (string, float)[0]),
                ["Stunned"] = (true, new (string, float)[0]),
                ["Airborne"] = (true, new (string, float)[0]),
                ["CelebrateHop"] = (true, new (string, float)[0]),
                ["CelebrateSpin"] = (true, new (string, float)[0]),
                ["CelebrateSway"] = (true, new (string, float)[0]),
                ["Roar"] = (false, new (string, float)[0]),
                ["ArmsGrab"] = (true, new (string, float)[0]),
                ["ArmsCarry"] = (true, new (string, float)[0]),
                // Story 095: the game strikes on the press, so each blow lands in its first twentieth of a
                // second (slap 0.05 s of 0.45, throw 0.05 s of 0.5; see tools/blender/monsters.py).
                ["Slap"] = (false, new[] { (MonsterView.SlapImpactEvent, 0.05f / 0.45f) }),
                ["HammerSwing"] = (false, new (string, float)[0]),
                ["Throw"] = (false, new[] { (MonsterView.ThrowReleaseEvent, 0.05f / 0.5f) }),
                ["TankShot"] = (false, new (string, float)[0]),
                ["HitFront"] = (false, new (string, float)[0]),
                ["HitBack"] = (false, new (string, float)[0])
            };

        /// <summary>Bone paths (from the model root) a clip may move, and what it may move on each.</summary>
        static readonly Dictionary<string, string[]> Animated = new Dictionary<string, string[]>
        {
            ["Body"] = new[] { "m_LocalPosition", "m_LocalRotation", "localEulerAngles", "m_LocalScale" },
            ["Body/ArmLeft"] = new[] { "m_LocalRotation", "localEulerAngles" },
            ["Body/ArmRight"] = new[] { "m_LocalRotation", "localEulerAngles" },
            ["FootLeft/StepLeft"] = new[] { "m_LocalPosition" },
            ["FootRight/StepRight"] = new[] { "m_LocalPosition" }
        };

        static (string, float)[] Footsteps()
        {
            return new[] { (MonsterView.FootstepEvent, 0.49f), (MonsterView.FootstepEvent, 0.98f) };
        }

        /// <summary>The FBX file of the monster called <paramref name="name"/>.</summary>
        public static string PathOf(string name)
        {
            return Folder + "/" + name + ".fbx";
        }

        /// <summary>The clip called <paramref name="clipName"/> from the shared clip source.</summary>
        public static AnimationClip Clip(string clipName)
        {
            string path = PathOf(ClipSource);
            foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is AnimationClip clip && clip.name == clipName)
                {
                    return clip;
                }
            }

            throw new InvalidOperationException(path + " has no clip called " + clipName + ". Export it with tools/blender/monsters.py.");
        }

        /// <summary>
        /// A scene copy of the monster <paramref name="name"/>'s model: its bones, and its parts drawn
        /// with <paramref name="material"/> using meshes that carry the outline normals, each passed
        /// through <paramref name="save"/> so they live as assets. Throws when a bone or part is missing,
        /// so a broken export stops the build instead of shipping a monster without arms.
        /// </summary>
        public static MonsterRig Instantiate(string name, string objectName, Material material, Func<Mesh, Mesh> save)
        {
            string path = PathOf(name);
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null)
            {
                throw new InvalidOperationException("No monster model at " + path + ". Export it with tools/blender/monsters.py.");
            }

            GameObject root = UnityEngine.Object.Instantiate(model);
            root.name = objectName;
            var prepared = new Dictionary<Mesh, Mesh>();
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh source = filter.sharedMesh;
                if (!prepared.TryGetValue(source, out Mesh mesh))
                {
                    mesh = save(Prepare(source, PartMeshName(name, filter.name), SkinColoursOf(name)));
                    prepared[source] = mesh;
                }

                filter.sharedMesh = mesh;
                filter.GetComponent<MeshRenderer>().sharedMaterials = new[] { material };
            }

            var eyes = new List<Transform>();
            for (Transform eye = root.transform.FindDeep(name + "_Eye0"); eye != null; eye = root.transform.FindDeep(name + "_Eye" + eyes.Count))
            {
                eyes.Add(eye);
            }

            var rig = new MonsterRig
            {
                Root = root,
                Body = Bone(root, "Body", path),
                ArmLeft = Bone(root, "ArmLeft", path),
                ArmRight = Bone(root, "ArmRight", path),
                StepLeft = Bone(root, "StepLeft", path),
                StepRight = Bone(root, "StepRight", path),
                Eyes = eyes.Count > 0 ? eyes.ToArray() : throw new InvalidOperationException(path + " has no eyes."),
                HatSocket = Bone(root, "HatSocket", path)
            };

            // Unity poses an animated model in the first frame of its first clip. Every curve the clips
            // keep has its rest at zero, unturned or unscaled, so put those bones back at rest.
            rig.Root.transform.localRotation = Quaternion.identity;
            rig.Body.localPosition = Vector3.zero;
            rig.Body.localRotation = Quaternion.identity;
            rig.Body.localScale = Vector3.one;
            rig.ArmLeft.localRotation = Quaternion.identity;
            rig.ArmRight.localRotation = Quaternion.identity;
            rig.StepLeft.localPosition = Vector3.zero;
            rig.StepRight.localPosition = Vector3.zero;
            return rig;
        }

        /// <summary>The asset name for a part's mesh: arms, feet and eyes share one mesh each.</summary>
        static string PartMeshName(string monster, string partObject)
        {
            string part = partObject.StartsWith(monster + "_", StringComparison.Ordinal) ? partObject.Substring(monster.Length + 1) : partObject;
            if (part.StartsWith("Arm", StringComparison.Ordinal))
            {
                return monster + "_Arm";
            }

            if (part.StartsWith("Foot", StringComparison.Ordinal))
            {
                return monster + "_Foot";
            }

            return part.StartsWith("Eye", StringComparison.Ordinal) ? monster + "_Eye" : monster + "_" + part;
        }

        /// <summary>
        /// The colours each monster's skin is painted with in <c>tools/blender/monsters.py</c>: skin,
        /// belly, feet and (Todol) back spikes. Vertices in these colours take a player's colour in a
        /// game (2026-11-28 improvements, phase 3); eyes, cheeks, horns and mouth keep theirs.
        /// </summary>
        static readonly Dictionary<string, Color32[]> SkinColours = new Dictionary<string, Color32[]>
        {
            ["Mungchi"] = new[] { Hex(0xFF9EC4), Hex(0xFFE3EE), Hex(0xE97AA8) },
            ["Todol"] = new[] { Hex(0x7FE0C3), Hex(0xDFFBF0), Hex(0x3FA98F), Hex(0x56BFA3) },
            // Story 047. Joreumi's lids are skin too; its horns, arms and blush keep their colours.
            ["Joreumi"] = new[] { Hex(0xFFD96B), Hex(0xFFF0B8), Hex(0xF5C94E) },
            ["Suyeomi"] = new[] { Hex(0x8EB8FF), Hex(0xC9DEFF), Hex(0x6B95E8) }
        };

        /// <summary>The colour the monster's skin is modelled in: what a player's colour replaces.</summary>
        public static Color SkinOf(string name)
        {
            return SkinColours.TryGetValue(name, out Color32[] colours) ? (Color)colours[0] : Color.white;
        }

        /// <summary>Vertex colours read back from the export may be a step or two off what was painted.</summary>
        const int SkinColourTolerance = 6;

        static Color32 Hex(int rgb)
        {
            return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        }

        static Color32[] SkinColoursOf(string name)
        {
            return SkinColours.TryGetValue(name, out Color32[] colours) ? colours : Array.Empty<Color32>();
        }

        /// <summary>True when a vertex colour is one of the skin colours.</summary>
        public static bool IsSkin(Color32 colour, Color32[] skin)
        {
            foreach (Color32 painted in skin)
            {
                if (Mathf.Abs(colour.r - painted.r) <= SkinColourTolerance && Mathf.Abs(colour.g - painted.g) <= SkinColourTolerance && Mathf.Abs(colour.b - painted.b) <= SkinColourTolerance)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// A copy of an imported mesh as one submesh with vertex colours, outline normals in UV 1, and
        /// in UV 2 a mark (x = 1) on the vertices in <paramref name="skin"/> colours. With
        /// <paramref name="keepParts"/> the submeshes stay apart, one per material, and UV 0 is kept:
        /// a lobby shop's sign is a part of its own, mapped onto a picture (story 053).
        /// </summary>
        public static Mesh Prepare(Mesh source, string name, Color32[] skin = null, bool keepParts = false)
        {
            Vector3[] vertices = source.vertices;
            Vector3[] normals = source.normals;
            Color32[] colours = source.colors32;
            if (colours.Length != vertices.Length)
            {
                throw new InvalidOperationException(source.name + " has no vertex colours; the toon shader would draw it black.");
            }

            var triangles = new List<int>();
            for (int i = 0; i < source.subMeshCount; i++)
            {
                triangles.AddRange(source.GetTriangles(i));
            }

            var mesh = new Mesh { name = name, indexFormat = source.indexFormat };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colours);
            mesh.SetUVs(1, MeshBuilder.OutlineNormals(vertices, normals));
            var marks = new Vector2[colours.Length];
            for (int i = 0; i < colours.Length; i++)
            {
                marks[i] = new Vector2(skin != null && IsSkin(colours[i], skin) ? 1f : 0f, 0f);
            }

            mesh.SetUVs(2, marks);
            if (keepParts && source.subMeshCount > 1)
            {
                var uv = new List<Vector2>();
                source.GetUVs(0, uv);
                if (uv.Count == vertices.Length)
                {
                    mesh.SetUVs(0, uv);
                }

                mesh.subMeshCount = source.subMeshCount;
                for (int i = 0; i < source.subMeshCount; i++)
                {
                    mesh.SetTriangles(source.GetTriangles(i), i);
                }
            }
            else
            {
                mesh.SetTriangles(triangles, 0);
            }

            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>True when a clip may keep a curve: only what the game's clips have always moved.</summary>
        public static bool KeepsCurve(string clipName, string path, string property)
        {
            bool armsOnly = clipName.StartsWith("Arms", StringComparison.Ordinal);
            if (armsOnly && !path.StartsWith("Body/Arm", StringComparison.Ordinal))
            {
                return false;
            }

            if (!Animated.TryGetValue(path, out string[] properties))
            {
                return false;
            }

            foreach (string allowed in properties)
            {
                if (property.StartsWith(allowed, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The clip name a take from Blender's FBX ("Mungchi_Rig|Idle") is known by.</summary>
        public static string ClipNameOf(string takeName)
        {
            int bar = takeName.LastIndexOf('|');
            return bar >= 0 ? takeName.Substring(bar + 1) : takeName;
        }

        static Transform Bone(GameObject root, string name, string path)
        {
            Transform bone = root.transform.FindDeep(name);
            if (bone == null)
            {
                throw new InvalidOperationException(path + " has no bone called " + name + ".");
            }

            return bone;
        }

        static Transform FindDeep(this Transform parent, string name)
        {
            foreach (Transform child in parent)
            {
                if (child.name == name)
                {
                    return child;
                }

                Transform found = child.FindDeep(name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// Import settings for the monster FBX files: meshes and bones as modeled, the clips named after
    /// the Blender actions with their loop flags and events, and only the curves the game animates.
    /// </summary>
    public sealed class MonsterModelImport : AssetPostprocessor
    {
        bool IsMonster => assetPath.StartsWith(MonsterModels.Folder + "/", StringComparison.Ordinal);

        /// <summary>Raise when these settings change, so Unity imports the monsters again.</summary>
        public override uint GetVersion()
        {
            return 3;
        }

        void OnPreprocessModel()
        {
            if (!IsMonster)
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;
            importer.preserveHierarchy = false;
            importer.isReadable = true;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.importBlendShapes = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
            importer.importConstraints = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.generateSecondaryUV = false;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            importer.importAnimation = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
        }

        void OnPreprocessAnimation()
        {
            if (!IsMonster)
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                clip.name = MonsterModels.ClipNameOf(clip.takeName);
                if (!MonsterModels.Clips.TryGetValue(clip.name, out (bool Loop, (string Function, float Phase)[] Events) settings))
                {
                    continue;
                }

                clip.loopTime = settings.Loop;
                var events = new AnimationEvent[settings.Events.Length];
                for (int i = 0; i < events.Length; i++)
                {
                    events[i] = new AnimationEvent { functionName = settings.Events[i].Function, time = settings.Events[i].Phase };
                }

                clip.events = events;
            }

            importer.clipAnimations = clips;
        }

        void OnPostprocessAnimation(GameObject root, AnimationClip clip)
        {
            if (!IsMonster)
            {
                return;
            }

            // Blender bakes every bone into every clip. The game's clips only ever moved the body, the
            // arms' turn and the steps: anything else would pin the arms and hat of one monster to the
            // other's places, since both play the same clips.
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            {
                if (!MonsterModels.KeepsCurve(clip.name, binding.path, binding.propertyName))
                {
                    AnimationUtility.SetEditorCurve(clip, binding, null);
                }
            }
        }
    }
}
