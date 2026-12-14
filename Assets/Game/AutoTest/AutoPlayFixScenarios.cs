#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Checks for the faults found by playing the 1.0.0 build (story 031).</summary>
    public sealed partial class AutoPlayDriver
    {
        const float ArmTolerance = 0.05f;

        /// <summary>The victory dances that jump: the hop and the spin. The third sways on the spot.</summary>
        const int JumpingDances = 2;

        readonly Dictionary<Transform, (Vector3 Position, Vector3 Scale)> _armRest = new Dictionary<Transform, (Vector3, Vector3)>();

        void RememberArms()
        {
            _armRest.Clear();
            foreach (MonsterView monster in View.Monsters)
            {
                foreach (Transform arm in new[] { monster.ArmLeft, monster.ArmRight })
                {
                    _armRest[arm] = (arm.localPosition, arm.localScale);
                }
            }
        }

        /// <summary>
        /// The arms are only ever turned by the animation, so anything that moves or resizes one leaves it
        /// that way. This compares every arm with where it was at the start and says what is off.
        /// </summary>
        void CheckArms(string when)
        {
            var faults = new List<string>();

            // Only the monsters in the game: a room's third and fourth wait hidden (2026-11-28, phase 4).
            for (int slot = 0; slot < View.ShownCount; slot++)
            {
                MonsterView monster = View.Monsters[slot];
                foreach (Transform arm in new[] { monster.ArmLeft, monster.ArmRight })
                {
                    // A slot redrawn as another monster (its player chose it) brings arms first seen now.
                    if (!_armRest.TryGetValue(arm, out (Vector3 Position, Vector3 Scale) rest))
                    {
                        rest = (arm.localPosition, arm.localScale);
                        _armRest[arm] = rest;
                    }
                    // Each arm bone carries its mesh as a child (story 041).
                    var renderer = arm.GetComponentInChildren<Renderer>();
                    bool shown = arm.gameObject.activeInHierarchy && renderer != null && renderer.enabled;
                    float moved = (arm.localPosition - rest.Position).magnitude;
                    float resized = (arm.localScale - rest.Scale).magnitude;
                    float fromBody = (renderer.bounds.center - monster.Body.position).magnitude / monster.transform.lossyScale.y;
                    if (!shown || moved > ArmTolerance || resized > ArmTolerance || fromBody > 4f)
                    {
                        faults.Add("monster " + slot + " " + arm.name + (shown ? string.Empty : " hidden") + " moved " + moved.ToString("F2") + " resized " + resized.ToString("F2")
                            + " (scale " + arm.localScale + ", " + fromBody.ToString("F1") + " body-units from the body)");
                    }
                }
            }

            Check(faults.Count == 0, "both monsters have their arms " + when + (faults.Count == 0 ? string.Empty : ": " + string.Join("; ", faults)));
        }

        /// <summary>
        /// Saves what pulling a large building sounds like, rumble then pop, as a sound file beside the
        /// screenshots. A test cannot say whether a sound is right; a person can, by listening to this.
        /// </summary>
        void WritePullSoundForListening()
        {
            if (string.IsNullOrEmpty(_evidenceDirectory))
            {
                return;
            }

            const int sampleRate = 44100;
            float[] rumble = SoundSynth.GrabRumble(sampleRate);
            float[] pop = SoundSynth.Pop(sampleRate);
            var samples = new List<float>();
            float pulling = Flow.Config.SpecOf(BuildingSize.Large).GrabSeconds;
            for (int i = 0; i < Mathf.RoundToInt(pulling * sampleRate); i++)
            {
                samples.Add(rumble[i % rumble.Length]);
            }

            samples.AddRange(pop);
            for (int i = 0; i < sampleRate / 4; i++)
            {
                samples.Add(0f);
            }

            string path = System.IO.Path.Combine(_evidenceDirectory, "pull-rumble-then-pop.wav");
            using (var writer = new System.IO.BinaryWriter(System.IO.File.Create(path)))
            {
                int bytes = samples.Count * 2;
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + bytes);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(sampleRate);
                writer.Write(sampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                writer.Write(bytes);
                foreach (float sample in samples)
                {
                    writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue));
                }
            }

            Log("sound for listening written to " + path);
        }

        /// <summary>True when a monster is on its feet: not a ragdoll, body upright and over its feet.</summary>
        bool Standing(MonsterView monster, out string why)
        {
            float upright = Vector3.Dot(monster.Body.up, Vector3.up);
            Vector3 offset = monster.Body.localPosition;
            float sideways = new Vector2(offset.x, offset.z).magnitude;
            why = "ragdoll " + monster.Ragdoll.Active + ", upright " + upright.ToString("F2") + ", body " + sideways.ToString("F2") + " to the side and " + offset.y.ToString("F2") + " up";
            return !monster.Ragdoll.Active && upright > 0.9f && sideways < 0.3f && offset.y > -0.2f && offset.y < 1.5f;
        }

        IEnumerator OpenCustomizeAndCheck(string label, string shot)
        {
            yield return ClickButton("Btn_Customize");
            yield return WaitSeconds(0.9f);
            bool standing = Standing(View.Monsters[0], out string why);
            Check(standing, "the monster in the dress-up window is on its feet " + label + ": " + why);
            yield return Screenshot(shot);
            yield return ClickButton("Btn_CloseCustomize");
            yield return WaitSeconds(0.3f);
        }

        /// <summary>The dress-up window after matches that ended in different ways: the monster must be standing in it.</summary>
        IEnumerator PreviewScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1f);
            yield return OpenCustomizeAndCheck("before any match", "09-preview-fresh");

            // Choose the spinning dance, as the player who reported this had.
            yield return ClickButton("Btn_Customize");
            yield return WaitSeconds(0.3f);
            yield return ClickButton("Btn_DanceNext");
            yield return WaitSeconds(0.2f);
            yield return ClickButton("Btn_CloseCustomize");
            yield return WaitSeconds(0.3f);

            // Lost, waited on the result screen, then back to the menu.
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, "the first match");
            Flow.Session.Simulation.Monsters[View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "lost");
            yield return WaitSeconds(2.5f);
            Check(View.Monsters[0].Ragdoll.Active, "the beaten monster lies as a ragdoll on the result screen");
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 6f, "the menu");
            yield return WaitSeconds(0.6f);
            yield return OpenCustomizeAndCheck("after a lost match", "10-preview-after-loss");

            // Lost and left at once, while the ragdoll is still tumbling.
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, "the second match");
            Flow.Session.Simulation.Monsters[View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "lost again");
            yield return WaitSeconds(0.25f);
            Flow.ReturnToMenu();
            yield return WaitUntil(() => Flow.State == AppState.Menu, 6f, "the menu");
            yield return OpenCustomizeAndCheck("after leaving while still falling", "11-preview-left-while-falling");

            // Left in the middle of a fight, through the pause window.
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, "the third match");
            yield return WaitSeconds(0.5f);
            Flow.ReturnToMenu();
            yield return WaitUntil(() => Flow.State == AppState.Menu, 6f, "the menu");
            yield return WaitSeconds(0.4f);
            yield return OpenCustomizeAndCheck("after leaving a fight", "12-preview-left-a-fight");

            // Won, then the menu.
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, "the fourth match");
            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "won");
            yield return WaitSeconds(1.5f);
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 6f, "the menu");
            yield return WaitSeconds(0.6f);
            yield return OpenCustomizeAndCheck("after a won match", "13-preview-after-win");
            Check(Standing(View.Monsters[1], out string other), "the other monster is on its feet on the menu too: " + other);
        }

        IEnumerator ArmsScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            HoldResults(ResultHoldSeconds);
            yield return StartSingleAndFight();
            yield return WaitSeconds(0.5f);
            GameSimulation sim = Flow.Session.Simulation;
            int mine = View.LocalSlot;
            int theirs = 1 - mine;
            RememberArms();
            CheckArms("at the start");
            yield return Screenshot("01-arms-at-start");

            // Jump and dash.
            yield return PulseKey(Key.Space);
            yield return WaitSeconds(1.2f);
            yield return PulseKey(Key.LeftShift);
            yield return WaitSeconds(0.8f);
            CheckArms("after a jump and a dash");

            // Start pulling a building up, then let go.
            int near = NearestStanding(BuildingSize.Large);
            yield return WalkUntil(() => Layout[near].Position, () => EdgeDistance(near) <= Reach - 0.2f, 15f, "a large building");
            AimAt(Layout[near].Position);
            yield return WaitSeconds(0.5f);
            AudioDirector audio = FindAnyObjectByType<AudioDirector>();
            Check(!audio.UsesRecording(AudioDirector.Cue.Grab) && !audio.UsesRecording(AudioDirector.Cue.Lift), "pulling and the pop are the game's own made sounds");
            WritePullSoundForListening();
            Check(!audio.GrabRumblePlaying(mine), "no rumble before a building is pulled");
            yield return PulseLeftMouse();
            yield return WaitSeconds(0.3f);
            Check(Me.Grabbing == near && audio.GrabRumblePlaying(mine), "the rumble sounds while a building is being pulled up");
            yield return WaitSeconds(0.25f);
            Check(audio.GrabRumblePlaying(mine), "and goes on for as long as the pull does");
            yield return PulseKey(Key.Q);
            yield return WaitSeconds(0.2f);
            Check(!audio.GrabRumblePlaying(mine), "letting go stops the rumble");
            yield return WaitSeconds(0.4f);
            CheckArms("after a cancelled grab");

            // Lift one, carry it, throw it at the opponent: a hit, with its hit stop.
            int pops = audio.TimesPlayed(AudioDirector.Cue.Lift);
            yield return GrabBuilding(NearestStanding(BuildingSize.Small));
            yield return null;
            Check(audio.TimesPlayed(AudioDirector.Cue.Lift) == pops + 1 && !audio.GrabRumblePlaying(mine), "the building comes free with one pop and the rumble ends");
            yield return WaitSeconds(0.4f);
            CheckArms("while carrying");
            sim.Monsters[mine].Position = OpenSpotNear(Foe.Position, ThrowTestDistance, 0);
            yield return WaitSeconds(0.6f);
            yield return AimAtFoeWithClearLine(ThrowTestDistance);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => View.ActiveThrowCount == 0 && Me.Held == MonsterState.NoBuilding, 6f, "the building lands");
            yield return WaitSeconds(0.8f);
            CheckArms("after a throw that hit");

            // A slap.
            sim.Monsters[mine].Position = sim.Monsters[theirs].Position + new Vector2(Flow.Config.SlapRange - 0.6f, 0f);
            yield return WaitSeconds(0.5f);
            AimAt(Foe.Position);
            yield return WaitSeconds(0.5f);
            yield return PulseSlap();
            yield return WaitSeconds(1f);
            _lookTarget = null;
            CheckArms("after a slap");
            yield return Screenshot("02-arms-after-fighting");

            // Losing a round: the player's monster falls apart as a ragdoll and is put together again.
            sim.Monsters[mine].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the round is lost");
            yield return WaitSeconds(2.5f);
            Check(View.Monsters[mine].Ragdoll.Active, "the beaten monster is a ragdoll");
            yield return Screenshot("03-arms-loser-ragdoll");
            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "the second round");
            yield return WaitSeconds(0.6f);
            Check(!View.Monsters[mine].Ragdoll.Active, "the monster is whole again for the next round");
            CheckArms("after being beaten and starting the next round");
            yield return Screenshot("04-arms-after-rematch");

            // Winning: the other one falls, the winner dances, and both are whole in the round after.
            sim.Monsters[theirs].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the round is won");
            yield return WaitSeconds(1.5f);
            MonsterView winner = View.Monsters[mine];
            Transform leftFoot = winner.FootLeft;
            Transform rightFoot = winner.FootRight;
            for (int dance = 0; dance < JumpingDances; dance++)
            {
                winner.ApplyLook(winner.TintIndex, winner.HatIndex, dance);
                yield return WaitSeconds(0.6f);
                float bodyLift = 0f;
                float feetLift = 0f;
                float watched = Time.realtimeSinceStartup + 1.8f;
                bool shot = false;
                while (Time.realtimeSinceStartup < watched)
                {
                    yield return null;
                    bodyLift = Mathf.Max(bodyLift, winner.Body.localPosition.y);

                    // The lower of the two feet: both have to be off the ground for it to be a jump.
                    feetLift = Mathf.Max(feetLift, Mathf.Min(leftFoot.localPosition.y, rightFoot.localPosition.y));
                    if (!shot && dance == 0 && winner.Body.localPosition.y > 0.9f)
                    {
                        shot = true;
                        yield return Screenshot("05-winner-in-the-air");
                    }
                }

                Check(bodyLift > 0.3f, "victory dance " + dance + " jumps: the body rises " + bodyLift.ToString("F2"));
                Check(feetLift > bodyLift * 0.6f, "and both feet leave the ground with it: the feet rise " + feetLift.ToString("F2") + " while the body rises " + bodyLift.ToString("F2"));
            }
            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "the third round");
            yield return WaitSeconds(0.6f);
            CheckArms("after winning and starting the next round");

            // Beaten twice in a row, then back through the menu.
            sim.Monsters[mine].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "the set is lost");
            yield return WaitSeconds(2f);
            yield return ClickButton("Btn_ToMenu");
            yield return WaitUntil(() => Flow.State == AppState.Menu, 6f, "the menu");
            yield return WaitSeconds(0.6f);
            CheckArms("on the menu after a set");
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, "a new match");
            yield return WaitSeconds(0.6f);
            CheckArms("in a new match after a set");
            yield return Screenshot("06-arms-new-match");
        }
    }
}
#endif
