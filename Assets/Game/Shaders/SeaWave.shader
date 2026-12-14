// Story 084 (Claude Code for Skyline Squabble): the sea that sweeps in over the city as a great wave, like a
// shrinking zone. Vertex colours with their alpha, see-through and drawn from both sides; on the wave's face
// (uv.y from 0 at its foot to 1 at its crest) streaks of foam climb it. The wave itself (uv.y -1 on its back,
// 0 or more on its face; the sea's surface and its foam carry -2) clears near the camera, so a view from just
// behind or beside it is not a wall of blue. Darkened by the time of day like the rest of the scene, and fogged.
// Pipeline: URP, Forward, one unlit pass. Budget: phones (Android) included; no texture reads, one sin and a
// smoothstep per pixel, no branches; variants only those of multi_compile_fog.
Shader "SkylineSquabble/SeaWave"
{
    Properties
    {
        [Header(Foam on the wave face)]
        _FoamSpeed ("Climb speed (bands a second)", Float) = 0.45
        _FoamBands ("Bands from foot to crest", Float) = 4
        _FoamStrength ("How white a band gets", Range(0, 1)) = 0.45
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "SeaWave"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // A band is the top 15% of each repeat, softened; it wavers a quarter band along the wave.
            #define BAND_START 0.82
            #define BAND_END 0.97
            #define WAVER_FREQUENCY 1.7
            #define WAVER_AMOUNT 0.25

            // The foam fades in over the lowest third of the face, and adds this much to the opacity.
            #define FOOT_FADE 3.0
            #define FOAM_OPACITY 0.3

            // The wave is clear this near the camera (metres), and whole this much farther on.
            #define NEAR_CLEAR 8.0
            #define NEAR_FADE 28.0

            // uv.y above this is the wave (its back or face); below it, the sea's surface and foam.
            #define WAVE_FROM -1.5

            CBUFFER_START(UnityPerMaterial)
                half _FoamSpeed;
                half _FoamBands;
                half _FoamStrength;
            CBUFFER_END

            // Set by EnvironmentDirector: how much light the time of day removes from the scene.
            half3 _SceneShade;

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                half fogFactor : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 color = input.color;

                // 1 on the face, 0 elsewhere (the sea's surface and the foam carry a negative uv.y).
                half onFace = step(0.0, input.uv.y);
                float climb = (input.uv.y * _FoamBands) - (_Time.y * _FoamSpeed) + (sin(input.uv.x * WAVER_FREQUENCY) * WAVER_AMOUNT);
                half streak = smoothstep(BAND_START, BAND_END, frac(climb)) * _FoamStrength * saturate(input.uv.y * FOOT_FADE) * onFace;
                color.rgb = lerp(color.rgb, half3(1.0, 1.0, 1.0), streak);
                color.a = saturate(color.a + (streak * FOAM_OPACITY));

                // The wave clears near the camera; the sea's surface does not.
                half isWave = step(WAVE_FROM, input.uv.y);
                half far = saturate((distance(input.positionWS, _WorldSpaceCameraPos) - NEAR_CLEAR) / NEAR_FADE);
                color.a *= lerp(1.0, far, isWave);

                color.rgb *= 1.0 - _SceneShade;
                color.rgb = MixFog(color.rgb, input.fogFactor);
                return color;
            }
            ENDHLSL
        }
    }
}
