// Skyline Squabble's glow on the ground (URP, forward, transparent), story 060: the soft round light a
// lamp throws on the street at night, and the colour a lit sign throws on the street in front of it, in the
// lobby. Every pool is a flat quad whose UV 0 runs 0..1 across it; the light falls off from its middle to
// its rim, worked out from the UV (no texture). Added to what is behind it, tinted by the vertex colour
// (sRGB, as everywhere in the game) and scaled by the vertex alpha, by _Strength and by how strongly the
// night is on (_CityGlow, set by EnvironmentDirector): by day it adds nothing.
// Aimed at desktop and mid-range Android: one draw for all the pools, no texture sample, no keywords.
Shader "SkylineSquabble/GroundGlow"
{
    Properties
    {
        _Strength ("Strength at full night", Range(0, 2)) = 0.6
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            // Lies on the street itself: pulled a little toward the camera, so it never fights the ground for depth.
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // SRGBToLinear, for the vertex colours.
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Strength;
            CBUFFER_END

            // Set by EnvironmentDirector: 0 by day, 1 at full night.
            half _CityGlow;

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
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = half4(SRGBToLinear(input.color.rgb), input.color.a);
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // From the middle (0) to the rim (1) of the pool, an ellipse filling the quad; the light
                // falls off as the square of what is left, so it has no edge.
                float2 fromMiddle = (input.uv * 2.0) - 1.0;
                half left = saturate(1.0 - dot(fromMiddle, fromMiddle));
                half3 glow = input.color.rgb * (left * left * input.color.a * _Strength * _CityGlow);

                // Added light fades into the fog as the things it lies on do: toward nothing.
                glow = MixFogColor(glow, half3(0.0, 0.0, 0.0), input.fogFactor);
                return half4(glow, 1.0);
            }
            ENDHLSL
        }
    }
}
