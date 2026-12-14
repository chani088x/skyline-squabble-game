using System.Collections.Generic;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// The root of CityDressing.prefab (story 061): the city's ground, road paint, coast and every lamp,
    /// tree, parked car, pond and traffic light, placed by hand. The game reads it at startup, merges it into
    /// a few meshes per area and takes its colliders away (<see cref="CityRuntime"/>).
    ///
    /// In the Scene view it draws what the code puts round the dressing, so pieces can be placed clear of it:
    /// building lots (blue), immovable structures (red), the training course's blocks and fences (orange),
    /// the areas the dressing is merged by (grey), and a red box round any piece that is in the way of one.
    /// </summary>
    public sealed class CityDressing : MonoBehaviour
    {
        /// <summary>Anything this tall or taller stands in the way; lower is flat (ground, paint, ponds).</summary>
        public const float StandingHeight = 0.3f;

        /// <summary>The side of a city block, sidewalk included.</summary>
        public const float BlockSpan = CityLayout.BlockHalfSize * 2f;

        /// <summary>How far past a moving car's lane line its side reaches: half a car's width.</summary>
        const float CarHalfWidth = 0.75f;

        /// <summary>How much two shapes may touch before they count as overlapping, in metres.</summary>
        const float Touch = 0.05f;

        /// <summary>The match's balance asset: where its buildings and structures stand. Set when baked.</summary>
        public GameConfig Config;

        /// <summary>The training course laid over the same city, for its blocks and fences. Set when baked.</summary>
        public CourseLayout Course;

        /// <summary>A piece standing where it should not, and what it is in the way of.</summary>
        public struct Problem
        {
            public Renderer Piece;
            public string Text;
        }

        /// <summary>
        /// Where a piece is in the world, from its mesh and transform: right in a scene, in a test and in the
        /// prefab editor alike, before the renderer has been drawn.
        /// </summary>
        public static Bounds PieceBounds(Renderer piece)
        {
            var filter = piece.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null)
            {
                return piece.bounds;
            }

            Bounds local = filter.sharedMesh.bounds;
            Matrix4x4 matrix = piece.transform.localToWorldMatrix;
            var world = new Bounds(matrix.MultiplyPoint3x4(local.center), Vector3.zero);
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 offset = Vector3.Scale(local.extents, new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f));
                world.Encapsulate(matrix.MultiplyPoint3x4(local.center + offset));
            }

            return world;
        }

        /// <summary>True for a piece no bigger than a block: one that belongs to a block or a spot, not the whole city.</summary>
        public static bool BlockSized(Bounds bounds)
        {
            return bounds.size.x <= BlockSpan + 0.5f && bounds.size.z <= BlockSpan + 0.5f;
        }

        /// <summary>True for a piece that stands up from the ground rather than lying flat on it.</summary>
        public static bool Standing(Bounds bounds)
        {
            return bounds.size.y >= StandingHeight;
        }

        /// <summary>True when the point is inside a city block (sidewalk included) that the course takes over.</summary>
        public static bool InClearedBlock(CourseLayout course, Vector2 point)
        {
            if (course == null)
            {
                return false;
            }

            const int Middle = CityLayout.BlocksPerSide / 2;
            int i = Mathf.RoundToInt(point.x / CityLayout.Pitch) + Middle;
            int j = Mathf.RoundToInt(point.y / CityLayout.Pitch) + Middle;
            if (i < 0 || j < 0 || i >= CityLayout.BlocksPerSide || j >= CityLayout.BlocksPerSide)
            {
                return false;
            }

            Vector2 offset = point - CityLayout.BlockCenter(i, j);
            return Mathf.Abs(offset.x) <= CityLayout.BlockHalfSize && Mathf.Abs(offset.y) <= CityLayout.BlockHalfSize && course.Clears(i, j);
        }

        /// <summary>True when the piece's ground footprint overlaps one of the course's fences or extra buildings.</summary>
        public static bool OverlapsCourse(GameConfig config, CourseLayout course, Bounds bounds)
        {
            if (course == null)
            {
                return false;
            }

            Rect footprint = Footprint(bounds);
            foreach (StaticBlocker fence in course.Fences)
            {
                if (footprint.Overlaps(Area(fence.Center, fence.HalfSize)))
                {
                    return true;
                }
            }

            foreach (BuildingPlacement building in course.ExtraBuildings)
            {
                float half = config.SpecOf(building.Size).FootprintHalfSize;
                if (footprint.Overlaps(Area(building.Position, new Vector2(half, half))))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Every standing piece no bigger than a block that stands on a building lot, in an immovable
        /// structure or in a moving car's lane, and every tree that stands on a pond (story 128). A tree on a
        /// lot would stand inside the building; one in a lane would have the traffic drive through it.
        /// </summary>
        public static List<Problem> FindProblems(Transform dressing, GameConfig config)
        {
            var problems = new List<Problem>();
            if (dressing == null || config == null)
            {
                return problems;
            }

            var obstacles = new List<(Rect Area, string What)>();
            foreach (BuildingPlacement building in config.BuildLayout())
            {
                float half = config.SpecOf(building.Size).FootprintHalfSize;
                obstacles.Add((Area(building.Position, new Vector2(half, half)), building.Size + " building lot at " + building.Position));
            }

            foreach (StaticBlocker blocker in config.BuildBlockers())
            {
                obstacles.Add((Area(blocker.Center, blocker.HalfSize), blocker.Kind + " at " + blocker.Center));
            }

            float laneReach = TrafficSystem.LaneOffset + CarHalfWidth;
            float roadEnd = CityLayout.RingRoad + (CityLayout.RoadWidth * 0.5f);
            for (float line = -CityLayout.RingRoad; line <= CityLayout.RingRoad; line += CityLayout.Pitch)
            {
                obstacles.Add((Rect.MinMaxRect(line - laneReach, -roadEnd, line + laneReach, roadEnd), "the traffic lanes of the road at x = " + line));
                obstacles.Add((Rect.MinMaxRect(-roadEnd, line - laneReach, roadEnd, line + laneReach), "the traffic lanes of the road at z = " + line));
            }

            foreach (Renderer piece in dressing.GetComponentsInChildren<Renderer>())
            {
                Bounds bounds = PieceBounds(piece);
                if (!piece.enabled || !Standing(bounds) || !BlockSized(bounds))
                {
                    continue;
                }

                Rect footprint = Footprint(bounds);
                foreach ((Rect area, string what) in obstacles)
                {
                    if (footprint.Overlaps(area))
                    {
                        problems.Add(new Problem { Piece = piece, Text = "'" + piece.name + "' at (" + bounds.center.x.ToString("F1") + ", " + bounds.center.z.ToString("F1") + ") is in " + what });
                        break;
                    }
                }
            }

            PondMarker[] ponds = dressing.GetComponentsInChildren<PondMarker>();
            foreach (TreeMarker tree in dressing.GetComponentsInChildren<TreeMarker>())
            {
                foreach (PondMarker pond in ponds)
                {
                    if (OnPond(tree.Spot, pond))
                    {
                        problems.Add(new Problem { Piece = tree.GetComponentInChildren<Renderer>(), Text = "'" + tree.name + "' at (" + tree.Spot.x.ToString("F1") + ", " + tree.Spot.y.ToString("F1") + ") stands on the pond at (" + pond.Spot.x.ToString("F1") + ", " + pond.Spot.y.ToString("F1") + ")" });
                        break;
                    }
                }
            }

            return problems;
        }

        /// <summary>True when a tree's trunk at that spot stands on the pond or its bank, or nearer its bank than a trunk needs.</summary>
        public static bool OnPond(Vector2 spot, PondMarker pond)
        {
            return (spot - pond.Spot).magnitude < pond.KeepOut - Touch;
        }

        /// <summary>
        /// Moves every tree of a dressing whose trunk stands on a pond straight out from the pond's middle to just
        /// clear of it, at the height it stood at (story 128). Returns a line for each tree moved: which, from
        /// where, to where. A tree clear of the ponds is not touched, so a second pass moves nothing.
        /// </summary>
        public static List<string> MoveTreesOffPonds(Transform dressing)
        {
            var moved = new List<string>();
            PondMarker[] ponds = dressing.GetComponentsInChildren<PondMarker>();
            foreach (TreeMarker tree in dressing.GetComponentsInChildren<TreeMarker>())
            {
                foreach (PondMarker pond in ponds)
                {
                    Vector2 from = tree.Spot;
                    if (!OnPond(from, pond))
                    {
                        continue;
                    }

                    Vector2 to = CityDressingShapes.OffThePond(from, pond.Spot, pond.KeepOut);
                    Transform trunk = tree.transform;
                    trunk.position = new Vector3(to.x, trunk.position.y, to.y);
                    moved.Add("'" + PathOf(trunk, dressing) + "' from (" + from.x.ToString("F2") + ", " + from.y.ToString("F2") + ") to (" + to.x.ToString("F2") + ", " + to.y.ToString("F2") + "): it stood "
                        + (from - pond.Spot).magnitude.ToString("F2") + " m from the middle of the pond at (" + pond.Spot.x.ToString("F1") + ", " + pond.Spot.y.ToString("F1") + ")");
                    break;
                }
            }

            return moved;
        }

        /// <summary>A piece's name with the names of the groups it is in, as the prefab's hierarchy shows it.</summary>
        static string PathOf(Transform piece, Transform root)
        {
            string path = piece.name;
            for (Transform parent = piece.parent; parent != null && parent != root; parent = parent.parent)
            {
                path = parent.name + "/" + path;
            }

            return path;
        }

        static Rect Footprint(Bounds bounds)
        {
            return Rect.MinMaxRect(bounds.min.x + Touch, bounds.min.z + Touch, bounds.max.x - Touch, bounds.max.z - Touch);
        }

        static Rect Area(Vector2 center, Vector2 half)
        {
            return new Rect(center - half, half * 2f);
        }

#if UNITY_EDITOR
        List<Problem> _shownProblems = new List<Problem>();
        float _problemsAt = -1f;

        void OnDrawGizmos()
        {
            if (Config == null || Config.City == null)
            {
                return;
            }

            Gizmos.color = new Color(0.35f, 0.75f, 1f);
            foreach (BuildingPlacement building in Config.BuildLayout())
            {
                BuildingSpec spec = Config.SpecOf(building.Size);
                Gizmos.DrawWireCube(new Vector3(building.Position.x, spec.Height * 0.5f, building.Position.y), new Vector3(spec.FootprintHalfSize * 2f, spec.Height, spec.FootprintHalfSize * 2f));
            }

            Gizmos.color = new Color(1f, 0.3f, 0.3f);
            foreach (StaticBlocker blocker in Config.BuildBlockers())
            {
                Gizmos.DrawWireCube(new Vector3(blocker.Center.x, blocker.Height * 0.5f, blocker.Center.y), new Vector3(blocker.HalfSize.x * 2f, blocker.Height, blocker.HalfSize.y * 2f));
            }

            if (Course != null)
            {
                Gizmos.color = new Color(1f, 0.6f, 0.15f);
                foreach (Vector2Int block in Course.ClearBlocks)
                {
                    Vector2 center = CityLayout.BlockCenter(block.x, block.y);
                    Gizmos.DrawWireCube(new Vector3(center.x, 0.4f, center.y), new Vector3(BlockSpan, 0.4f, BlockSpan));
                }

                foreach (StaticBlocker fence in Course.Fences)
                {
                    Gizmos.DrawWireCube(new Vector3(fence.Center.x, fence.Height * 0.5f, fence.Center.y), new Vector3(fence.HalfSize.x * 2f, fence.Height, fence.HalfSize.y * 2f));
                }
            }

            Gizmos.color = new Color(0.6f, 0.6f, 0.65f, 0.6f);
            for (int k = 0; k <= CityRuntime.ChunksPerSide; k++)
            {
                float at = CityRuntime.ChunkOrigin + (k * CityRuntime.ChunkSpan);
                float from = CityRuntime.ChunkOrigin;
                float to = CityRuntime.ChunkOrigin + (CityRuntime.ChunksPerSide * CityRuntime.ChunkSpan);
                Gizmos.DrawLine(new Vector3(at, 0.5f, from), new Vector3(at, 0.5f, to));
                Gizmos.DrawLine(new Vector3(from, 0.5f, at), new Vector3(to, 0.5f, at));
            }

            // Worked out twice a second at most: the dressing has over a thousand pieces.
            if (Time.realtimeSinceStartup - _problemsAt > 0.5f || _problemsAt < 0f)
            {
                _shownProblems = FindProblems(transform, Config);
                _problemsAt = Time.realtimeSinceStartup;
            }

            Gizmos.color = Color.red;
            foreach (Problem problem in _shownProblems)
            {
                if (problem.Piece != null)
                {
                    Bounds bounds = PieceBounds(problem.Piece);
                    Gizmos.DrawWireCube(bounds.center, bounds.size + (Vector3.one * 0.6f));
                    Gizmos.DrawLine(bounds.center, bounds.center + (Vector3.up * 12f));
                }
            }
        }
#endif
    }
}
