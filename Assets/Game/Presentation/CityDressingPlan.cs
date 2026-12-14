using System;
using System.Collections.Generic;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>What a piece of the city's dressing is (story 061).</summary>
    public enum DressingKind
    {
        BlockGround,
        Lamp,
        ParkedCar,
        Tree,
        Pond,
        TrafficLight
    }

    /// <summary>One piece of the city's dressing as the code laid it out: a Decor prefab and where it goes.</summary>
    public struct DressingPiece
    {
        public DressingKind Kind;

        /// <summary>Where the piece's pivot stands in the world.</summary>
        public Vector3 Position;

        /// <summary>Turn about the vertical, in degrees.</summary>
        public float Yaw;

        public float Scale;

        /// <summary>A parked car's colour (an index into <see cref="CityDressingShapes.CarColors"/>), or a block's district.</summary>
        public int Variant;

        /// <summary>The city block the piece belongs to, or (-1, -1) for the street's.</summary>
        public Vector2Int Block;
    }

    /// <summary>
    /// How the code dressed the city before story 061 moved the dressing into a prefab the team edits by hand:
    /// every lamp, parked car, tree, pond, block's ground and traffic light, in the order and with the random
    /// numbers the code used. The baker builds CityDressing.prefab from it once. The game walks it at
    /// startup only to take the same random numbers as before, so the towers drawn after it keep their
    /// colours and windows, and to place the balloons; what is seen comes from the prefab.
    /// </summary>
    public sealed class CityDressingPlan
    {
        /// <summary>How far from the fountain the plaza's trees stand.</summary>
        public const float PlazaTreeRadius = 11f;

        /// <summary>A lamp stands this far out from its block's middle, and this far either side of the middle of that side.</summary>
        const float LampOut = 14.2f;
        const float LampAside = 8f;

        /// <summary>A parked car stands this far out from its block's middle, in the road's parking strip.</summary>
        const float CarOut = 16.1f;
        const float CarSpread = 10f;
        const double CarChance = 0.45;

        /// <summary>A traffic light stands this far along both roads from a crossing's middle.</summary>
        const float TrafficLightOffset = 5.6f;

        const int MaximumBalloons = 14;
        const float TreeGround = 0.2f;
        const float PondHeight = 0.24f;
        const float CarHeight = 0.03f;

        public readonly List<DressingPiece> Pieces = new List<DressingPiece>(1400);

        /// <summary>Where the balloons are tied.</summary>
        public readonly List<Vector3> BalloonAnchors = new List<Vector3>(MaximumBalloons);

        readonly CityLayout _city;
        readonly CourseLayout _course;
        readonly System.Random _random;

        CityDressingPlan(CityLayout city, CourseLayout course, System.Random random)
        {
            _city = city;
            _course = course;
            _random = random;
        }

        /// <summary>
        /// Lays the dressing out. <paramref name="cleared"/> tells which ground is left empty (the lobby's
        /// copy): a block whose middle is there gets nothing, nor a traffic light standing there.
        /// <paramref name="random"/> is the city's dressing random (seed + 1), moved on as the code moved it.
        /// </summary>
        public static CityDressingPlan Make(CityLayout city, CourseLayout course, Func<Vector2, bool> cleared, System.Random random)
        {
            var plan = new CityDressingPlan(city, course, random);
            for (float line = -CityLayout.RingRoad; line <= CityLayout.RingRoad; line += CityLayout.Pitch)
            {
                for (float cross = -CityLayout.RingRoad; cross <= CityLayout.RingRoad; cross += CityLayout.Pitch)
                {
                    var at = new Vector2(line + TrafficLightOffset, cross + TrafficLightOffset);
                    if (!cleared(at))
                    {
                        plan.Add(DressingKind.TrafficLight, new Vector3(at.x, 0f, at.y), 0f, 1f, 0, new Vector2Int(-1, -1));
                    }
                }
            }

            for (int j = 0; j < CityLayout.BlocksPerSide; j++)
            {
                for (int i = 0; i < CityLayout.BlocksPerSide; i++)
                {
                    if (!cleared(CityLayout.BlockCenter(i, j)))
                    {
                        plan.DressBlock(i, j);
                    }
                }
            }

            return plan;
        }

        void DressBlock(int i, int j)
        {
            var block = new Vector2Int(i, j);
            Vector2 center = CityLayout.BlockCenter(i, j);
            DistrictKind district = _city.DistrictAt(i, j);
            Add(DressingKind.BlockGround, new Vector3(center.x, 0f, center.y), 0f, 1f, (int)district, block);

            foreach (Vector2 outward in new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right })
            {
                var along = new Vector2(outward.y, outward.x);
                float yaw = Mathf.Atan2(outward.x, outward.y) * Mathf.Rad2Deg;
                Vector2 first = center + (outward * LampOut) + (along * LampAside);
                Vector2 second = center + (outward * LampOut) - (along * LampAside);
                Add(DressingKind.Lamp, new Vector3(first.x, 0f, first.y), yaw, 1f, 0, block);
                Add(DressingKind.Lamp, new Vector3(second.x, 0f, second.y), yaw, 1f, 0, block);
                if (district != DistrictKind.Park && _random.NextDouble() < CarChance)
                {
                    Vector2 at = center + (outward * CarOut) + (along * Range(-CarSpread, CarSpread));
                    bool alongZ = Mathf.Abs(along.y) > 0.5f;
                    int colour = _random.Next(CityDressingShapes.CarColors.Length);
                    Add(DressingKind.ParkedCar, new Vector3(at.x, CarHeight, at.y), alongZ ? 0f : 90f, 1f, colour, block);
                }
            }

            // A block a course has taken over keeps its lawn and lamps but nothing that would stand in the way.
            if (_course != null && _course.Clears(i, j))
            {
                return;
            }

            // The plaza is where the opening's two monsters stand: a balloon there ran its string through one.
            if ((district == DistrictKind.Park || district == DistrictKind.Midtown) && BalloonAnchors.Count < MaximumBalloons && ((i + j) % 2) == 0)
            {
                BalloonAnchors.Add(new Vector3(center.x + 14.4f, 0.3f, center.y - 3f));
            }

            switch (district)
            {
                case DistrictKind.Residential:
                    Tree(block, center + new Vector2(Range(-2f, 2f), Range(-2f, 2f)), 1.5f);
                    Tree(block, center + new Vector2(Range(-3f, 3f), Range(-3f, 3f)), 1.1f);
                    break;

                case DistrictKind.Midtown:
                    Tree(block, center, 1.3f);
                    break;

                case DistrictKind.Plaza:
                    // Only the far (north) side of the ring is planted. The opening films the plaza
                    // from the road to the south with a monster at each side of the fountain; a full
                    // ring put a tree inside each monster and three more between them and the camera.
                    for (int k = 1; k <= 3; k++)
                    {
                        float radians = k / 8f * Mathf.PI * 2f;
                        Tree(block, center + (new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * PlazaTreeRadius), 1.1f);
                    }

                    break;

                case DistrictKind.Park:
                    Park(block, center);
                    break;
            }
        }

        void Park(Vector2Int block, Vector2 center)
        {
            bool hasWheel = (center - CityLayout.FerrisWheelCenter).sqrMagnitude < 1f;
            for (int k = 0; k < 16; k++)
            {
                Vector2 spot = center + new Vector2(Range(-12.5f, 12.5f), Range(-12.5f, 12.5f));
                if (!hasWheel || Mathf.Abs(spot.x - center.x) > 7f)
                {
                    // A park without the wheel has a pond in its middle: a tree meant for the pond stands at its
                    // edge instead (story 128). No random number more or less, so the towers keep their colours.
                    Tree(block, hasWheel ? spot : CityDressingShapes.OffThePond(spot, center), Range(1f, 1.7f));
                }
            }

            if (!hasWheel)
            {
                Add(DressingKind.Pond, new Vector3(center.x, PondHeight, center.y), 0f, 1f, 0, block);
            }
        }

        void Tree(Vector2Int block, Vector2 at, float scale)
        {
            Add(DressingKind.Tree, new Vector3(at.x, TreeGround, at.y), 0f, scale, 0, block);
        }

        void Add(DressingKind kind, Vector3 position, float yaw, float scale, int variant, Vector2Int block)
        {
            Pieces.Add(new DressingPiece { Kind = kind, Position = position, Yaw = yaw, Scale = scale, Variant = variant, Block = block });
        }

        float Range(float min, float max)
        {
            return min + ((float)_random.NextDouble() * (max - min));
        }
    }
}
