#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Checks for physics props and ragdolls, the Animator, animation events, IK and customisation.</summary>
    public sealed partial class AutoPlayDriver
    {
        static bool InState(Animator animator, int layer, string state)
        {
            return animator.GetCurrentAnimatorStateInfo(layer).IsName(state) || (animator.IsInTransition(layer) && animator.GetNextAnimatorStateInfo(layer).IsName(state));
        }

        IEnumerator SawState(Animator animator, int layer, string state, float seconds, System.Action<bool> result)
        {
            float end = Time.realtimeSinceStartup + seconds;
            bool seen = false;
            while (Time.realtimeSinceStartup < end && !seen)
            {
                seen = InState(animator, layer, state);
                yield return null;
            }

            result(seen);
        }

        /// <summary>Watches a quiet match for slow frames and for game time falling behind real time.</summary>
        IEnumerator PerfWatchScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            float seconds = float.TryParse(Arg("--linger"), out float parsed) ? parsed : 40f;
            float startReal = Time.realtimeSinceStartup;
            float startTimer = Latest.PhaseTimer;
            int frames = 0;
            int slow = 0;
            float worst = 0f;
            float lost = 0f;
            while (Time.realtimeSinceStartup - startReal < seconds)
            {
                yield return null;
                float frame = Time.unscaledDeltaTime;
                frames++;
                worst = Mathf.Max(worst, frame);
                if (frame > 0.05f)
                {
                    slow++;
                    lost += frame - 0.05f;
                    if (slow <= 12)
                    {
                        Log("slow frame " + (frame * 1000f).ToString("F0") + " ms at " + (Time.realtimeSinceStartup - startReal).ToString("F1") + " s, hour " + View.Environment.Hour.ToString("F1"));
                    }
                }
            }

            float real = Time.realtimeSinceStartup - startReal;
            float game = startTimer - Latest.PhaseTimer;
            Log("watched " + real.ToString("F1") + " s: " + frames + " frames, average " + (frames / real).ToString("F0") + " fps, worst frame " + (worst * 1000f).ToString("F0") + " ms, " + slow + " frames over 50 ms");
            Log("game time advanced " + game.ToString("F2") + " s, drift " + (real - game).ToString("F2") + " s");
            Check(Mathf.Abs(real - game) < 0.5f, "game time keeps up with real time: drift " + (real - game).ToString("F2") + " s over " + real.ToString("F0") + " s");
            Check(slow <= 2, "no more than a couple of frames take over 50 ms: " + slow);
        }

        /// <summary>Forces a low frame rate and checks that the match clock still follows real time.</summary>
        IEnumerator SlowFramesScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 8;
            yield return WaitSeconds(1f);
            float startReal = Time.realtimeSinceStartup;
            float startTimer = Latest.PhaseTimer;
            int startSteps = Flow.Session.SimulatedSteps;
            int frames = 0;
            Vector2 before = Me.Position;
            SetKey(Key.W, true);

            // The walk is straight ahead from wherever the match began, so a building may stop it. What
            // slow frames must not change is the walking speed, so that is measured over half a second
            // at a time and the best stretch is the one that counts.
            const int window = 4;
            var trail = new System.Collections.Generic.List<(Vector2 Position, float Time)> { (Me.Position, Time.realtimeSinceStartup) };
            float bestSpeed = 0f;
            while (Time.realtimeSinceStartup - startReal < 6f)
            {
                yield return null;
                frames++;
                trail.Add((Me.Position, Time.realtimeSinceStartup));
                if (trail.Count > window)
                {
                    (Vector2 Position, float Time) from = trail[trail.Count - 1 - window];
                    bestSpeed = Mathf.Max(bestSpeed, (Me.Position - from.Position).magnitude / (Time.realtimeSinceStartup - from.Time));
                }
            }

            SetKey(Key.W, false);
            float real = Time.realtimeSinceStartup - startReal;
            float game = startTimer - Latest.PhaseTimer;
            int steps = Flow.Session.SimulatedSteps - startSteps;
            Application.targetFrameRate = -1;
            Log("at " + (frames / real).ToString("F1") + " fps: " + real.ToString("F2") + " s real, " + game.ToString("F2") + " s of game time, " + steps + " steps in " + frames + " frames");
            Check(frames / real < 12f, "the frame rate really was low: " + (frames / real).ToString("F1") + " fps");
            Check(Mathf.Abs(real - game) < 0.4f, "the match clock follows real time at a low frame rate: drift " + (real - game).ToString("F2") + " s");
            Check(steps > frames * 2, "slow frames are simulated in several short steps");
            float walkSpeed = Flow.Config.MoveSpeed;
            Check(bestSpeed > walkSpeed * 0.8f && bestSpeed < walkSpeed * 1.2f,
                "the monster still walks at full speed: " + bestSpeed.ToString("F1") + " m/s of " + walkSpeed.ToString("F1") + " (" + (Me.Position - before).magnitude.ToString("F0") + " m from the start in 6 s)");
        }

        IEnumerator PhysicsScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            HoldResults(ResultHoldSeconds);
            yield return WaitSeconds(1.2f);

            // The menu holds no city (story 118): this looks at one before a round, so it asks for it.
            yield return ShowCityInMenu();
            bool floor = Physics.Raycast(new Vector3(20f, 60f, 20f), Vector3.down, out RaycastHit ground, 100f, ~0, QueryTriggerInteraction.Ignore);
            Check(floor && ground.collider.name == "GroundCollider" && Mathf.Abs(ground.point.y) < 0.01f, "the city has a solid floor: " + (floor ? ground.collider.name : "nothing"));
            Check(Mathf.Approximately(Physics.gravity.y, -25f), "gravity is set for the scale of the game");

            // Cars: rigid bodies that follow their lane until a force throws them.
            TrafficSystem traffic = View.City.TrafficSystem;
            Transform car = GameObject.Find("Car").transform;
            Rigidbody carBody = car.GetComponent<Rigidbody>();
            Check(carBody != null && carBody.isKinematic && car.GetComponent<BoxCollider>() != null, "a driving car is a kinematic rigid body with a collider");
            int thrown = traffic.Blast(car.position, 5f, 18f);
            yield return null;
            yield return new WaitForFixedUpdate();
            Check(thrown >= 1 && !carBody.isKinematic && traffic.FlyingCars >= 1, "a blast hands the car to physics: " + thrown + " thrown");
            float highest = 0f;
            float watch = Time.realtimeSinceStartup + 1.2f;
            while (Time.realtimeSinceStartup < watch)
            {
                highest = Mathf.Max(highest, car.position.y);
                yield return null;
            }

            Check(highest > 2f, "the car is thrown into the air: " + highest.ToString("F1") + " m");
            yield return Screenshot("01-car-thrown");
            yield return WaitUntil(() => carBody.isKinematic, 7f, "the car returning to the road");
            yield return null;
            Vector3 driving = car.position;
            yield return WaitSeconds(0.3f);
            Check(Mathf.Abs(car.position.y) < 0.05f && (car.position - driving).magnitude > 1f, "afterwards the car drives on along its road");

            // Balloons: tethered by a joint, lifted by a force.
            BalloonField balloons = View.City.Balloons;
            Check(balloons.Count >= 4, "balloons are tied around the city: " + balloons.Count);
            int jointed = 0;
            bool inReach = true;
            yield return WaitSeconds(2f);
            for (int i = 0; i < balloons.Count; i++)
            {
                Rigidbody body = balloons.BodyAt(i);
                jointed += body.GetComponent<ConfigurableJoint>() != null && !body.isKinematic ? 1 : 0;
                float distance = (body.position - balloons.AnchorAt(i)).magnitude;
                inReach &= distance > 4f && distance < BalloonField.RopeLength + 3.2f;
            }

            Check(jointed == balloons.Count, "every balloon is a rigid body on a joint");
            Check(inReach, "lift holds each balloon up at the end of its rope");

            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 20f, CheckerPhaseFighting);
            GameSimulation sim = Flow.Session.Simulation;

            // The round's map was loaded afresh (story 118): these are its balloons, not the ones looked at above.
            balloons = View.City.Balloons;
            yield return WaitSeconds(2f);
            Vector3 anchor = balloons.AnchorAt(0);
            Rigidbody first = balloons.BodyAt(0);
            Vector3 restOffset = first.position - anchor;
            sim.Monsters[View.LocalSlot].Position = new Vector2(anchor.x, anchor.z);
            float farthest = 0f;
            float pushed = 0f;
            watch = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < watch)
            {
                Vector3 offset = first.position - anchor;
                farthest = Mathf.Max(farthest, offset.magnitude);
                pushed = Mathf.Max(pushed, new Vector2(offset.x - restOffset.x, offset.z - restOffset.z).magnitude);
                yield return null;
            }

            Check(pushed > 1.5f, "a monster walking into a balloon pushes it aside: " + pushed.ToString("F1") + " m");
            Check(farthest < BalloonField.RopeLength + 3.2f, "the rope never lets it go further than its length: " + farthest.ToString("F1") + " m");
            yield return Screenshot("02-balloon-pushed");

            Rigidbody second = balloons.BodyAt(1);
            int blasted = PhysicsBlast.Apply(second.position + (Vector3.right * 2f), 8f, 12f);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Check(blasted >= 1 && second.linearVelocity.magnitude > 2f, "an explosion force blows loose bodies away: " + second.linearVelocity.magnitude.ToString("F1") + " m/s");

            // Ragdoll
            MonsterView foe = View.Monsters[1 - View.LocalSlot];
            Check(foe.Ragdoll.JointCount == 4 && !foe.Ragdoll.Active && foe.Animator.enabled, "a healthy monster is animated, with its ragdoll asleep");
            sim.Monsters[View.LocalSlot].Position = Me.Position + new Vector2(20f, 0f);
            sim.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "finished");
            yield return WaitSeconds(0.2f);
            Check(foe.Ragdoll.Active && !foe.Animator.enabled && !foe.Ragdoll.Core.isKinematic, "the beaten monster becomes a ragdoll");
            Check(foe.GetComponentsInChildren<CharacterJoint>().Length == 4, "its limbs hang from the body on character joints");
            Vector3 start = foe.Body.position;
            Quaternion startRotation = foe.Body.rotation;
            yield return WaitSeconds(0.5f);
            yield return Screenshot("03-ragdoll");
            yield return WaitSeconds(1.2f);
            Check((foe.Body.position - start).magnitude > 1f || Quaternion.Angle(foe.Body.rotation, startRotation) > 20f, "the ragdoll tumbles: moved " + (foe.Body.position - start).magnitude.ToString("F1") + " m");
            Check(foe.Body.position.y > -0.5f, "it lands on the floor, not through it: y " + foe.Body.position.y.ToString("F1"));

            yield return NextRound();
            yield return WaitUntil(() => IsFighting, 12f, "second fight");
            yield return WaitSeconds(0.3f);
            Check(!foe.Ragdoll.Active && foe.Animator.enabled && foe.Ragdoll.Core.isKinematic, "a rematch puts the monster back together");
            Check(foe.Body.localPosition.magnitude < 0.1f && Quaternion.Angle(foe.Body.localRotation, Quaternion.identity) < 3f, "its body is back in place: " + foe.Body.localPosition);
        }

        IEnumerator AnimationScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            MonsterView me = MyView;
            MonsterView foe = View.Monsters[1 - View.LocalSlot];
            Animator animator = me.Animator;
            Check(animator.runtimeAnimatorController != null && animator.layerCount == 3 && animator.GetLayerName(1) == MonsterView.UpperLayerName && animator.GetLayerName(2) == MonsterView.ActionLayerName, "the monster has an Animator with a body layer, an upper-body layer and an action layer (story 095)");
            Check(animator.parameterCount == 16, "the controller has its parameters: " + animator.parameterCount);

            float roadYaw = Mathf.Round(Flow.LocalInput.Yaw / 90f) * 90f;
            _lookBurst = new Vector2(Mathf.DeltaAngle(Flow.LocalInput.Yaw, roadYaw) / Flow.LocalInput.MouseSensitivity, 0f);
            yield return WaitSeconds(0.6f);
            Check(InState(animator, 0, MonsterView.LocomotionState) && Mathf.Abs(animator.GetFloat(MonsterView.MoveYParameter)) < 0.1f, "standing still plays the idle end of the locomotion blend tree");
            int idleSteps = me.FootstepCount;
            yield return WaitSeconds(0.5f);
            Check(me.FootstepCount == idleSteps, "no footstep events fire while standing");

            foreach ((Key key, string axis, float sign, string label) in new[]
            {
                (Key.D, MonsterView.MoveXParameter, 1f, "right"),
                (Key.A, MonsterView.MoveXParameter, -1f, "left"),
                (Key.W, MonsterView.MoveYParameter, 1f, "forward"),
                (Key.S, MonsterView.MoveYParameter, -1f, "backward")
            })
            {
                int before = me.FootstepCount;
                SetKey(key, true);
                yield return WaitSeconds(0.45f);
                float value = animator.GetFloat(axis) * sign;
                yield return WaitSeconds(0.55f);
                SetKey(key, false);
                Check(value > 0.6f, "moving " + label + " drives the blend tree: " + value.ToString("F2"));
                Check(me.FootstepCount - before >= 1 && me.FootstepCount - before <= 4, "walking " + label + " fires footstep events: " + (me.FootstepCount - before));
                yield return WaitSeconds(0.35f);
            }

            bool seen = false;
            SetKey(Key.W, true);
            yield return PulseKey(Key.LeftShift);
            yield return SawState(animator, 0, MonsterView.DashState, 0.3f, value => seen = value);
            SetKey(Key.W, false);
            Check(seen, "dashing switches the body to the dash state");
            yield return WaitSeconds(0.5f);

            int building = NearestStanding(BuildingSize.Large);
            yield return WalkBeside(building);
            yield return PulseLeftMouse();
            yield return WaitForGrabStart(1.5f);
            yield return WaitSeconds(0.25f);
            Check(InState(animator, 0, MonsterView.HeaveState), "grabbing plays the heave state on the body");
            Check(InState(animator, 1, MonsterView.ArmsGrabState), "and the grab state on the upper-body layer");
            var target = new Vector3(Layout[building].Position.x, Mathf.Min(SpecAt(building).Height * 0.7f, 8f), Layout[building].Position.y);
            float armAngle = Vector3.Angle(-me.ArmLeft.up, target - me.ArmLeft.position);
            Check(me.ReachWeight > 0.5f && armAngle < 40f, "IK turns the arms towards the building: weight " + me.ReachWeight.ToString("F2") + ", off by " + armAngle.ToString("F0") + " degrees");
            yield return Screenshot("01-arms-reach");
            yield return WaitUntil(() => Me.Held != MonsterState.NoBuilding, 3f, "lifted");
            yield return WaitSeconds(0.5f);
            Check(InState(animator, 1, MonsterView.ArmsCarryState) && me.ReachWeight < 0.1f, "carrying holds the arms up on the upper-body layer");
            SetKey(Key.W, true);
            yield return WaitSeconds(0.5f);
            Check(InState(animator, 0, MonsterView.LocomotionState) && InState(animator, 1, MonsterView.ArmsCarryState) && animator.GetFloat(MonsterView.MoveYParameter) > 0.4f, "the legs walk while the arms carry: two layers at once");
            SetKey(Key.W, false);

            AimAt(Me.Position + (ViewForward * 28f));
            yield return WaitSeconds(0.5f);
            int releases = me.ThrowReleaseCount;
            yield return PulseLeftMouse();
            int action = animator.GetLayerIndex(MonsterView.ActionLayerName);
            yield return SawState(animator, action, MonsterView.ThrowState, 0.3f, value => seen = value);
            Check(seen, "throwing plays the throw on the action layer");
            yield return WaitSeconds(0.5f);
            Check(me.ThrowReleaseCount == releases + 1, "the throw clip fires its release event once");
            yield return WaitUntil(() => View.ActiveThrowCount == 0, 4f, "landing");
            Check(InState(animator, 1, MonsterView.ArmsFreeState), "afterwards the arms are free again");

            _lookTarget = null;
            _lookBurst = new Vector2(Mathf.DeltaAngle(Flow.LocalInput.Yaw, (Mathf.Atan2(Foe.Position.x - Me.Position.x, Foe.Position.y - Me.Position.y) * Mathf.Rad2Deg) + 70f) / Flow.LocalInput.MouseSensitivity, 0f);
            yield return WaitSeconds(0.7f);
            Check(me.EyeTurnDegrees > 5f, "the eyes turn towards the opponent: " + me.EyeTurnDegrees.ToString("F0") + " degrees");

            yield return WalkUntil(() => Foe.Position, () => (Foe.Position - Me.Position).magnitude <= Flow.Config.SlapRange - 0.3f, 60f, "melee range");
            AimAt(Foe.Position);
            yield return WaitSeconds(0.5f);
            int slaps = me.SlapImpactCount;
            bool stunned = false;
            bool reacted = false;
            yield return PulseSlap();
            float end = Time.realtimeSinceStartup + 0.7f;
            seen = false;
            while (Time.realtimeSinceStartup < end)
            {
                seen |= InState(animator, action, MonsterView.SlapState);
                reacted |= InState(foe.Animator, 0, MonsterView.HitFrontState) || InState(foe.Animator, 0, MonsterView.HitBackState);
                stunned |= foe.Animator.GetBool(MonsterView.StunnedParameter);
                yield return null;
            }

            Check(seen, "slapping plays the slap on the action layer");
            // A slap's stun is shorter than the blow's reaction, which shows it; a longer stun wobbles on after it.
            Check(reacted, "the monster that was hit snaps away from the blow");
            Check(stunned, "and is stunned");
            yield return WaitSeconds(0.3f);
            Check(me.SlapImpactCount == slaps + 1, "the slap clip fires its impact event once");

            Flow.Session.Simulation.Monsters[1 - View.LocalSlot].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "finished");
            yield return WaitSeconds(0.6f);
            Check(InState(animator, 0, MonsterView.CelebrateStatePrefix + me.DanceIndex), "the winner dances");
            yield return Screenshot("02-winner-dance");
        }

        IEnumerator CustomizeScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1f);
            MonsterView mine = View.Monsters[0];
            Check(GameObject.Find("Btn_Customize") != null, "the menu has a customise button");
            yield return ClickButton("Btn_Customize");
            yield return WaitSeconds(0.3f);
            RawImage preview = GameObject.Find("Customize_Preview").GetComponent<RawImage>();
            Check(preview.texture is RenderTexture && View.Preview.Showing, "the window shows a live Render Texture preview");
            RenderTexture source = View.Preview.Texture;
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = source;
            var copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            var colours = new System.Collections.Generic.HashSet<Color32>();
            int opaque = 0;
            int sampled = 0;
            Color32[] pixels = copy.GetPixels32();
            for (int i = 0; i < pixels.Length; i += 97)
            {
                sampled++;
                opaque += pixels[i].a > 250 ? 1 : 0;
                colours.Add(pixels[i]);
            }

            Destroy(copy);
            Camera previewCamera = View.Preview.GetComponent<Camera>();
            Log("preview camera at " + previewCamera.transform.position + " enabled " + previewCamera.enabled + ", " + opaque + " of " + sampled + " samples opaque, " + colours.Count + " colours");
            // The monster is filmed alone on its podium from the front (2026-11-29), over the window's own
            // sky: the picture holds the monster and clear ground round it.
            Check(opaque > sampled * 0.05f && opaque < sampled * 0.95f && colours.Count > 20, "the preview picture has been drawn: " + colours.Count + " colours");
            Vector3 toCamera = previewCamera.transform.position - mine.transform.position;
            toCamera.y = 0f;
            Check(Vector3.Dot(toCamera.normalized, mine.transform.forward) > 0.9f, "the preview films the monster from the front: " + Vector3.Dot(toCamera.normalized, mine.transform.forward).ToString("F2"));
            if (HomeStage.LobbyBaked)
            {
                yield return WaitUntil(() => View.HomeStageSettled, 4f, "the camera at the dress-up shop");
                Check(View.HomeStageShown && View.HomeFocus == LobbyShop.DressUp, "the dress-up window turns the camera to its shop in the lobby, not round the city: " + View.HomeFocus);
            }
            CheckUiFitsScreen("customise window");

            // Colour is not dress-up (2026-11-28): the monster wears its own, pink for Mungchi.
            var block = new MaterialPropertyBlock();
            mine.Renderers[0].GetPropertyBlock(block);
            Check(GameObject.Find("Btn_TintNext") == null && mine.TintIndex == 0 && block.GetVector("_BodyHue") == PlayerColors.BodyHue(0, false, mine.Skin), "no colour row; the monster wears its own colour");

            yield return ClickButton("Btn_HatNext");
            yield return ClickButton("Btn_HatNext");
            GameObject hat = mine.Hats[1];
            Check(Flow.Settings.LookHat == 2 && mine.HatIndex == 2 && hat.activeInHierarchy, "the hat button puts a hat on");
            Check(hat.transform.parent == mine.HatSocket && mine.HatSocket.IsChildOf(mine.Body), "the hat hangs from the socket on the body, so it moves with it");
            Check(hat.transform.position.y > mine.transform.position.y + 5f, "the hat sits on the head: " + (hat.transform.position.y - mine.transform.position.y).ToString("F1") + " m up");
            int shown = 0;
            foreach (GameObject other in mine.Hats)
            {
                shown += other.activeSelf ? 1 : 0;
            }

            Check(shown == 1, "only the chosen hat is shown");

            yield return ClickButton("Btn_DanceNext");
            yield return WaitSeconds(0.6f);
            Check(Flow.Settings.LookDance == 1 && InState(mine.Animator, 0, MonsterView.CelebrateStatePrefix + "1"), "the dance button changes the dance, shown in the preview");
            yield return Screenshot("01-customise-window");

            yield return ClickButton("Btn_HatPrev");
            Check(Flow.Settings.LookHat == 1, "the back arrows step the other way");
            yield return ClickButton("Btn_HatNext");
            yield return ClickButton("Btn_CloseCustomize");
            yield return WaitSeconds(0.5f);
            // Story 049: home films the monster on its podium, cut out; the dance stops.
            Check(View.Preview.Showing && View.Preview.Cutout && InState(mine.Animator, 0, MonsterView.LocomotionState), "closing goes back to the monster on its podium, and stops the dance");

            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            yield return WaitSeconds(0.3f);
            MonsterView foe = View.Monsters[1];
            Check(mine.HatIndex == 2 && mine.DanceIndex == 1, "the chosen look is worn in the match");
            Log("the opponent wears tint " + foe.TintIndex + ", hat " + foe.HatIndex + ", dance " + foe.DanceIndex);
            yield return Screenshot("02-look-in-match");
            Flow.Session.Simulation.Monsters[1].Health = 0f;
            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 3f, "finished");
            yield return WaitSeconds(0.7f);
            Check(InState(mine.Animator, 0, MonsterView.CelebrateStatePrefix + "1"), "the winner does the chosen dance");
            yield return Screenshot("03-chosen-dance");
        }

        IEnumerator LookLoadScenario()
        {
            yield return WaitSeconds(1f);
            MonsterView mine = View.Monsters[0];
            Check(Flow.Settings.LookHat == 2 && Flow.Settings.LookDance == 1, "the look survived the restart");
            Check(mine.HatIndex == 2, "and the monster on the menu wears it");
        }

        IEnumerator NetLookScenario(bool isHost)
        {
            Flow.Settings.LookTint = isHost ? 2 : 3;
            Flow.Settings.LookHat = isHost ? 1 : 4;
            Flow.Settings.LookDance = isHost ? 0 : 2;
            yield return WaitSeconds(1.5f);
            yield return isHost ? ClickButton("Btn_Host") : JoinByAddress();
            yield return WaitUntil(() => IsFighting, 40f, CheckerPhaseFighting);
            yield return WaitUntil(() => View.Monsters[1].HatIndex == 4, 5f, "the client's look");
            MonsterView host = View.Monsters[0];
            MonsterView client = View.Monsters[1];
            Check(host.HatIndex == 1 && host.DanceIndex == 0, "the host's look is shown: " + host.HatIndex + "/" + host.DanceIndex);
            Check(client.HatIndex == 4 && client.DanceIndex == 2, "the client's look is shown: " + client.HatIndex + "/" + client.DanceIndex);
            Check(host.TintIndex != client.TintIndex, "two of the same monster are told apart by colour: " + host.TintIndex + " and " + client.TintIndex);
            yield return Screenshot(isHost ? "04-host-sees-looks" : "05-client-sees-looks");
            if (!isHost)
            {
                Flow.Session.SubmitRawLookForTesting(0x7F7F7F7F);
            }

            // The raw look names another monster, so the client's seat is drawn by a new object: read it afresh.
            // The hat was already the last one; the monster is what changes.
            yield return WaitUntil(() => View.Monsters[1].Character == NetProtocol.LookCharacterCount - 1, 5f, "the host cleaned the raw look");
            client = View.Monsters[1];
            Check(client.HatIndex == NetProtocol.LookHatCount - 1 && client.DanceIndex == NetProtocol.LookDanceCount - 1 && client.Character == NetProtocol.LookCharacterCount - 1, "out-of-range look values are forced into range by the host: " + client.HatIndex + "/" + client.DanceIndex + "/" + client.Character);
            yield return WaitSeconds(2f);
        }
    }
}
#endif
