// A tower's big screen (story 132): the news helicopter's picture, shown as a lit panel. It takes no light and no
// shadow, so it reads as a screen in the sun and in a tower's shade alike; only the time of day dims it a little
// less than it dims the city (a screen shines). No outline pass: the casing round it has the outline.
Shader "SkylineSquabble/BroadcastScreen"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Picture (UV 0)", 2D) = "black" {}
        _Brightness ("Brightness", Range(0, 2)) = 1.08
        _Edge ("Dark edge round the picture, as a share of its height", Range(0, 0.1)) = 0.02
        _NightKeep ("How much of the night's darkening the screen ignores", Range(0, 1)) = 0.8
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                half _Brightness;
                half _Edge;
                half _NightKeep;
            CBUFFER_END

            // Set by EnvironmentDirector: the light the time of day removes.
            half3 _SceneShade;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 picture = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _Brightness;

                // A soft dark edge, as a panel's picture has inside its casing. 16 to 9: the edge is as wide
                // across as it is high.
                half2 fromEdge = min(input.uv, 1.0 - input.uv) * half2(16.0 / 9.0, 1.0);
                half edge = saturate(min(fromEdge.x, fromEdge.y) / max(_Edge, 0.0001));
                picture *= lerp(0.35, 1.0, edge);

                picture *= 1.0 - (_SceneShade * (1.0 - _NightKeep));
                return half4(picture, 1.0);
            }
            ENDHLSL
        }
    }
}
