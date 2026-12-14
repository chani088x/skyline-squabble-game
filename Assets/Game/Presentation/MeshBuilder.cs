using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// Assembles vertex-coloured meshes from simple solids. Each solid stores position-averaged normals
    /// in UV channel 1, which the toon shader uses to draw an outline without gaps at hard edges.
    /// </summary>
    public sealed class MeshBuilder
    {
        readonly List<Vector3> _vertices = new List<Vector3>();
        readonly List<Vector3> _normals = new List<Vector3>();
        readonly List<Color32> _colors = new List<Color32>();
        readonly List<Vector3> _outlineNormals = new List<Vector3>();
        readonly List<int> _triangles = new List<int>();
        int _partStart;

        /// <summary>Marks a colour as self-lit: the toon shader makes zero-alpha vertices glow at night.</summary>
        public static Color Emissive(Color color)
        {
            color.a = 0f;
            return color;
        }

        /// <summary>Applied to everything added afterwards.</summary>
        public Matrix4x4 Transform { get; set; } = Matrix4x4.identity;

        public void AddBox(Vector3 center, Vector3 size, Color color)
        {
            BeginPart();
            Vector3 h = size * 0.5f;
            AddQuadFace(center, new Vector3(0, 0, h.z), new Vector3(h.x, 0, 0), new Vector3(0, h.y, 0), color);
            AddQuadFace(center, new Vector3(0, 0, -h.z), new Vector3(h.x, 0, 0), new Vector3(0, h.y, 0), color);
            AddQuadFace(center, new Vector3(h.x, 0, 0), new Vector3(0, 0, h.z), new Vector3(0, h.y, 0), color);
            AddQuadFace(center, new Vector3(-h.x, 0, 0), new Vector3(0, 0, h.z), new Vector3(0, h.y, 0), color);
            AddQuadFace(center, new Vector3(0, h.y, 0), new Vector3(h.x, 0, 0), new Vector3(0, 0, h.z), color);
            AddQuadFace(center, new Vector3(0, -h.y, 0), new Vector3(h.x, 0, 0), new Vector3(0, 0, h.z), color);
            EndPart();
        }

        /// <summary>A sphere coloured from zenith to horizon, for the sky.</summary>
        public void AddGradientDome(float radius, Color zenith, Color horizon, int longitude = 28, int latitude = 16)
        {
            BeginPart();
            int start = _vertices.Count;
            for (int y = 0; y <= latitude; y++)
            {
                float theta = y / (float)latitude * Mathf.PI;
                float height = Mathf.Cos(theta);
                Color color = Color.Lerp(horizon, zenith, Mathf.Pow(Mathf.Clamp01(height), 0.55f));
                for (int x = 0; x <= longitude; x++)
                {
                    float phi = x / (float)longitude * Mathf.PI * 2f;
                    var unit = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), height, Mathf.Sin(theta) * Mathf.Sin(phi));
                    AddVertex(unit * radius, unit, color);
                }
            }

            int stride = longitude + 1;
            for (int y = 0; y < latitude; y++)
            {
                for (int x = 0; x < longitude; x++)
                {
                    int a = start + (y * stride) + x;
                    AddTriangleChecked(a, a + 1, a + stride);
                    AddTriangleChecked(a + 1, a + stride + 1, a + stride);
                }
            }

            EndPart();
        }

        /// <summary>True when nothing has been added.</summary>
        public bool IsEmpty => _vertices.Count == 0;

        /// <summary>A single-sided rectangle, for windows and signs flush with a wall.</summary>
        public void AddPanel(Vector3 center, Vector3 normal, Vector3 up, float width, float height, Color color)
        {
            BeginPart();
            Vector3 side = Vector3.Cross(up, normal).normalized * (width * 0.5f);
            Vector3 lift = up.normalized * (height * 0.5f);
            int v0 = AddVertex(center - side - lift, normal, color);
            int v1 = AddVertex(center + side - lift, normal, color);
            int v2 = AddVertex(center + side + lift, normal, color);
            int v3 = AddVertex(center - side + lift, normal, color);
            AddTriangleChecked(v0, v1, v2);
            AddTriangleChecked(v0, v2, v3);
            EndPart();
        }

        /// <summary>An upward-facing rectangle for road paint.</summary>
        public void AddFlat(Vector3 center, float sizeX, float sizeZ, Color color)
        {
            AddPanel(center, Vector3.up, Vector3.forward, sizeX, sizeZ, color);
        }

        public void AddSphere(Vector3 center, Vector3 radii, Color color, int longitude = 20, int latitude = 14)
        {
            BeginPart();
            int start = _vertices.Count;
            for (int y = 0; y <= latitude; y++)
            {
                float v = y / (float)latitude;
                float theta = v * Mathf.PI;
                for (int x = 0; x <= longitude; x++)
                {
                    float u = x / (float)longitude;
                    float phi = u * Mathf.PI * 2f;
                    var unit = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));
                    Vector3 point = new Vector3(unit.x * radii.x, unit.y * radii.y, unit.z * radii.z);
                    Vector3 normal = new Vector3(unit.x / radii.x, unit.y / radii.y, unit.z / radii.z).normalized;
                    AddVertex(center + point, normal, color);
                }
            }

            int stride = longitude + 1;
            for (int y = 0; y < latitude; y++)
            {
                for (int x = 0; x < longitude; x++)
                {
                    int a = start + (y * stride) + x;
                    int b = a + 1;
                    int c = a + stride;
                    int d = c + 1;
                    AddTriangleChecked(a, b, c);
                    AddTriangleChecked(b, d, c);
                }
            }

            EndPart();
        }

        public void AddCone(Vector3 baseCenter, float radius, float height, Color color, int segments = 14)
        {
            BeginPart();
            Vector3 apex = baseCenter + (Vector3.up * height);
            float slope = radius / height;
            for (int i = 0; i < segments; i++)
            {
                float a0 = i / (float)segments * Mathf.PI * 2f;
                float a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                Vector3 p0 = baseCenter + (new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius);
                Vector3 p1 = baseCenter + (new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius);
                Vector3 n0 = new Vector3(Mathf.Cos(a0), slope, Mathf.Sin(a0)).normalized;
                Vector3 n1 = new Vector3(Mathf.Cos(a1), slope, Mathf.Sin(a1)).normalized;
                Vector3 nMid = (n0 + n1).normalized;
                int v0 = AddVertex(p0, n0, color);
                int v1 = AddVertex(p1, n1, color);
                int top = AddVertex(apex, nMid, color);
                AddTriangleChecked(v0, top, v1);

                int c = AddVertex(baseCenter, Vector3.down, color);
                int b0 = AddVertex(p0, Vector3.down, color);
                int b1 = AddVertex(p1, Vector3.down, color);
                AddTriangleChecked(c, b0, b1);
            }

            EndPart();
        }

        public void AddCylinder(Vector3 baseCenter, float radius, float height, Color color, int segments = 12)
        {
            BeginPart();
            Vector3 top = baseCenter + (Vector3.up * height);
            for (int i = 0; i < segments; i++)
            {
                float a0 = i / (float)segments * Mathf.PI * 2f;
                float a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                Vector3 n0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                Vector3 n1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                int v0 = AddVertex(baseCenter + (n0 * radius), n0, color);
                int v1 = AddVertex(baseCenter + (n1 * radius), n1, color);
                int v2 = AddVertex(top + (n1 * radius), n1, color);
                int v3 = AddVertex(top + (n0 * radius), n0, color);
                AddTriangleChecked(v0, v3, v2);
                AddTriangleChecked(v0, v2, v1);

                int c = AddVertex(top, Vector3.up, color);
                int t0 = AddVertex(top + (n0 * radius), Vector3.up, color);
                int t1 = AddVertex(top + (n1 * radius), Vector3.up, color);
                AddTriangleChecked(c, t1, t0);
            }

            EndPart();
        }

        /// <summary>A flat ring on the XZ plane, unit outer radius.</summary>
        public void AddRing(float innerRadius, float outerRadius, Color color, int segments = 48)
        {
            BeginPart();
            for (int i = 0; i < segments; i++)
            {
                float a0 = i / (float)segments * Mathf.PI * 2f;
                float a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                Vector3 d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                int v0 = AddVertex(d0 * innerRadius, Vector3.up, color);
                int v1 = AddVertex(d0 * outerRadius, Vector3.up, color);
                int v2 = AddVertex(d1 * outerRadius, Vector3.up, color);
                int v3 = AddVertex(d1 * innerRadius, Vector3.up, color);
                AddTriangleChecked(v0, v1, v2);
                AddTriangleChecked(v0, v2, v3);
            }

            EndPart();
        }

        /// <summary>
        /// A mesh made elsewhere, read once so it can be appended many times (story 061: the city's dressing
        /// pieces, merged per area at startup). A mesh without vertex colours reads as white; one without
        /// outline normals in UV channel 1 gets them worked out here.
        /// </summary>
        public sealed class Source
        {
            internal Vector3[] Vertices;
            internal Vector3[] Normals;
            internal Color32[] Colors;
            internal Vector3[] Outline;
            internal int[] Triangles;

            /// <summary>Reads a mesh; it must be readable (<see cref="Mesh.isReadable"/>).</summary>
            public static Source Read(Mesh mesh)
            {
                var source = new Source
                {
                    Vertices = mesh.vertices,
                    Normals = mesh.normals,
                    Colors = mesh.colors32,
                    Triangles = mesh.triangles
                };
                int count = source.Vertices.Length;
                if (source.Normals.Length != count)
                {
                    source.Normals = new Vector3[count];
                    System.Array.Fill(source.Normals, Vector3.up);
                }

                if (source.Colors.Length != count)
                {
                    source.Colors = new Color32[count];
                    System.Array.Fill(source.Colors, new Color32(255, 255, 255, 255));
                }

                // A mesh from Blender may carry 2D lightmap coordinates in that channel rather than normals.
                if (mesh.HasVertexAttribute(VertexAttribute.TexCoord1) && mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord1) == 3)
                {
                    var outline = new List<Vector3>(count);
                    mesh.GetUVs(1, outline);
                    source.Outline = outline.ToArray();
                }
                else
                {
                    source.Outline = OutlineNormals(source.Vertices, source.Normals).ToArray();
                }

                return source;
            }

            /// <summary>
            /// A copy whose white vertices wear <paramref name="colour"/> instead: a Blender model's walls left white
            /// for the game to paint (story 092: the towers). A vertex counts as white from 250 up in each channel
            /// and drawn by day (alpha 255); the rest keep their colours.
            /// </summary>
            public Source WithWhitePainted(Color32 colour)
            {
                var painted = (Color32[])Colors.Clone();
                for (int i = 0; i < painted.Length; i++)
                {
                    Color32 c = painted[i];
                    if (c.r >= WhiteFrom && c.g >= WhiteFrom && c.b >= WhiteFrom && c.a == 255)
                    {
                        painted[i] = new Color32(colour.r, colour.g, colour.b, 255);
                    }
                }

                return new Source { Vertices = Vertices, Normals = Normals, Colors = painted, Outline = Outline, Triangles = Triangles };
            }

            const byte WhiteFrom = 250;
        }

        /// <summary>Appends a mesh read with <see cref="Source.Read"/>, moved, turned and scaled by <paramref name="matrix"/>.</summary>
        public void AddMesh(Source source, Matrix4x4 matrix)
        {
            int start = _vertices.Count;
            Matrix4x4 normalMatrix = matrix.inverse.transpose;
            for (int i = 0; i < source.Vertices.Length; i++)
            {
                _vertices.Add(matrix.MultiplyPoint3x4(source.Vertices[i]));
                _normals.Add(normalMatrix.MultiplyVector(source.Normals[i]).normalized);
                _colors.Add(source.Colors[i]);
                _outlineNormals.Add(normalMatrix.MultiplyVector(source.Outline[i]).normalized);
            }

            // A mirroring scale turns the triangles inside out unless their order is turned too.
            bool mirrored = matrix.determinant < 0f;
            int[] triangles = source.Triangles;
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                _triangles.Add(start + triangles[i]);
                _triangles.Add(start + triangles[mirrored ? i + 2 : i + 1]);
                _triangles.Add(start + triangles[mirrored ? i + 1 : i + 2]);
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh
            {
                name = name,
                indexFormat = _vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16
            };
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetColors(_colors);
            mesh.SetUVs(1, _outlineNormals);
            mesh.SetTriangles(_triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        void AddQuadFace(Vector3 center, Vector3 offset, Vector3 axisA, Vector3 axisB, Color color)
        {
            Vector3 normal = offset.normalized;
            Vector3 c = center + offset;
            int v0 = AddVertex(c - axisA - axisB, normal, color);
            int v1 = AddVertex(c + axisA - axisB, normal, color);
            int v2 = AddVertex(c + axisA + axisB, normal, color);
            int v3 = AddVertex(c - axisA + axisB, normal, color);
            AddTriangleChecked(v0, v1, v2);
            AddTriangleChecked(v0, v2, v3);
        }

        int AddVertex(Vector3 position, Vector3 normal, Color color)
        {
            _vertices.Add(Transform.MultiplyPoint3x4(position));
            _normals.Add(Transform.MultiplyVector(normal).normalized);
            _colors.Add(color);
            return _vertices.Count - 1;
        }

        void AddTriangleChecked(int a, int b, int c)
        {
            Vector3 face = Vector3.Cross(_vertices[b] - _vertices[a], _vertices[c] - _vertices[a]);
            Vector3 average = _normals[a] + _normals[b] + _normals[c];
            if (Vector3.Dot(face, average) < 0f)
            {
                (b, c) = (c, b);
            }

            _triangles.Add(a);
            _triangles.Add(b);
            _triangles.Add(c);
        }

        void BeginPart()
        {
            _partStart = _vertices.Count;
        }

        void EndPart()
        {
            AppendOutlineNormals(_vertices, _normals, _partStart, _outlineNormals);
        }

        /// <summary>
        /// The normals the toon shader's outline pass reads from UV channel 1: for each vertex, the
        /// normalised sum of the normals of every vertex at the same place (to a millimetre). Vertices
        /// split at a hard edge or a colour edge then push the outline the same way, so it has no gaps.
        /// For meshes made outside this class, such as the monsters modeled in Blender.
        /// </summary>
        public static List<Vector3> OutlineNormals(IReadOnlyList<Vector3> vertices, IReadOnlyList<Vector3> normals)
        {
            var result = new List<Vector3>(vertices.Count);
            AppendOutlineNormals(vertices, normals, 0, result);
            return result;
        }

        static void AppendOutlineNormals(IReadOnlyList<Vector3> vertices, IReadOnlyList<Vector3> normals, int start, List<Vector3> output)
        {
            var sums = new Dictionary<Vector3Int, Vector3>();
            for (int i = start; i < vertices.Count; i++)
            {
                Vector3Int key = Quantize(vertices[i]);
                sums.TryGetValue(key, out Vector3 sum);
                sums[key] = sum + normals[i];
            }

            for (int i = start; i < vertices.Count; i++)
            {
                output.Add(sums[Quantize(vertices[i])].normalized);
            }
        }

        static Vector3Int Quantize(Vector3 position)
        {
            return new Vector3Int(
                Mathf.RoundToInt(position.x * 1000f),
                Mathf.RoundToInt(position.y * 1000f),
                Mathf.RoundToInt(position.z * 1000f));
        }
    }
}
