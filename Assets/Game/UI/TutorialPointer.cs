using UnityEngine;

namespace SkylineSquabble.UI
{
    /// <summary>
    /// Where the tutorial's arrow goes for a thing in the world (story 125, the feedback session's 2026-12-07 item 9):
    /// over the thing, pointing down at it, while it is on the screen; and when it is off the screen or behind the
    /// camera, at the screen's edge on that side, pointing out toward it. Worked out here from the thing's place in
    /// the camera's picture, so it can be tested without a screen.
    /// </summary>
    public static class TutorialPointer
    {
        /// <summary>The arrow's turn when it points down. Its picture points up.</summary>
        public const float Down = 180f;

        /// <summary>
        /// The arrow's place and turn for a thing seen at <paramref name="viewport"/> (the camera's picture: 0 to 1
        /// across and up, and how far ahead; behind the camera the last is negative and the first two are mirrored
        /// through the middle). <paramref name="size"/> is the screen in the units the place is given in, measured
        /// from its middle; the arrow stays <paramref name="margin"/> inside its edges, and over a thing it sits
        /// <paramref name="lift"/> above it. True when the arrow is over the thing itself.
        /// </summary>
        public static bool Place(Vector3 viewport, Vector2 size, float margin, float lift, out Vector2 position, out float degrees)
        {
            var reach = new Vector2(Mathf.Max(1f, (size.x * 0.5f) - margin), Mathf.Max(1f, (size.y * 0.5f) - margin));
            var at = new Vector2((viewport.x - 0.5f) * size.x, (viewport.y - 0.5f) * size.y);
            bool ahead = viewport.z > 0f;
            if (ahead && Mathf.Abs(at.x) <= reach.x && Mathf.Abs(at.y) <= reach.y)
            {
                // A thing near the top has no room for the whole lift: the arrow stops at the margin, still over it.
                position = new Vector2(at.x, Mathf.Min(at.y + lift, reach.y));
                degrees = Down;
                return true;
            }

            // Behind the camera the picture is mirrored, so the way to the thing is the other way; straight behind
            // (or dead ahead, which cannot be off the screen) there is no way to speak of, and the arrow goes down.
            Vector2 way = ahead ? at : -at;
            if (way.sqrMagnitude < 1f)
            {
                way = Vector2.down;
            }

            float toEdge = Mathf.Min(reach.x / Mathf.Max(Mathf.Abs(way.x), 0.0001f), reach.y / Mathf.Max(Mathf.Abs(way.y), 0.0001f));
            position = way * toEdge;
            degrees = Mathf.Atan2(-way.x, way.y) * Mathf.Rad2Deg;
            return false;
        }

        /// <summary>
        /// An arrow over a thing must not lie over the tutorial's card, which fills the middle of the upper screen,
        /// just where a thing straight ahead is seen: an arrow at <paramref name="at"/> that would touch the card
        /// (grown by <paramref name="clearance"/> all round, for the arrow's own size) is moved straight down to just
        /// under it, onto the thing's bubble. Beside the card, under it or over it, the arrow stays where it is.
        /// </summary>
        public static Vector2 KeepUnder(Vector2 at, Rect card, float clearance)
        {
            bool beside = at.x <= card.xMin - clearance || at.x >= card.xMax + clearance;
            bool clear = at.y <= card.yMin - clearance || at.y >= card.yMax + clearance;
            return beside || clear ? at : new Vector2(at.x, card.yMin - clearance);
        }

        /// <summary>The way an arrow turned by <paramref name="degrees"/> points on the screen: up at 0, down at 180, right at -90.</summary>
        public static Vector2 Pointing(float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            return new Vector2(-Mathf.Sin(radians), Mathf.Cos(radians));
        }
    }
}
