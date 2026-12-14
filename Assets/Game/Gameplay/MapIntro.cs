using UnityEngine;

namespace SkylineSquabble.Gameplay
{
    /// <summary>The picture the map's introduction shows.</summary>
    public enum MapIntroShot : byte
    {
        None = 0,

        /// <summary>The camera turns round the city.</summary>
        City = 1,

        /// <summary>The map's Ferris wheel, with its name and a line under it.</summary>
        Gimmick = 2
    }

    /// <summary>
    /// The map's introduction (story 126): before the first round of a match the camera turns round the city and then
    /// shows the map's Ferris wheel with its name. It is the first part of that round's countdown, which is longer by
    /// its length: the host's clock runs it, so every machine sees the same length and nothing new is sent. What is
    /// here is arithmetic on that clock and on where the camera stands, asked by the rules, the camera, the screen and
    /// the sounds.
    /// </summary>
    public static class MapIntro
    {
        /// <summary>The most the wheel's camera may stand off the wheel's face, in degrees: past it the wheel is seen nearly edge on.</summary>
        public const float MostSkewDegrees = 45f;

        /// <summary>How many places <see cref="GimmickSides"/> gives for the wheel's camera.</summary>
        public const int SideCount = 4;

        /// <summary>While the host says the introduction runs, a screen's own clock for it never reaches the end.</summary>
        const float LeastLeft = 0.001f;

        /// <summary>A wheel nearer the middle of the map than this, in metres, has no "city side".</summary>
        const float MiddleMetres = 1f;

        /// <summary>
        /// How long the introduction lasts: the moment the camera stands where its turn begins (the loading screen
        /// lifts meanwhile), the turn round the city, and the wheel where the map has one.
        /// </summary>
        public static float Seconds(GameConfig config, bool hasGimmick)
        {
            return Mathf.Max(0f, config.MapIntroLeadSeconds) + Mathf.Max(0f, config.MapIntroCitySeconds) + GimmickSeconds(config, hasGimmick);
        }

        /// <summary>
        /// How long the introduction before a round is. Only a match's first round has one, where whoever begins the
        /// rounds asks for it: that round begins from <see cref="MatchPhase.Waiting"/>, the rounds after it and a
        /// rematch from <see cref="MatchPhase.Finished"/>.
        /// </summary>
        public static float SecondsBefore(MatchPhase from, bool asked, GameConfig config, bool hasGimmick)
        {
            return asked && from == MatchPhase.Waiting ? Seconds(config, hasGimmick) : 0f;
        }

        /// <summary>How much of the introduction is left on a countdown's clock: none once the count itself runs, and none outside the countdown.</summary>
        public static float Left(MatchPhase phase, float phaseTimer, GameConfig config)
        {
            return phase == MatchPhase.Countdown ? Mathf.Max(0f, phaseTimer - config.CountdownSeconds) : 0f;
        }

        /// <summary>The picture for what is left of the introduction: the city first, the wheel for the last of it.</summary>
        public static MapIntroShot ShotAt(float left, GameConfig config, bool hasGimmick)
        {
            if (left <= 0f)
            {
                return MapIntroShot.None;
            }

            return left > GimmickSeconds(config, hasGimmick) ? MapIntroShot.City : MapIntroShot.Gimmick;
        }

        /// <summary>How far the turn round the city has come, from 0 to 1: 0 while the camera still stands at its start.</summary>
        public static float CityProgress(float left, GameConfig config, bool hasGimmick)
        {
            float city = Mathf.Max(0f, config.MapIntroCitySeconds);
            return city > 0f ? Mathf.Clamp01(1f - ((left - GimmickSeconds(config, hasGimmick)) / city)) : 1f;
        }

        /// <summary>How far the wheel's picture has come, from 0 to 1.</summary>
        public static float GimmickProgress(float left, GameConfig config)
        {
            float gimmick = Mathf.Max(0f, config.MapIntroGimmickSeconds);
            return gimmick > 0f ? Mathf.Clamp01(1f - (left / gimmick)) : 1f;
        }

