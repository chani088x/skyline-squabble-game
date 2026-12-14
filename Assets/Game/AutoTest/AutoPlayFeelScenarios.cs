#if AUTOTEST
using System.Collections;
using System.Collections.Generic;
using SkylineSquabble.Gameplay;
using SkylineSquabble.Presentation;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SkylineSquabble.AutoTest
{
    /// <summary>Checks the look and feel layer: procedural motion, effects and sound.</summary>
    public sealed partial class AutoPlayDriver
    {
        FeedbackDirector Feedback => _feedback != null ? _feedback : (_feedback = FindAnyObjectByType<FeedbackDirector>());
        FeedbackDirector _feedback;

        MonsterView MyView => View.Monsters[View.LocalSlot];

        float _bodyMin;
        float _bodyMax;

        IEnumerator SampleBodyStretch(float seconds)
        {
            _bodyMin = float.MaxValue;
            _bodyMax = float.MinValue;
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                float y = MyView.Body.localScale.y;
                _bodyMin = Mathf.Min(_bodyMin, y);
                _bodyMax = Mathf.Max(_bodyMax, y);
                yield return null;
            }
        }

        IEnumerator FeelScenario()
        {
            Flow.AiCreated += brain => brain.Passive = true;
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 25f, CheckerPhaseFighting);
            yield return WaitSeconds(0.2f);

            Check(Audioless() == false, "synthesised sounds contain audible samples");

            HoldMove((Vector2.zero - Me.Position).normalized);
            yield return WaitSeconds(0.4f);
            yield return SampleBodyStretch(1.0f);
            StopMoving();
            Check(_bodyMax - _bodyMin > 0.06f, "walking bounces the body, range " + (_bodyMax - _bodyMin));

            yield return WaitSeconds(0.4f);
            HoldMove((Foe.Position - Me.Position).normalized);
            yield return PulseKey(Key.LeftShift);
            float dashStretch = 0f;
            float deadline = Time.realtimeSinceStartup + 0.25f;
            while (Time.realtimeSinceStartup < deadline)
            {
                dashStretch = Mathf.Max(dashStretch, MyView.Body.localScale.z);
                yield return null;
            }

            StopMoving();
            Check(dashStretch > 1.15f, "dashing stretches the body, z scale " + dashStretch);

            yield return WaitSeconds(0.3f);
            int target = NearestStanding(BuildingSize.Large);
            yield return WalkUntil(() => Layout[target].Position, () => EdgeDistance(target) <= Reach - 0.2f, 18f, "large building");
            AimAt(Layout[target].Position);
            yield return WaitSeconds(0.4f);
            yield return PulseLeftMouse();
            yield return SampleBodyStretch(0.35f);
            Check(_bodyMax - _bodyMin > 0.08f, "pulling up a building heaves the body, range " + (_bodyMax - _bodyMin));
            yield return Screenshot("01-grabbing");
            yield return WaitUntil(() => Me.Held != MonsterState.NoBuilding, 3f, "lifted");
            yield return WaitSeconds(0.5f);
            Check(Mathf.Abs(Mathf.DeltaAngle(MyView.ArmLeft.localEulerAngles.x, 0f)) > 5f, "holding raises the arms");
            yield return Screenshot("02-holding");

            int held = Me.Held;
            yield return ApproachFoeWithin(SpecAt(held).MaxRange * 0.7f);
            AimAt(Foe.Position);
            yield return WaitSeconds(0.4f);
            yield return PulseLeftMouse();
            yield return WaitSeconds(0.15f);
            yield return Screenshot("03-building-in-the-air");

            yield return WaitUntil(() => View.ActiveThrowCount == 0, 4f, "landing");
            yield return null;
            Check(Feedback.ActiveDebris > 10, "impact throws debris: " + Feedback.ActiveDebris);
            Check(View.CameraRig.Shake > 0f, "impact shakes the camera: " + View.CameraRig.Shake);
            yield return Screenshot("04-impact-debris");
            yield return WaitSeconds(0.25f);
            yield return Screenshot("05-impact-settling");

            var foeRenderer = View.Monsters[1 - View.LocalSlot].Renderers[0];
            var block = new MaterialPropertyBlock();
            foeRenderer.GetPropertyBlock(block);
            Log("foe flash value " + block.GetFloat("_Flash"));

            yield return WaitSeconds(1.2f);
            AimAt(Foe.Position);
            yield return WalkUntil(() => Foe.Position, () => (Foe.Position - Me.Position).magnitude <= Flow.Config.SlapRange - 0.3f, 15f, "melee range");
            AimAt(Foe.Position);
            yield return WaitSeconds(0.4f);
            yield return PulseSlap();
            yield return WaitSeconds(0.1f);
            yield return SampleFoeWobble();
            Check(_bodyMax - _bodyMin > 0.08f, "the hit monster wobbles, range " + (_bodyMax - _bodyMin));

            var expected = new List<AudioDirector.Cue>
            {
                AudioDirector.Cue.Click, AudioDirector.Cue.Tick, AudioDirector.Cue.Go, AudioDirector.Cue.Dash,
                AudioDirector.Cue.Grab, AudioDirector.Cue.Lift, AudioDirector.Cue.Throw,
                AudioDirector.Cue.Hit, AudioDirector.Cue.Slap
            };
            AudioDirector audioBank = FindAnyObjectByType<AudioDirector>();
            foreach (AudioDirector.Cue cue in expected)
            {
                Check(audioBank.TimesPlayed(cue) > 0, "sound played: " + cue);
            }

            Check(audioBank.TimesPlayed(AudioDirector.Cue.ImpactSmall) + audioBank.TimesPlayed(AudioDirector.Cue.ImpactLarge) > 0, "impact sound played");

            var samples = new float[1024];
            float peak = 0f;
            double dspStart = AudioSettings.dspTime;
            audioBank.Play(AudioDirector.Cue.ImpactLarge);
            float audioDeadline = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < audioDeadline)
            {
                yield return null;
                AudioListener.GetOutputData(samples, 0);
                foreach (float sample in samples)
                {
                    peak = Mathf.Max(peak, Mathf.Abs(sample));
                }
            }

            double dspElapsed = AudioSettings.dspTime - dspStart;
            AudioConfiguration configuration = AudioSettings.GetConfiguration();
            Log("audio caps " + AudioSettings.driverCapabilities + " rate " + AudioSettings.outputSampleRate + " buffer " + configuration.dspBufferSize + " dspElapsed " + dspElapsed.ToString("F3") + " paused " + AudioListener.pause + " volume " + AudioListener.volume + " listener " + (FindAnyObjectByType<AudioListener>() != null) + " focused " + Application.isFocused + " peak " + peak);
            Check(dspElapsed > 0.5, "the audio clock is running");
            Check(peak > 0.02f, "the audio mixer outputs non-silent samples, peak " + peak);

            // Win jingle: finish the opponent, then listen for the result cue.
            int safety = 0;
            while (Latest.MatchPhase == MatchPhase.Fighting && safety++ < 10)
            {
                yield return PlayToWin();
                yield return null;
            }

            yield return WaitUntil(() => Latest.MatchPhase == MatchPhase.Finished, 8f, "finished");
            yield return WaitSeconds(0.3f);
            Check(audioBank.TimesPlayed(AudioDirector.Cue.Win) > 0, "win jingle played");
            yield return Screenshot("06-winner-hop");
        }

        IEnumerator SampleFoeWobble()
        {
            MonsterView foe = View.Monsters[1 - View.LocalSlot];
            _bodyMin = float.MaxValue;
            _bodyMax = float.MinValue;
            float end = Time.realtimeSinceStartup + 0.3f;
            while (Time.realtimeSinceStartup < end)
            {
                float y = foe.Body.localScale.y;
                _bodyMin = Mathf.Min(_bodyMin, y);
                _bodyMax = Mathf.Max(_bodyMax, y);
                yield return null;
            }
        }

        bool Audioless()
        {
            AudioDirector bank = FindAnyObjectByType<AudioDirector>();
            foreach (AudioDirector.Cue cue in System.Enum.GetValues(typeof(AudioDirector.Cue)))
            {
                if (!bank.HasAudibleSamples(cue))
                {
                    Log("silent cue: " + cue);
                    return true;
                }
            }

            return false;
        }
    }
}
#endif
