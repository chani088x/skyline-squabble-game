#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.App;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Checks for the environment and rendering features: the match's fixed sky, particles, lights, LOD, audio.</summary>
    public sealed partial class AutoPlayDriver
    {
        EnvironmentDirector Sky => View.Environment;

        ParticleFx Particles => _particles != null ? _particles : (_particles = FindAnyObjectByType<ParticleFx>());
        ParticleFx _particles;

        AudioDirector GameAudio => Flow.Audio;

        IEnumerator EnvironmentScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            float lobbyHour = Sky.Hour;
            yield return WaitSeconds(1.2f);

            // The menu holds no city (story 118): its fountains come with a round's map, and go with it.
            Check(Particles.FountainCount == 0 && GameAudio.WaterEmitterCount == 0, "with no map loaded there are no fountains: " + Particles.FountainCount);
            float lobbyHours = Mathf.Repeat(Sky.Hour - lobbyHour, 24f);
            Check(lobbyHours > 0.03f && lobbyHours < 1f, "outside a match the hours run on: " + lobbyHour.ToString("F2") + " to " + Sky.Hour.ToString("F2"));

            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 12f, CheckerPhaseFighting);
            yield return WaitSeconds(0.5f);
            Check(Particles.FountainCount > 0 && GameAudio.WaterEmitterCount == Particles.FountainCount, "fountains spray particles and make a sound: " + Particles.FountainCount);
            Check(GameAudio.WorldVoicesAreSpatial(), "world sounds use fully 3D voices");
            // No map and no camera drawing one (story 103).
            Check(GameObject.Find("Hud_Minimap") == null && GameObject.Find("MinimapCamera") == null, "there is no map on the HUD and no camera drawing one");

            // A match is a clear morning that never changes (story 115).
            yield return WaitUntil(() => !Sky.Lapsing, SkyClock.LapseSeconds + 2f, "the hours to run on to the match's");
            yield return null;
            Light sun = Sky.Sun;
            Check(Mathf.Approximately(Sky.Hour, SkyClock.MatchHour), "a match is drawn at ten in the morning: " + Sky.Hour.ToString("F2"));
            Check(Mathf.Approximately(Sky.Glow, 0f) && Sky.ActiveLampLights == 0 && Shader.GetGlobalFloat("_CityGlow") < 0.01f, "in a match no lamp or window is lit: " + Sky.ActiveLampLights + " lamps");
            Check(sun.cookie == null, "no cloud shadows on the sun");
            Check(Mathf.Approximately(RenderSettings.fogStartDistance, 170f) && Mathf.Approximately(RenderSettings.fogEndDistance, 1250f), "the clear day's fog: " + RenderSettings.fogStartDistance + " to " + RenderSettings.fogEndDistance);
            Check(sun.transform.forward.y < -0.8f, "the sun stands high, sixty degrees up: " + sun.transform.forward.y.ToString("F2"));
            int redraws = Sky.SkyRedraws;
            Quaternion sunTurn = sun.transform.rotation;
            float sunIntensity = sun.intensity;
            Color fog = RenderSettings.fogColor;
            Color ambient = RenderSettings.ambientLight;
            Vector4 skyShade = Shader.GetGlobalVector("_SkyShade");
            Vector4 skyAdd = Shader.GetGlobalVector("_SkyAdd");
            yield return Screenshot("01-day-clear");
            yield return WaitSeconds(8f);
            Check(Sky.SkyRedraws == redraws, "the sky is not drawn again as the match goes on: " + (Sky.SkyRedraws - redraws) + " times in 8 s");
            Check(Mathf.Approximately(Sky.Hour, SkyClock.MatchHour) && sun.transform.rotation == sunTurn && Mathf.Approximately(sun.intensity, sunIntensity), "the sun stays where it was: " + Sky.Hour.ToString("F2"));
            Check(RenderSettings.fogColor == fog && RenderSettings.ambientLight == ambient && Shader.GetGlobalVector("_SkyShade") == skyShade && Shader.GetGlobalVector("_SkyAdd") == skyAdd, "the fog, the ambient light and the sky stay as they were");

            // An hour set for a test goes back at once: there is no night in a match.
            Sky.SetForTesting(23f, true);
            yield return null;
            yield return null;
            Check(Mathf.Approximately(Sky.Hour, SkyClock.MatchHour) && Sky.ActiveLampLights == 0 && Shader.GetGlobalFloat("_CityGlow") < 0.01f, "no night in a match: " + Sky.Hour.ToString("F2") + ", " + Sky.ActiveLampLights + " lamps");
            yield return WaitSeconds(0.3f);

            // Level of detail
            int total = 0;
            int withLod = 0;
            for (int i = 0; i < Layout.Length; i++)
            {
                total++;
                withLod += View.BuildingAt(i).GetComponent<LODGroup>() != null ? 1 : 0;
            }

            Check(withLod == total, "every building has an LOD group: " + withLod + " of " + total);
            int far = -1;
            int near = NearestStanding(BuildingSize.Small);
            for (int i = 0; i < Layout.Length; i++)
            {
                float distance = (Layout[i].Position - Me.Position).magnitude;
                if (Layout[i].Size == BuildingSize.Small && distance > 215f && distance < 300f)
                {
                    far = i;
                    break;
                }
            }

            if (far >= 0)
            {
                _lookHeight = 3f;
                AimAt(Layout[far].Position);
                yield return WaitSeconds(0.8f);
                BuildingView distant = View.BuildingAt(far);
                Check(!distant.Body.isVisible && distant.LowDetail.isVisible, "a distant building is drawn with its simple LOD: detailed " + distant.Body.isVisible + ", simple " + distant.LowDetail.isVisible);
            }
            else
            {
                Fail("no distant small building to check the LOD on");
            }

            AimAt(Layout[near].Position);
            yield return WaitSeconds(0.8f);
            Check(View.BuildingAt(near).Body.isVisible, "a nearby building is drawn in full detail");

            TrafficSystem traffic = View.City.TrafficSystem;
            Check(traffic.VisibleCars > 0 && traffic.VisibleCars < traffic.TotalCars, "cars outside the view or far away are culled: " + traffic.VisibleCars + " of " + traffic.TotalCars + " drawn");

            // Highlight, particles and 3D sound on a throw
            int building = NearestStanding(BuildingSize.Large);
            yield return WalkBeside(building);
            Check(View.BuildingAt(building).IsHighlighted, "the building a grab would take glows");
            yield return Screenshot("06-grab-target-glow");
            yield return PulseLeftMouse();
            yield return WaitUntil(() => Me.Held == building, 3f, "lifted");
            yield return WaitSeconds(0.3f);
            Check(!View.BuildingAt(building).IsHighlighted, "the glow ends once the building is lifted");

            AimAt(Me.Position + (ViewForward * 30f));
            yield return WaitSeconds(0.6f);
            // The landing point is taken from the game's own report: the aim can move between now and
            // the click, for example when the crosshair rests on something that drives away.
            Vector2 landedAt = Vector2.zero;
            Vector2 thrownTo = Vector2.zero;
            Vector2 expectedTarget = Vector2.zero;
            bool landed = false;
            Vector2 aimAtClick = Vector2.zero;
            System.Action<SimEvent> watchLanding = simEvent =>
            {
                if (simEvent.Kind == SimEventKind.ThrowStarted)
                {
                    // Planned from the aim at the click: once the building leaves the hand the camera moves and the
                    // aim with it. Since story 101 the throw ends at the first building in its way.
                    thrownTo = simEvent.B;
                    GameSimulation sim = Flow.Session.Simulation;
                    FlightPath plan = sim.PlanThrow(sim.Monsters[simEvent.Monster], (BuildingSize)simEvent.Size, aimAtClick);
                    expectedTarget = plan.Target;
                    Log("the throw's plan ends " + (plan.Blocked ? "on building " + plan.Blocker : "on the ground") + " at " + plan.End.ToString("F2"));
                }
                else if (simEvent.Kind == SimEventKind.ThrowLanded)
                {
                    landedAt = simEvent.A;
                    landed = true;
                }
            };
            View.EventRaised += watchLanding;
            int spatialBefore = GameAudio.SpatialPlayCount;
            aimAtClick = Flow.LocalInput.LastAim;
            yield return PulseLeftMouse();
            yield return WaitUntil(() => View.ActiveThrowCount == 1, 1f, "thrown");
            yield return WaitUntil(() => View.ActiveThrowCount == 0, 4f, "landing");
            yield return null;
            yield return null;
            // Fewer, bigger cartoon pieces since story 107: a ring of puffs, toy chips and smoke.
            Check(Particles.AliveBurstParticles > 12, "the impact throws up particles: " + Particles.AliveBurstParticles);
            Check(GameAudio.SpatialPlayCount > spatialBefore, "the throw and impact played world sounds");
            bool heard = GameAudio.TryGetLastPosition(AudioDirector.Cue.ImpactLarge, out Vector3 heardAt);
            View.EventRaised -= watchLanding;
            Log("aim at the click, after the range limit " + expectedTarget + ", thrown to " + thrownTo + ", landed at " + landedAt);
            Check((thrownTo - expectedTarget).magnitude < 0.5f, "the building is thrown at the point under the crosshair when the button was pressed, or the building in its way: off by " + (thrownTo - expectedTarget).magnitude.ToString("F2") + " m");
            Check(landed && (landedAt - thrownTo).magnitude < 0.5f, "it lands where it was thrown: off by " + (landedAt - thrownTo).magnitude.ToString("F2") + " m");
            Check(heard && landed && (new Vector2(heardAt.x, heardAt.z) - landedAt).magnitude < 1f, "the impact sound comes from where the building landed: " + heardAt + " vs " + landedAt);
            yield return Screenshot("07-impact-particles");
        }

        IEnumerator GraphicsScenario()
        {
            yield return WaitSeconds(1f);
            var pipeline = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var cameraData = View.MainCamera.GetComponent<UniversalAdditionalCameraData>();
            Volume volume = FindAnyObjectByType<Volume>();
            Check(volume != null && volume.isGlobal && volume.sharedProfile.Has<Bloom>() && volume.sharedProfile.Has<Vignette>() && volume.sharedProfile.Has<ColorAdjustments>(), "a global post-processing volume has bloom, vignette and colour adjustments");
            Check(cameraData.renderPostProcessing && volume.enabled, "post-processing is on at high quality");
            Check(pipeline.msaaSampleCount == 4 && Mathf.Approximately(pipeline.renderScale, 1f), "high quality uses 4x MSAA at full scale");
            int authoredCascades = pipeline.shadowCascadeCount;
            LightShadows authoredSunShadows = Sky.Sun.shadows;

            yield return ClickButton("Btn_Settings");
            yield return WaitSeconds(0.1f);
            CheckUiFitsScreen("settings with graphics options");
            System.Func<string> quality = () => ButtonText("Btn_Quality");
            Check(quality() == Strings.QualityHigh, "quality starts high: " + quality());
            yield return Screenshot("01-settings-graphics");

            yield return ClickButton("Btn_Quality");
            yield return WaitSeconds(0.2f);
            Check(quality() == Strings.QualityLow, "the button moves to low: " + quality());
            Check(pipeline.renderScale < 0.9f && pipeline.msaaSampleCount == 1, "low quality lowers render scale and MSAA: " + pipeline.renderScale + ", " + pipeline.msaaSampleCount);
            Check(!cameraData.renderPostProcessing && !volume.enabled, "low quality turns post-processing off");
            Check(pipeline.shadowDistance < 100f && QualitySettings.lodBias < 1f, "low quality shortens shadows and detail distance");
            Check(Sky.MaximumLamps == 4 && Particles.Density < 0.5f, "low quality uses fewer lamps and particles");
            Check(pipeline.shadowCascadeCount == 1 && Sky.Sun.shadows == GraphicsQuality.SunShadowsFor(0, authoredSunShadows), "low quality draws the sun's shadow in one slice with a hard edge: " + pipeline.shadowCascadeCount + ", " + Sky.Sun.shadows);
            yield return Screenshot("02-quality-low");

            yield return ClickButton("Btn_Quality");
            yield return WaitSeconds(0.1f);
            Check(quality() == Strings.QualityMedium && pipeline.msaaSampleCount == 2 && cameraData.renderPostProcessing, "medium quality is in between");
            Check(pipeline.shadowCascadeCount == GraphicsQuality.ShadowCascadesFor(1, authoredCascades) && Sky.Sun.shadows == authoredSunShadows, "medium quality draws fewer shadow slices and keeps the soft edge: " + pipeline.shadowCascadeCount + ", " + Sky.Sun.shadows);
            yield return Screenshot("02b-quality-medium");
            yield return ClickButton("Btn_Quality");
            yield return WaitSeconds(0.2f);
            Check(quality() == Strings.QualityHigh && pipeline.shadowCascadeCount == authoredCascades && Sky.Sun.shadows == authoredSunShadows && pipeline.msaaSampleCount == 4, "high quality is what the game started with: " + pipeline.shadowCascadeCount + " slices, " + Sky.Sun.shadows);
            yield return Screenshot("02c-quality-high");
            yield return ClickButton("Btn_Quality");
            yield return ClickButton("Btn_Quality");
            yield return WaitSeconds(0.1f);
            Check(quality() == Strings.QualityMedium, "back on medium for the rest: " + quality());

            Check(QualitySettings.vSyncCount == 0, "vertical sync starts off");
            yield return ClickButton("Btn_VSync");
            yield return WaitSeconds(0.1f);
            Check(QualitySettings.vSyncCount == 1, "the button turns vertical sync on");
            yield return ClickButton("Btn_VSync");
            yield return WaitSeconds(0.1f);
            Check(QualitySettings.vSyncCount == 0, "and off again");

            Check(GameObject.Find("Hud_Perf") == null, "the performance read-out starts hidden");
            yield return ClickButton("Btn_Perf");
            yield return WaitSeconds(1.2f);
            GameObject perf = GameObject.Find("Hud_Perf");
            Check(perf != null && perf.GetComponent<Text>().text.StartsWith("FPS "), "the performance read-out shows: " + (perf != null ? perf.GetComponent<Text>().text : "missing"));
            yield return ClickButton("Btn_CloseSettings");
            yield return WaitSeconds(0.2f);
            yield return Screenshot("03-performance-readout");
        }

        IEnumerator PostCompareScenario()
        {
            yield return WaitSeconds(1.5f);
            Sky.SetForTesting(12f, true);
            yield return WaitSeconds(0.5f);
            yield return Screenshot("zz-post-on");
            Flow.Settings.Quality = 0;
            Flow.ApplySettings();
            yield return WaitSeconds(0.3f);
            yield return Screenshot("zz-post-off");
            Log("color space " + QualitySettings.activeColorSpace + " hdr " + View.MainCamera.allowHDR);
        }

        IEnumerator GraphicsLoadScenario()
        {
            yield return WaitSeconds(1f);
            var pipeline = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            Check(Flow.Settings.Quality == 1 && pipeline.msaaSampleCount == 2, "the quality level survived the restart: " + Flow.Settings.Quality);
            Check(Flow.Settings.ShowPerformance && GameObject.Find("Hud_Perf") != null, "the performance read-out survived the restart");
        }
    }
}
#endif
