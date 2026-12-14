using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.EditorTools
{
    /// <summary>
    /// The game's art built from solids in code. The monsters are the exception: they are modeled in
    /// Blender (tools/blender/monsters.py) and read by <see cref="MonsterModels"/>.
    /// </summary>
    public static class ArtFactory
    {
        static readonly Color Dark = Hex("3A2A44");
        static readonly Color White = Hex("FFFFFF");

        public static Color Hex(string rgb)
        {
            ColorUtility.TryParseHtmlString("#" + rgb, out Color color);
            return color;
        }

        /// <summary>The hats a player can put on a monster, each with its base at the origin.</summary>
        public static Mesh[] BuildHats()
        {
            var crown = new MeshBuilder();
            crown.AddCylinder(Vector3.zero, 0.56f, 0.32f, Hex("FFD66B"), 14);
            for (int i = 0; i < 5; i++)
            {
                float angle = i / 5f * Mathf.PI * 2f;
                crown.AddCone(new Vector3(Mathf.Cos(angle) * 0.44f, 0.3f, Mathf.Sin(angle) * 0.44f), 0.15f, 0.36f, Hex("FFD66B"), 8);
            }

            crown.AddSphere(new Vector3(0f, 0.18f, 0.56f), new Vector3(0.11f, 0.11f, 0.06f), Hex("FF6F91"), 8, 6);

            var topHat = new MeshBuilder();
            topHat.AddCylinder(Vector3.zero, 0.8f, 0.09f, Dark, 16);
            topHat.AddCylinder(new Vector3(0f, 0.09f, 0f), 0.52f, 0.86f, Dark, 16);
            topHat.AddCylinder(new Vector3(0f, 0.1f, 0f), 0.54f, 0.16f, Hex("FF9EC4"), 16);

            var bow = new MeshBuilder();
            bow.AddSphere(new Vector3(-0.42f, 0.3f, 0f), new Vector3(0.42f, 0.3f, 0.2f), Hex("FF6F91"), 12, 8);
            bow.AddSphere(new Vector3(0.42f, 0.3f, 0f), new Vector3(0.42f, 0.3f, 0.2f), Hex("FF6F91"), 12, 8);
            bow.AddSphere(new Vector3(0f, 0.3f, 0f), new Vector3(0.17f, 0.2f, 0.22f), Hex("FFE3EE"), 10, 8);

            var partyHat = new MeshBuilder();
            partyHat.AddCone(Vector3.zero, 0.5f, 1.15f, Hex("7FE0C3"), 14);
            partyHat.AddCylinder(Vector3.zero, 0.53f, 0.1f, Hex("FFD66B"), 14);
            partyHat.AddSphere(new Vector3(0f, 1.18f, 0f), Vector3.one * 0.16f, Hex("FFD66B"), 8, 6);

            return new[] { crown.ToMesh("Hat_Crown"), topHat.ToMesh("Hat_TopHat"), bow.ToMesh("Hat_Bow"), partyHat.ToMesh("Hat_Party") };
        }

        public static Mesh BuildRing()
        {
            var builder = new MeshBuilder();
            builder.AddRing(0.86f, 1f, White);
            return builder.ToMesh("Ring");
        }

        public static Mesh BuildDot()
        {
            var builder = new MeshBuilder();
            builder.AddSphere(Vector3.zero, new Vector3(0.22f, 0.22f, 0.22f), White, 10, 8);
            return builder.ToMesh("Dot");
        }

        public static Mesh BuildDebris()
        {
            var builder = new MeshBuilder();
            builder.AddBox(Vector3.zero, Vector3.one, White);
            return builder.ToMesh("Debris");
        }

        /// <summary>The body of a defence tank: a low hull on two tracks, about 4.6 m long.</summary>
        public static Mesh BuildTankHull()
        {
            var builder = new MeshBuilder();
            Color hull = Hex("7C9A62");
            Color deck = Hex("93B377");
            Color track = Hex("3E4A46");
            builder.AddBox(new Vector3(0f, 1.05f, 0f), new Vector3(3f, 1.1f, 4.6f), hull);
            builder.AddBox(new Vector3(0f, 1.7f, -0.3f), new Vector3(2.4f, 0.3f, 3.2f), deck);
            builder.AddBox(new Vector3(-1.55f, 0.5f, 0f), new Vector3(0.8f, 1f, 5f), track);
            builder.AddBox(new Vector3(1.55f, 0.5f, 0f), new Vector3(0.8f, 1f, 5f), track);
            builder.AddBox(new Vector3(-0.9f, 1.25f, 2.32f), new Vector3(0.4f, 0.3f, 0.1f), MeshBuilder.Emissive(Hex("FFF3B0")));
            builder.AddBox(new Vector3(0.9f, 1.25f, 2.32f), new Vector3(0.4f, 0.3f, 0.1f), MeshBuilder.Emissive(Hex("FFF3B0")));
            return builder.ToMesh("TankHull");
        }

        /// <summary>The turret, with its pivot at the origin and the gun along +Z.</summary>
        public static Mesh BuildTankTurret()
        {
            var builder = new MeshBuilder();
            builder.AddSphere(new Vector3(0f, 0.45f, 0f), new Vector3(1.2f, 0.75f, 1.35f), Hex("86A86B"), 16, 10);
            builder.Transform = Matrix4x4.TRS(new Vector3(0f, 0.55f, 0.8f), Quaternion.Euler(90f, 0f, 0f), Vector3.one);
            builder.AddCylinder(Vector3.zero, 0.22f, 2.6f, Hex("5F7A4C"), 10);
            builder.AddCylinder(new Vector3(0f, 2.4f, 0f), 0.32f, 0.35f, Hex("3E4A46"), 10);
            builder.Transform = Matrix4x4.identity;
            builder.AddSphere(new Vector3(0f, 1.3f, -0.4f), new Vector3(0.24f, 0.24f, 0.24f), MeshBuilder.Emissive(Hex("FFD34D")), 10, 8);
            return builder.ToMesh("TankTurret");
        }

        /// <summary>An exclamation mark shown over a tank that has found a monster.</summary>
        public static Mesh BuildIconAlert()
        {
            var builder = new MeshBuilder();
            Color red = MeshBuilder.Emissive(Hex("FF4B4B"));
            builder.AddBox(new Vector3(0f, 1.75f, 0f), new Vector3(0.6f, 1.9f, 0.3f), red);
            builder.AddBox(new Vector3(0f, 0.3f, 0f), new Vector3(0.6f, 0.6f, 0.3f), red);
            return builder.ToMesh("IconAlert");
        }

        /// <summary>A question mark shown over a tank that suspects something.</summary>
        public static Mesh BuildIconQuestion()
        {
            var builder = new MeshBuilder();
            Color yellow = MeshBuilder.Emissive(Hex("FFD34D"));
            builder.AddBox(new Vector3(0f, 2.5f, 0f), new Vector3(1.5f, 0.45f, 0.3f), yellow);
            builder.AddBox(new Vector3(0.53f, 1.95f, 0f), new Vector3(0.45f, 0.9f, 0.3f), yellow);
            builder.AddBox(new Vector3(0.25f, 1.45f, 0f), new Vector3(1f, 0.4f, 0.3f), yellow);
            builder.AddBox(new Vector3(0f, 1.05f, 0f), new Vector3(0.45f, 0.5f, 0.3f), yellow);
            builder.AddBox(new Vector3(0f, 0.3f, 0f), new Vector3(0.5f, 0.5f, 0.3f), yellow);
            return builder.ToMesh("IconQuestion");
        }

        /// <summary>A low pile of broken pieces about one metre in radius; it is scaled to the blast.</summary>
        public static Mesh BuildRubble()
        {
            var builder = new MeshBuilder();
            var random = new System.Random(4411);
            Color[] colors = { Hex("9A9AA2"), Hex("B9B2A6"), Hex("7E7A86"), Hex("C9BFAE") };
            for (int i = 0; i < 22; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float distance = Mathf.Sqrt((float)random.NextDouble()) * 0.85f;
                float width = 0.14f + ((float)random.NextDouble() * 0.2f);
                float height = 0.06f + ((float)random.NextDouble() * 0.2f);
                builder.Transform = Matrix4x4.TRS(
                    new Vector3(Mathf.Cos(angle) * distance, height * 0.5f, Mathf.Sin(angle) * distance),
                    Quaternion.Euler(0f, (float)random.NextDouble() * 90f, ((float)random.NextDouble() * 24f) - 12f),
                    Vector3.one);
                builder.AddBox(Vector3.zero, new Vector3(width * 1.6f, height, width), colors[random.Next(colors.Length)]);
            }

            builder.Transform = Matrix4x4.identity;
            return builder.ToMesh("Rubble");
        }

        // ---- terrain vegetation

        /// <summary>A pine about ten metres tall, for the hills.</summary>
        public static Mesh BuildPineTree()
        {
            var builder = new MeshBuilder();
            Color needles = Hex("4FA36B");
            builder.AddCylinder(Vector3.zero, 0.5f, 3f, Hex("8A6B4A"), 8);
            builder.AddCone(new Vector3(0f, 2.2f, 0f), 3.2f, 4.5f, needles, 10);
            builder.AddCone(new Vector3(0f, 4.7f, 0f), 2.5f, 4f, Hex("5DB579"), 10);
            builder.AddCone(new Vector3(0f, 7.1f, 0f), 1.7f, 3.4f, Hex("6CC487"), 10);
            return builder.ToMesh("TerrainPine");
        }

        /// <summary>A round-topped tree about nine metres tall, for the low ground.</summary>
        public static Mesh BuildRoundTree()
        {
            var builder = new MeshBuilder();
            builder.AddCylinder(Vector3.zero, 0.6f, 3.6f, Hex("8A6B4A"), 8);
            builder.AddSphere(new Vector3(0f, 6f, 0f), new Vector3(3.6f, 3.1f, 3.6f), Hex("6DC46A"), 12, 9);
            builder.AddSphere(new Vector3(1.6f, 7.4f, 0.6f), new Vector3(2.1f, 1.9f, 2.1f), Hex("84D27C"), 10, 8);
            return builder.ToMesh("TerrainRoundTree");
        }

        /// <summary>Three flowers on short stems, scattered over the meadows as a terrain detail.</summary>
        public static Mesh BuildFlowerClump()
        {
            var builder = new MeshBuilder();
            Color stem = Hex("5DB579");
            Vector3[] spots = { new Vector3(-0.35f, 0f, 0.1f), new Vector3(0.3f, 0f, -0.25f), new Vector3(0.05f, 0f, 0.4f) };
            string[] petals = { "FF8FC4", "FFE08A", "FFFFFF" };
            for (int i = 0; i < spots.Length; i++)
            {
                float height = 0.55f + (i * 0.14f);
                builder.AddBox(spots[i] + (Vector3.up * (height * 0.5f)), new Vector3(0.07f, height, 0.07f), stem);
                builder.AddSphere(spots[i] + (Vector3.up * height), new Vector3(0.2f, 0.14f, 0.2f), MeshBuilder.Emissive(Hex(petals[i])), 8, 6);
            }

            return builder.ToMesh("TerrainFlowers");
        }

        // ---- course kit (training ground)

        /// <summary>A 4 m fence section along X: two posts and two rails.</summary>
        public static Mesh BuildFenceSection()
        {
            var builder = new MeshBuilder();
            Color post = Hex("8A6B4A");
            Color rail = Hex("D9BB8C");
            builder.AddBox(new Vector3(-1.8f, 1.7f, 0f), new Vector3(0.45f, 3.4f, 0.45f), post);
            builder.AddBox(new Vector3(1.8f, 1.7f, 0f), new Vector3(0.45f, 3.4f, 0.45f), post);
            builder.AddBox(new Vector3(0f, 1.2f, 0f), new Vector3(4f, 0.35f, 0.25f), rail);
            builder.AddBox(new Vector3(0f, 2.5f, 0f), new Vector3(4f, 0.35f, 0.25f), rail);
            return builder.ToMesh("KitFenceSection");
        }

        /// <summary>A unit cube standing on the ground; a gate leaf or a raft is this, scaled.</summary>
        public static Mesh BuildKitBlock(string name, string color)
        {
            var builder = new MeshBuilder();
            builder.AddBox(new Vector3(0f, 0.5f, 0f), Vector3.one, Hex(color));
            return builder.ToMesh(name);
        }

        public static Mesh BuildGatePost()
        {
            var builder = new MeshBuilder();
            // Wider than the 1.2 m the course allows it. A fence that runs up to a gate ends on that
            // line: its rail ends lay exactly in the post's face and z-fought, and its own end post
            // reaches up to 3 cm further. At 1.32 m both end well inside the post (story 036).
            builder.AddBox(new Vector3(0f, 4f, 0f), new Vector3(1.32f, 8f, 1.32f), Hex("5C6B8A"));
            builder.AddBox(new Vector3(0f, 8.2f, 0f), new Vector3(1.6f, 0.5f, 1.6f), Hex("7F90B5"));
            builder.AddSphere(new Vector3(0f, 8.9f, 0f), new Vector3(0.45f, 0.45f, 0.45f), MeshBuilder.Emissive(Hex("FFD34D")), 10, 8);
            return builder.ToMesh("KitGatePost");
        }

        public static Mesh BuildPadlock()
        {
            var builder = new MeshBuilder();
            builder.AddBox(new Vector3(0f, 0f, 0f), new Vector3(1.6f, 1.4f, 1.6f), MeshBuilder.Emissive(Hex("FFC83D")));
            builder.AddBox(new Vector3(-0.45f, 1.1f, 0f), new Vector3(0.25f, 0.9f, 0.25f), Hex("9AA6C4"));
            builder.AddBox(new Vector3(0.45f, 1.1f, 0f), new Vector3(0.25f, 0.9f, 0.25f), Hex("9AA6C4"));
            builder.AddBox(new Vector3(0f, 1.55f, 0f), new Vector3(1.15f, 0.25f, 0.25f), Hex("9AA6C4"));
            return builder.ToMesh("KitPadlock");
        }

        /// <summary>The fixed rim of a pressure plate, one metre in radius.</summary>
        public static Mesh BuildPlateBase()
        {
            var builder = new MeshBuilder();
            builder.AddCylinder(Vector3.zero, 1f, 0.12f, Hex("59607A"), 24);
            return builder.ToMesh("KitPlateBase");
        }

        /// <summary>The part of a pressure plate that sinks.</summary>
        public static Mesh BuildPlateTop()
        {
            var builder = new MeshBuilder();
            builder.AddCylinder(Vector3.zero, 0.86f, 0.4f, Hex("F2F2F2"), 24);
            return builder.ToMesh("KitPlateTop");
        }

        public static Mesh BuildWater()
        {
            var builder = new MeshBuilder();
            builder.AddFlat(Vector3.zero, 1f, 1f, Hex("4FB4EE"));
            return builder.ToMesh("KitWater");
        }

        public static Mesh BuildCheckpointPole()
        {
            var builder = new MeshBuilder();
            builder.AddCylinder(Vector3.zero, 1.2f, 0.25f, Hex("59607A"), 16);
            builder.AddBox(new Vector3(0f, 4f, 0f), new Vector3(0.3f, 8f, 0.3f), Hex("F2F2F2"));
            return builder.ToMesh("KitCheckpointPole");
        }

        public static Mesh BuildCheckpointFlag()
        {
            var builder = new MeshBuilder();
            builder.AddBox(new Vector3(1.35f, 0f, 0f), new Vector3(2.7f, 1.7f, 0.14f), Hex("FFFFFF"));
            return builder.ToMesh("KitCheckpointFlag");
        }

        /// <summary>The ring on the ground under an item.</summary>
        public static Mesh BuildPickupRing()
        {
            var builder = new MeshBuilder();
            builder.AddRing(1.5f, 1.9f, MeshBuilder.Emissive(Hex("FFE9A8")));
            return builder.ToMesh("KitPickupRing");
        }

        public static Mesh BuildItemKey()
        {
            var builder = new MeshBuilder();
            Color gold = MeshBuilder.Emissive(Hex("FFC83D"));
            builder.AddBox(new Vector3(0f, 0.2f, 0f), new Vector3(0.3f, 1.9f, 0.3f), gold);
            builder.AddBox(new Vector3(0f, 1.5f, 0f), new Vector3(1.1f, 0.9f, 0.3f), gold);
            builder.AddBox(new Vector3(0.4f, -0.55f, 0f), new Vector3(0.5f, 0.25f, 0.3f), gold);
            builder.AddBox(new Vector3(0.4f, -0.1f, 0f), new Vector3(0.5f, 0.25f, 0.3f), gold);
            return builder.ToMesh("KitItemKey");
        }

        /// <summary>A flying drop of water, longer along +Z, its direction of flight.</summary>
        public static Mesh BuildWaterDrop()
        {
            var builder = new MeshBuilder();
            builder.AddSphere(Vector3.zero, new Vector3(0.55f, 0.55f, 0.85f), MeshBuilder.Emissive(Hex("8FE3FF")), 12, 9);
            return builder.ToMesh("WaterDrop");
        }

        public static Mesh BuildItemTrophy()
        {
            var builder = new MeshBuilder();
            Color gold = MeshBuilder.Emissive(Hex("FFD34D"));
            builder.AddCylinder(new Vector3(0f, -0.8f, 0f), 0.7f, 0.25f, Hex("8A6B4A"), 14);
            builder.AddCylinder(new Vector3(0f, -0.55f, 0f), 0.18f, 0.7f, gold, 10);
            builder.AddCylinder(new Vector3(0f, 0.15f, 0f), 0.75f, 1.1f, gold, 16);
            builder.AddBox(new Vector3(-0.95f, 0.75f, 0f), new Vector3(0.35f, 0.5f, 0.18f), gold);
            builder.AddBox(new Vector3(0.95f, 0.75f, 0f), new Vector3(0.35f, 0.5f, 0.18f), gold);
            return builder.ToMesh("KitItemTrophy");
        }

        public static Mesh BuildPuff()
        {
            var builder = new MeshBuilder();
            builder.AddSphere(Vector3.zero, Vector3.one, White, 12, 9);
            return builder.ToMesh("Puff");
        }
    }
}
