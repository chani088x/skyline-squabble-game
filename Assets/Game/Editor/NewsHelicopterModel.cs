using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// The news helicopter's model (story 132): "Low Poly Helicopter" by antonmoek, CC Attribution
    /// (https://sketchfab.com/3d-models/low-poly-helicopter-5bbed2de9baa4a13a7faa72653b78b64), the one our teammate's
    /// helicopter camera flew. The file and its palette picture are kept as downloaded in <see cref="Folder"/>;
    /// what the game draws is prepared from them here, every time the project content is built: turned nose
    /// forward, scaled to <see cref="Length"/>, the palette's colours moved onto the vertices (so it is drawn with
    /// the game's one toon material and no texture), the body's parts joined, and each rotor cut out about its own
    /// middle. The changes are listed in THIRD-PARTY-NOTICES.md, as the licence asks.
    /// </summary>
    public static class NewsHelicopterModel
    {
        /// <summary>Where the downloaded files are kept, unchanged.</summary>
        public const string Folder = "Assets/ThirdParty/Antonmoek/LowPolyHelicopter";

        /// <summary>The model, and the picture its faces take their colours from.</summary>
        public const string ModelPath = Folder + "/Helicopter.fbx";
        public const string PalettePath = Folder + "/Palette.png";

        /// <summary>The file's own names: the big rotor on top, and the small one on the tail.</summary>
        public const string MainRotorPart = "Propeller_2";
        public const string TailRotorPart = "Propeller";

        /// <summary>Nose to tail, in metres: a toy among monsters, seen from a hundred metres off.</summary>
        public const float Length = 18f;

        // The camera pod hangs this far behind the nose's tip, its middle this far under the belly there.
        const float PodBehindNose = 3.4f;
        const float PodUnderBelly = 0.3f;

        // The belly is looked for this close to the centre line (the skids are farther out) and to the pod's place.
        const float BellyAcross = 0.7f;
        const float BellyAlong = 1.2f;

        /// <summary>The helicopter as the game draws it. The meshes are new each time and the caller's to keep or destroy.</summary>
        public sealed class Parts
        {
            /// <summary>Everything that does not turn, nose along +z, its middle (front to back, side to side, top to bottom) at the pivot.</summary>
            public Mesh Body;

            /// <summary>The rotors, each about its own middle.</summary>
            public Mesh MainRotor;
            public Mesh TailRotor;

            /// <summary>Where each rotor's middle is on the body, and the axis it turns about.</summary>
            public Vector3 MainHub;
            public Vector3 TailHub;
            public Vector3 MainAxis;
            public Vector3 TailAxis;

            /// <summary>Where the camera pod's middle hangs: under the nose, on the centre line.</summary>
            public Vector3 PodPlace;
        }

        /// <summary>Prepares the helicopter from the downloaded file. Throws when the file is missing or is not the model expected.</summary>
        public static Parts Load()
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (model == null)
            {
                throw new InvalidOperationException("No helicopter at " + ModelPath + ". It is antonmoek's Low Poly Helicopter (see THIRD-PARTY-NOTICES.md).");
            }

            Texture2D palette = ReadPalette();
            var body = new Soup();
            var main = new Soup();
            var tail = new Soup();
            try
            {
                Matrix4x4 toRoot = model.transform.worldToLocalMatrix;
                foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (filter.sharedMesh == null)
                    {
                        continue;
                    }

                    Soup into = filter.name == MainRotorPart ? main : filter.name == TailRotorPart ? tail : body;
                    into.Add(filter.sharedMesh, toRoot * filter.transform.localToWorldMatrix, palette);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(palette);
            }

            if (body.Vertices.Count == 0 || main.Vertices.Count == 0 || tail.Vertices.Count == 0)
            {
                throw new InvalidOperationException(ModelPath + " is not the helicopter expected: it needs a body and the rotors " + MainRotorPart + " and " + TailRotorPart + ".");
            }

            // Which way it points as imported: the tail rotor is behind the body's middle, the main rotor above it.
            Bounds asImported = body.Bounds();
            Vector3 toTail = tail.Bounds().center - asImported.center;
            if (main.Bounds().center.y <= asImported.center.y)
            {
                throw new InvalidOperationException(ModelPath + " does not stand upright as imported: its main rotor is not above its body.");
            }

            Vector3 nose = Mathf.Abs(toTail.x) >= Mathf.Abs(toTail.z)
                ? new Vector3(toTail.x > 0f ? -1f : 1f, 0f, 0f)
                : new Vector3(0f, 0f, toTail.z > 0f ? -1f : 1f);
            Quaternion turn = Quaternion.Inverse(Quaternion.LookRotation(nose, Vector3.up));
            body.Turn(turn);
            main.Turn(turn);
            tail.Turn(turn);

            // Its length, and its middle at the pivot.
            Bounds turned = body.Bounds();
            float scale = Length / turned.size.z;
            body.MoveAndScale(turned.center, scale);
            main.MoveAndScale(turned.center, scale);
            tail.MoveAndScale(turned.center, scale);

            var parts = new Parts();
            parts.MainHub = main.Bounds().center;
            parts.TailHub = tail.Bounds().center;
            main.MoveAndScale(parts.MainHub, 1f);
            tail.MoveAndScale(parts.TailHub, 1f);
            parts.MainAxis = Thinnest(main.Bounds());
            parts.TailAxis = Thinnest(tail.Bounds());
            if (main.Bounds().size.sqrMagnitude <= tail.Bounds().size.sqrMagnitude)
            {
                throw new InvalidOperationException(ModelPath + ": " + MainRotorPart + " should be the big rotor and " + TailRotorPart + " the small one.");
            }

            Bounds made = body.Bounds();
            float podAlong = made.max.z - PodBehindNose;
            parts.PodPlace = new Vector3(0f, body.LowestNear(podAlong, BellyAcross, BellyAlong) - PodUnderBelly, podAlong);
            parts.Body = body.ToMesh("NewsHelicopterBody");
            parts.MainRotor = main.ToMesh("NewsHelicopterMainRotor");
            parts.TailRotor = tail.ToMesh("NewsHelicopterTailRotor");
            return parts;
        }

        /// <summary>The palette picture, read from its file as it is (no import settings to depend on).</summary>
        static Texture2D ReadPalette()
        {
            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath), PalettePath);
            if (!File.Exists(path))
            {
                throw new InvalidOperationException("No palette at " + PalettePath + ": the helicopter's colours come from it.");
            }

            var palette = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            if (!palette.LoadImage(File.ReadAllBytes(path), false))
            {
                UnityEngine.Object.DestroyImmediate(palette);
                throw new InvalidOperationException(PalettePath + " could not be read as a picture.");
            }

            return palette;
        }

        static Vector3 Thinnest(Bounds bounds)
        {
            Vector3 size = bounds.size;
            return size.x <= size.y && size.x <= size.z ? Vector3.right : size.y <= size.z ? Vector3.up : Vector3.forward;
        }

        /// <summary>Triangles gathered from the file's parts, each corner with the colour its face has on the palette.</summary>
        sealed class Soup
        {
            public readonly List<Vector3> Vertices = new List<Vector3>(2048);
            readonly List<Vector3> _normals = new List<Vector3>(2048);
            readonly List<Color32> _colours = new List<Color32>(2048);
            readonly List<int> _triangles = new List<int>(6144);

            /// <summary>
            /// Adds a part, placed by <paramref name="place"/>. A face takes one colour, the palette's under the
            /// middle of its three corners: the file maps every face onto a patch of flat colour, and a corner on
            /// the edge of a patch would pick up its neighbour's.
            /// </summary>
            public void Add(Mesh mesh, Matrix4x4 place, Texture2D palette)
            {
                Vector3[] vertices = mesh.vertices;
                Vector3[] normals = mesh.normals;
                Vector2[] uv = mesh.uv;
                if (normals.Length != vertices.Length || uv.Length != vertices.Length)
                {
                    throw new InvalidOperationException(ModelPath + ": the part " + mesh.name + " has no normals or no mapping onto the palette.");
                }

                Matrix4x4 forNormals = place.inverse.transpose;
                bool mirrored = place.determinant < 0f;
                var made = new Dictionary<(int, int), int>();
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    int[] triangles = mesh.GetTriangles(sub);
                    for (int t = 0; t + 2 < triangles.Length; t += 3)
                    {
                        int a = triangles[t];
                        int b = triangles[mirrored ? t + 2 : t + 1];
                        int c = triangles[mirrored ? t + 1 : t + 2];
                        Vector2 middle = (uv[a] + uv[b] + uv[c]) / 3f;
                        Color32 colour = palette.GetPixel(
                            Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(middle.x, 1f) * palette.width), 0, palette.width - 1),
                            Mathf.Clamp(Mathf.FloorToInt(Mathf.Repeat(middle.y, 1f) * palette.height), 0, palette.height - 1));
                        colour.a = 255;
                        int key = (colour.r << 16) | (colour.g << 8) | colour.b;
                        _triangles.Add(Corner(a, key, colour, vertices, normals, place, forNormals, made));
                        _triangles.Add(Corner(b, key, colour, vertices, normals, place, forNormals, made));
                        _triangles.Add(Corner(c, key, colour, vertices, normals, place, forNormals, made));
                    }
                }
            }

            int Corner(int index, int key, Color32 colour, Vector3[] vertices, Vector3[] normals, Matrix4x4 place, Matrix4x4 forNormals, Dictionary<(int, int), int> made)
            {
                if (!made.TryGetValue((index, key), out int corner))
                {
                    corner = Vertices.Count;
                    Vertices.Add(place.MultiplyPoint3x4(vertices[index]));
                    _normals.Add(forNormals.MultiplyVector(normals[index]).normalized);
                    _colours.Add(colour);
                    made[(index, key)] = corner;
                }

                return corner;
            }

            public Bounds Bounds()
            {
                var bounds = new Bounds(Vertices[0], Vector3.zero);
                foreach (Vector3 vertex in Vertices)
                {
                    bounds.Encapsulate(vertex);
                }

                return bounds;
            }

            public void Turn(Quaternion turn)
            {
                for (int i = 0; i < Vertices.Count; i++)
                {
                    Vertices[i] = turn * Vertices[i];
                    _normals[i] = turn * _normals[i];
                }
            }

            /// <summary>Puts <paramref name="pivot"/> at the origin, then scales about it.</summary>
            public void MoveAndScale(Vector3 pivot, float scale)
            {
                for (int i = 0; i < Vertices.Count; i++)
                {
                    Vertices[i] = (Vertices[i] - pivot) * scale;
                }
            }

            /// <summary>
            /// The lowest point of the part near the centre line, <paramref name="along"/> the nose's way; of the
            /// whole centre strip when nothing is that close.
            /// </summary>
            public float LowestNear(float along, float across, float reach)
            {
                float lowest = float.MaxValue;
                float lowestOfStrip = float.MaxValue;
                foreach (Vector3 vertex in Vertices)
                {
                    if (Mathf.Abs(vertex.x) > across)
                    {
                        continue;
                    }

                    lowestOfStrip = Mathf.Min(lowestOfStrip, vertex.y);
                    if (Mathf.Abs(vertex.z - along) <= reach)
                    {
                        lowest = Mathf.Min(lowest, vertex.y);
                    }
                }

                return lowest < float.MaxValue ? lowest : lowestOfStrip < float.MaxValue ? lowestOfStrip : Bounds().min.y;
            }

            /// <summary>A mesh ready for the toon shader: vertex colours, and outline normals in UV 1.</summary>
            public Mesh ToMesh(string name)
            {
                var raw = new Mesh { name = name + "Raw" };
                raw.SetVertices(Vertices);
                raw.SetNormals(_normals);
                raw.SetColors(_colours);
                raw.SetTriangles(_triangles, 0);
                Mesh mesh = MonsterModels.Prepare(raw, name);
                UnityEngine.Object.DestroyImmediate(raw);
                return mesh;
            }
        }
    }

    /// <summary>
    /// Import settings for the helicopter's file (story 132): its meshes as they are, readable so the build can
    /// prepare them, its parts kept apart under their own names, and nothing else of it (no materials, no animation).
    /// </summary>
    public sealed class NewsHelicopterImport : AssetPostprocessor
    {
        /// <summary>Raise when these settings change, so Unity imports the file again.</summary>
        public override uint GetVersion()
        {
            return 1;
        }

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(NewsHelicopterModel.Folder + "/", StringComparison.Ordinal))
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;
            importer.preserveHierarchy = true;
            importer.isReadable = true;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.optimizeMeshPolygons = false;
            importer.optimizeMeshVertices = false;
            importer.weldVertices = true;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.importBlendShapes = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
            importer.importConstraints = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.generateSecondaryUV = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importAnimation = false;
        }
    }
}
