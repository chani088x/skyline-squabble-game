using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Looks for the cause of z-fighting in drawn geometry (story-036-touch-fixes-and-outline.md):
    /// two surfaces that face the same way, lie in the same plane or within a hair of it, and cover
    /// some of the same area. Which of the two the depth buffer shows then changes from pixel to
    /// pixel and frame to frame. It works on triangles handed to it and knows nothing of scenes, so
    /// it can be tested on its own. It is a tool for checking the game, not part of playing it.
    /// </summary>
    public sealed class CoplanarFinder
    {
        /// <summary>Two overlapping surfaces.</summary>
        public struct Clash
        {
            /// <summary>What the two triangles belong to, as named when they were added.</summary>
            public string First;
            public string Second;

            /// <summary>A point inside the shared area.</summary>
            public Vector3 Point;

            /// <summary>The way both surfaces face.</summary>
            public Vector3 Normal;

            /// <summary>How far apart the two planes are; zero when they are the same plane.</summary>
            public float Gap;

            /// <summary>The area both cover, in square units.</summary>
            public float Area;

            /// <summary>
            /// True when both surfaces are painted the same colour. Whichever of them wins a pixel then
            /// looks the same, so the overlap is wasteful but cannot be seen to flicker.
            /// </summary>
            public bool SameColour;
        }

        struct Face
        {
            public Vector3 A;
            public Vector3 B;
            public Vector3 C;
            public Vector3 Normal;
            public float Offset;
            public int Owner;
            public Color32 Colour;
        }

        const float NormalStep = 0.02f;
        const float SmallestTriangle = 0.000001f;
        const int ColourTolerance = 2;

        readonly List<Face> _faces = new List<Face>();
        readonly List<Vector3> _lows = new List<Vector3>();
        readonly List<Vector3> _highs = new List<Vector3>();
        readonly List<string> _owners = new List<string>();
        bool _listSameColour = true;

        /// <summary>How many triangles have been added.</summary>
        public int TriangleCount => _faces.Count;

        /// <summary>Adds one white triangle, in world space, wound the way it is drawn. A sliver with no area is ignored.</summary>
        public void AddTriangle(string owner, Vector3 a, Vector3 b, Vector3 c)
        {
            AddTriangle(owner, a, b, c, new Color32(255, 255, 255, 255));
        }

        /// <summary>Adds one triangle of the colour given, in world space, wound the way it is drawn. A sliver with no area is ignored.</summary>
        public void AddTriangle(string owner, Vector3 a, Vector3 b, Vector3 c, Color32 colour)
        {
            Vector3 cross = Vector3.Cross(b - a, c - a);
            if (cross.sqrMagnitude < SmallestTriangle * SmallestTriangle)
            {
                return;
            }

            int index = _owners.Count > 0 && _owners[_owners.Count - 1] == owner ? _owners.Count - 1 : _owners.Count;
            if (index == _owners.Count)
            {
                _owners.Add(owner);
            }

            Vector3 normal = cross.normalized;
            _faces.Add(new Face { A = a, B = b, C = c, Normal = normal, Offset = Vector3.Dot(normal, a), Owner = index, Colour = colour });
            _lows.Add(Vector3.Min(a, Vector3.Min(b, c)));
            _highs.Add(Vector3.Max(a, Vector3.Max(b, c)));
        }

        /// <summary>
        /// Adds every triangle of a mesh as it stands in the world. A triangle takes the colour of its
        /// first corner multiplied by the tint, which is how the game's flat-shaded meshes are painted.
        /// </summary>
        public void AddMesh(string owner, Mesh mesh, Matrix4x4 toWorld, Color tint)
        {
            Vector3[] vertices = mesh.vertices;
            Color32[] colours = mesh.colors32;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                if (mesh.GetTopology(sub) != MeshTopology.Triangles)
                {
                    continue;
                }

                int[] triangles = mesh.GetTriangles(sub);
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    Color colour = colours.Length == vertices.Length ? (Color)colours[triangles[i]] * tint : tint;
                    AddTriangle(
                        owner,
                        toWorld.MultiplyPoint3x4(vertices[triangles[i]]),
                        toWorld.MultiplyPoint3x4(vertices[triangles[i + 1]]),
                        toWorld.MultiplyPoint3x4(vertices[triangles[i + 2]]),
                        colour);
                }
            }
        }

        /// <summary>
        /// Finds surfaces that face the same way, lie no further apart than the gap given and share at
        /// least the area given. Triangles added under the same name are compared with each other too:
        /// one mesh can lay a face over its own.
        /// </summary>
        /// <param name="largestGap">How far apart two planes may be and still count; 0 finds only exact overlaps.</param>
        /// <param name="smallestArea">Shared area below this is ignored, so faces that only meet along an edge do not count.</param>
        /// <param name="limit">Stops after this many, so one bad mesh cannot fill the report.</param>
        public List<Clash> Find(float largestGap, float smallestArea, int limit)
        {
            return Find(largestGap, smallestArea, limit, true);
        }

        /// <summary>How many overlaps between surfaces of one colour the last search passed over without listing.</summary>
        public int SameColourPassedOver { get; private set; }

        /// <summary>
        /// As above. With sameColourToo false, overlaps between surfaces of one colour are counted in
        /// <see cref="SameColourPassedOver"/> instead of listed, so that however many of those there
        /// are, they cannot use up the limit and hide an overlap that can be seen.
        /// </summary>
        public List<Clash> Find(float largestGap, float smallestArea, int limit, bool sameColourToo)
        {
            _listSameColour = sameColourToo;
            SameColourPassedOver = 0;
            var clashes = new List<Clash>();
            var buckets = new Dictionary<Vector3Int, List<int>>();
            for (int i = 0; i < _faces.Count; i++)
            {
                Vector3Int key = NormalKey(_faces[i].Normal);
                if (!buckets.TryGetValue(key, out List<int> bucket))
                {
                    bucket = new List<int>();
                    buckets.Add(key, bucket);
                }

                bucket.Add(i);
            }

            // Faces whose normals fall either side of a rounding step must still meet: each bucket is
            // compared with itself and with its neighbours, each pair of buckets once.
            foreach (KeyValuePair<Vector3Int, List<int>> entry in buckets)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            var other = new Vector3Int(entry.Key.x + dx, entry.Key.y + dy, entry.Key.z + dz);
                            bool same = dx == 0 && dy == 0 && dz == 0;
                            if (!same && (Compare(entry.Key, other) >= 0 || !buckets.ContainsKey(other)))
                            {
                                continue;
                            }

                            Sweep(entry.Value, same ? null : buckets[other], largestGap, smallestArea, limit, clashes);
                            if (clashes.Count >= limit)
                            {
                                return clashes;
                            }
                        }
                    }
                }
            }

            return clashes;
        }

        static Vector3Int NormalKey(Vector3 normal)
        {
            return new Vector3Int(Mathf.RoundToInt(normal.x / NormalStep), Mathf.RoundToInt(normal.y / NormalStep), Mathf.RoundToInt(normal.z / NormalStep));
        }

        static int Compare(Vector3Int a, Vector3Int b)
        {
            return a.x != b.x ? a.x.CompareTo(b.x) : a.y != b.y ? a.y.CompareTo(b.y) : a.z.CompareTo(b.z);
        }

        /// <summary>Sorted by how far along the normal each plane lies, only planes close together need comparing.</summary>
        void Sweep(List<int> first, List<int> second, float largestGap, float smallestArea, int limit, List<Clash> clashes)
        {
            var all = new List<(float Offset, int Face, bool FromFirst)>(first.Count + (second != null ? second.Count : 0));
            foreach (int face in first)
            {
                all.Add((_faces[face].Offset, face, true));
            }

            if (second != null)
            {
                foreach (int face in second)
                {
                    all.Add((_faces[face].Offset, face, false));
                }
            }

            all.Sort((a, b) => a.Offset.CompareTo(b.Offset));
            float window = largestGap + 0.0005f;
            for (int i = 0; i < all.Count; i++)
            {
                for (int j = i + 1; j < all.Count && all[j].Offset - all[i].Offset <= window; j++)
                {
                    // Across two buckets, only pairs with one face from each: the rest are found in their own bucket.
                    if (second != null && all[i].FromFirst == all[j].FromFirst)
                    {
                        continue;
                    }

                    // Most pairs in one plane are nowhere near each other: their boxes, widened by the gap allowed, say so cheaply.
                    Vector3 lowA = _lows[all[i].Face];
                    Vector3 highA = _highs[all[i].Face];
                    Vector3 lowB = _lows[all[j].Face];
                    Vector3 highB = _highs[all[j].Face];
                    if (highA.x + window < lowB.x || highB.x + window < lowA.x || highA.y + window < lowB.y || highB.y + window < lowA.y || highA.z + window < lowB.z || highB.z + window < lowA.z)
                    {
                        continue;
                    }

                    if (TryClash(_faces[all[i].Face], _faces[all[j].Face], largestGap, smallestArea, out Clash clash))
                    {
                        if (clash.SameColour && !_listSameColour)
                        {
                            SameColourPassedOver++;
                            continue;
                        }

                        clashes.Add(clash);
                        if (clashes.Count >= limit)
                        {
                            return;
                        }
                    }
                }
            }
        }

        bool TryClash(in Face a, in Face b, float largestGap, float smallestArea, out Clash clash)
        {
            clash = default;
            if (Vector3.Dot(a.Normal, b.Normal) < 0.9995f)
            {
                return false;
            }

            // The planes must be close over the whole of the second triangle, not only on average.
            float gap = Mathf.Max(
                Mathf.Abs(Vector3.Dot(a.Normal, b.A) - a.Offset),
                Mathf.Abs(Vector3.Dot(a.Normal, b.B) - a.Offset),
                Mathf.Abs(Vector3.Dot(a.Normal, b.C) - a.Offset));
            if (gap > largestGap + 0.0005f)
            {
                return false;
            }

            Vector3 tangent = Vector3.Cross(a.Normal, Mathf.Abs(a.Normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 bitangent = Vector3.Cross(a.Normal, tangent);
            var shared = new List<Vector2>
            {
                Flatten(a.A, tangent, bitangent), Flatten(a.B, tangent, bitangent), Flatten(a.C, tangent, bitangent)
            };
            Vector2 b0 = Flatten(b.A, tangent, bitangent);
            Vector2 b1 = Flatten(b.B, tangent, bitangent);
            Vector2 b2 = Flatten(b.C, tangent, bitangent);
            if (SignedArea(b0, b1, b2) < 0f)
            {
                (b1, b2) = (b2, b1);
            }

            if (SignedArea(shared[0], shared[1], shared[2]) < 0f)
            {
                (shared[1], shared[2]) = (shared[2], shared[1]);
            }

            shared = Clip(shared, b0, b1);
            shared = Clip(shared, b1, b2);
            shared = Clip(shared, b2, b0);
            float area = Area(shared);
            if (area < smallestArea)
            {
                return false;
            }

            Vector2 middle = Vector2.zero;
            foreach (Vector2 point in shared)
            {
                middle += point;
            }

            middle /= shared.Count;
            clash = new Clash
            {
                First = _owners[a.Owner],
                Second = _owners[b.Owner],
                Point = (a.Normal * a.Offset) + (tangent * middle.x) + (bitangent * middle.y),
                Normal = a.Normal,
                Gap = gap,
                Area = area,
                SameColour = Mathf.Abs(a.Colour.r - b.Colour.r) <= ColourTolerance && Mathf.Abs(a.Colour.g - b.Colour.g) <= ColourTolerance && Mathf.Abs(a.Colour.b - b.Colour.b) <= ColourTolerance
            };
            return true;
        }

        static Vector2 Flatten(Vector3 point, Vector3 tangent, Vector3 bitangent)
        {
            return new Vector2(Vector3.Dot(point, tangent), Vector3.Dot(point, bitangent));
        }

        static float SignedArea(Vector2 a, Vector2 b, Vector2 c)
        {
            return 0.5f * (((b.x - a.x) * (c.y - a.y)) - ((b.y - a.y) * (c.x - a.x)));
        }

        /// <summary>Keeps the part of a polygon on the left of the line from one point to the next.</summary>
        static List<Vector2> Clip(List<Vector2> polygon, Vector2 from, Vector2 to)
        {
            var kept = new List<Vector2>(polygon.Count + 2);
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 current = polygon[i];
                Vector2 next = polygon[(i + 1) % polygon.Count];
                float sideCurrent = SignedArea(from, to, current);
                float sideNext = SignedArea(from, to, next);
                if (sideCurrent >= 0f)
                {
                    kept.Add(current);
                }

                if ((sideCurrent > 0f && sideNext < 0f) || (sideCurrent < 0f && sideNext > 0f))
                {
                    kept.Add(Vector2.Lerp(current, next, sideCurrent / (sideCurrent - sideNext)));
                }
            }

            return kept;
        }

        static float Area(List<Vector2> polygon)
        {
            float twice = 0f;
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 current = polygon[i];
                Vector2 next = polygon[(i + 1) % polygon.Count];
                twice += (current.x * next.y) - (next.x * current.y);
            }

            return Mathf.Abs(twice) * 0.5f;
        }
    }
}
