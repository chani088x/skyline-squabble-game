#if AUTOTEST
using System.Collections;
using System.IO;
using SkylineSquabble.AI;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 095, the hit feel. <c>hit-faces</c>: each of the four monsters' eyes turned into the X and the swirl,
    /// close up from the front, on one sheet (Joreumi's lids are part of its body, so its marks are looked at with
    /// them). <c>hit-feel</c>: the player lands the five blows on a still opponent (a slap, a hammer, a water shot, a
    /// building, a tank's shell); each hit event says what hit, the comic word for it and its stars show, the
    /// opponent's eyes turn into the blow's mark and the camera shakes as hard as the blow. A picture of each, from
    /// the player's camera and of the opponent's face.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const float HitShakeSlack = 0.02f;

        SimEvent _lastHit;
        int _hitsSeen;
        float _shakeAtHit;

        SimEvent _hitFeelLanding;
        int _hitFeelLandings;

        void RecordHit(SimEvent simEvent)
        {
            if (simEvent.Kind == SimEventKind.ThrowLanded)
            {
                _hitFeelLanding = simEvent;
                _hitFeelLandings++;
            }

            if (simEvent.Kind != SimEventKind.MonsterHit)
            {
                return;
            }

            _lastHit = simEvent;
            _hitsSeen++;

            // The feedback director heard the event first (it listens from its OnEnable): its shake is in.
            _shakeAtHit = View.CameraRig.Shake;
        }

        MonsterView FoeView => View.Monsters[1 - View.LocalSlot];

        IEnumerator HitFacesScenario()
        {
            int players = Flow.Settings.SoloPlayers;
            int chosen = Flow.Settings.LookCharacter;
            Flow.Settings.SoloPlayers = NetProtocol.LookCharacterCount;
            Flow.Settings.LookCharacter = 0;
            yield return StartPassiveSingle();
            Flow.Settings.SoloPlayers = players;
            Flow.Settings.LookCharacter = chosen;

            Flow.Config.GroundItemMax = 0;
            View.Environment.SettleForTesting();
            yield return StandInTheOpen();
            Vector2 spot = SimMe.Position;
            Vector2 ahead = Ahead();
            Vector2 side = new Vector2(ahead.y, -ahead.x);
            int count = View.ShownCount;
            Check(count == NetProtocol.LookCharacterCount, "all four monsters play: " + count);

            var target = new RenderTexture(FacePictureSize, FacePictureSize, 24);
            var cameraObject = new GameObject("FaceCamera");
            Camera faceCamera = cameraObject.AddComponent<Camera>();
            faceCamera.fieldOfView = FaceCameraFieldOfView;
            faceCamera.targetTexture = target;
            faceCamera.enabled = false;
            var sheet = new Texture2D(FacePictureSize * count, FacePictureSize * 2, TextureFormat.RGB24, false);

            for (int slot = 0; slot < count; slot++)
            {
                MonsterView face = View.Monsters[slot];
                float until = Time.realtimeSinceStartup + 0.9f;
                while (Time.realtimeSinceStartup < until)
                {
                    Place(slot, spot, ahead);
                    int other = 0;
                    for (int each = 0; each < count; each++)
                    {
                        if (each != slot)
                        {
                            Place(each, spot + (ahead * 40f) + (side * ((other - 1) * 9f)), -ahead);
                            other++;
                        }
                    }

                    yield return null;
                }

                float scale = face.transform.localScale.y;
                Vector3 eyes = face.FacePoint;
                cameraObject.transform.position = eyes + (face.transform.forward * (FaceCameraDistance * scale)) + (Vector3.up * (0.4f * scale));
                cameraObject.transform.LookAt(eyes);

                foreach (HitFace shown in new[] { HitFace.Cross, HitFace.Swirl })
                {
                    face.ShowHitFace(shown, false);
                    yield return null;
                    yield return null;
                    Check(face.HitFaceShown == shown, "monster " + face.Character + " shows the " + shown + ": " + face.HitFaceShown);
                    CheckMarksShown(face, shown);
                    faceCamera.enabled = true;
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    RenderTexture.active = target;
                    sheet.ReadPixels(new Rect(0, 0, FacePictureSize, FacePictureSize), slot * FacePictureSize, shown == HitFace.Cross ? FacePictureSize : 0);
                    RenderTexture.active = null;
                    faceCamera.enabled = false;
                }

                // It passes: the eyes come back.
                yield return WaitSeconds(face.DizzyFaceSeconds + 0.2f);
                Check(face.HitFaceShown == HitFace.None, "monster " + face.Character + ": the face passes");
                CheckMarksShown(face, HitFace.None);
            }

            sheet.Apply();
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                string path = Path.Combine(_evidenceDirectory, "01-faces-cross-above-swirl-below.png");
                File.WriteAllBytes(path, sheet.EncodeToPNG());
                Log("screenshot " + path.Replace('\\', '/'));
            }

            Object.Destroy(cameraObject);
            target.Release();
        }

        /// <summary>Each eye is hidden and shows the face's mark, or shows itself and no mark for None.</summary>
        void CheckMarksShown(MonsterView face, HitFace shown)
        {
            int wrong = 0;
            for (int i = 0; i < face.Eyes.Length; i++)
            {
                Renderer eye = face.Eyes[i].GetComponent<Renderer>();
                bool cross = face.HitCrosses != null && i < face.HitCrosses.Length && face.HitCrosses[i].activeInHierarchy;
                bool swirl = face.HitSwirls != null && i < face.HitSwirls.Length && face.HitSwirls[i].activeInHierarchy;
                bool right = eye != null && eye.enabled == (shown == HitFace.None) && cross == (shown == HitFace.Cross) && swirl == (shown == HitFace.Swirl);
                wrong += right ? 0 : 1;
            }

            Check(face.Eyes.Length > 0 && wrong == 0, "monster " + face.Character + ": every eye " + (shown == HitFace.None ? "is back" : "shows its " + shown) + " (" + wrong + " of " + face.Eyes.Length + " not)");
        }

        IEnumerator HitFeelScenario()
        {
            yield return StartPassiveSingle();
            yield return WaitUntil(() => Force.NavMeshReady && Force.Deployed, 20f, "the defence force is deployed");

            // The words are English on every screen (2026-12-04); this run checks them on a Korean one.
            Check(Strings.Language == GameLanguage.Korean, "the comic words are seen on a Korean screen: " + Strings.Language);
            GameConfig game = Flow.Config;
            GameSimulation sim = Flow.Session.Simulation;
            game.GroundItemMax = 0;
            View.Environment.SettleForTesting();
            View.EventRaised += RecordHit;
            var target = new RenderTexture(FacePictureSize, FacePictureSize, 24);
            var cameraObject = new GameObject("FaceCamera");
            Camera faceCamera = cameraObject.AddComponent<Camera>();
            faceCamera.fieldOfView = FaceCameraFieldOfView;
            faceCamera.targetTexture = target;
            faceCamera.enabled = false;
            yield return StandInTheOpen();
            Vector2 stand = SimMe.Position;
            Vector2 ahead = Ahead();

            // A slap: the opponent just in front.
            yield return ReadyForABlow(stand, ahead, game.SlapRange - 0.6f);
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.4f);
            yield return BlowLands(HitKind.Slap, () => PulseSlap(), 2f, "01-slap", faceCamera, target);

            // A hammer swing, from beyond a slap.
            yield return ReadyForABlow(stand, ahead, game.HammerRange - 2f);
            sim.SpawnGroundItem(GroundItemKind.Hammer, SimMe.Position);
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.Hammer, 2f, "picked the hammer up");
            yield return ReadyForABlow(stand, ahead, game.HammerRange - 2f);
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.5f);
            yield return BlowLands(HitKind.Hammer, () => PressAction(), 2f, "02-hammer", faceCamera, target);
            yield return PressDrop();

            // A water shot from 20 m.
            yield return ReadyForABlow(stand, ahead, 20f);
            sim.SpawnGroundItem(GroundItemKind.WaterGun, SimMe.Position);
            yield return WaitUntil(() => SimMe.Weapon == (int)GroundItemKind.WaterGun, 2f, "picked the water gun up");
            yield return ReadyForABlow(stand, ahead, 20f);
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.5f);
            yield return BlowLands(HitKind.Water, () => PressAction(), 4f, "03-water", faceCamera, target);
            yield return PressDrop();

            // A building thrown at the opponent standing still.
            int building = NearestStanding(BuildingSize.Medium);
            yield return GrabBuilding(building);
            int held = Me.Held;
            Check(held != MonsterState.NoBuilding, "a building in hand to throw");
            if (held != MonsterState.NoBuilding)
            {
                // Thrown along the open road the blows above were dealt on. From where the building was pulled up
                // the way to the opponent can run through another building, which takes the throw (story 101): a
                // round puts the monsters somewhere else every time, and a run in three ended there.
                // "throwFrom=there" throws from there as it did, to see that.
                float reach = SpecAt(held).MaxRange * 0.5f;
                int landings = _hitFeelLandings;
                if (Arg("--throwFrom") == "there")
                {
                    Vector2 from = SimMe.Position;
                    Vector2 toward = (SimFoe.Position - from).sqrMagnitude > 1f ? (SimFoe.Position - from).normalized : ahead;
                    SimFoe.Position = from + (toward * reach);
                    SimFoe.Health = game.MaxHealth;
                }
                else
                {
                    yield return ReadyForABlow(stand, ahead, reach);
                }

                Vector2 foeAt = SimFoe.Position;
                AimAt(foeAt);
                yield return WaitSeconds(0.5f);
                yield return BlowLands(HitKind.Building, () => PulseLeftMouse(), 5f, "04-building", faceCamera, target);
                Log("[hit-feel] the thrown building " + (_hitFeelLandings > landings
                    ? "came down " + (_hitFeelLanding.A - foeAt).magnitude.ToString("F1") + " m from where the opponent stood, " + _hitFeelLanding.Value2.ToString("F1") + " m up, on monster " + _hitFeelLanding.Other
                    : "has not come down") + "; thrown from " + SimMe.Position.ToString("F0") + " at " + foeAt.ToString("F0"));
            }

            // A shell from a tank in hand.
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
            Check(SimMe.HeldTank == tank.Id, "a tank in hand to fire");
            yield return ReadyForABlow(stand, ahead, 25f);
            AimAt(SimFoe.Position);
            yield return WaitSeconds(0.7f);
            yield return BlowLands(HitKind.Shell, () => FireHeldTank(tank), 4f, "05-shell", faceCamera, target);

            View.EventRaised -= RecordHit;
            Object.Destroy(cameraObject);
            target.Release();
            _lookTarget = null;
        }

        /// <summary>
        /// Fires the tank in the player's hands and checks it is drawn firing: it kicks back or rocks and its flash
        /// shows. A picture from the player's camera.
        /// </summary>
        IEnumerator FireHeldTank(DefenceTank tank)
        {
            int fires = tank.FiresShown;
            yield return PulseLeftMouse();
            yield return WaitUntil(() => tank.FiresShown > fires, 1f, "the tank in hand is drawn firing");
            Log("[tank-fire] in hand: flash " + tank.FlashShown + ", recoil " + tank.RecoilShown.ToString("F2") + " m, rock " + tank.RockShown.ToString("F1") + " degrees");
            Check(tank.FiresShown > fires && (tank.RecoilShown > 0f || tank.RockShown != 0f), "the tank in hand is drawn firing: recoil " + tank.RecoilShown.ToString("F2") + ", rock " + tank.RockShown.ToString("F1"));
            yield return Screenshot("05-shell-fired");
        }

        /// <summary>
        /// <c>defence-tank-fire</c>: a patrolling tank that sees the player fires, and is drawn firing. Its flash
        /// shows at the muzzle, its turret kicks back along the barrel and slides home, its hull rocks up and settles
        /// past rest, and all of it is back at rest once the shot is over. Close-up pictures from the side: the
        /// flash, the rock at its height, at rest.
        /// </summary>
        IEnumerator DefenceTankFireScenario()
        {
            yield return StartDefenceMatch();
            DefenceConfig config = Force.Config;
            View.Environment.SettleForTesting();
            DefenceTank gunner = Force.Tanks[0];
            Force.BenchAllExcept(gunner);
            HideMonsters();
            Vector2 stand = RoadPoint(0f);
            SimMe.Position = stand;
            gunner.PlaceForTesting(stand + (Vector2.left * 45f), 90f);
            gunner.HoldPosition = true;
            gunner.Calm();
            yield return StandInTheOpen();
            SimMe.Position = stand;
            AimAt(gunner.Position);
            yield return WaitUntil(() => gunner.State == AlertState.Alert, 5f, "the tank spots the monster");
            Vector3 turretRest = gunner.Turret.localPosition;

            // A camera beside the tank, square to its barrel.
            var target = new RenderTexture(FacePictureSize, FacePictureSize, 24);
            var cameraObject = new GameObject("TankCamera");
            Camera side = cameraObject.AddComponent<Camera>();
            side.fieldOfView = FaceCameraFieldOfView;
            side.targetTexture = target;
            side.enabled = false;
            var sheet = new Texture2D(FacePictureSize * 3, FacePictureSize, TextureFormat.RGB24, false);

            int fires = gunner.FiresShown;
            int shells = Force.ShellsFired;
            yield return WaitUntil(() => gunner.FiresShown > fires, config.FireIntervalSeconds + 2f, "the tank fires");

            // The shot is drawn in the tank's LateUpdate: look once this frame is drawn.
            yield return new WaitForEndOfFrame();
            Check(Force.ShellsFired > shells, "the shell drawn fired is a shell in the air: " + Force.ShellsFired);
            Check(gunner.FlashShown, "the flash shows as it fires");
            Check(gunner.RecoilShown > 0f, "the turret kicks back as it fires: " + gunner.RecoilShown.ToString("F2"));

            Bounds body = gunner.Renderers[0].bounds;
            foreach (Renderer part in gunner.Renderers)
            {
                body.Encapsulate(part.bounds);
            }

            Vector3 barrel = gunner.Muzzle.forward;
            Vector3 across = Vector3.Cross(Vector3.up, new Vector3(barrel.x, 0f, barrel.z).normalized);
            float distance = body.extents.magnitude * 3.4f;
            cameraObject.transform.position = body.center + (across * distance) + (Vector3.up * (body.extents.y * 0.6f));
            cameraObject.transform.LookAt(body.center + (barrel * (body.extents.magnitude * 0.3f)));

            // The road is narrow: the camera may stand in a building beside it, so nothing nearer than the tank's
            // own size is drawn.
            side.nearClipPlane = distance - (body.extents.magnitude * 1.6f);
            Log("[tank-fire] tank " + body.center.ToString("F1") + ", size " + body.size.ToString("F1") + ", camera " + cameraObject.transform.position.ToString("F1") + ", near " + side.nearClipPlane.ToString("F1"));

            // The flash, as soon as it can be drawn.
            yield return TankPicture(side, target, sheet, 0);
            Log("[tank-fire] flash picture: flash " + gunner.FlashShown + ", recoil " + gunner.RecoilShown.ToString("F2") + " m");

            // Watch the shot through: the most it kicks and rocks, and the bounce past rest.
            float mostRecoil = gunner.RecoilShown;
            float mostRock = gunner.RockShown;
            float leastRock = gunner.RockShown;
            bool rockPictured = false;
            float watchUntil = Time.realtimeSinceStartup + Mathf.Max(gunner.RecoilSeconds, gunner.RockSeconds) + 0.3f;
            while (Time.realtimeSinceStartup < watchUntil)
            {
                mostRecoil = Mathf.Max(mostRecoil, gunner.RecoilShown);
                mostRock = Mathf.Max(mostRock, gunner.RockShown);
                leastRock = Mathf.Min(leastRock, gunner.RockShown);
                if (!rockPictured && gunner.RockShown >= gunner.RockDegrees * 0.85f)
                {
                    rockPictured = true;
                    yield return TankPicture(side, target, sheet, 1);
                    continue;
                }

                yield return null;
            }

            Log("[tank-fire] most recoil " + mostRecoil.ToString("F2") + " of " + gunner.RecoilDistance + " m, rock " + mostRock.ToString("F1") + " to " + leastRock.ToString("F1") + " of " + gunner.RockDegrees + " degrees");
            Check(mostRecoil >= gunner.RecoilDistance * 0.6f, "the turret kicks most of the way back: " + mostRecoil.ToString("F2"));
            Check(mostRock >= gunner.RockDegrees * 0.85f && rockPictured, "the hull rocks up to its height: " + mostRock.ToString("F1"));
            Check(leastRock < 0f && leastRock > -gunner.RockDegrees * 0.5f, "the hull settles a little past rest: " + leastRock.ToString("F1"));

            // At rest again.
            yield return TankPicture(side, target, sheet, 2);
            Check(!gunner.FlashShown && gunner.RecoilShown == 0f && gunner.RockShown == 0f, "the shot is over: flash " + gunner.FlashShown + ", recoil " + gunner.RecoilShown + ", rock " + gunner.RockShown);
            Check((gunner.Turret.localPosition - turretRest).sqrMagnitude < 0.0001f, "the turret is back where it was");
            Check(gunner.Rig.localPosition.sqrMagnitude < 0.0001f && Quaternion.Angle(gunner.Rig.localRotation, Quaternion.identity) < 0.01f, "the hull is back on the ground");

            sheet.Apply();
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                string path = Path.Combine(_evidenceDirectory, "01-tank-fire-flash-rock-rest.png");
                File.WriteAllBytes(path, sheet.EncodeToPNG());
                Log("screenshot " + path.Replace('\\', '/'));
            }

            yield return Screenshot("02-tank-fires-from-the-player");
            Object.Destroy(cameraObject);
            target.Release();
            _lookTarget = null;
        }

        IEnumerator TankPicture(Camera camera, RenderTexture target, Texture2D sheet, int column)
        {
            camera.enabled = true;
            yield return null;
            yield return new WaitForEndOfFrame();
            RenderTexture.active = target;
            sheet.ReadPixels(new Rect(0, 0, FacePictureSize, FacePictureSize), column * FacePictureSize, 0);
            RenderTexture.active = null;
            camera.enabled = false;
        }

        /// <summary>Stands the opponent still, at full health, this far ahead of the player, and lets the last blow pass.</summary>
        IEnumerator ReadyForABlow(Vector2 stand, Vector2 ahead, float distance)
        {
            float until = Time.realtimeSinceStartup + 1.4f;
            while (Time.realtimeSinceStartup < until)
            {
                SimMe.Position = stand;
                SimMe.Knockback = Vector2.zero;
                Place(1 - View.LocalSlot, stand + (ahead * distance), -ahead);
                SimFoe.Health = Flow.Config.MaxHealth;
                yield return null;
            }
        }

        /// <summary>
        /// Lands a blow with <paramref name="strike"/> and checks how it shows: the hit says its kind, the comic word
        /// and its stars are up, the opponent's eyes show the blow's mark and the camera shakes as hard as the blow.
        /// Pictures from the player's camera and of the opponent's face.
        /// </summary>
        IEnumerator BlowLands(HitKind kind, System.Func<IEnumerator> strike, float wait, string picture, Camera faceCamera, RenderTexture target)
        {
            int before = _hitsSeen;
            yield return strike();
            yield return WaitUntil(() => _hitsSeen > before && _lastHit.Monster == 1 - View.LocalSlot, wait, kind + " lands");
            if (_hitsSeen == before)
            {
                yield break;
            }

            SimEvent hit = _lastHit;
            Vector3 camera = View.MainCamera.transform.position;
            float near = Mathf.Clamp01(1.2f - ((camera - new Vector3(hit.A.x, 0.3f, hit.A.y)).magnitude / 90f));
            float expected = HitFeel.Shake(hit.Value, hit.Value2 <= 0f, Feedback.HitShakeLightest, Feedback.HitShakeHeaviest, Feedback.HitShakeFullDamage, Feedback.HitShakeKnockout) * near;
            HitFace face = HitFeel.FaceFor(kind, hit.Value2 <= 0f);
            Log("[hit-feel] " + kind + ": " + hit.Value.ToString("F0") + " damage, word \"" + Ui.LastHitWord + "\", face " + FoeView.HitFaceShown + ", shake " + _shakeAtHit.ToString("F2") + " (this blow " + expected.ToString("F2") + ", 0.34 x " + near.ToString("F2") + " before)");
            Check(hit.Size == (byte)kind, kind + ": the hit says what hit: " + (HitKind)hit.Size);
            Check(Ui.LastHitWord == Strings.HitWord(kind) && Ui.VisibleHitWords > 0, kind + ": the comic word is up: \"" + Ui.LastHitWord + "\", " + Ui.VisibleHitWords + " up");
            Check(FoeView.HitFaceShown == face, kind + ": the opponent's eyes show the " + face + ": " + FoeView.HitFaceShown);
            CheckMarksShown(FoeView, face);
            Check(_shakeAtHit >= expected - HitShakeSlack, kind + ": the camera shakes as hard as the blow: " + _shakeAtHit.ToString("F2") + " for " + expected.ToString("F2"));

            yield return WaitSeconds(0.1f);
            yield return Screenshot(picture);

            // The opponent's face, close up, while it still shows the mark; the player's monster steps back out of
            // the picture.
            Vector2 back = SimMe.Position - SimFoe.Position;
            SimMe.Position += (back.sqrMagnitude > 0.01f ? back.normalized : Vector2.down) * 40f;
            yield return null;
            float scale = FoeView.transform.localScale.y;
            Vector3 eyes = FoeView.FacePoint;
            faceCamera.transform.position = eyes + (FoeView.transform.forward * (FaceCameraDistance * scale)) + (Vector3.up * (0.4f * scale));
            faceCamera.transform.LookAt(eyes);
            faceCamera.enabled = true;
            yield return null;
            yield return new WaitForEndOfFrame();
            var shot = new Texture2D(FacePictureSize, FacePictureSize, TextureFormat.RGB24, false);
            RenderTexture.active = target;
            shot.ReadPixels(new Rect(0, 0, FacePictureSize, FacePictureSize), 0, 0);
            RenderTexture.active = null;
            faceCamera.enabled = false;
            shot.Apply();
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                string path = Path.Combine(_evidenceDirectory, picture + "-face.png");
                File.WriteAllBytes(path, shot.EncodeToPNG());
                Log("screenshot " + path.Replace('\\', '/'));
            }

            Object.Destroy(shot);
            Check(FoeView.HitFaceShown == face, kind + ": the face still shows in its close-up");
        }
    }
}
#endif
