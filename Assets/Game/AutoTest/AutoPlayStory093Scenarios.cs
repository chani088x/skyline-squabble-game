#if AUTOTEST
using System.Collections;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 093: a weapon is held out in front. For each of the four monsters in turn, alone: with a hammer
    /// and then a water gun in hand the right arm points forward, the hammer's handle stands up and the gun's
    /// nozzle looks ahead; walking swings the left arm while the right stays out; a hammer swing takes the
    /// arm for the slap and gives it back; throwing the weapon away lets the arm hang again. Pictures from
    /// the camera behind: standing, walking, the swing and the shot.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const float HeldArmMostDegrees = 40f;
        const float HammerHandleMostDegrees = 25f;
        const float NozzleMostDegrees = 20f;
        const float LeftArmSwingLeastDegrees = 6f;

        static readonly string[] PoseMonsterNames = { "mungchi", "todol", "joreumi", "suyeomi" };

        IEnumerator WeaponPoseScenario()
        {
            int chosen = Flow.Settings.LookCharacter;
            for (int character = 0; character < NetProtocol.LookCharacterCount; character++)
            {
                Flow.Settings.LookCharacter = character;
                yield return StartPassiveSingle();
                Check(MyView.Character == character, "I play monster " + character + ": " + MyView.Character);
                yield return WeaponPoseFor(character, GroundItemKind.Hammer);
                yield return WeaponPoseFor(character, GroundItemKind.WaterGun);
                yield return LeaveMatchToMenu();
            }

            Flow.Settings.LookCharacter = chosen;
        }

        IEnumerator WeaponPoseFor(int character, GroundItemKind kind)
        {
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            HeldWeaponsView held = View.HeldWeapons;
            int mine = View.LocalSlot;
            string label = PoseMonsterNames[character] + " " + (kind == GroundItemKind.Hammer ? "hammer" : "water gun");
            string picture = (character + 1) + "-" + PoseMonsterNames[character] + (kind == GroundItemKind.Hammer ? "-hammer" : "-water");

            int most = game.GroundItemMax;
            game.GroundItemMax = 0;
            SimFoe.Position = SimMe.Position + (Vector2.left * 80f);
            yield return StandInTheOpen();
            sim.SpawnGroundItem(kind, SimMe.Position);
            yield return WaitUntil(() => SimMe.Weapon == (int)kind, 2f, "picked the " + label + " up");
            yield return WaitSeconds(0.7f);

            // Standing: the arm out in front, the weapon turned to the body.
            Transform weapon = held.HeldBy(mine);
            Check(weapon != null && weapon.parent == MyView.ArmRight, label + ": drawn in the right hand");
            if (weapon == null)
            {
                game.GroundItemMax = most;
                yield break;
            }

            Vector3 forward = MyView.transform.forward;
            float arm = Vector3.Angle(-MyView.ArmRight.up, forward);
            Log("[pose] " + label + ": hold " + MyView.WeaponHoldWeight.ToString("F2") + ", right arm " + arm.ToString("F0") + " deg from ahead, weapon " + Vector3.Dot(weapon.position - MyView.transform.position, forward).ToString("F1") + " m in front");
            Check(MyView.WeaponHoldWeight > 0.95f, label + ": the arm is held out: " + MyView.WeaponHoldWeight.ToString("F2"));
            Check(arm < HeldArmMostDegrees, label + ": the right arm points forward: " + arm.ToString("F0") + " deg");
            Check(Vector3.Dot(weapon.position - MyView.transform.position, forward) > 0.5f, label + ": the weapon is in front of the body");
            if (kind == GroundItemKind.Hammer)
            {
                float handle = Vector3.Angle(weapon.up, Vector3.up);
                Check(handle < HammerHandleMostDegrees, label + ": the handle stands up with the head on top: " + handle.ToString("F0") + " deg");

                // Turned a quarter about the handle (2026-12-03): the head's ends face forward and back.
                float head = Vector3.Angle(weapon.right, forward);
                head = Mathf.Min(head, 180f - head);
                Check(head < HammerHandleMostDegrees, label + ": the head's ends face forward and back: " + head.ToString("F0") + " deg off");
            }
            else
            {
                float nozzle = Vector3.Angle(weapon.forward, forward);
                Check(nozzle < NozzleMostDegrees, label + ": the nozzle looks ahead: " + nozzle.ToString("F0") + " deg");
            }

            yield return Screenshot(picture + "-standing");

            // Walking: the left arm swings with the steps, the right stays out.
            float leftLow = float.MaxValue;
            float leftHigh = float.MinValue;
            float rightWorst = 0f;
            SetKey(Key.W, true);
            float until = Time.realtimeSinceStartup + 1.2f;
            bool pictured = false;
            while (Time.realtimeSinceStartup < until)
            {
                yield return new WaitForEndOfFrame();
                float swing = Vector3.SignedAngle(Vector3.down, MyView.Body.InverseTransformDirection(-MyView.ArmLeft.up), Vector3.right);
                leftLow = Mathf.Min(leftLow, swing);
                leftHigh = Mathf.Max(leftHigh, swing);
                rightWorst = Mathf.Max(rightWorst, Vector3.Angle(-MyView.ArmRight.up, MyView.transform.forward));
                if (!pictured && Time.realtimeSinceStartup > until - 0.5f)
                {
                    pictured = true;
                    yield return Screenshot(picture + "-walking");
                }
            }

            SetKey(Key.W, false);
            Log("[pose] " + label + ": walking, the left arm swung " + (leftHigh - leftLow).ToString("F0") + " deg, the right arm at most " + rightWorst.ToString("F0") + " deg from ahead");
            Check(leftHigh - leftLow > LeftArmSwingLeastDegrees, label + ": the left arm swings with the walk: " + (leftHigh - leftLow).ToString("F0") + " deg");
            Check(rightWorst < HeldArmMostDegrees, label + ": the right arm stays out while walking: " + rightWorst.ToString("F0") + " deg");
            yield return WaitSeconds(0.4f);

            if (kind == GroundItemKind.Hammer)
            {
                // A swing: the slap takes the arm and brings the hammer down, then gives the arm back.
                yield return PressAction();
                yield return WaitSeconds(0.1f);
                float during = MyView.WeaponHoldWeight;
                yield return Screenshot(picture + "-swing");
                yield return WaitSeconds(0.12f);
                yield return Screenshot(picture + "-swing-down");
                yield return WaitSeconds(1.1f);
                Log("[pose] " + label + ": hold " + during.ToString("F2") + " in the swing, " + MyView.WeaponHoldWeight.ToString("F2") + " after it");
                Check(during < 0.3f, label + ": the swing takes the arm: " + during.ToString("F2"));
                Check(MyView.WeaponHoldWeight > 0.95f && Vector3.Angle(-MyView.ArmRight.up, MyView.transform.forward) < HeldArmMostDegrees, label + ": after the swing the hammer is held out again");
            }
            else
            {
                // A shot from the nozzle out in front.
                int drawn = held.DropsDrawn;
                Vector3 nozzle = weapon.TransformPoint(held.NozzleInModel);
                yield return PressAction();
                yield return WaitSeconds(0.06f);
                yield return Screenshot(picture + "-shot");
                Check(held.DropsDrawn == drawn + 1, label + ": the shot flies: " + (held.DropsDrawn - drawn));
                Check(Vector3.Dot(nozzle - MyView.transform.position, MyView.transform.forward) > 1f, label + ": the water leaves the nozzle in front of the body");
                yield return WaitSeconds(0.8f);
            }

            // Thrown away: the arm hangs again.
            yield return PressDrop();
            yield return WaitUntil(() => SimMe.Weapon == MonsterState.NoItem, 1f, "threw the " + label + " away");
            yield return WaitSeconds(0.5f);
            Check(MyView.WeaponHoldWeight < 0.01f, label + ": with the hand empty the arm is no longer held out: " + MyView.WeaponHoldWeight.ToString("F2"));
            game.GroundItemMax = most;
        }

        const int FrontPictureSize = 480;
        const float FrontCameraDistance = 15f;
        const float FrontCameraHeight = 3.2f;
        const float FrontCameraFieldOfView = 34f;

        /// <summary>
        /// The four monsters with a weapon in hand, filmed whole from the front by a camera of the scenario's own:
        /// hammers in the top row, water guns below, in one sheet.
        /// </summary>
        IEnumerator WeaponFrontsScenario()
        {
            int players = Flow.Settings.SoloPlayers;
            int chosen = Flow.Settings.LookCharacter;
            Flow.Settings.SoloPlayers = NetProtocol.LookCharacterCount;
            Flow.Settings.LookCharacter = 0;
            yield return StartPassiveSingle();
            Flow.Settings.SoloPlayers = players;
            Flow.Settings.LookCharacter = chosen;

            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;
            View.Environment.SettleForTesting();
            yield return StandInTheOpen();
            Vector2 spot = SimMe.Position;
            Vector2 ahead = Ahead();
            Vector2 side = new Vector2(ahead.y, -ahead.x);
            int count = View.ShownCount;
            Check(count == NetProtocol.LookCharacterCount, "all four monsters play: " + count);

            var target = new RenderTexture(FrontPictureSize, FrontPictureSize, 24);
            var cameraObject = new GameObject("FrontCamera");
            Camera front = cameraObject.AddComponent<Camera>();
            front.fieldOfView = FrontCameraFieldOfView;
            front.targetTexture = target;
            front.enabled = false;
            var sheet = new Texture2D(FrontPictureSize * count, FrontPictureSize * 2, TextureFormat.RGB24, false);

            GroundItemKind[] kinds = { GroundItemKind.Hammer, GroundItemKind.WaterGun };
            for (int row = 0; row < kinds.Length; row++)
            {
                for (int slot = 0; slot < count; slot++)
                {
                    sim.Monsters[slot].Weapon = (int)kinds[row];
                    sim.Monsters[slot].WeaponUses = kinds[row] == GroundItemKind.Hammer ? game.HammerUses : game.WaterShots;
                }

                for (int slot = 0; slot < count; slot++)
                {
                    MonsterView monster = View.Monsters[slot];

                    // This monster faces the camera; the others stand well beyond it, so its eyes look ahead.
                    float until = Time.realtimeSinceStartup + 1f;
                    while (Time.realtimeSinceStartup < until)
                    {
                        Place(slot, spot, ahead);
                        int other = 0;
                        for (int each = 0; each < count; each++)
                        {
                            if (each != slot)
                            {
                                Place(each, spot + (ahead * 50f) + (side * ((other - 1) * 9f)), -ahead);
                                other++;
                            }
                        }

                        yield return null;
                    }

                    Check(monster.WeaponHoldWeight > 0.95f, "monster " + monster.Character + " holds the " + kinds[row] + " out: " + monster.WeaponHoldWeight.ToString("F2"));
                    float scale = monster.transform.localScale.y;
                    Vector3 middle = monster.transform.position + (Vector3.up * (FrontCameraHeight * scale));
                    cameraObject.transform.position = middle + (monster.transform.forward * (FrontCameraDistance * scale)) + (Vector3.up * (1.5f * scale));
                    cameraObject.transform.LookAt(middle);
                    yield return WaitOutBlink(monster);

                    front.enabled = true;
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    RenderTexture.active = target;
                    sheet.ReadPixels(new Rect(0, 0, FrontPictureSize, FrontPictureSize), slot * FrontPictureSize, (kinds.Length - 1 - row) * FrontPictureSize);
                    RenderTexture.active = null;
                    front.enabled = false;
                }
            }

            sheet.Apply();
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                string path = System.IO.Path.Combine(_evidenceDirectory, "11-front-hammers-above-water-guns-below.png");
                System.IO.File.WriteAllBytes(path, sheet.EncodeToPNG());
                Log("screenshot " + path.Replace('\\', '/'));
            }

            Object.Destroy(cameraObject);
            target.Release();
            for (int slot = 0; slot < count; slot++)
            {
                sim.Monsters[slot].Weapon = MonsterState.NoItem;
            }
        }
    }
}
#endif
