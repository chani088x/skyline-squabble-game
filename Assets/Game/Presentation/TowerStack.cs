using System.Collections.Generic;
using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>The pieces a tower is stacked from (story 092 step 2), each a Blender model in CityTowers.fbx.</summary>
    public enum TowerPieceKind
    {
        Lobby,
        Storey,
        Band,
        Cap,
        Roof
    }

    /// <summary>One piece of a tower, where it stands.</summary>
    public struct TowerPiece
    {
        public TowerPieceKind Kind;

        /// <summary>The tier it belongs to, 0 at the bottom (the lobby and the roof have none: 0).</summary>
        public int Tier;

        /// <summary>A storey's look: which of its windows are lit at night (0 for the other pieces).</summary>
        public int Look;

        /// <summary>Its bottom's height above the ground, in metres.</summary>
        public float Bottom;

        /// <summary>How far it is stretched up: a band's height in metres (it is modelled 1 m high), 1 for the rest.</summary>
        public float Stretch;
    }

    /// <summary>
    /// How a downtown tower is stacked from its Blender pieces (story 092 step 2, tools/blender/city_towers.py): the
    /// tiers the code-made towers had (each 0.62 of the height left, the last all of it; each 0.72 as wide as the
    /// one below), the bottom tier on a lobby, whole storeys up each tier, a plain band of wall filling what is left
    /// under the ledge on top, the roof on the last ledge. Storeys are never stretched, so their windows keep their
    /// shape whatever the tower's height.
    ///
    /// It takes as many of the city's random numbers as the code-made windows did, in the same order (one per
    /// window column of each row of their grid, tier by tier), so what the city draws after the towers (container
    /// colours, the hills) stays as it was. They pick each storey's look.
    /// </summary>
    public static class TowerStack
    {
        /// <summary>How far the bottom tier's pieces reach from the middle (city_towers.py MODEL_HALF): the huge class's.</summary>
        public const float ModelHalf = 7f;

        /// <summary>How much narrower each tier is than the one below (city_towers.py TIER_SHRINK).</summary>
        public const float TierShrink = 0.72f;

        /// <summary>The share of the height left that a tier takes, the last tier taking all of it.</summary>
        public const float TierShare = 0.62f;

        public const float StoreyHeight = 2.8f;
        public const float LobbyHeight = 4.2f;
        public const float CapHeight = 0.6f;
        public const int MaxTiers = 3;
        public const int StoreyLooks = 3;

        // A band thinner than this is left out: the ledge covers it.
        const float ThinnestBand = 0.05f;

        // The code-made windows' grid, which the random numbers follow: its rows from 2.2 m over a tier's bottom to
        // 1 m under its top, 2.8 m apart; its columns from 1.4 m in from one edge to 1.2 m in from the other, 2.5 m apart.
        const float OldRowsFrom = 2.2f;
        const float OldRowsTo = 1f;
        const float OldRowStep = 2.8f;
        const float OldColumnsFrom = 1.4f;
        const float OldColumnsTo = 1.2f;
        const float OldColumnStep = 2.5f;

        /// <summary>How far a tier's pieces reach from the middle on a tower <see cref="ModelHalf"/> wide.</summary>
        public static float TierHalf(int tier)
        {
            return ModelHalf * Mathf.Pow(TierShrink, tier);
        }

        /// <summary>
        /// The pieces of a tower <paramref name="height"/> high (to its top ledge), of 1 + <paramref name="variant"/>
        /// tiers, its footprint <paramref name="halfSize"/> each way from the middle as the city laid it out, bottom
        /// to top. Takes the code-made windows' share of <paramref name="random"/>.
        /// </summary>
        public static void Stack(float height, byte variant, Vector2 halfSize, System.Random random, List<TowerPiece> into)
        {
            into.Clear();
            int tiers = Mathf.Min(1 + variant, MaxTiers);
            float bottom = 0f;
            float remaining = height;
            Vector2 half = halfSize;
            for (int tier = 0; tier < tiers; tier++)
            {
                // The same sums as the code-made towers, so the window grid and its random numbers come out the same.
                float tierHeight = tier == tiers - 1 ? remaining : remaining * TierShare;
                int draws = OldWindowDraws(half, bottom + OldRowsFrom, bottom + tierHeight - OldRowsTo);
                float top = bottom + tierHeight;
                float floor = bottom;
                if (tier == 0)
                {
                    into.Add(new TowerPiece { Kind = TowerPieceKind.Lobby, Bottom = floor, Stretch = 1f });
                    floor += LobbyHeight;
                }

                int storeys = Mathf.Max(0, Mathf.FloorToInt((top - floor) / StoreyHeight));
                for (int i = 0; i < draws || i < storeys; i++)
                {
                    int look = i < draws ? Mathf.Min((int)(random.NextDouble() * StoreyLooks), StoreyLooks - 1) : i % StoreyLooks;
                    if (i < storeys)
                    {
                        into.Add(new TowerPiece { Kind = TowerPieceKind.Storey, Tier = tier, Look = look, Bottom = floor + (i * StoreyHeight), Stretch = 1f });
                    }
                }

                float filled = floor + (storeys * StoreyHeight);
                if (top - filled > ThinnestBand)
                {
                    into.Add(new TowerPiece { Kind = TowerPieceKind.Band, Tier = tier, Bottom = filled, Stretch = top - filled });
                }

                into.Add(new TowerPiece { Kind = TowerPieceKind.Cap, Tier = tier, Bottom = top, Stretch = 1f });
                bottom += tierHeight;
                remaining -= tierHeight;
                half *= TierShrink;
            }

            into.Add(new TowerPiece { Kind = TowerPieceKind.Roof, Bottom = bottom + CapHeight, Stretch = 1f });
        }

        /// <summary>
        /// How many random numbers the code-made windows of one tier took (story 092: kept so the city's later
        /// random numbers stay where they were): one per window column of each row, a column lighting the two
        /// opposite windows of a pair of sides.
        /// </summary>
        public static int OldWindowDraws(Vector2 half, float from, float to)
        {
            int count = 0;
            for (float y = from; y < to; y += OldRowStep)
            {
                for (float x = -half.x + OldColumnsFrom; x <= half.x - OldColumnsTo; x += OldColumnStep)
                {
                    count++;
                }

                for (float z = -half.y + OldColumnsFrom; z <= half.y - OldColumnsTo; z += OldColumnStep)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>The tower pieces' meshes (story 092 step 2), loaded from CityTowers.fbx when the project is rebuilt.</summary>
    [System.Serializable]
    public sealed class TowerModels
    {
        public Mesh Lobby;
        public Mesh LobbyFar;
        public Mesh Roof;
        public Mesh RoofFar;

        /// <summary>By tier, then look: [tier * <see cref="TowerStack.StoreyLooks"/> + look].</summary>
        public Mesh[] Storeys;
        public Mesh[] StoreysFar;

        /// <summary>By tier.</summary>
        public Mesh[] Bands;
        public Mesh[] BandsFar;
        public Mesh[] Caps;
        public Mesh[] CapsFar;

        /// <summary>True when every piece is there.</summary>
        public bool IsComplete =>
            Lobby != null && LobbyFar != null && Roof != null && RoofFar != null
            && Full(Storeys, TowerStack.MaxTiers * TowerStack.StoreyLooks) && Full(StoreysFar, TowerStack.MaxTiers * TowerStack.StoreyLooks)
            && Full(Bands, TowerStack.MaxTiers) && Full(BandsFar, TowerStack.MaxTiers)
            && Full(Caps, TowerStack.MaxTiers) && Full(CapsFar, TowerStack.MaxTiers);

        /// <summary>The mesh of a piece, near or far away.</summary>
        public Mesh MeshOf(in TowerPiece piece, bool far)
        {
            switch (piece.Kind)
            {
                case TowerPieceKind.Lobby: return far ? LobbyFar : Lobby;
                case TowerPieceKind.Roof: return far ? RoofFar : Roof;
                case TowerPieceKind.Storey: return (far ? StoreysFar : Storeys)[(piece.Tier * TowerStack.StoreyLooks) + piece.Look];
                case TowerPieceKind.Band: return (far ? BandsFar : Bands)[piece.Tier];
                default: return (far ? CapsFar : Caps)[piece.Tier];
            }
        }

        static bool Full(Mesh[] meshes, int count)
        {
            return meshes != null && meshes.Length == count && System.Array.TrueForAll(meshes, mesh => mesh != null);
        }
    }
}
