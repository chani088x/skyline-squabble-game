#if AUTOTEST
using System.Collections;
using System.IO;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Networking;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 094: raging no longer squeezes or slants the eyes. Alone with all four monsters: each face is
    /// filmed close from the front by a camera of the scenario's own, first as it is and then raging; the
    /// eyes keep their size and turn while the body glows red. The pictures sit side by side in one sheet.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const int FacePictureSize = 400;
        const float FaceCameraDistance = 6.5f;
        const float FaceCameraFieldOfView = 34f;
        const float EyeOpenAtLeast = 0.95f;
        const float EyeTiltAtMost = 3f;

        /// <summary>The longest the pictures wait for a blink to end: a blink lasts 0.13 s.</summary>
        const float BlinkWaitSeconds = 0.4f;

        IEnumerator RageFacesScenario()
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

            var target = new RenderTexture(FacePictureSize, FacePictureSize, 24);
            var cameraObject = new GameObject("FaceCamera");
            Camera faceCamera = cameraObject.AddComponent<Camera>();
            faceCamera.fieldOfView = FaceCameraFieldOfView;
            faceCamera.targetTexture = target;
            faceCamera.enabled = false;
            var sheet = new Texture2D(FacePictureSize * count, FacePictureSize * 2, TextureFormat.RGB24, false);

            for (int pass = 0; pass < 2; pass++)
            {
                bool raging = pass == 1;
                for (int slot = 0; slot < count; slot++)
                {
                    sim.Monsters[slot].Health = raging ? game.RageHealth : game.MaxHealth;
                }

                for (int slot = 0; slot < count; slot++)
                {
                    MonsterView face = View.Monsters[slot];

                    // This monster faces the camera; the others stand well beyond it, so its eyes look ahead.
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

                    Check(face.ShownRaging == raging, "monster " + face.Character + (raging ? " is drawn raging" : " is drawn calm"));
                    float scale = face.transform.localScale.y;
                    Vector3 eyes = face.FacePoint;
                    cameraObject.transform.position = eyes + (face.transform.forward * (FaceCameraDistance * scale)) + (Vector3.up * (0.4f * scale));
                    cameraObject.transform.LookAt(eyes);

                    // Not in a blink: the picture waits for open eyes.
                    yield return WaitOutBlink(face);

                    faceCamera.enabled = true;
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    RenderTexture.active = target;
                    sheet.ReadPixels(new Rect(0, 0, FacePictureSize, FacePictureSize), slot * FacePictureSize, raging ? 0 : FacePictureSize);
                    RenderTexture.active = null;
                    faceCamera.enabled = false;

                    float open = float.MaxValue;
                    float tilt = 0f;
                    foreach (Transform eye in face.Eyes)
                    {
                        open = Mathf.Min(open, eye.localScale.y);
                        tilt = Mathf.Max(tilt, Mathf.Abs(Mathf.DeltaAngle(eye.localEulerAngles.z, 0f)));
                    }

                    Log("[faces] monster " + face.Character + (raging ? " raging" : " calm") + ": eyes open " + open.ToString("F2") + ", tilted " + tilt.ToString("F1") + " deg");
                    if (raging)
                    {
                        Check(open >= EyeOpenAtLeast, "monster " + face.Character + ": raging keeps the eyes open: " + open.ToString("F2"));
                        Check(tilt <= EyeTiltAtMost, "monster " + face.Character + ": raging does not slant the eyes: " + tilt.ToString("F1") + " deg");
                    }
                }
            }

            sheet.Apply();
            if (!string.IsNullOrEmpty(_evidenceDirectory))
            {
                string path = Path.Combine(_evidenceDirectory, "01-faces-calm-above-raging-below.png");
                File.WriteAllBytes(path, sheet.EncodeToPNG());
                Log("screenshot " + path.Replace('\\', '/'));
            }

            Object.Destroy(cameraObject);
            target.Release();
            for (int slot = 0; slot < count; slot++)
            {
                sim.Monsters[slot].Health = game.MaxHealth;
            }
        }

        /// <summary>Stands a monster on a spot, facing a way, and keeps it from sliding.</summary>
        void Place(int slot, Vector2 at, Vector2 facing)
        {
            MonsterState state = Flow.Session.Simulation.Monsters[slot];
            state.Position = at;
            state.Facing = facing;
            state.Knockback = Vector2.zero;
        }

        /// <summary>
        /// Waits until <paramref name="monster"/> is not in a blink. Timed in seconds rather than frames: since story 116 a
        /// frame can take a millisecond, so thirty frames ended inside the blink.
        /// </summary>
        IEnumerator WaitOutBlink(MonsterView monster)
        {
            float until = Time.realtimeSinceStartup + BlinkWaitSeconds;
            while (Blinking(monster) && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
        }

        static bool Blinking(MonsterView monster)
        {
            foreach (Transform eye in monster.Eyes)
            {
                if (eye.localScale.y < 0.3f)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
#endif
