using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>What a city block is used for.</summary>
    public enum DistrictKind : byte
    {
        Residential = 0,
        Midtown = 1,
        Downtown = 2,
        Plaza = 3,
        Park = 4,
        Harbor = 5
    }

    /// <summary>The kind of immovable structure a blocker represents.</summary>
    public enum BlockerKind : byte
    {
        Skyscraper = 0,
        Containers = 1,
        Fountain = 2,
        FerrisWheel = 3,
        Fence = 4
    }

    /// <summary>An immovable rectangle in the world.</summary>
    [System.Serializable]
    public struct StaticBlocker
    {
        public Vector2 Center;
        public Vector2 HalfSize;
        public float Height;
        public BlockerKind Kind;
        public byte Variant;
    }

    /// <summary>
    /// An original open-world city, generated from a seed so the host and every client build the same
    /// one: a road grid, districts, liftable buildings and immovable structures.
    /// </summary>
    public sealed class CityLayout
    {
        public const int BlocksPerSide = 9;
        public const float Pitch = 40f;
        public const float RoadWidth = 10f;
        public const float BlockHalfSize = 15f;
        public const float RingRoad = 180f;
        public const float CoastHalfSize = 200f;
        public const int TintCount = 6;

        const int Middle = BlocksPerSide / 2;
        const float SpawnExtent = 140f;

        static readonly Vector2Int[] PerimeterSlots =
        {
            new Vector2Int(-1, -1), new Vector2Int(0, -1), new Vector2Int(1, -1), new Vector2Int(-1, 0),
            new Vector2Int(1, 0), new Vector2Int(-1, 1), new Vector2Int(0, 1), new Vector2Int(1, 1)
        };

        static readonly Vector2Int[] CornerSlots =
        {
            new Vector2Int(-1, -1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(1, 1)
        };

        readonly DistrictKind[,] _districts = new DistrictKind[BlocksPerSide, BlocksPerSide];

        public CityLayout(int seed)
        {
            var random = new System.Random(seed);
            var buildings = new List<BuildingPlacement>(480);
            var blockers = new List<StaticBlocker>(64);
            for (int j = 0; j < BlocksPerSide; j++)
            {
                for (int i = 0; i < BlocksPerSide; i++)
                {
                    DistrictKind district = Classify(i, j);
                    _districts[i, j] = district;
                    Vector2 center = BlockCenter(i, j);
                    switch (district)
                    {
                        case DistrictKind.Residential: FillResidential(center, random, buildings); break;
                        case DistrictKind.Midtown: FillMidtown(center, random, buildings); break;
                        case DistrictKind.Downtown: FillDowntown(center, random, buildings, blockers); break;
                        case DistrictKind.Plaza: blockers.Add(Blocker(center, new Vector2(5f, 5f), 3f, BlockerKind.Fountain, 0)); break;
                        case DistrictKind.Harbor: FillHarbor(center, random, buildings, blockers); break;
                    }
                }
            }

            blockers.Add(Blocker(FerrisWheelCenter, new Vector2(3.5f, 11f), 44f, BlockerKind.FerrisWheel, 0));
            Buildings = buildings.ToArray();
            Blockers = blockers.ToArray();

            var spawnPoints = new List<Vector2>(64);
            for (float x = -SpawnExtent; x <= SpawnExtent; x += Pitch)
            {
                for (float z = -SpawnExtent; z <= SpawnExtent; z += Pitch)
                {
                    spawnPoints.Add(new Vector2(x, z));
                }
            }

            SpawnPoints = spawnPoints.ToArray();
        }

        public BuildingPlacement[] Buildings { get; }
        public StaticBlocker[] Blockers { get; }

        /// <summary>Road intersections a monster may start on.</summary>
        public Vector2[] SpawnPoints { get; }

        /// <summary>Where the park's Ferris wheel stands.</summary>
        public static Vector2 FerrisWheelCenter => BlockCenter(7, 6);

        public DistrictKind DistrictAt(int i, int j)
        {
            return _districts[i, j];
        }

        public static Vector2 BlockCenter(int i, int j)
        {
            return new Vector2((i - Middle) * Pitch, (j - Middle) * Pitch);
        }

        /// <summary>Nearest road centre line to a coordinate on one axis.</summary>
        public static float NearestRoad(float value)
        {
            float line = (Mathf.Round((value - (Pitch * 0.5f)) / Pitch) * Pitch) + (Pitch * 0.5f);
            return Mathf.Clamp(line, -RingRoad, RingRoad);
        }

        static DistrictKind Classify(int i, int j)
        {
            int distance = Mathf.Max(Mathf.Abs(i - Middle), Mathf.Abs(j - Middle));
            if (distance == 0)
            {
                return DistrictKind.Plaza;
            }

            bool bigPark = i >= 6 && i <= 7 && j >= 5 && j <= 6;
            bool smallPark = i == 1 && j >= 2 && j <= 3;
            if (bigPark || smallPark)
            {
                return DistrictKind.Park;
            }

            if (i == BlocksPerSide - 1 && j >= 1 && j <= 6)
            {
                return DistrictKind.Harbor;
            }

            if (distance == 1)
            {
                return DistrictKind.Downtown;
            }

            return distance == 2 ? DistrictKind.Midtown : DistrictKind.Residential;
        }

        static void FillResidential(Vector2 center, System.Random random, List<BuildingPlacement> buildings)
        {
            foreach (Vector2Int slot in PerimeterSlots)
            {
                if (random.NextDouble() < 0.18)
                {
                    continue;
                }

                BuildingSize size = random.NextDouble() < 0.14 ? BuildingSize.Medium : BuildingSize.Small;
                AddBuilding(buildings, center + ((Vector2)slot * 10f), size, slot, random);
            }
        }

        static void FillMidtown(Vector2 center, System.Random random, List<BuildingPlacement> buildings)
        {
            foreach (Vector2Int slot in CornerSlots)
            {
                if (random.NextDouble() < 0.1)
                {
                    continue;
                }

                BuildingSize size = random.NextDouble() < 0.3 ? BuildingSize.Large : BuildingSize.Medium;
                AddBuilding(buildings, center + ((Vector2)slot * 7.5f), size, slot, random);
            }
        }

        static void FillDowntown(Vector2 center, System.Random random, List<BuildingPlacement> buildings, List<StaticBlocker> blockers)
        {
            Vector2Int tower = CornerSlots[random.Next(CornerSlots.Length)];
            float halfSize = 6f + ((float)random.NextDouble() * 1.5f);
            float height = 40f + ((float)random.NextDouble() * 45f);
            blockers.Add(Blocker(center + ((Vector2)tower * 6.5f), new Vector2(halfSize, halfSize), height, BlockerKind.Skyscraper, (byte)random.Next(3)));
            foreach (Vector2Int slot in CornerSlots)
            {
                if (slot != tower)
                {
                    AddBuilding(buildings, center + ((Vector2)slot * 8f), BuildingSize.Large, slot, random);
                }
            }
        }

        static void FillHarbor(Vector2 center, System.Random random, List<BuildingPlacement> buildings, List<StaticBlocker> blockers)
        {
            for (int row = -1; row <= 1; row++)
            {
                float height = 2.6f * (1 + random.Next(2));
                blockers.Add(Blocker(center + new Vector2(-4f, row * 8f), new Vector2(7f, 2.4f), height, BlockerKind.Containers, (byte)random.Next(3)));
            }

            AddBuilding(buildings, center + new Vector2(9f, -8f), BuildingSize.Medium, new Vector2Int(1, 0), random);
            AddBuilding(buildings, center + new Vector2(9f, 8f), BuildingSize.Medium, new Vector2Int(1, 0), random);
        }

        static StaticBlocker Blocker(Vector2 center, Vector2 halfSize, float height, BlockerKind kind, byte variant)
        {
            return new StaticBlocker { Center = center, HalfSize = halfSize, Height = height, Kind = kind, Variant = variant };
        }

        static void AddBuilding(List<BuildingPlacement> buildings, Vector2 position, BuildingSize size, Vector2Int outward, System.Random random)
        {
            int turns;
            if (outward.x != 0 && outward.y != 0)
            {
                turns = random.NextDouble() < 0.5 ? (outward.y > 0 ? 0 : 2) : (outward.x > 0 ? 1 : 3);
            }
            else if (outward.y != 0)
            {
                turns = outward.y > 0 ? 0 : 2;
            }
            else
            {
                turns = outward.x > 0 ? 1 : 3;
            }

            buildings.Add(new BuildingPlacement(position.x, position.y, size)
            {
                Variant = (byte)random.Next(3),
                QuarterTurns = (byte)turns,
                TintIndex = (byte)random.Next(TintCount)
            });
        }
    }

    /// <summary>Road-following navigation over the city's grid.</summary>
    public static class CityRouter
    {
        const float OnRoadMargin = 5.5f;
        const float FinalApproach = 6f;

        /// <summary>The point to walk toward next on the way from one place to another.</summary>
        public static Vector2 NextWaypoint(CityLayout city, Vector2 from, Vector2 to)
        {
            if (city == null)
            {
                return to;
            }

            Vector2 roadTarget = NearestRoadPoint(to);
            if ((from - roadTarget).magnitude <= FinalApproach || (from - to).magnitude <= FinalApproach || InTheSameBlock(from, to))
            {
                return to;
            }

            float roadX = CityLayout.NearestRoad(from.x);
            float roadZ = CityLayout.NearestRoad(from.y);
            bool onVertical = Mathf.Abs(from.x - roadX) <= OnRoadMargin;
            bool onHorizontal = Mathf.Abs(from.y - roadZ) <= OnRoadMargin;
            if (!onVertical && !onHorizontal)
            {
                return Mathf.Abs(from.x - roadX) < Mathf.Abs(from.y - roadZ)
                    ? new Vector2(roadX, from.y)
                    : new Vector2(from.x, roadZ);
            }

            bool targetOnVertical = Mathf.Abs(roadTarget.x - CityLayout.NearestRoad(roadTarget.x)) < 0.01f;
            if (targetOnVertical)
            {
                if (onVertical && Mathf.Approximately(roadX, roadTarget.x))
                {
                    return roadTarget;
                }

                return onHorizontal
                    ? new Vector2(roadTarget.x, roadZ)
                    : new Vector2(roadX, CityLayout.NearestRoad(roadTarget.y));
            }

            if (onHorizontal && Mathf.Approximately(roadZ, roadTarget.y))
            {
                return roadTarget;
            }

            return onVertical
                ? new Vector2(roadX, roadTarget.y)
                : new Vector2(CityLayout.NearestRoad(roadTarget.x), roadZ);
        }

        /// <summary>
        /// True when both points are off the roads in one block: the way is then straight across it. Without this a
        /// target deep in a block (the Ferris wheel's boarding spot, 13 m from the road) left a band where heading
        /// straight on had stopped and the way back to the road began, and the AI went back and forth in it
        /// (2026-12-02).
        /// </summary>
        static bool InTheSameBlock(Vector2 from, Vector2 to)
        {
            return Mathf.RoundToInt(from.x / CityLayout.Pitch) == Mathf.RoundToInt(to.x / CityLayout.Pitch)
                && Mathf.RoundToInt(from.y / CityLayout.Pitch) == Mathf.RoundToInt(to.y / CityLayout.Pitch)
                && Mathf.Abs(from.x - CityLayout.NearestRoad(from.x)) > OnRoadMargin
                && Mathf.Abs(from.y - CityLayout.NearestRoad(from.y)) > OnRoadMargin;
        }

        /// <summary>The closest point on any road centre line.</summary>
        public static Vector2 NearestRoadPoint(Vector2 point)
        {
            float roadX = CityLayout.NearestRoad(point.x);
            float roadZ = CityLayout.NearestRoad(point.y);
            return Mathf.Abs(point.x - roadX) < Mathf.Abs(point.y - roadZ)
                ? new Vector2(roadX, point.y)
                : new Vector2(point.x, roadZ);
        }
    }
}
