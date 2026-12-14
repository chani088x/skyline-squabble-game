// Story 128 (Claude Code for Skyline Squabble): the water of a park's pond. It draws the model's vertex colours
// (a paler blue round the edge, a deeper one in the middle) with slow rings widening from the pond's middle,
// so the water is seen to move. Opaque. Not lit, as a pond lies flat under the open sky; darkened by the time
// of day like the rest of the scene, and fogged.
// Pipeline: URP, Forward, one unlit pass and a depth pass. Budget: phones (Android) included; no texture reads;
// one sin, one square root and one smoothstep per pixel, no branches; variants only those of multi_compile_fog.
// A city has five ponds, each some 60 square metres of water.
Shader "SkylineSquabble/PondWater"
{
    Properties
    {
        [Header(Rings widening from the middle)]
        _RingSpacing ("Metres from one ring to the next", Float) = 1.25
        _RingSpeed ("Metres a ring widens in a second", Float) = 0.22
        _RingWidth ("Share of the spacing a ring takes", Range(0.02, 0.5)) = 0.12
        _RingStrength ("How pale a ring gets", Range(0, 1)) = 0.34
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "PondWater"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // SRGBToLinear, for the vertex colours.
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            // A ring is not a true circle: it wavers across the pond, this many radians a metre along x and z, by
            // this share of the spacing.
            #define WAVER_ALONG float2(1.7, 1.3)
            #define WAVER_AMOUNT 0.16

            // A ring's edges are this soft, as a share of its own width.
            #define RING_SOFT 0.45

            // The rings fade out over this many metres short of the water's edge, which lies this far out.
            #define EDGE_AT 4.05
            #define EDGE_FADE 0.9

            CBUFFER_START(UnityPerMaterial)
                half _RingSpacing;
                half _RingSpeed;
                half _RingWidth;
                half _RingStrength;
            CBUFFER_END

            // Set by EnvironmentDirector: how much light the time of day removes from the scene.
            half3 _SceneShade;

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 color : COLOR;
                float2 fromMiddle : TEXCOORD0;
                half fogFactor : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);

                // The model's colours are painted in sRGB, as the toon shader reads them.
                output.color = SRGBToLinear(input.color.rgb);

                // The pond's pivot is its middle: the model's own x and z are metres from it.
                output.fromMiddle = input.positionOS.xz;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float reach = length(input.fromMiddle);

                // 0 to 1 from one ring to the next, moving outwards with time.
                float turn = frac(((reach - (_Time.y * _RingSpeed)) / _RingSpacing) + (sin(dot(input.fromMiddle, WAVER_ALONG)) * WAVER_AMOUNT));

                // The ring is the stretch round the middle of each turn.
                half fromRing = abs(turn - 0.5) / max(_RingWidth * 0.5, 0.001);
                half ring = 1.0 - smoothstep(1.0 - RING_SOFT, 1.0, fromRing);
                ring *= saturate((EDGE_AT - reach) / EDGE_FADE);

                half3 color = lerp(input.color, half3(1.0, 1.0, 1.0), ring * _RingStrength);
                color *= 1.0 - _SceneShade;
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 Vert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 Frag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }
    }
}
