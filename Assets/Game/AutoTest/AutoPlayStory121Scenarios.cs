#if AUTOTEST
using System.Collections;
using System.IO;
using SkylineSquabble.AI;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 121 (feedback 2026-12-07, "NPC가 뒤에 있는 나를 때림. 고개를 안 돌렸음"): a slap lands only in front of
    /// the one slapping. <c>slap-behind</c>: the player's slap swings at the air with the opponent behind it, and
    /// with it beside it body to body; once the player has turned to it the slap lands, and the drawn body faces the
    /// one slapped as the slap is shown. The computer's monster, with the player suddenly behind it, turns first and
    /// slaps <see cref="GameConfig.AiSlapTurnSeconds"/> later, its drawn body facing the player; one that has faced
    /// the player all along slaps at once. A sheet of pictures from above, the player's three slaps above and the
    /// computer's turn below, and a picture from the player's camera of the computer's slap.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        // The opponent stands this far behind the one slapping, inside the reach a slap had all around until story
        // 121; beside it, this far from touching; and this far ahead where it is only looked at.
        const float SlapBehindBack = 8f;
        const float SlapBesideGap = 0.3f;
        const float SlapBehindFar = 16f;

        // The pictures: three across, the player's slaps above the computer's; each this long in game time after the
        // slap key. A drawn body counts as facing the one it slaps within this many degrees.
        const int SlapBehindColumns = 3;
        const float SlapBehindPictureAfter = 0.06f;
        const float SlapBodyFacingSlack = 5f;

        // The pictures leave this much room around the two bodies, so a body that lunges or is knocked back stays in.
        const float SlapBehindPictureRoom = 7f;

        // The computer's monster may take this much longer than the turn to slap, and no step less than it.
        const float SlapTurnEarly = 0.02f;
        const float SlapTurnLate = 0.3f;
        const float SlapAtOnceWithin = 0.1f;

        AiBrain _slapBehindBrain;
        float _mySlapBodyOff = -1f;
        float _foeSlapBodyOff = -1f;
        float _foeSlapAt;
        int _foeSlaps;

        /// <summary>
        /// How far the drawn body of the one slapping is turned from the one it slaps, as the slap is shown. Where the
        /// two stand is taken from the rules, not from the drawn bodies: one this scenario has just moved is drawn in
        /// its old place until the frame's end.
        /// </summary>
        void WatchSlapFacing(SimEvent simEvent)
        {
            if (simEvent.Kind != SimEventKind.Slapped || simEvent.Other < 0 || simEvent.Other >= View.Monsters.Length)
            {
                return;
            }

            GameSimulation sim = Flow.Session.Simulation;
            Transform slapper = View.Monsters[simEvent.Monster].transform;
            Vector2 apart = sim.Monsters[simEvent.Other].Position - sim.Monsters[simEvent.Monster].Position;
            var to = new Vector3(apart.x, 0f, apart.y);
            Vector3 forward = slapper.forward;
            forward.y = 0f;
            float off = Vector3.Angle(forward, to);
            if (simEvent.Monster == View.LocalSlot)
            {
                _mySlapBodyOff = off;
            }
            else
            {
                _foeSlapBodyOff = off;
                _foeSlapAt = Time.time;
                _foeSlaps++;
            }
        }

        IEnumerator SlapBehindScenario()
        {
            Flow.AiCreated += brain => _slapBehindBrain = brain;
            yield return StartPassiveSingle();
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;
            View.Environment.SettleForTesting();
            View.EventRaised += CountSlaps;
            View.EventRaised += WatchSlapFacing;
            yield return StandInTheOpen();
            Vector2 crossing = SimMe.Position;
            Vector2 ahead = Ahead();
            if (Vector2.Dot(crossing, ahead) > 0f)
            {
                // The far spot ahead lies towards the middle of the city, not out over the coast.
                yield return StandInTheOpen(-ahead);
                ahead = Ahead();
            }

            Vector2 right = new Vector2(ahead.y, -ahead.x);
            Vector2 behind = crossing - (ahead * SlapBehindBack);
            Vector2 beside = crossing + (right * ((game.MonsterRadius * 2f) + SlapBesideGap));
            Check(_slapBehindBrain != null, "the computer's monster has its brain");
            Check(SlapBehindBack < game.SlapRange, "the opponent behind stands inside the reach a slap had all around: " + SlapBehindBack + " m of " + game.SlapRange + " m");

            var target = new RenderTexture(FacePictureSize, FacePictureSize, 24);
            var cameraObject = new GameObject("SlapBehindCamera");
            Camera above = cameraObject.AddComponent<Camera>();
            above.fieldOfView = FaceCameraFieldOfView;
            above.targetTexture = target;
            above.enabled = false;
            var sheet = new Texture2D(FacePictureSize * SlapBehindColumns, FacePictureSize * 2, TextureFormat.RGB24, false);
            float distance = SlapCameraDistance(crossing, behind);

            // The player looks along the road: the opponent behind it, then beside it, is not slapped.
            AimAt(crossing + (ahead * 40f));
            yield return SlapAtTheAir(crossing, behind, "behind, " + SlapBehindBack + " m", above, target, sheet, 0, distance);
            yield return SlapAtTheAir(crossing, beside, "beside, body to body", above, target, sheet, 1, distance);

            // The player turns to the one behind and slaps as soon as it has it in front: the slap lands, and the
            // drawn body, which turns more slowly than the aim, faces the one slapped.
            yield return HoldForASlap(crossing, behind, 0.6f);
            AimSlapCamera(above, crossing, behind, distance);
            int landed = _slapsLanded;
            float health = SimFoe.Health;
            _mySlapBodyOff = -1f;
            AimAt(behind);
            float until = Time.realtimeSinceStartup + 4f;
            while (!sim.SlapReaches(SimMe, SimFoe, SimMe.Facing) && Time.realtimeSinceStartup < until)
            {
                StandForASlap(crossing, behind);
                yield return null;
            }

            float scale = Time.timeScale;
            Time.timeScale = SlapPictureTimeScale;
            float pressed = Time.time;
            yield return PulseSlap();
            while (Time.time < pressed + SlapBehindPictureAfter)
            {
                yield return null;
            }

            yield return SideColumn(above, target, sheet, 1, 2);
            Time.timeScale = scale;
            yield return WaitSeconds(0.2f);
            Log("[slap-behind] turned to it: landed " + (_slapsLanded - landed) + ", health " + health.ToString("F0") + " to " + SimFoe.Health.ToString("F0") + ", drawn body " + _mySlapBodyOff.ToString("F1") + " degrees off the one slapped");
            Check(_slapsLanded == landed + 1 && SimFoe.Health < health, "turned to the one behind, the slap lands");
            Check(_mySlapBodyOff >= 0f && _mySlapBodyOff <= SlapBodyFacingSlack, "the player's drawn body faces the one it slaps as the slap is shown: " + _mySlapBodyOff.ToString("F1") + " degrees off");
            yield return WaitSeconds(game.SlapCooldownSeconds);

            // The computer's monster looks at the player far along the road; then the player is behind it.
            Vector2 farAhead = crossing + (ahead * SlapBehindFar);
            AimAt(crossing);
            yield return HoldForASlap(farAhead, crossing, 1.2f);
            Vector3 along = new Vector3(ahead.x, 0f, ahead.y);
            float bodyBefore = Vector3.Angle(FoeView.transform.forward, along);
            Check(bodyBefore <= SlapBodyFacingSlack, "the computer's monster faces along the road, away from where the player will stand: " + bodyBefore.ToString("F1") + " degrees off");
            AimSlapCamera(above, crossing, behind, distance);
            scale = Time.timeScale;
            Time.timeScale = SlapPictureTimeScale;
            yield return SideColumn(above, target, sheet, 0, 0);

            int foeSlaps = _foeSlaps;
            _foeSlapBodyOff = -1f;
            SimMe.Position = behind;
            SimMe.Knockback = Vector2.zero;
            SimMe.Health = game.MaxHealth;
            SimFoe.SlapCooldown = 0f;
            _slapBehindBrain.Passive = false;
            float moved = Time.time;
            yield return SideColumn(above, target, sheet, 0, 1);
            float seenAt = Time.time;
            bool slappedBeforeThePicture = _foeSlaps > foeSlaps;
            yield return WaitUntil(() => _foeSlaps > foeSlaps, 6f, "the computer's monster slaps the player behind it");
            _slapBehindBrain.Passive = true;
            float turned = _foeSlapAt - moved;
            float mindOff = Vector2.Angle(SimFoe.Facing, SimMe.Position - SimFoe.Position);
            while (Time.time < _foeSlapAt + SlapBehindPictureAfter)
            {
                yield return null;
            }

            yield return SideColumn(above, target, sheet, 0, 2);
            yield return Screenshot("02-the-computers-monster-turned-to-me-and-slaps");
            Time.timeScale = scale;
            Log("[slap-behind] the computer's monster: slapped " + turned.ToString("F3") + " s after the player stood behind it (the turn takes " + game.AiSlapTurnSeconds + " s; the picture of it still turned away " + (seenAt - moved).ToString("F3") + " s after), drawn body " + _foeSlapBodyOff.ToString("F1") + " degrees off the player, facing " + mindOff.ToString("F1") + " degrees off, the player's health " + SimMe.Health.ToString("F0"));
            Check(_foeSlaps > foeSlaps && SimMe.Health < game.MaxHealth, "the computer's monster slaps the player that came behind it, and it lands");
            Check(!slappedBeforeThePicture && turned >= game.AiSlapTurnSeconds - SlapTurnEarly, "it turns to the player before it slaps: " + turned.ToString("F3") + " s after, the turn takes " + game.AiSlapTurnSeconds + " s");
            Check(turned <= game.AiSlapTurnSeconds + SlapTurnLate, "it slaps as soon as it has turned: " + turned.ToString("F3") + " s after");
            Check(_foeSlapBodyOff >= 0f && _foeSlapBodyOff <= SlapBodyFacingSlack, "its drawn body faces the player as the slap is shown: " + _foeSlapBodyOff.ToString("F1") + " degrees off");
            yield return WaitSeconds(game.SlapCooldownSeconds);

            // One that has faced the player all along does not wait: the player steps into its reach, in front.
            Vector2 inFront = crossing + (ahead * SlapBehindBack);
            yield return HoldForASlap(farAhead, crossing, 1.2f);
            foeSlaps = _foeSlaps;
            SimMe.Position = inFront;
            SimMe.Knockback = Vector2.zero;
            SimMe.Health = game.MaxHealth;
            SimFoe.SlapCooldown = 0f;
            _slapBehindBrain.Passive = false;
            moved = Time.time;
            yield return WaitUntil(() => _foeSlaps > foeSlaps, 6f, "the computer's monster slaps the player in front of it");
            _slapBehindBrain.Passive = true;
            float atOnce = _foeSlapAt - moved;
            Log("[slap-behind] in front all along: slapped " + atOnce.ToString("F3") + " s after the player came into reach");
            Check(_foeSlaps > foeSlaps && atOnce <= SlapAtOnceWithin && SimMe.Health < game.MaxHealth, "having faced the player all along, it slaps at once: " + atOnce.ToString("F3") + " s after");

            sheet.Apply();
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                string path = Path.Combine(_evidenceDirectory, "01-from-above-player-behind-beside-turned-computer-before-behind-slap.png");
                File.WriteAllBytes(path, sheet.EncodeToPNG());
                Log("screenshot " + path.Replace('\\', '/'));
            }

            View.EventRaised -= CountSlaps;
            View.EventRaised -= WatchSlapFacing;
            Object.Destroy(cameraObject);
            target.Release();
            _lookTarget = null;
        }

        /// <summary>One frame of <see cref="HoldForASlap"/>: the player here, the opponent there facing it at full health.</summary>
        void StandForASlap(Vector2 me, Vector2 foe)
        {
            SimMe.Position = me;
            SimMe.Knockback = Vector2.zero;
            Place(1 - View.LocalSlot, foe, (me - foe).normalized);
            SimFoe.Health = Flow.Config.MaxHealth;
        }

        /// <summary>
        /// The player slaps with the opponent where the slap does not reach: it swings at the air, and the opponent
        /// keeps its health. A picture from above goes in the sheet's upper row.
        /// </summary>
        IEnumerator SlapAtTheAir(Vector2 me, Vector2 foe, string what, Camera above, RenderTexture target, Texture2D sheet, int column, float distance)
        {
            GameConfig game = Flow.Config;
            yield return HoldForASlap(me, foe, 1.2f);
            AimSlapCamera(above, me, foe, distance);
            float off = Vector2.Angle(SimMe.Facing, foe - me);
            float apart = (foe - me).magnitude;
            int landed = _slapsLanded;
            int missed = _slapsMissed;
            float health = SimFoe.Health;
            float scale = Time.timeScale;
            Time.timeScale = SlapPictureTimeScale;
            float pressed = Time.time;
            yield return PulseSlap();
            while (Time.time < pressed + SlapBehindPictureAfter)
            {
                yield return null;
            }

            yield return SideColumn(above, target, sheet, 1, column);
            Time.timeScale = scale;
            yield return WaitSeconds(0.2f);
            Log("[slap-behind] " + what + ": " + apart.ToString("F2") + " m, " + off.ToString("F1") + " degrees off the way the player faces; landed " + (_slapsLanded - landed) + ", swung at the air " + (_slapsMissed - missed) + ", health " + health.ToString("F0") + " to " + SimFoe.Health.ToString("F0"));
            Check(off > game.SlapFrontHalfAngle && apart <= game.SlapRange, what + ": the opponent is in reach but not in front: " + apart.ToString("F2") + " m, " + off.ToString("F1") + " degrees off");
            Check(_slapsLanded == landed && _slapsMissed == missed + 1 && SimFoe.Health == health, what + ": the slap swings at the air");
            yield return WaitSeconds(game.SlapCooldownSeconds);
        }

        /// <summary>How far away the camera above stands to see two bodies this far apart, with room around them.</summary>
        float SlapCameraDistance(Vector2 one, Vector2 other)
        {
            Bounds body = BoundsOf(View.Monsters[View.LocalSlot]);
            float bodyHalf = Mathf.Max(body.extents.x, body.extents.y, body.extents.z);
            float halfWidth = ((other - one).magnitude * 0.5f) + bodyHalf + SlapBehindPictureRoom;
            return halfWidth / Mathf.Tan(FaceCameraFieldOfView * 0.5f * Mathf.Deg2Rad);
        }

        /// <summary>Puts the camera square to the line between two spots, looking down at its middle from this far.</summary>
        void AimSlapCamera(Camera above, Vector2 one, Vector2 other, float distance)
        {
            Bounds body = BoundsOf(View.Monsters[View.LocalSlot]);
            float bodyHalf = Mathf.Max(body.extents.x, body.extents.y, body.extents.z);
            Vector3 middle = new Vector3((one.x + other.x) * 0.5f, body.center.y, (one.y + other.y) * 0.5f);
            Vector3 line = new Vector3(other.x - one.x, 0f, other.y - one.y).normalized;
            Vector3 across = Vector3.Cross(Vector3.up, line);
            float down = SlapPictureDown * Mathf.Deg2Rad;
            above.transform.position = middle + (across * (distance * Mathf.Cos(down))) + (Vector3.up * (distance * Mathf.Sin(down)));
            above.transform.LookAt(middle);
            above.nearClipPlane = Mathf.Max(0.3f, distance - (bodyHalf + SlapBehindPictureRoom));
        }
    }
}
#endif
