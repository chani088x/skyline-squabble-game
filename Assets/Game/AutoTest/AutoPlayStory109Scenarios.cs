#if AUTOTEST
using System.Collections;
using System.IO;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// The feedback session's 2026-12-06 items. <c>slap-front</c> (story 109): the player slaps an opponent far in
    /// front of it, 40 degrees off the aim and just inside the front reach; the slap lands, and the slapper's body
    /// lunges the way beyond its arm's reach so the hand gets there (a near slap does not lunge). A sheet of side
    /// pictures through the slap, looking down, a near slap straight ahead above and the far one below at the same
    /// scale; and a picture from the player's camera.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // Where the player stands for the far slap: this far back from a crossing, the opponent this far along the
        // cross road from the crossing's middle, so it is 10.5 m away at 40 degrees, on the road.
        const float SlapFrontBack = 8f;
        const float SlapFrontAcross = 6.75f;
        const float SlapNearAhead = 6f;

        // The side pictures: this many through a slap, one before the press and the rest this far apart in game
        // time, with the game slowed so each is drawn.
        const int SlapPictureColumns = 6;
        const float SlapPictureEvery = 0.06f;
        const float SlapPictureTimeScale = 0.3f;

        // The side pictures look down from this high, with this much room around the two bodies; nothing nearer the
        // camera than that room in front of them is drawn, so the houses beside the road do not hide them.
        const float SlapPictureDown = 50f;
        const float SlapPictureRoom = 3f;

        int _slapsLanded;
        int _slapsMissed;

        void CountSlaps(SimEvent simEvent)
        {
            if (simEvent.Monster != View.LocalSlot)
            {
                return;
            }

            _slapsLanded += simEvent.Kind == SimEventKind.Slapped ? 1 : 0;
            _slapsMissed += simEvent.Kind == SimEventKind.SlapMissed ? 1 : 0;
        }

        static Bounds BoundsOf(MonsterView monster)
        {
            Bounds bounds = monster.Renderers[0].bounds;
            foreach (Renderer part in monster.Renderers)
            {
                bounds.Encapsulate(part.bounds);
            }

            return bounds;
        }

        IEnumerator SlapFrontScenario()
        {
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            game.GroundItemMax = 0;
            View.Environment.SettleForTesting();
            View.EventRaised += CountSlaps;
            yield return StandInTheOpen();
            Vector2 crossing = SimMe.Position;
            Vector2 ahead = Ahead();
            Vector2 right = new Vector2(ahead.y, -ahead.x);
            Vector2 me = crossing - (ahead * SlapFrontBack);
            Vector2 far = crossing + (right * SlapFrontAcross);
            Vector2 near = me + (ahead * SlapNearAhead);
            float farDistance = (far - me).magnitude;
            float farAngle = Vector2.Angle(ahead, far - me);
            Log("[slap-front] far opponent " + farDistance.ToString("F2") + " m, " + farAngle.ToString("F1") + " degrees off the aim; the arm reaches " + game.SlapRange + " m, a lunge " + game.SlapFrontRange + " m, within " + game.SlapFrontHalfAngle + " degrees of the front");
            Check(farDistance > game.SlapRange && farDistance < game.SlapFrontRange && farAngle < game.SlapFrontHalfAngle, "the far opponent is beyond the arm's reach, inside the lunge's, in front: " + farDistance.ToString("F2") + " m at " + farAngle.ToString("F1"));
            AimAt(crossing + (ahead * 40f));

            var target = new RenderTexture(FacePictureSize, FacePictureSize, 24);
            var cameraObject = new GameObject("SlapCamera");
            Camera side = cameraObject.AddComponent<Camera>();
            side.fieldOfView = FaceCameraFieldOfView;
            side.targetTexture = target;
            side.enabled = false;
            var sheet = new Texture2D(FacePictureSize * SlapPictureColumns, FacePictureSize * 2, TextureFormat.RGB24, false);

            // The far slap below, then the near one above from as far away, so both are at one scale.
            float distance = 0f;
            yield return SlapSideRow(me, far, 0, side, target, sheet, "far in front", d => distance = d, 0f);
            yield return SlapSideRow(me, near, 1, side, target, sheet, "near, straight ahead", null, distance);
            sheet.Apply();
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                string path = Path.Combine(_evidenceDirectory, "01-slap-side-near-above-far-below.png");
                File.WriteAllBytes(path, sheet.EncodeToPNG());
                Log("screenshot " + path.Replace('\\', '/'));
            }

            // The far slap again, from the player's camera.
            yield return HoldForASlap(me, far, 1.2f);
            int landed = _slapsLanded;
            float health = SimFoe.Health;
            yield return PulseSlap();
            yield return WaitSeconds(0.06f);
            yield return Screenshot("02-far-front-slap-from-the-player");
            Check(_slapsLanded > landed && SimFoe.Health < health, "the far slap lands again: " + health.ToString("F0") + " to " + SimFoe.Health.ToString("F0"));
            Check(_slapsMissed == 0, "no slap swung at the air: " + _slapsMissed);

            View.EventRaised -= CountSlaps;
            Object.Destroy(cameraObject);
            target.Release();
            _lookTarget = null;
        }

        /// <summary>Stands the player and the opponent here, the opponent facing the player at full health, for a while.</summary>
        IEnumerator HoldForASlap(Vector2 me, Vector2 foe, float seconds)
        {
            Vector2 facing = (me - foe).normalized;
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                SimMe.Position = me;
                SimMe.Knockback = Vector2.zero;
                Place(1 - View.LocalSlot, foe, facing);
                SimFoe.Health = Flow.Config.MaxHealth;
                yield return null;
            }
        }

        /// <summary>
        /// A row of side pictures through one slap: the camera square to the line between the two, as far away as
        /// <paramref name="distance"/> (or far enough to see both, given back through <paramref name="framed"/>).
        /// </summary>
        IEnumerator SlapSideRow(Vector2 me, Vector2 foe, int row, Camera side, RenderTexture target, Texture2D sheet, string what, System.Action<float> framed, float distance)
        {
            yield return HoldForASlap(me, foe, 1.2f);
            Bounds body = BoundsOf(View.Monsters[View.LocalSlot]);
            float bodyHalf = Mathf.Max(body.extents.x, body.extents.y, body.extents.z);
            Vector3 middle = new Vector3((me.x + foe.x) * 0.5f, body.center.y, (me.y + foe.y) * 0.5f);
            Vector3 line = new Vector3(foe.x - me.x, 0f, foe.y - me.y).normalized;
            Vector3 across = Vector3.Cross(Vector3.up, line);
            if (distance <= 0f)
            {
                float halfWidth = ((foe - me).magnitude * 0.5f) + bodyHalf + SlapPictureRoom;
                distance = halfWidth / Mathf.Tan(FaceCameraFieldOfView * 0.5f * Mathf.Deg2Rad);
                framed?.Invoke(distance);
            }

            float down = SlapPictureDown * Mathf.Deg2Rad;
            side.transform.position = middle + (across * (distance * Mathf.Cos(down))) + (Vector3.up * (distance * Mathf.Sin(down)));
            side.transform.LookAt(middle);
            side.nearClipPlane = Mathf.Max(0.3f, distance - (bodyHalf + SlapPictureRoom));

            int landed = _slapsLanded;
            float health = SimFoe.Health;
            MonsterView slapper = View.Monsters[View.LocalSlot];
            int lunges = slapper.LungeCount;
            float mostLunge = 0f;
            float scale = Time.timeScale;
            Time.timeScale = SlapPictureTimeScale;
            yield return SideColumn(side, target, sheet, row, 0);
            float pressed = Time.time;
            yield return PulseSlap();
            for (int column = 1; column < SlapPictureColumns; column++)
            {
                float at = pressed + (column * SlapPictureEvery);
                while (Time.time < at)
                {
                    mostLunge = Mathf.Max(mostLunge, slapper.LungeShown);
                    yield return null;
                }

                yield return SideColumn(side, target, sheet, row, column);
                mostLunge = Mathf.Max(mostLunge, slapper.LungeShown);
            }

            float lungeEnd = Time.time + slapper.SlapLungeSeconds;
            while (Time.time < lungeEnd)
            {
                mostLunge = Mathf.Max(mostLunge, slapper.LungeShown);
                yield return null;
            }

            Time.timeScale = scale;
            float beyond = (foe - me).magnitude - Flow.Config.SlapRange;
            Log("[slap-front] " + what + ": lunged " + (slapper.LungeCount - lunges) + " time(s), most " + mostLunge.ToString("F2") + " m, beyond the arm " + beyond.ToString("F2") + " m");
            if (beyond > 0f)
            {
                Check(slapper.LungeCount > lunges && mostLunge >= beyond * 0.9f && mostLunge <= beyond + 0.01f, what + ": the slapper lunges the way beyond its arm: " + mostLunge.ToString("F2") + " of " + beyond.ToString("F2") + " m");
            }
            else
            {
                Check(slapper.LungeCount == lunges && mostLunge == 0f, what + ": within its arm's reach it does not lunge: " + mostLunge.ToString("F2") + " m");
            }
            Log("[slap-front] " + what + ": " + (foe - me).magnitude.ToString("F2") + " m, body " + bodyHalf.ToString("F1") + " m half, landed " + (_slapsLanded - landed) + ", health " + health.ToString("F0") + " to " + SimFoe.Health.ToString("F0") + ", camera " + distance.ToString("F1") + " m away");
            Check(_slapsLanded > landed && SimFoe.Health < health, what + ": the slap lands");
            yield return WaitSeconds(Flow.Config.SlapCooldownSeconds);
        }

        IEnumerator SideColumn(Camera camera, RenderTexture target, Texture2D sheet, int row, int column)
        {
            camera.enabled = true;
            yield return null;
            yield return new WaitForEndOfFrame();
            RenderTexture.active = target;
            sheet.ReadPixels(new Rect(0, 0, FacePictureSize, FacePictureSize), column * FacePictureSize, row * FacePictureSize);
            RenderTexture.active = null;
            camera.enabled = false;
        }
    }
}
#endif
