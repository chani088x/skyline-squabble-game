using UnityEngine;

namespace SkylineSquabble.Presentation
{
    /// <summary>
    /// The arithmetic of the news broadcast (story 132): where the helicopter flies, what its camera takes in, how
    /// often it draws a picture, and where a tower's big screen hangs. No scene and no state, so it is checked
    /// alone (NewsBroadcastTests). The round itself is our teammate's (their HelicopterOrbitCamera): sine across, cosine
    /// ahead, a steady turn.
    /// </summary>
    public static class NewsBroadcast
    {
        /// <summary>
        /// The layer of the helicopter and of the screens. The helicopter's own camera leaves it out: a screen
        /// in its picture would be read from the texture being drawn into.
        /// </summary>
        public const int Layer = 28;

        /// <summary>The opening of a screen's casing, 16 to 9, in metres (tools/blender/broadcast.py SCREEN_WIDE, SCREEN_HIGH).</summary>
        public const float ScreenWide = 11f;
        public const float ScreenHigh = 6.1875f;

        /// <summary>How wide a bar of the casing is across (broadcast.py BAR).</summary>
        public const float FrameBar = 0.5f;

        /// <summary>How far out from the casing's wall side the picture lies (broadcast.py FACE_DEPTH).</summary>
        public const float FaceDepth = 0.34f;

        /// <summary>The wall left free on each side of a screen that had to shrink to fit.</summary>
        public const float ScreenSideGap = 0.3f;

        const float FullTurn = 360f;

        // A picture that is due within this is drawn now: sixty frames of a sixtieth do not quite add up to a second.
        const float DueSlack = 0.00001f;

        /// <summary>
        /// The middle of the monsters still up (health above zero) among the first <paramref name="count"/> seats,
        /// and how far the farthest of them is from it. False when none is up.
        /// </summary>
        public static bool Middle(Vector2[] places, float[] health, int count, out Vector2 middle, out float reach)
        {
            middle = Vector2.zero;
            reach = 0f;
            int seats = Mathf.Min(count, Mathf.Min(places.Length, health.Length));
            int living = 0;
            for (int i = 0; i < seats; i++)
            {
                if (health[i] > 0f)
                {
                    middle += places[i];
                    living++;
                }
            }

            if (living == 0)
            {
                return false;
            }

            middle /= living;
            for (int i = 0; i < seats; i++)
            {
                if (health[i] > 0f)
                {
                    reach = Mathf.Max(reach, Vector2.Distance(places[i], middle));
                }
            }

            return true;
        }

        /// <summary>
        /// How wide the helicopter's round is: <paramref name="beyond"/> outside the monster furthest from the
        /// middle (<paramref name="reach"/> away), so it never flies over one of them and loses it under its
        /// camera, and no wider than <paramref name="widest"/>.
        /// </summary>
        public static float Round(float reach, float beyond, float widest)
        {
            return Mathf.Min(beyond + Mathf.Max(0f, reach), Mathf.Max(beyond, widest));
        }

        /// <summary>
        /// Where the helicopter is on its round about <paramref name="middle"/> (the ground's x and z): north of it
        /// at no turn, east of it a quarter turn on.
        /// </summary>
        public static Vector3 Place(Vector2 middle, float degrees, float radius, float altitude)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector3(middle.x + (Mathf.Sin(radians) * radius), altitude, middle.y + (Mathf.Cos(radians) * radius));
        }

        /// <summary>The round's angle after some time, kept within one turn.</summary>
        public static float Turn(float degrees, float degreesPerSecond, float seconds)
        {
            return Mathf.Repeat(degrees + (degreesPerSecond * seconds), FullTurn);
        }

        /// <summary>
        /// A point gliding after another: the same wherever the frames fall, and never past what it follows.
        /// </summary>
        public static Vector2 Follow(Vector2 from, Vector2 to, float sharpness, float seconds)
        {
            return Vector2.Lerp(from, to, Share(sharpness, seconds));
        }

        /// <summary><see cref="Follow(Vector2, Vector2, float, float)"/> for one number.</summary>
        public static float Follow(float from, float to, float sharpness, float seconds)
        {
            return Mathf.Lerp(from, to, Share(sharpness, seconds));
        }

        static float Share(float sharpness, float seconds)
        {
            return 1f - Mathf.Exp(-Mathf.Max(0f, sharpness) * Mathf.Max(0f, seconds));
        }

        /// <summary>
        /// The camera's angle of view, in degrees, that takes in every monster up: twice the angle from the middle
        /// to the farthest of them and a margin round it, seen from <paramref name="distance"/> away.
        /// </summary>
        public static float Zoom(float reach, float distance, float margin, float narrowest, float widest)
        {
            float wanted = 2f * Mathf.Atan2(reach + margin, Mathf.Max(distance, 1f)) * Mathf.Rad2Deg;
            return Mathf.Clamp(wanted, narrowest, widest);
        }

