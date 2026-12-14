Shader "SkylineSquabble/SkyDome"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" }

        Pass
        {
            Name "Sky"
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            // Set by EnvironmentDirector: the light the time of day removes from the sky, and a tint it adds.
            half3 _SkyShade;
            half3 _SkyAdd;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = SRGBToLinear(input.color.rgb);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4((input.color * (1.0 - _SkyShade)) + _SkyAdd, 1.0);
            }
            ENDHLSL
        }
    }
}
