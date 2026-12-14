#if AUTOTEST
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using SkylineSquabble.Presentation;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SkylineSquabble.AutoTest
{
    /// <summary>
    /// What each part of the picture costs (2026-12-06, the user: "가능한 한 최대한의 프레임 속도를 끌어올려라").
    /// <c>perf-matrix</c> starts a match alone (a clear morning, as every match since story 115), then draws it with one thing switched
    /// off at a time and writes down the frame rate, the main thread's, the render thread's and the graphics
    /// card's time for a frame, and how much was drawn. It measures; it judges nothing but that the match ran.
    ///
    /// "quality" picks the settings screen's level (0 low, 1 medium, 2 high); "seconds" is how long each variant is watched; "ai=on" lets the
    /// opponents fight; "only=name" watches one variant; "shot=on" keeps a picture of every variant.
    /// </summary>
    public sealed partial class AutoPlayDriver
    {
        const string MatrixTag = "[perf-matrix] ";
        const float MatrixTallScreen = 1440f;

        struct MatrixVariant
        {
            public string Name;
            public Action Apply;
            public Action Revert;
        }

        /// <summary>Applies a quality level the way the settings screen does, and keeps the frame rate unbound.</summary>
        void SetMatrixQuality(int level)
        {
            Flow.Settings.Quality = level;
            Flow.ApplySettings();
            QualitySettings.vSyncCount = 0;
        }

        IEnumerator PerfMatrixScenario()
        {
            bool fighting = Arg("--ai") == "on";
            Flow.AiCreated += brain => brain.Passive = !fighting;
            yield return WaitSeconds(1f);
            yield return ClickButton("Btn_Single");
            yield return WaitUntil(() => IsFighting, 15f, CheckerPhaseFighting);
            View.Environment.SettleForTesting();
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            float seconds = PerfArg("--seconds", 4f);
            string only = Arg("--only");
            bool shots = Arg("--shot") == "on";
            if (Arg("--quality") != null)
            {
                // The settings screen's level, 0 (low) to 2 (high), instead of the one the build starts at.
                SetMatrixQuality((int)PerfArg("--quality", GraphicsQuality.DefaultLevel));
            }

            yield return WaitSeconds(3f);
            Terrain terrain = Terrain.activeTerrain;
            var mergedTrees = terrain != null ? terrain.GetComponent<TerrainTrees>() : null;
            if (Arg("--view") == "hills")
            {
                // The mainland's wooded hills from the shore, as the scenery check looks at them.
                View.CameraRig.Suspended = true;
                var shore = new Vector3(70f, 0f, 500f);
                shore.y = terrain.SampleHeight(shore) + terrain.transform.position.y + 14f;
                View.MainCamera.transform.SetPositionAndRotation(shore, Quaternion.LookRotation(new Vector3(-0.35f, 0.08f, 1f)));
                View.CameraRig.Sky.position = shore;
                yield return WaitSeconds(1f);
            }

            if (Arg("--still") == "on")
            {
                // Nothing moves, so two variants can be compared pixel by pixel.
                Time.timeScale = 0f;
            }

            var pipeline = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var rendererList = (ScriptableRendererData[])typeof(UniversalRenderPipelineAsset)
                .GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(pipeline);
            ScriptableRendererFeature occlusion = null;
            foreach (ScriptableRendererFeature feature in rendererList[0].rendererFeatures)
            {
                if (feature != null && feature.GetType().Name.Contains("AmbientOcclusion"))
                {
                    occlusion = feature;
                }
            }

            // Switched back to what it was, not simply on: the renderers keep it off (story 116).
            bool occlusionOn = occlusion != null && occlusion.isActive;
            Light sun = RenderSettings.sun;
            foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (sun == null && light.type == LightType.Directional && light.shadows != LightShadows.None)
                {
                    sun = light;
                }
            }

            UniversalAdditionalCameraData cameraData = View.MainCamera.GetUniversalAdditionalCameraData();
            GameObject canvas = GameObject.Find("Canvas");
            var traffic = FindFirstObjectByType<TrafficSystem>();
            int msaa = pipeline.msaaSampleCount;
            float shadowDistance = pipeline.shadowDistance;
            int cascades = pipeline.shadowCascadeCount;
            float scale = pipeline.renderScale;
            bool hdr = pipeline.supportsHDR;
            bool opaqueTexture = pipeline.supportsCameraOpaqueTexture;
            bool depthTexture = pipeline.supportsCameraDepthTexture;
            LightShadows sunShadows = sun != null ? sun.shadows : LightShadows.None;
            int lamps = View.Environment.MaximumLamps;
            var toonMaterials = new List<Material>();
            foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (material.shader != null && material.shader.name == "SkylineSquabble/ToonVertexColor" && material.GetShaderPassEnabled(GraphicsQuality.OutlinePass))
                {
                    toonMaterials.Add(material);
                }
            }

            Log(MatrixTag + "setup: " + Screen.width + "x" + Screen.height + ", hour " + View.Environment.Hour.ToString("F1") + ", ai " + (fighting ? "fighting" : "passive") + ", msaa " + msaa + ", shadow distance " + shadowDistance.ToString("F0")
                + ", cascades " + cascades + ", hdr " + hdr + ", opaque texture " + opaqueTexture + ", depth texture " + depthTexture + ", occlusion " + (occlusion != null && occlusion.isActive) + ", sun " + (sun != null ? sun.name + " " + sunShadows : "none")
                + ", lamps " + lamps + ", toon materials " + toonMaterials.Count + ", trees " + (mergedTrees != null ? mergedTrees.TreeCount + " in " + mergedTrees.PatchCount + " patches" : "by the terrain") + ", quality " + QualitySettings.names[QualitySettings.GetQualityLevel()]);

            int startLevel = Flow.Settings.Quality;
            var variants = new List<MatrixVariant>
            {
                new MatrixVariant { Name = "base", Apply = () => { }, Revert = () => { } },
                // The settings screen's lighter levels, in the same scene as the level the run started at.
                new MatrixVariant { Name = "level-medium", Apply = () => SetMatrixQuality(1), Revert = () => SetMatrixQuality(startLevel) },
                new MatrixVariant { Name = "level-low", Apply = () => SetMatrixQuality(0), Revert = () => SetMatrixQuality(startLevel) },
                new MatrixVariant { Name = "no-occlusion", Apply = () => occlusion?.SetActive(false), Revert = () => occlusion?.SetActive(occlusionOn) },
                new MatrixVariant { Name = "no-opaque-texture", Apply = () => pipeline.supportsCameraOpaqueTexture = false, Revert = () => pipeline.supportsCameraOpaqueTexture = opaqueTexture },
                new MatrixVariant
                {
                    Name = "no-occlusion-no-copies",
                    Apply = () => { occlusion?.SetActive(false); pipeline.supportsCameraOpaqueTexture = false; pipeline.supportsCameraDepthTexture = false; },
                    Revert = () => { occlusion?.SetActive(occlusionOn); pipeline.supportsCameraOpaqueTexture = opaqueTexture; pipeline.supportsCameraDepthTexture = depthTexture; },
                },
                new MatrixVariant { Name = "msaa-2", Apply = () => pipeline.msaaSampleCount = 2, Revert = () => pipeline.msaaSampleCount = msaa },
                new MatrixVariant { Name = "msaa-1", Apply = () => pipeline.msaaSampleCount = 1, Revert = () => pipeline.msaaSampleCount = msaa },
                new MatrixVariant { Name = "no-shadows", Apply = () => sun.shadows = LightShadows.None, Revert = () => sun.shadows = sunShadows },
                new MatrixVariant { Name = "hard-shadows", Apply = () => sun.shadows = LightShadows.Hard, Revert = () => sun.shadows = sunShadows },
                new MatrixVariant { Name = "cascades-2", Apply = () => pipeline.shadowCascadeCount = 2, Revert = () => pipeline.shadowCascadeCount = cascades },
                new MatrixVariant { Name = "shadow-distance-half", Apply = () => pipeline.shadowDistance = shadowDistance * 0.5f, Revert = () => pipeline.shadowDistance = shadowDistance },
                new MatrixVariant { Name = "no-post", Apply = () => cameraData.renderPostProcessing = false, Revert = () => cameraData.renderPostProcessing = true },
                new MatrixVariant { Name = "no-hdr", Apply = () => pipeline.supportsHDR = false, Revert = () => pipeline.supportsHDR = hdr },
                // As many pixels as a 2560x1440 screen draws, for a desktop that is 1920x1080 while it is measured.
                new MatrixVariant { Name = "scale-1440p", Apply = () => pipeline.renderScale = MatrixTallScreen / Screen.height, Revert = () => pipeline.renderScale = scale },
                new MatrixVariant { Name = "scale-half", Apply = () => pipeline.renderScale = 0.5f, Revert = () => pipeline.renderScale = scale },
                new MatrixVariant { Name = "no-lamps", Apply = () => View.Environment.MaximumLamps = 0, Revert = () => View.Environment.MaximumLamps = lamps },
                new MatrixVariant { Name = "no-outline", Apply = () => SetOutline(toonMaterials, false), Revert = () => SetOutline(toonMaterials, true) },
                new MatrixVariant { Name = "trees-by-terrain", Apply = () => mergedTrees.DrawMerged(false), Revert = () => mergedTrees.DrawMerged(true) },
                new MatrixVariant
                {
                    Name = "no-trees",
                    Apply = () => { terrain.drawTreesAndFoliage = false; mergedTrees.gameObject.transform.Find("TerrainTrees").gameObject.SetActive(false); },
                    Revert = () => { terrain.drawTreesAndFoliage = true; mergedTrees.DrawMerged(true); },
                },
                new MatrixVariant { Name = "no-terrain", Apply = () => terrain.enabled = false, Revert = () => terrain.enabled = true },
                new MatrixVariant { Name = "no-sea", Apply = () => View.Sea.gameObject.SetActive(false), Revert = () => View.Sea.gameObject.SetActive(true) },
                new MatrixVariant { Name = "no-traffic", Apply = () => traffic.gameObject.SetActive(false), Revert = () => traffic.gameObject.SetActive(true) },
                new MatrixVariant { Name = "no-ui", Apply = () => canvas.SetActive(false), Revert = () => canvas.SetActive(true) },
                new MatrixVariant { Name = "no-city", Apply = () => View.City.gameObject.SetActive(false), Revert = () => View.City.gameObject.SetActive(true) },
                new MatrixVariant { Name = "base-again", Apply = () => { }, Revert = () => { } },
            };

            var timings = new FrameTiming[1];
            ProfilerRecorder draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            ProfilerRecorder setPasses = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            ProfilerRecorder triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            ProfilerRecorder casters = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
            ProfilerRecorder allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            foreach (MatrixVariant variant in variants)
            {
                if (only != null && variant.Name != only && variant.Name != "base")
                {
                    continue;
                }

                bool applied = true;
                try
                {
                    variant.Apply();
                }
                catch (Exception exception)
                {
                    applied = false;
                    Log(MatrixTag + variant.Name + ": could not be set (" + exception.GetType().Name + ")");
                }

                if (!applied)
                {
                    continue;
                }

                yield return WaitSeconds(1f);
                if (shots)
                {
                    yield return Screenshot("matrix-" + variant.Name);
                }

                int frames = 0;
                int timed = 0;
                double main = 0, render = 0, gpu = 0, wait = 0, cpu = 0;
                double drawSum = 0, setPassSum = 0, triangleSum = 0, casterSum = 0, allocatedSum = 0;
                var frameTimes = new List<float>(4096);
                float started = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - started < seconds)
                {
                    yield return null;
                    frames++;
                    frameTimes.Add(Time.unscaledDeltaTime);
                    drawSum += draws.LastValue;
                    setPassSum += setPasses.LastValue;
                    triangleSum += triangles.LastValue;
                    casterSum += casters.LastValue;
                    allocatedSum += allocated.LastValue;
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].cpuFrameTime > 0)
                    {
                        timed++;
                        cpu += timings[0].cpuFrameTime;
                        main += timings[0].cpuMainThreadFrameTime;
                        render += timings[0].cpuRenderThreadFrameTime;
                        gpu += timings[0].gpuFrameTime;
                        wait += timings[0].cpuMainThreadPresentWaitTime;
                    }
                }

                float real = Time.realtimeSinceStartup - started;
                frameTimes.Sort();
                int count = Mathf.Max(1, timed);
                Log(MatrixTag + variant.Name.PadRight(24) + " fps " + (frames / real).ToString("F0").PadLeft(4) + "  frame ms p50 " + (PerfPercentile(frameTimes, 0.5f) * 1000f).ToString("F2") + " p99 " + (PerfPercentile(frameTimes, 0.99f) * 1000f).ToString("F2")
                    + "  main " + (main / count).ToString("F2") + " render " + (render / count).ToString("F2") + " gpu " + (gpu / count).ToString("F2") + " present-wait " + (wait / count).ToString("F2")
                    + "  draws " + (drawSum / frames).ToString("F0") + " setpass " + (setPassSum / frames).ToString("F0") + " tris " + (triangleSum / frames / 1000.0).ToString("F0") + "k casters " + (casterSum / frames).ToString("F0")
                    + " alloc " + (allocatedSum / frames).ToString("F0"));
                variant.Revert();
            }

            draws.Dispose();
            setPasses.Dispose();
            triangles.Dispose();
            casters.Dispose();
            allocated.Dispose();
            Check(IsFighting, "the match ran through the whole measurement");
        }

        static void SetOutline(List<Material> materials, bool on)
        {
            foreach (Material material in materials)
            {
                material.SetShaderPassEnabled(GraphicsQuality.OutlinePass, on);
            }
        }
    }
}
#endif
