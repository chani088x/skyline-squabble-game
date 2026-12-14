#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 095 step 3, the monsters' own moves and the blows they take. <c>monster-moves</c>: the player slaps the
    /// opponent, swings a hammer at it, throws a building and fires a tank held overhead. Each blow starts on the
    /// action layer in the frame it is struck and lets go when it is over; the slap and the hammer throw the
    /// opponent's body back from the blow; the hammer stays in the hand, up over the head and down in front, and is
    /// held out again afterwards; the throw lunges and ends with empty arms down; the shot kicks the arms back and
    /// they still hold the tank. A blow from behind throws the body forward. Water on hands that hold something only
    /// flashes, a slap on them throws the body back while the arms keep holding. A side-on sheet of the four moves,
    /// three moments each.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const int MovePictureSize = 400;
        const int MoveMoments = 3;
        const int MoveRows = 4;
        const float MoveLeanDegrees = 10f;

        RenderTexture _moveTarget;
        Camera _moveCamera;
        Texture2D _moveSheet;

        int ActionLayer => MyView.Animator.GetLayerIndex(MonsterView.ActionLayerName);

        static float LeanOf(MonsterView monster)
        {
            return Mathf.DeltaAngle(0f, monster.Body.localEulerAngles.x);
        }

        static bool Playing(MonsterView monster, int layer, string state)
        {
            Animator animator = monster.Animator;
            return animator.GetCurrentAnimatorStateInfo(layer).IsName(state)
                || (animator.IsInTransition(layer) && animator.GetNextAnimatorStateInfo(layer).IsName(state));
        }

        /// <summary>How far into the action layer's blow the player's monster is, in seconds; below 0 at rest.</summary>
        float ActionTime()
        {
            AnimatorStateInfo state = MyView.Animator.GetCurrentAnimatorStateInfo(ActionLayer);
            return state.IsName(MonsterView.ActionNoneState) ? -1f : state.normalizedTime * state.length;
        }

        /// <summary>
        /// Points the camera at the player's monster from in front and to its right (the slapping arm's side), at a
        /// point ahead of it, far enough to see it whole.
        /// </summary>
        void AimMoveCamera(float ahead)
        {
            Bounds body = new Bounds(MyView.transform.position, Vector3.zero);
            foreach (Renderer part in MyView.GetComponentsInChildren<Renderer>())
            {
                body.Encapsulate(part.bounds);
            }

            Vector3 forward = MyView.transform.forward;
            Vector3 across = (Vector3.Cross(Vector3.up, forward).normalized + (forward * 0.9f)).normalized;
            // Far enough back for an arm or a hammer up over the head, or a building held up, to stay in the picture.
            float height = Mathf.Max(body.size.y, 4f);
            Vector3 look = MyView.transform.position + (forward * ahead) + (Vector3.up * (height * 0.8f));
            float distance = (height * 3.4f) + ahead;
            _moveCamera.transform.position = look + (across * distance) + (Vector3.up * (height * 0.35f));
            _moveCamera.transform.LookAt(look);
            _moveCamera.nearClipPlane = 0.5f;
            _moveCamera.farClipPlane = distance * 4f;
        }

        readonly List<Renderer> _hiddenForPicture = new List<Renderer>();

        /// <summary>
        /// The road is narrow, so the camera often stands behind a building: whatever stands between it and the
        /// player's monster is hidden for the picture (not the monsters, the tank or a weapon, nor the ground).
        /// </summary>
        void HideWhatIsInTheWay()
        {
            Bounds body = new Bounds(MyView.transform.position, Vector3.zero);
            foreach (Renderer part in MyView.GetComponentsInChildren<Renderer>())
            {
                body.Encapsulate(part.bounds);
            }

            Vector3 eye = _moveCamera.transform.position;
            Vector3 up = Vector3.up * body.extents.y;
            Vector3 side = Vector3.Cross(Vector3.up, eye - body.center).normalized * body.extents.x;
            Vector3[] targets = { body.center, body.center + up, body.center - (up * 0.7f), body.center + side, body.center - side, body.center + (up * 2.2f) };
            foreach (Renderer renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!renderer.enabled || renderer.bounds.size.y < 1f || renderer.GetComponentInParent<MonsterView>() != null || renderer.GetComponentInParent<DefenceTank>() != null)
                {
                    continue;
                }

                BuildingView building = renderer.GetComponentInParent<BuildingView>();
                if (building != null && building.transform.position.y > 0.5f)
                {
                    continue; // Held up or in the air: part of the move.
                }

                foreach (Vector3 target in targets)
                {
                    var ray = new Ray(eye, target - eye);
                    if (renderer.bounds.IntersectRay(ray, out float along) && along < (target - eye).magnitude - (body.extents.x * 1.2f))
                    {
                        renderer.enabled = false;
                        _hiddenForPicture.Add(renderer);
                        break;
                    }
                }
            }

            Log("[moves] hid " + _hiddenForPicture.Count + " things in the camera's way");
        }

        void ShowWhatWasHidden()
        {
            foreach (Renderer renderer in _hiddenForPicture)
            {
                if (renderer != null)
                {
                    renderer.enabled = true;
                }
            }

            _hiddenForPicture.Clear();
        }

        /// <summary>
        /// Strikes with <paramref name="strike"/> and pictures the action layer's blow at the given moments of it, in
        /// one row of the sheet. Records the action layer's weight in the frame after the strike.
        /// </summary>
        IEnumerator PictureMove(int row, System.Func<IEnumerator> strike, float[] moments, System.Action<float> weightAfterStrike)
        {
            int before = MyView.ActionCount;
            HideWhatIsInTheWay();
            yield return strike();
            float until = Time.realtimeSinceStartup + 0.5f;
            while (MyView.ActionCount == before && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            weightAfterStrike(MyView.ActionLayerWeight);
            _moveCamera.enabled = true;
            int moment = 0;
            until = Time.realtimeSinceStartup + 1.5f;
            while (moment < moments.Length && Time.realtimeSinceStartup < until)
            {
                yield return new WaitForEndOfFrame();
                float time = ActionTime();
                if (time >= moments[moment])
                {
                    RenderTexture.active = _moveTarget;
                    _moveSheet.ReadPixels(new Rect(0, 0, MovePictureSize, MovePictureSize), moment * MovePictureSize, (MoveRows - 1 - row) * MovePictureSize);
                    RenderTexture.active = null;
                    Log("[moves] row " + row + ", picture " + moment + " at " + time.ToString("F3") + " s (asked " + moments[moment].ToString("F3") + ")");
                    moment++;
                }

                yield return null;
            }

            _moveCamera.enabled = false;
            ShowWhatWasHidden();
            Check(moment == moments.Length, "row " + row + ": every moment of the move pictured: " + moment);
        }

        IEnumerator MonsterMovesScenario()
        {
            yield return StartPassiveSingle();
            yield return WaitUntil(() => Force.NavMeshReady && Force.Deployed, 20f, "the defence force is deployed");
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;
            View.Environment.SettleForTesting();
            MonsterView foe = FoeView;
            _moveTarget = new RenderTexture(MovePictureSize, MovePictureSize, 24);
            var cameraObject = new GameObject("MoveCamera");
            _moveCamera = cameraObject.AddComponent<Camera>();
            _moveCamera.fieldOfView = 40f;
            _moveCamera.targetTexture = _moveTarget;
            _moveCamera.enabled = false;
            _moveSheet = new Texture2D(MovePictureSize * MoveMoments, MovePictureSize * MoveRows, TextureFormat.RGB24, false);

            yield return StandInTheOpen();
            Vector2 stand = SimMe.Position;
            Vector2 ahead = Ahead();

            // The slap, at the opponent facing the player: its body is thrown back.
            yield return ReadyForABlow(stand, ahead, game.SlapRange - 0.6f);
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.4f);
            AimMoveCamera((game.SlapRange - 0.6f) * 0.5f);
            int slapImpacts = MyView.SlapImpactCount;
            int foeHits = foe.HitReactionCount;
            float foeLean = 0f;
            float weight = 0f;
            yield return PictureMove(0, () => PulseSlap(), new[] { 0.02f, 0.05f, 0.12f }, value => weight = value);
            Check(weight > 0.99f, "the slap shows in the frame it is struck: weight " + weight.ToString("F2"));
            yield return WatchLean(foe, 0.3f, value => foeLean = value);
            Check(foe.HitReactionCount == foeHits + 1, "the slapped opponent reacts once: " + (foe.HitReactionCount - foeHits));
            Check(foeLean < -MoveLeanDegrees, "a slap from the front throws its body back: " + foeLean.ToString("F0") + " degrees");
            Check(MyView.SlapImpactCount == slapImpacts + 1, "the slap clip fires its impact once");
            yield return WaitSeconds(0.5f);
            Check(MyView.ActionLayerWeight < 0.001f && Playing(MyView, ActionLayer, MonsterView.ActionNoneState), "after the slap the action layer lets go");

            // The hammer: up over the head and down in front, gripped all the way, then held out again.
            yield return ReadyForABlow(stand, ahead, game.HammerRange - 2f);
            sim.SpawnGroundItem(GroundItemKind.Hammer, SimMe.Position);
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.Hammer, 2f, "picked the hammer up");
            yield return ReadyForABlow(stand, ahead, game.HammerRange - 2f);
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.6f);
            AimMoveCamera((game.HammerRange - 2f) * 0.5f);
            Transform hammer = MyView.ArmRight.Find("HeldWeapon_" + GroundItemKind.Hammer);
            Check(hammer != null, "the hammer is in the right hand");
            foeHits = foe.HitReactionCount;
            var hammerHeights = new List<float>();
            float leastHold = 1f;
            float leastGrip = 1f;
            yield return PictureMove(1, () => PressAction(), new[] { 0.025f, 0.06f, 0.15f }, value => weight = value);
            Check(weight > 0.99f, "the hammer swing shows in the frame it is struck: weight " + weight.ToString("F2"));
            float watchUntil = Time.realtimeSinceStartup + 0.4f;
            while (Time.realtimeSinceStartup < watchUntil && ActionTime() >= 0f)
            {
                leastHold = Mathf.Min(leastHold, MyView.WeaponHoldWeight);
                leastGrip = Mathf.Min(leastGrip, MyView.WeaponGripWeight);
                yield return null;
            }

            Check(leastHold < 0.05f, "the swing takes the arm from the hold: " + leastHold.ToString("F2"));
            Check(leastGrip > 0.9f, "and the hand keeps its grip on the hammer: " + leastGrip.ToString("F2"));
            Check(foe.HitReactionCount == foeHits + 1, "the hammered opponent reacts: " + (foe.HitReactionCount - foeHits));
            yield return WaitSeconds(0.8f);
            Check(MyView.WeaponHoldWeight > 0.95f && Vector3.Angle(-MyView.ArmRight.up, MyView.transform.forward) < 30f, "after the swing the hammer is held out again: " + MyView.WeaponHoldWeight.ToString("F2"));
            if (hammer != null)
            {
                // A second swing, watched for how high and how low the hammer goes.
                yield return ReadyForABlow(stand, ahead, game.HammerRange - 2f);
                float top = float.MinValue;
                float bottom = float.MaxValue;
                float shoulder = MyView.ArmRight.position.y;
                float arm = Vector3.Distance(MyView.ArmRight.position, hammer.position);
                yield return PressAction();
                watchUntil = Time.realtimeSinceStartup + 0.25f;
                while (Time.realtimeSinceStartup < watchUntil)
                {
                    yield return new WaitForEndOfFrame();
                    float time = ActionTime();
                    if (time >= 0f && time <= 0.04f)
                    {
                        top = Mathf.Max(top, hammer.position.y);
                    }
                    else if (time > 0.05f && time <= 0.13f)
                    {
                        bottom = Mathf.Min(bottom, hammer.position.y);
                    }

                    yield return null;
                }

                Log("[moves] hammer: shoulder " + shoulder.ToString("F1") + ", arm " + arm.ToString("F1") + ", highest " + top.ToString("F1") + ", lowest " + bottom.ToString("F1"));
                Check(top > shoulder + (arm * 0.7f) && bottom < shoulder, "the hammer goes up over the head and comes down in front: " + top.ToString("F1") + " then " + bottom.ToString("F1") + " (shoulder " + shoulder.ToString("F1") + ")");
            }

            yield return PressDrop();
            yield return WaitSeconds(0.5f);

            // The throw: the body lunges into it and the arms end down and empty.
            int building = NearestStanding(BuildingSize.Medium);
            yield return GrabBuilding(building);
            Check(Me.Held != MonsterState.NoBuilding, "a building in hand to throw");
            AimAt(Me.Position + (ViewForward * 28f));
            yield return WaitSeconds(0.6f);
            AimMoveCamera(3f);
            int releases = MyView.ThrowReleaseCount;
            float myLean = 0f;
            yield return PictureMove(2, () => PulseLeftMouse(), new[] { 0.02f, 0.06f, 0.2f }, value => weight = value);
            Check(weight > 0.99f, "the throw shows in the frame it is thrown: weight " + weight.ToString("F2"));
            Check(MyView.ThrowReleaseCount == releases + 1, "the throw clip lets go once");
            yield return WaitSeconds(0.6f);
            float armLeft = Quaternion.Angle(Quaternion.identity, MyView.ArmLeft.localRotation);
            Check(armLeft < 45f && MyView.ActionLayerWeight < 0.001f, "after the throw the arms are down: " + armLeft.ToString("F0") + " degrees");
            yield return WaitUntil(() => View.ActiveThrowCount == 0, 4f, "the building lands");

            // The throw's lunge, watched on its own: the body leans into it.
            int other = NearestStanding(BuildingSize.Medium);
            yield return GrabBuilding(other);
            AimAt(Me.Position + (ViewForward * 28f));
            yield return WaitSeconds(0.6f);
            yield return PulseLeftMouse();
            yield return WatchLean(MyView, 0.25f, value => myLean = value);
            Check(myLean > MoveLeanDegrees, "the body lunges into the throw: " + myLean.ToString("F0") + " degrees");
            yield return WaitUntil(() => View.ActiveThrowCount == 0, 4f, "the building lands");

            // A tank held overhead fires: the arms kick back and still hold it.
            yield return StandInTheOpen();
            stand = SimMe.Position;
            ahead = Ahead();
            DefenceTank tank = Force.Tanks[0];
            Force.BenchAllExcept(tank);
            Vector2 right = new Vector2(ahead.y, -ahead.x);
            tank.PlaceForTesting(stand + (right * TankBeside), 0f);
            tank.HoldPosition = true;
            tank.Calm();
            yield return WaitSeconds(0.3f);
            AimAt(tank.Position);
            yield return WaitSeconds(0.6f);
            yield return PulseLeftMouse();
            yield return WaitUntil(() => SimMe.HeldTank == tank.Id, 3f, "pulled the tank up");
            yield return ReadyForABlow(stand, ahead, 25f);
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.7f);
            AimMoveCamera(2f);
            Quaternion carried = MyView.ArmLeft.localRotation;
            float kick = 0f;
            yield return PictureMove(3, () => PulseLeftMouse(), new[] { 0.015f, 0.03f, 0.2f }, value => weight = value);
            Check(weight > 0.99f, "the shot shows in the frame it is fired: weight " + weight.ToString("F2"));
            yield return WaitSeconds(0.6f);
            Check(Quaternion.Angle(carried, MyView.ArmLeft.localRotation) < 15f && MyView.ActionLayerWeight < 0.001f, "after the shot the arms hold the tank up again");
            yield return PulseLeftMouse();
            watchUntil = Time.realtimeSinceStartup + 0.15f;
            while (Time.realtimeSinceStartup < watchUntil)
            {
                yield return new WaitForEndOfFrame();
                kick = Mathf.Max(kick, Quaternion.Angle(carried, MyView.ArmLeft.localRotation));
                yield return null;
            }

            Check(kick > 10f, "a shot kicks the arms back: " + kick.ToString("F0") + " degrees");

            // With the tank held, water only flashes; a slap throws the body back while the arms keep holding.
            yield return WaitSeconds(0.6f);
            int myHits = MyView.HitReactionCount;
            View.ApplyEvent(HitOnMe(HitKind.Water));
            yield return WaitSeconds(0.1f);
            Check(MyView.HandsBusy && MyView.HitReactionCount == myHits, "water on hands that hold a tank only flashes");
            View.ApplyEvent(HitOnMe(HitKind.Slap));
            yield return WatchLean(MyView, 0.2f, value => myLean = value);
            Check(MyView.HitReactionCount == myHits + 1, "a slap on them is felt");
            Check(myLean < -MoveLeanDegrees, "the body is thrown back: " + myLean.ToString("F0") + " degrees");
            Check(Quaternion.Angle(carried, MyView.ArmLeft.localRotation) < 30f, "while the arms keep the tank up");

            // A blow from behind throws the body forward: the opponent behind the player, who looks ahead (the
            // opponent's own AI would turn it round to face the player).
            AimAt(stand + (ahead * 30f));
            float behindUntil = Time.realtimeSinceStartup + 0.8f;
            while (Time.realtimeSinceStartup < behindUntil)
            {
                SimMe.Position = stand;
                Place(1 - View.LocalSlot, stand - (ahead * 12f), ahead);
                yield return null;
            }

            myHits = MyView.HitReactionCount;
            View.ApplyEvent(HitOnMe(HitKind.Slap));
            yield return WatchLean(MyView, 0.2f, value => myLean = value);
            Check(MyView.HitReactionCount == myHits + 1 && myLean > MoveLeanDegrees, "a blow from behind throws the body forward: " + myLean.ToString("F0") + " degrees");

            _moveSheet.Apply();
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                string path = Path.Combine(_evidenceDirectory, "01-moves-slap-hammer-throw-shot.png");
                File.WriteAllBytes(path, _moveSheet.EncodeToPNG());
                Log("screenshot " + path.Replace('\\', '/'));
            }

            Object.Destroy(cameraObject);
            _moveTarget.Release();
            _lookTarget = null;
        }

        SimEvent HitOnMe(HitKind kind)
        {
            return new SimEvent
            {
                Kind = SimEventKind.MonsterHit,
                Monster = (sbyte)View.LocalSlot,
                Other = (sbyte)(1 - View.LocalSlot),
                Size = (byte)kind,
                A = SimMe.Position,
                Value = 1f,
                Value2 = SimMe.Health
            };
        }

        /// <summary>Watches a monster's lean for a while and reports the furthest it went, forward or back.</summary>
        IEnumerator WatchLean(MonsterView monster, float seconds, System.Action<float> result)
        {
            float furthest = 0f;
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until)
            {
                yield return new WaitForEndOfFrame();
                float lean = LeanOf(monster);
                if (Mathf.Abs(lean) > Mathf.Abs(furthest))
                {
                    furthest = lean;
                }

                yield return null;
            }

            result(furthest);
        }
    }
}
#endif
