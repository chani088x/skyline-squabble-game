#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.Presentation;
using SkylineSquabble.UI;
using UnityEngine;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// Story 060, the user's asks (2026-11-30): "저녁일 때 상점, 배틀패스 이런 건물에 간판에 불 들어오게, 저녁에
    /// 가로등도 켜지게" and "간판 자체도 빛나게, 거리도 빛나게". (The shops' yellow outline was asked for too and
    /// then dropped: "노란색 테두리 빼자".)
    /// The lobby is shot by day, at dusk and at night with the time held; at night its own lamps carry the
    /// real lights, the bulbs round the signs take turns, and night costs no more frame time than day.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        /// <summary>How far a lit lamp light may stand from a lamp's head, in metres.</summary>
        const float LampHeadReach = 0.3f;

        /// <summary>How much longer a frame may take at night than by day: a quarter, and two milliseconds of slack.</summary>
        const float NightFrameShare = 1.25f;
        const float NightFrameSlack = 0.002f;

        IEnumerator LobbyNightScenario()
        {
            yield return WaitSeconds(1.5f);
            if (Flow.TitleShowing)
            {
                Flow.DismissTitle();
                yield return WaitSeconds(0.6f);
            }

            yield return WaitUntil(() => View.Stage != null && View.Stage.Night != null, 15f, "the lobby, with what lights it at night");
            if (View.Stage == null || View.Stage.Night == null)
            {
                yield break;
            }

            HomeStage stage = View.Stage;
            LobbyNight night = stage.Night;
            EnvironmentDirector sky = View.Environment;
            Check(night.LampPositions.Count >= 4, "the lobby knows where its street lamps' heads are: " + night.LampPositions.Count);
            Check(night.BulbGroups.Length == 3, "the bulbs round the signs are in three groups: " + night.BulbGroups.Length);

            float dayFrame = 0f;
            foreach ((float hour, string label) in new[] { (12f, "day"), (18.8f, "dusk"), (22f, "night") })
            {
                sky.SetForTesting(hour, true);
                yield return WaitSeconds(1.5f);
                int lit = LitLampLights(out int astray);
                Log("[night] " + label + ": glow " + sky.Glow.ToString("F2") + ", " + lit + " lamp lights lit, bulbs " + night.BulbLevel(0).ToString("F2") + "/" + night.BulbLevel(1).ToString("F2") + "/" + night.BulbLevel(2).ToString("F2"));
                if (label == "day")
                {
                    Check(sky.Glow == 0f && lit == 0 && night.Night == 0f, "by day the lobby has no lights on: " + lit + " lamp lights");
                }
                else
                {
                    Check(lit > 0 && astray == 0, label + ": the lamp lights are on the lobby's own lamps: " + lit + " lit, " + astray + " elsewhere");
                }

                if (label == "night")
                {
                    int wanted = Mathf.Min(sky.MaximumLamps, night.LampPositions.Count);
                    Check(sky.Glow > 0.99f && lit == wanted, "at night as many of the lobby's lamps are lit as the quality allows: " + lit + " of " + wanted);
                    int bright = 0;
                    for (int g = 0; g < night.BulbGroups.Length; g++)
                    {
                        bright += night.BulbLevel(g) == 1f ? 1 : 0;
                    }

                    Check(night.Night > 0.99f && (SignMotion.Reduced ? bright == 3 : bright == 1), "the bulbs are lit, one group at a time the bright one: " + bright);
                }

                yield return Screenshot("0" + (label == "day" ? 1 : label == "dusk" ? 2 : 3) + "-lobby-" + label);

                if (label == "day")
                {
                    yield return MeanFrame(seconds => dayFrame = seconds);
                }
                else if (label == "night")
                {
                    float nightFrame = 0f;
                    yield return MeanFrame(seconds => nightFrame = seconds);
                    Check(nightFrame <= (dayFrame * NightFrameShare) + NightFrameSlack, "night costs no more frame time than day: " + (nightFrame * 1000f).ToString("F1") + " ms against " + (dayFrame * 1000f).ToString("F1") + " ms");
                }
            }

            // Two signs up close at night: the camera turns to a shop as its window opens; the screen's UI is
            // hidden for the shot, so the sign is seen.
            foreach ((string open, string close, string shot) in new[] { ("Btn_BattlePass", "Btn_CloseBattlePass", "04-battle-pass-sign-night"), ("Btn_Shop", "Btn_CloseShop", "04-shop-sign-night") })
            {
                yield return ClickButton(open);
                yield return WaitSeconds(0.2f);
                yield return WaitUntil(() => View.HomeStageSettled, 5f, "the camera at the sign of " + open);
                yield return WaitSeconds(0.4f);
                var hidden = new List<Canvas>();
                foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (canvas.isRootCanvas && canvas.renderMode != RenderMode.WorldSpace && canvas.enabled)
                    {
                        canvas.enabled = false;
                        hidden.Add(canvas);
                    }
                }

                yield return Screenshot(shot);
                foreach (Canvas canvas in hidden)
                {
                    canvas.enabled = true;
                }

                yield return ClickButton(close);
                yield return WaitSeconds(0.8f);
            }

            // The same at the phone's quality: fewer real lights, the rest of the night unchanged.
            int level = Flow.Graphics.Level;
            Flow.Graphics.Apply(0, false);
            sky.SetForTesting(12f, true);
            yield return WaitSeconds(1.5f);
            float lowDay = 0f;
            yield return MeanFrame(seconds => lowDay = seconds);
            sky.SetForTesting(22f, true);
            yield return WaitSeconds(1.5f);
            float lowNight = 0f;
            yield return MeanFrame(seconds => lowNight = seconds);
            int lowLit = LitLampLights(out int lowAstray);
            Check(lowLit == Mathf.Min(sky.MaximumLamps, night.LampPositions.Count) && lowAstray == 0, "at low quality the lobby lights " + lowLit + " lamps, the most it allows (" + sky.MaximumLamps + ")");
            Check(lowNight <= (lowDay * NightFrameShare) + NightFrameSlack, "at low quality night costs no more frame time than day: " + (lowNight * 1000f).ToString("F1") + " ms against " + (lowDay * 1000f).ToString("F1") + " ms");
            yield return Screenshot("05-lobby-night-low-quality");
            Flow.Graphics.Apply(level, false);
        }

        /// <summary>How many lamp lights are lit, and how many of those stand on none of the lamps they are given to.</summary>
        int LitLampLights(out int astray)
        {
            int lit = 0;
            astray = 0;
            IReadOnlyList<Vector3> lamps = View.Environment.LampPlaces;
            foreach (Light light in View.Environment.LampLights)
            {
                if (!light.enabled || light.intensity <= 0.01f)
                {
                    continue;
                }

                lit++;
                float nearest = float.MaxValue;
                foreach (Vector3 lamp in lamps)
                {
                    nearest = Mathf.Min(nearest, Vector3.Distance(lamp, light.transform.position));
                }

                astray += nearest > LampHeadReach ? 1 : 0;
            }

            return lit;
        }

        /// <summary>The mean time a frame takes over two seconds.</summary>
        IEnumerator MeanFrame(System.Action<float> result)
        {
            int frames = 0;
            float started = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - started < 2f)
            {
                yield return null;
                frames++;
            }

            result((Time.realtimeSinceStartup - started) / Mathf.Max(1, frames));
        }
    }
}
#endif
