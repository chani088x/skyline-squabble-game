using SkylineSquabble.App;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SkylineSquabble.UI
{
    /// <summary>The optional performance read-out: frame rate, frame time, draw calls, triangles, memory.</summary>
    public sealed partial class GameUI
    {
        const float PerfRefreshSeconds = 0.5f;

        Text _perf;
        Image _perfPlate;
        ProfilerRecorder _drawCalls;
        ProfilerRecorder _triangles;
        ProfilerRecorder _memory;
        float _perfTimer;
        float _perfTime;
        int _perfFrames;

        void BuildPerf()
        {
            _perfPlate = CreatePanel(_root, "Hud_PerfPlate", new Vector2(0f, 1f), new Vector2(430f, -172f), new Vector2(600f, 40f), Tone.Chrome);
            _perf = CreateText(_root, string.Empty, 24, UiWhite, new Vector2(0f, 1f), new Vector2(468f, -172f), new Vector2(800f, 32f), false, TextAnchor.MiddleLeft);
            _perf.name = "Hud_Perf";
            _perf.gameObject.SetActive(false);
            _perfPlate.gameObject.SetActive(false);
            _drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _memory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
        }

        void OnDestroy()
        {
            ReleaseAchievements();
            ReleaseBack();
            _drawCalls.Dispose();
            _triangles.Dispose();
            _memory.Dispose();
        }

        void UpdatePerf()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f3Key.wasPressedThisFrame)
            {
                Flow.Settings.ShowPerformance = !Flow.Settings.ShowPerformance;
                Flow.Settings.Save();
                if (SettingsOpen)
                {
                    RefreshSettings();
                }
            }

            bool show = Flow.Settings.ShowPerformance;
            SetActive(_perf.gameObject, show);
            if (!show)
            {
                SetActive(_perfPlate.gameObject, false);
                return;
            }

            FitPlate(_perfPlate, _perf, 32f, 10f);

            _perfTime += Time.unscaledDeltaTime;
            _perfFrames++;
            _perfTimer -= Time.unscaledDeltaTime;
            if (_perfTimer > 0f)
            {
                return;
            }

            float frameSeconds = _perfTime / Mathf.Max(1, _perfFrames);
            _perfTimer = PerfRefreshSeconds;
            _perfTime = 0f;
            _perfFrames = 0;
            _perf.text = string.Format(
                Strings.PerfFormat,
                Mathf.RoundToInt(1f / Mathf.Max(frameSeconds, 0.0001f)),
                (frameSeconds * 1000f).ToString("F1"),
                CounterText(_drawCalls, 1L),
                CounterText(_triangles, 1000L),
                CounterText(_memory, 1024L * 1024L));
        }

        static string CounterText(ProfilerRecorder recorder, long unit)
        {
            return recorder.Valid && recorder.LastValue > 0 ? (recorder.LastValue / unit).ToString() : "-";
        }
    }
}