        /// <summary>
        /// The clock a screen shows the introduction by. The host's word comes in steps, and a camera moved by it
        /// alone would move in steps; so the screen runs its own clock down, kept within <paramref name="lead"/>
        /// seconds of the host's. It starts and ends with the host's, and stops with it (a game alone, paused).
        /// </summary>
        public static float Follow(float shown, float fromHost, float deltaTime, float lead)
        {
            if (fromHost <= 0f)
            {
                return 0f;
            }

            if (shown <= 0f)
            {
                return fromHost;
            }

            return Mathf.Clamp(shown - deltaTime, Mathf.Max(fromHost - lead, LeastLeft), fromHost + lead);
        }

        /// <summary>
        /// The side of the city the turn ends on, as a compass bearing in degrees (0 is +Z, 90 is +X): across the
        /// middle from the wheel, so the last of the turn looks over the city at it. With no wheel, or one in the
        /// middle, it ends on the south side.
        /// </summary>
        public static float CityEndDegrees(Vector2 wheelHome, bool hasGimmick)
        {
            return hasGimmick && wheelHome.sqrMagnitude > MiddleMetres * MiddleMetres ? Mathf.Atan2(-wheelHome.x, -wheelHome.y) * Mathf.Rad2Deg : 180f;
        }

        /// <summary>
        /// Where the camera is on its turn round the city: on a circle round the middle, coming
        /// <see cref="GameConfig.MapIntroTurnDegrees"/> round to <paramref name="endDegrees"/>.
        /// </summary>
        public static Vector3 CityEye(float progress, float endDegrees, GameConfig config)
        {
            float degrees = endDegrees - ((1f - Mathf.Clamp01(progress)) * config.MapIntroTurnDegrees);
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(radians) * config.MapIntroEyeDistance, config.MapIntroEyeHeight, Mathf.Cos(radians) * config.MapIntroEyeDistance);
        }

        /// <summary>
        /// The ways from the wheel its camera may stand, on the ground, best first. The best looks from the side of
        /// the city's middle, as the end of the turn did, but no more than <see cref="MostSkewDegrees"/> off the
        /// wheel's face; then the same off the other way; then the two on the wheel's other face.
        /// </summary>
        public static void GimmickSides(Vector2 wheelHome, Vector2 wheelPlane, Vector2[] sides)
        {
            Vector2 plane = wheelPlane.sqrMagnitude > 0f ? wheelPlane.normalized : Vector2.up;
            var across = new Vector2(-plane.y, plane.x);
            Vector2 inward = wheelHome.sqrMagnitude > MiddleMetres * MiddleMetres ? -wheelHome.normalized : across;
            Vector2 face = Vector2.Dot(inward, across) >= 0f ? across : -across;
            float skew = Mathf.Clamp(Vector2.SignedAngle(face, inward), -MostSkewDegrees, MostSkewDegrees);
            sides[0] = Turned(face, skew);
            sides[1] = Turned(face, -skew);
            sides[2] = Turned(-face, -skew);
            sides[3] = Turned(-face, skew);
        }

        /// <summary>
        /// Where the wheel's camera stands: <see cref="GameConfig.MapIntroGimmickDistance"/> from the axle along
        /// <paramref name="side"/> and a little above it, coming nearer by <see cref="GameConfig.MapIntroGimmickPush"/>
        /// of that as the picture goes on.
        /// </summary>
        public static Vector3 GimmickEye(Vector3 axle, Vector2 side, float progress, GameConfig config)
        {
            float distance = config.MapIntroGimmickDistance * (1f - (config.MapIntroGimmickPush * Mathf.Clamp01(progress)));
            return axle + new Vector3(side.x * distance, config.MapIntroGimmickLift, side.y * distance);
        }

        static float GimmickSeconds(GameConfig config, bool hasGimmick)
        {
            return hasGimmick ? Mathf.Max(0f, config.MapIntroGimmickSeconds) : 0f;
        }

        static Vector2 Turned(Vector2 way, float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            return new Vector2((way.x * cos) - (way.y * sin), (way.x * sin) + (way.y * cos));
        }
    }
}
