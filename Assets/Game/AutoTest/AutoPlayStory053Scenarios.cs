#if AUTOTEST
using System.Collections;
using SkylineSquabble.Presentation;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 053, the user's ask (2026-11-29): "광장말고 다른 후보장소들 스크린샷 찍어봐라". The lobby is the
    /// city copied round its fountain plaza; these are the other places it could be copied round. The
    /// camera stands to each spot as the home camera stands to the podium's spot, the UI put away, so the
    /// shots compare with the home screen's view. The plaza is shot the same way, to compare.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>
        /// The places: a name, the ground spot (x, z; CityLayout's blocks are 40 m apart, the roads between
        /// them on the 20s), and which way the camera stands from it, in degrees about the vertical from +Z
        /// (the home camera's side): turned where the view is better (the Ferris wheel behind, the sea ahead).
        /// </summary>
        static readonly (string Name, float X, float Z, float Yaw)[] LobbySpots =
        {
            ("plaza", 0f, 0f, 0f),
            ("park-ferris-wheel", 100f, 60f, 180f),
            ("small-park", -120f, -60f, 0f),
            ("harbor", 150f, -20f, -90f),
            ("downtown-crossing", 20f, 20f, 0f),
            ("residential-crossing", -100f, 100f, 0f),
            ("coast-ring-road", -20f, -180f, 0f),
        };

        IEnumerator LobbySpotsScenario()
        {
            yield return WaitSeconds(2f);
            yield return WaitUntil(() => View.HomeStageSettled, 8f, "the home camera on the square");
            yield return Screenshot("00-home");

            // Where the home camera stands to the podium's spot, and its lens.
            Transform eye = View.MainCamera.transform;
            Vector3 offset = eye.position - HomeStage.Origin;
            Quaternion look = eye.rotation;
            float lens = View.MainCamera.fieldOfView;

            // The UI away and the camera held, so it can be stood by hand.
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                canvas.enabled = false;
            }

            View.CameraRig.Suspended = true;
            foreach ((string name, float x, float z, float yaw) in LobbySpots)
            {
                Quaternion turn = Quaternion.Euler(0f, yaw, 0f);
                eye.SetPositionAndRotation(new Vector3(x, 0f, z) + (turn * offset), turn * look);
                View.MainCamera.fieldOfView = lens;
                if (View.CameraRig.Sky != null)
                {
                    View.CameraRig.Sky.position = eye.position;
                }

                yield return WaitSeconds(0.8f);
                Log("spot " + name + ": camera at " + eye.position.ToString("F1"));
                yield return Screenshot("spot-" + name);
            }

            View.CameraRig.Suspended = false;
            Check(true, "the candidate places are shot");
        }
    }
}
#endif
