using System;
using SkylineSquabble.Gameplay;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// The shapes of the city's dressing (story 061), as the code drew them before they moved into
    /// CityDressing.prefab: each Decor piece about its own pivot, and the city-wide ground, road paint and
    /// coast in world coordinates. The baker saves them as meshes; the game draws the parked cars' shape
    /// for its moving traffic too.
    /// </summary>
    public static class CityDressingShapes
    {
        static readonly Color Sand = CityRuntime.Hex("F4E0B0");
        static readonly Color MidtownTile = CityRuntime.Hex("E6E1D3");
        static readonly Color DowntownStone = CityRuntime.Hex("C7C9D9");
        static readonly Color HarborGround = CityRuntime.Hex("B3B6C2");
        static readonly Color TrafficLightCase = CityRuntime.Hex("4A4F63");
        static readonly Color StopLight = MeshBuilder.Emissive(CityRuntime.Hex("FF6F6F"));
        static readonly Color GoLight = MeshBuilder.Emissive(CityRuntime.Hex("7FE0A0"));
        static readonly Color Wheel = CityRuntime.Hex("3A3F52");
        static readonly Color Coral = CityRuntime.Hex("FF8A7A");
        static readonly Color Crane = CityRuntime.Hex("FFD66B");

        /// <summary>The parked and moving cars' colours, and the names of the parked cars' Decor prefabs.</summary>
        public static readonly Color[] CarColors = { CityRuntime.Hex("FFFFFF"), CityRuntime.Hex("FF8A7A"), CityRuntime.Hex("8AA8FF"), CityRuntime.Hex("FFD66B"), CityRuntime.Hex("7FE0C3"), CityRuntime.Hex("C9B6FF") };
        public static readonly string[] CarColorNames = { "White", "Coral", "Blue", "Yellow", "Mint", "Lilac" };

        /// <summary>Where a lamp's light hangs from its pivot: past the bulb over the road (the lamp faces +z).</summary>
        public static readonly Vector3 LampLightPoint = new Vector3(0f, 3.1f, 1.6f);

        /// <summary>A street lamp, its arm and bulb reaching toward +z (the road).</summary>
        public static void Lamp(MeshBuilder builder)
        {
            builder.AddBox(new Vector3(0f, 1.8f, 0f), new Vector3(0.16f, 3.6f, 0.16f), CityRuntime.LampPost);
            builder.AddBox(new Vector3(0f, 3.55f, 0.5f), new Vector3(0.12f, 0.12f, 1.12f), CityRuntime.LampPost);
            builder.AddBox(new Vector3(0f, 3.42f, 1f), new Vector3(0.42f, 0.2f, 0.42f), CityRuntime.Bulb);
        }

        /// <summary>A tree a metre and a bit tall in the trunk, its pivot on the ground; scaled whole per tree.</summary>
        public static void Tree(MeshBuilder builder)
        {
            builder.AddCylinder(Vector3.zero, 0.24f, 1.3f, CityRuntime.Trunk, 6);
            builder.AddSphere(Vector3.up * 2.4f, new Vector3(1.3f, 1.4f, 1.3f), CityRuntime.Leaf, 8, 6);
            builder.AddSphere(new Vector3(0.4f, 3.2f, 0.2f), Vector3.one * 0.78f, CityRuntime.LeafLight, 8, 6);
        }

        /// <summary>A car, nose toward +z, its pivot on the road.</summary>
        public static void Car(MeshBuilder builder, Color body)
        {
            builder.AddBox(new Vector3(0f, 0.55f, 0f), new Vector3(1.5f, 0.55f, 3f), body);
            builder.AddBox(new Vector3(0f, 1.05f, -0.15f), new Vector3(1.28f, 0.5f, 1.5f), CityRuntime.GlassDark);
            foreach (float z in new[] { -0.95f, 0.95f })
            {
                builder.AddBox(new Vector3(-0.72f, 0.26f, z), new Vector3(0.22f, 0.52f, 0.52f), Wheel);
                builder.AddBox(new Vector3(0.72f, 0.26f, z), new Vector3(0.22f, 0.52f, 0.52f), Wheel);
            }
        }

        /// <summary>A traffic light, its lamps facing +z.</summary>
        public static void TrafficLight(MeshBuilder builder)
        {
            builder.AddBox(new Vector3(0f, 1.6f, 0f), new Vector3(0.16f, 3.2f, 0.16f), CityRuntime.LampPost);
            builder.AddBox(new Vector3(0f, 3.3f, 0f), new Vector3(0.45f, 0.9f, 0.45f), TrafficLightCase);
            builder.AddBox(new Vector3(0f, 3.5f, 0.25f), new Vector3(0.22f, 0.22f, 0.05f), StopLight);
            builder.AddBox(new Vector3(0f, 3.1f, 0.25f), new Vector3(0.22f, 0.22f, 0.05f), GoLight);
        }

        /// <summary>
        /// How far a pond's bank reaches from its middle, in metres: the model's (story 128,
        /// tools/blender/park_pond.py, OUTER).
        /// </summary>
        public const float PondOuterRadius = 4.8f;

        /// <summary>A tree's trunk stands at least this far outside a pond's bank.</summary>
        public const float PondTreeClearance = 1.2f;

        /// <summary>How far from a pond's middle a tree's trunk stands at the least.</summary>
        public const float PondKeepOut = PondOuterRadius + PondTreeClearance;

        /// <summary>
        /// Where a tree meant for a spot stands with a pond nearby: where it was meant when that is clear of the
        /// pond, and else straight out from the pond's middle to just clear of it (east, from the very middle).
        /// </summary>
        public static Vector2 OffThePond(Vector2 spot, Vector2 pond, float keepOut = PondKeepOut)
        {
            Vector2 from = spot - pond;
            float apart = from.magnitude;
            if (apart >= keepOut)
            {
                return spot;
            }

            Vector2 outward = apart > 0.001f ? from / apart : Vector2.right;
            return pond + (outward * keepOut);
        }

        /// <summary>
        /// A park's pond as the baker first makes it, flat on its pivot. The pond that is seen is the model put on
        /// its Decor prefab afterwards (story 128, PondModel in the editor).
        /// </summary>
        public static void Pond(MeshBuilder builder)
        {
            builder.AddFlat(Vector3.zero, 11f, 7f, CityRuntime.SeaColor);
        }

        /// <summary>A block's sidewalk and the ground inside it, in its district's colour, about the block's middle.</summary>
        public static void BlockGround(MeshBuilder builder, DistrictKind district)
        {
            builder.AddFlat(new Vector3(0f, 0.14f, 0f), 30f, 30f, CityRuntime.Sidewalk);
            builder.AddFlat(new Vector3(0f, 0.2f, 0f), 26.8f, 26.8f, GroundColor(district));
        }

        /// <summary>The sand the city stands on and the road surface inside the ring road, in world coordinates.</summary>
        public static void Ground(MeshBuilder builder)
        {
            float coast = CityLayout.CoastHalfSize;
            float road = (CityLayout.RingRoad + (CityLayout.RoadWidth * 0.5f)) * 2f;
            builder.AddBox(new Vector3(0f, -1.5f, 0f), new Vector3(coast * 2f, 3f, coast * 2f), Sand);
            builder.AddFlat(new Vector3(0f, 0.03f, 0f), road, road, CityRuntime.Road);
        }

        /// <summary>The lane dashes and the crossings' zebra stripes, each put in the builder of the area it lies in.</summary>
        public static void RoadPaint(Func<float, float, MeshBuilder> areaAt)
        {
            for (float line = -CityLayout.RingRoad; line <= CityLayout.RingRoad; line += CityLayout.Pitch)
            {
                for (float along = -176f; along <= 176f; along += 8f)
                {
                    if (Mathf.Abs(along - CityLayout.NearestRoad(along)) < 8f)
                    {
                        continue;
                    }

                    areaAt(line, along).AddFlat(new Vector3(line, 0.07f, along), 0.3f, 3.6f, CityRuntime.Paint);
                    areaAt(along, line).AddFlat(new Vector3(along, 0.07f, line), 3.6f, 0.3f, CityRuntime.Paint);
                }

                for (float cross = -CityLayout.RingRoad; cross <= CityLayout.RingRoad; cross += CityLayout.Pitch)
                {
                    MeshBuilder paint = areaAt(line, cross);
                    for (int stripe = -3; stripe <= 3; stripe++)
                    {
                        float offset = stripe * 1.3f;
                        paint.AddFlat(new Vector3(line + offset, 0.07f, cross + 6.8f), 0.7f, 2.4f, CityRuntime.Paint);
                        paint.AddFlat(new Vector3(line + offset, 0.07f, cross - 6.8f), 0.7f, 2.4f, CityRuntime.Paint);
                        paint.AddFlat(new Vector3(line + 6.8f, 0.07f, cross + offset), 2.4f, 0.7f, CityRuntime.Paint);
                        paint.AddFlat(new Vector3(line - 6.8f, 0.07f, cross + offset), 2.4f, 0.7f, CityRuntime.Paint);
                    }
                }
            }
        }

        /// <summary>The breakwaters and their pillars, the pier and its gantries, the harbour cranes and the lighthouse, in world coordinates.</summary>
        public static void Coast(MeshBuilder coast)
        {
            foreach (float z in new[] { -192.5f, 192.5f })
            {
                coast.AddBox(new Vector3(0f, 7.4f, z), new Vector3(350f, 0.7f, 8f), CityRuntime.Concrete);
                AddPillars(coast, z, true);
            }

            coast.AddBox(new Vector3(-192.5f, 7.4f, 0f), new Vector3(8f, 0.7f, 350f), CityRuntime.Concrete);
            AddPillars(coast, -192.5f, false);

            coast.AddBox(new Vector3(0f, 7.6f, 340f), new Vector3(12f, 0.8f, 290f), CityRuntime.Concrete);
            foreach (float z in new[] { 280f, 400f })
            {
                coast.AddBox(new Vector3(-7f, 20f, z), new Vector3(2f, 44f, 2f), Coral);
                coast.AddBox(new Vector3(7f, 20f, z), new Vector3(2f, 44f, 2f), Coral);
                coast.AddBox(new Vector3(0f, 36f, z), new Vector3(16f, 2f, 2f), Coral);
            }

            foreach (float z in new[] { -100f, -60f, -20f, 20f })
            {
                coast.AddBox(new Vector3(190f, 13f, z), new Vector3(1.6f, 26f, 1.6f), Crane);
                coast.AddBox(new Vector3(182f, 26f, z), new Vector3(30f, 1.4f, 1.4f), Crane);
            }

            var lighthouse = new Vector3(-190f, 0f, -190f);
            coast.AddCylinder(lighthouse, 4f, 16f, Color.white, 14);
            coast.AddCylinder(lighthouse + (Vector3.up * 8f), 4.05f, 4f, Coral, 14);
            coast.AddCylinder(lighthouse + (Vector3.up * 16f), 2.4f, 3.5f, CityRuntime.GlassLit, 12);
            coast.AddCone(lighthouse + (Vector3.up * 19.5f), 3f, 3f, Coral, 12);
        }

        static void AddPillars(MeshBuilder builder, float fixedAxis, bool alongX)
        {
            for (float along = -168f; along <= 168f; along += 24f)
            {
                var position = alongX ? new Vector3(along, 3.5f, fixedAxis) : new Vector3(fixedAxis, 3.5f, along);
                builder.AddBox(position, new Vector3(1.5f, 7f, 1.5f), CityRuntime.Concrete);
            }
        }

        /// <summary>The ground inside a block of each district.</summary>
        public static Color GroundColor(DistrictKind district)
        {
            switch (district)
            {
                case DistrictKind.Midtown: return MidtownTile;
                case DistrictKind.Downtown: return DowntownStone;
                case DistrictKind.Plaza: return CityRuntime.PlazaTile;
                case DistrictKind.Park: return CityRuntime.ParkGrass;
                case DistrictKind.Harbor: return HarborGround;
                default: return CityRuntime.Grass;
            }
        }
    }
}
