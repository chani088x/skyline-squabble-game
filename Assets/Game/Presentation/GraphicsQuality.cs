using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SkylineSquabble.Presentation
{
    /// <summary>Applies the graphics quality level and vertical sync chosen in settings.</summary>
    public sealed class GraphicsQuality : MonoBehaviour
    {
        public const int LevelCount = 3;
        public const int DefaultLevel = 2;

        /// <summary>
        /// The toon shader's outline pass, and the name of the renderer feature that draws it for every model at
        /// once after their lit passes.
        /// </summary>
        public const string OutlinePass = "ToonOutline";

        static readonly float[] RenderScale = { 0.75f, 1f, 1f };
        static readonly int[] Msaa = { 1, 2, 4 };
        static readonly float[] ShadowDistance = { 70f, 120f, 170f };
        static readonly int[] ShadowCascades = { 1, 2, 4 };
        const int SoftShadowsFromLevel = 1;
        static readonly float[] LodBias = { 0.8f, 1.4f, 2f };
        static readonly int[] LampLights = { 4, 8, 12 };
        static readonly float[] ParticleDensity = { 0.45f, 0.75f, 1f };

        public UniversalAdditionalCameraData MainCamera;
        public Volume PostVolume;
        public EnvironmentDirector Environment;
        public ParticleFx Particles;

        UniversalRenderPipelineAsset _pipeline;
        int _authoredCascades;
        Light _sun;
        LightShadows _authoredSunShadows;

        /// <summary>The level in use, 0 (low) to 2 (high).</summary>
        public int Level { get; private set; } = DefaultLevel;

        /// <summary>
        /// How many slices the sun's shadow map is cut into at a level: the level's own count, and never more than
        /// the pipeline was made with, so high stays what the pipeline already drew (four on a desktop, one on a phone).
        /// </summary>
        public static int ShadowCascadesFor(int level, int authored)
        {
            return Mathf.Clamp(ShadowCascades[Mathf.Clamp(level, 0, LevelCount - 1)], 1, Mathf.Max(1, authored));
        }

        /// <summary>
        /// How the sun's shadow edge is drawn at a level: low draws a soft-edged shadow hard, which saves the
        /// filtering of every lit pixel; any other level, and a sun that was not soft, keeps what the scene has.
        /// </summary>
        public static LightShadows SunShadowsFor(int level, LightShadows authored)
        {
            return authored == LightShadows.Soft && level < SoftShadowsFromLevel ? LightShadows.Hard : authored;
        }

        /// <summary>Applies a quality level and the vertical sync choice at once.</summary>
        public void Apply(int level, bool verticalSync)
        {
            Level = Mathf.Clamp(level, 0, LevelCount - 1);
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
            {
                pipeline.renderScale = RenderScale[Level];
                pipeline.msaaSampleCount = Msaa[Level];
                pipeline.shadowDistance = ShadowDistance[Level];
                if (_pipeline != pipeline)
                {
                    RestoreCascades();
                    _pipeline = pipeline;
                    _authoredCascades = pipeline.shadowCascadeCount;
                }

                pipeline.shadowCascadeCount = ShadowCascadesFor(Level, _authoredCascades);
            }

            Light sun = Environment.Sun;
            if (sun != null)
            {
                if (_sun != sun)
                {
                    _sun = sun;
                    _authoredSunShadows = sun.shadows;
                }

                sun.shadows = SunShadowsFor(Level, _authoredSunShadows);
            }

            QualitySettings.lodBias = LodBias[Level];
            QualitySettings.vSyncCount = verticalSync ? 1 : 0;
            bool post = Level > 0;
            MainCamera.renderPostProcessing = post;
            PostVolume.enabled = post;
            Environment.MaximumLamps = LampLights[Level];
            Particles.Density = ParticleDensity[Level];
        }

        void OnDestroy()
        {
            RestoreCascades();
        }

        /// <summary>The pipeline is a shared asset; in the Editor a level's count would otherwise outlive the play session.</summary>
        void RestoreCascades()
        {
            if (_pipeline != null)
            {
                _pipeline.shadowCascadeCount = _authoredCascades;
            }
        }
    }
}