        /// <summary>
        /// True on the frames the camera draws a picture: <paramref name="perSecond"/> of them a second, however
        /// many frames the screen draws. After a stall it draws once; the pictures missed are not made up for.
        /// </summary>
        public static bool FeedDue(ref float waited, float seconds, float perSecond)
        {
            if (perSecond <= 0f)
            {
                waited = 0f;
                return false;
            }

            float every = 1f / perSecond;
            waited += seconds;
            if (waited + DueSlack < every)
            {
                return false;
            }

            waited = waited >= every * 2f ? 0f : Mathf.Max(0f, waited - every);
            return true;
        }

        /// <summary>How high the helicopter flies: clear of the tallest tower, and never under its lowest flight.</summary>
        public static float Altitude(float tallest, float clearance, float lowest)
        {
            return Mathf.Max(lowest, tallest + clearance);
        }

        /// <summary>
        /// The wall of a tower that looks away from the middle of the map (the ground's x and z), as a step along
        /// one axis. Its other screen hangs on the wall opposite.
        /// </summary>
        public static Vector2 Outward(Vector2 tower)
        {
            return Mathf.Abs(tower.x) >= Mathf.Abs(tower.y)
                ? new Vector2(tower.x < 0f ? -1f : 1f, 0f)
                : new Vector2(0f, tower.y < 0f ? -1f : 1f);
        }

        /// <summary>
        /// The stretch of plain wall a screen hangs on, on a tower <paramref name="height"/> tall stacked in
        /// <paramref name="tiers"/> tiers as <see cref="TowerStack"/> stacks them, each narrower than the one below:
        /// the tier the <paramref name="wanted"/> height falls in. A screen hung across two tiers would stand off
        /// the narrower one.
        /// </summary>
        /// <param name="bottom">Where that tier's wall is clear of the lobby, or of the ledge of the tier below.</param>
        /// <param name="top">Where its own ledge begins.</param>
        /// <returns>The tier, 0 at the bottom.</returns>
        public static int ScreenTier(float height, int tiers, float wanted, out float bottom, out float top)
        {
            // The same sums as TowerStack.Stack: a tier takes its share of the height left, the last all of it.
            int last = Mathf.Clamp(tiers, 1, TowerStack.MaxTiers) - 1;
            float floor = 0f;
            float remaining = height;
            int tier = 0;
            float tierHeight = last == 0 ? remaining : remaining * TowerStack.TierShare;
            while (tier < last && wanted >= floor + tierHeight)
            {
                floor += tierHeight;
                remaining -= tierHeight;
                tier++;
                tierHeight = tier == last ? remaining : remaining * TowerStack.TierShare;
            }

            // The bottom tier stands on the lobby's glass; an upper one has the ledge of the tier below round its foot.
            bottom = floor + (tier == 0 ? TowerStack.LobbyHeight : TowerStack.CapHeight);
            top = floor + tierHeight;
            return tier;
        }

        /// <summary>
        /// How much a screen shrinks to fit a wall <paramref name="across"/> wide each way from its middle and
        /// <paramref name="band"/> high; 1 on a wall big enough for its casing.
        /// </summary>
        public static float ScreenScale(float across, float band)
        {
            float wide = ((across * 2f) - (ScreenSideGap * 2f)) / (ScreenWide + (FrameBar * 2f));
            float high = band / (ScreenHigh + (FrameBar * 2f));
            return Mathf.Clamp01(Mathf.Min(wide, high));
        }

        /// <summary>
        /// Where a screen's casing hangs, from the foot of its tower: <paramref name="off"/> out from the wall
        /// that stands <paramref name="wall"/> from the tower's middle and looks along <paramref name="facing"/>,
        /// at the <paramref name="wanted"/> height or as near it as keeps the casing, shrunk by
        /// <paramref name="scale"/>, between the wall's <paramref name="bottom"/> and <paramref name="top"/>.
        /// </summary>
        public static Vector3 ScreenPlace(float wall, float bottom, float top, float scale, Vector2 facing, float wanted, float off)
        {
            float halfHigh = ((ScreenHigh * 0.5f) + FrameBar) * scale;
            float lowest = bottom + halfHigh;
            float up = Mathf.Clamp(wanted, lowest, Mathf.Max(lowest, top - halfHigh));
            return new Vector3(facing.x * (wall + off), up, facing.y * (wall + off));
        }

        /// <summary>
        /// The sheet the picture shows on: the casing's opening, facing +z, the picture the right way round for
        /// someone in front of it (who looks along -z, so their left is +x). A new mesh each call.
        /// </summary>
        public static Mesh BuildFace()
        {
            float x = ScreenWide * 0.5f;
            float y = ScreenHigh * 0.5f;
            var mesh = new Mesh { name = "BroadcastFace" };
            mesh.vertices = new[] { new Vector3(x, -y, 0f), new Vector3(-x, -y, 0f), new Vector3(-x, y, 0f), new Vector3(x, y, 0f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            mesh.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            mesh.triangles = new[] { 0, 3, 2, 0, 2, 1 };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
