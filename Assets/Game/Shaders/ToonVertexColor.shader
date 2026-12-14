// Skyline Squabble's toon shader (URP, forward): vertex colours lit in two tones, an outline pass drawn
// from smoothed normals in UV 1, and a player's colour on a monster's skin marked in UV 2. Every model
// in the game uses it; aimed at desktop and mid-range Android.
// It does not read the screen-space ambient occlusion, the depth texture or the opaque texture; with every
// model on this shader the renderers leave all three off (ProjectBuilder.ConfigureRenderers).
// Story 053: a material may also lay a picture over the vertex colours, mapped by UV 0 (the lobby's
// signs, drawn from the sticker kit). The picture is a keyword (_BASE_MAP_ON) so that the materials
// without one, which is all the rest, take no texture sample.
// Story 060: at night such a picture lights up like a sign, as strongly as the night is (_CityGlow): its
// white board glows (the user: "간판에 흰색 부분이 빛나게 해줘. 글자는 안빛나도됨"), and its dark ink (the
// lettering and the lines) may shine in a neon colour, which the lobby's signs leave off. Only the
// _BASE_MAP_ON variant does this; it adds no variant of its own.
Shader "SkylineSquabble/ToonVertexColor"
{
    Properties
    {
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        [Toggle(_BASE_MAP_ON)] _UseBaseMap ("Picture over the vertex colours", Float) = 0
        [NoScaleOffset] _BaseMap ("Picture (UV 0)", 2D) = "white" {}
        [Header(Sign at night)]
        [HDR] _SignNeon ("Neon of the picture's ink at full night", Color) = (0, 0, 0, 0)
        _SignBacklight ("White of the picture lit from behind at full night", Range(0, 3)) = 0
        _ShadowTint ("Shadow Tint", Color) = (0.62, 0.6, 0.86, 1)
        _Rim ("Rim light, the toy plastic sheen on the edges", Range(0, 1)) = 0.28
        _GroundShade ("How much darker a wall is where it meets the ground", Range(0, 0.5)) = 0.14
        _GroundShadeHeight ("How high above the ground that darkening fades out, in metres", Float) = 9
        _Flash ("Hit Flash", Range(0, 1)) = 0
        _BodyHue ("Body Hue (hue, saturation scale, value scale, on)", Vector) = (0, 1, 1, 0)
        [HDR] _Glow ("Glow", Color) = (0, 0, 0, 0)
        _OutlineWidth ("Outline Width (pixels at 720p)", Range(0, 6)) = 1.6
        _OutlineColor ("Outline Color", Color) = (0.2, 0.15, 0.27, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            half4 _ShadowTint;
            half _Rim;
            half _GroundShade;
            float _GroundShadeHeight;
            half _Flash;
            half4 _Glow;
            float4 _BodyHue;
            float _OutlineWidth;
            half4 _OutlineColor;
            half4 _SignNeon;
            half _SignBacklight;
        CBUFFER_END

        // Set by EnvironmentDirector. Shade is the light the time of day removes; glow is how
        // strongly vertices marked as emissive (vertex alpha 0) shine.
        half3 _SceneShade;
        half _CityGlow;

        // Set by EnvironmentDirector (graphics polish, 2026-12-04): the light the shadow side gets back from the sky
        // above and from the sunlit ground below, so it is not dull. Zero where nothing sets them.
        half3 _SkyBounce;
        half3 _GroundBounce;
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma shader_feature_local_fragment _BASE_MAP_ON

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;

                // x is 1 on a monster's skin-coloured parts, which take the player's colour.
                float2 skin : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
                float2 uv : TEXCOORD3;
                half4 color : COLOR;
            };

            // RgbToHsv and HsvToRgb come from the render pipeline's Color.hlsl, included by Core.hlsl.

            // A monster in a player's colour (2026-11-28 improvements, phase 3): its skin-coloured
            // parts take the colour's hue, and their saturation and brightness are scaled so that the
            // skin itself comes out as the colour. Done on the sRGB vertex colour, before lighting.
            float3 PaintSkin(float3 srgb, float skin)
            {
                if (_BodyHue.w < 0.5 || skin < 0.5)
                {
                    return srgb;
                }

                float3 hsv = RgbToHsv(srgb);
                hsv.x = _BodyHue.x;
                hsv.y = saturate(hsv.y * _BodyHue.y);
                hsv.z = saturate(hsv.z * _BodyHue.z);
                return HsvToRgb(hsv);
            }

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.color = half4(SRGBToLinear(PaintSkin(input.color.rgb, input.skin.x)), input.color.a);
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                Light light = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 normal = normalize(input.normalWS);
                half lambert = dot(normal, light.direction);
                half lit = smoothstep(-0.02, 0.12, lambert) * light.shadowAttenuation;
                #if defined(_LIGHT_COOKIES)
                    lit *= dot(SampleMainLightCookie(input.positionWS), half3(0.3333, 0.3333, 0.3333));
                #endif

                // A monster (painted in a player's colour) keeps the look it had before the graphics polish (story
                // 108, the user: "몬스터 그래픽 원래대로 해라"): the old rim, no light back on its shadow side, no
                // darkening toward the ground and no shine. The city keeps story 106's.
                half monster = step(0.5, _BodyHue.w);

                half3 viewDirection = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half rim = smoothstep(0.62, 0.95, 1.0 - saturate(dot(normal, viewDirection))) * lit * lerp(_Rim, 0.18, monster);

                half3 baseColor = input.color.rgb * _Tint.rgb;
                #if defined(_BASE_MAP_ON)
                    half3 picture = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                    baseColor *= picture;
                #endif
                // The shadow side takes back some light: cool from the sky on what faces up, warm from the ground on
                // what faces down.
                half3 shade = _ShadowTint.rgb + (lerp(_GroundBounce, _SkyBounce, (normal.y * 0.5) + 0.5) * (1.0 - monster));
                half3 color = lerp(baseColor * shade, baseColor, lit) * lerp(1.0, light.color.rgb, 0.35);

                // Walls and sides darken a little toward the ground they stand on, so buildings and monsters sit on
                // it; what faces up (roads, roofs) is left alone.
                half low = 1.0 - saturate(input.positionWS.y / _GroundShadeHeight);
                color *= 1.0 - (_GroundShade * low * saturate(1.0 - normal.y) * (1.0 - monster));
                color += rim;
                color *= 1.0 - _SceneShade;

                #if defined(_ADDITIONAL_LIGHTS)
                    InputData inputData = (InputData)0;
                    inputData.positionWS = input.positionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                    uint lightCount = GetAdditionalLightsCount();
                    half3 extra = half3(0.0, 0.0, 0.0);
                    LIGHT_LOOP_BEGIN(lightCount)
                        Light extraLight = GetAdditionalLight(lightIndex, input.positionWS);
                        half facing = smoothstep(-0.1, 0.35, dot(normal, extraLight.direction));
                        extra += extraLight.color * (extraLight.distanceAttenuation * facing);
                    LIGHT_LOOP_END
                    // Capped, so a surface right next to a lamp is lit, not burnt out.
                    color += baseColor * min(extra, half3(0.85, 0.85, 0.85));
                #endif

                color += (baseColor * ((1.0 - input.color.a) * _CityGlow * 2.4)) + _Glow.rgb;
                #if defined(_BASE_MAP_ON)
                    // By linear luminance: the navy lettering and lines are about 0.03, the coloured icons 0.35 to
                    // 0.7 (the yellow crown), the white board 0.9 and more. Ink is the darkest of them, white
                    // the board alone: neither takes in the icons.
                    const half InkBelow = 0.2;
                    const half InkFade = 0.15;
                    const half WhiteAbove = 0.78;
                    const half WhiteFade = 0.08;
                    half brightness = Luminance(picture);
                    half ink = saturate((InkBelow - brightness) / InkFade);
                    half white = saturate((brightness - WhiteAbove) / WhiteFade);
                    color += ((baseColor * (_SignBacklight * white)) + (_SignNeon.rgb * ink)) * _CityGlow;
                #endif
                color = lerp(color, half3(1.0, 1.0, 1.0), _Flash);
                color = MixFog(color, input.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            // The outline has a pass name of its own and is drawn after every model's lit pass by the renderers'
            // "ToonOutline" Render Objects feature (ProjectBuilder.ConfigureRenderers). Under "SRPDefaultUnlit" the
            // pipeline drew it straight after each model's lit pass, so the two shader passes alternated model by
            // model and the SRP Batcher started a new batch for every one: about a thousand shader set-ups a frame
            // (measured 2026-12-07). The picture is the same: the depth test decides what shows either way.
            // A material whose outline is zero wide (ToonFlat, ToonInstanced) switches this pass off.
            Name "Outline"
            Tags { "LightMode" = "ToonOutline" }
            Cull Front

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 smoothNormalOS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half fogFactor : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float4 positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.smoothNormalOS);
                float3 normalCS = mul((float3x3)UNITY_MATRIX_VP, normalWS);
                float2 direction = normalCS.xy;
                float length2 = dot(direction, direction);
                if (length2 > 0.000001)
                {
                    direction /= sqrt(length2);
                    float2 pixels = _OutlineWidth * (_ScreenParams.y / 720.0) * 2.0 / _ScreenParams.xy;
                    positionCS.xy += direction * pixels * positionCS.w;
                }

                Varyings output;
                output.positionCS = positionCS;
                output.fogFactor = ComputeFogFactor(positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(MixFog(_OutlineColor.rgb, input.fogFactor), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirection = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirection = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, positionCS.w * UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, positionCS.w * UNITY_NEAR_CLIP_VALUE);
                #endif
                return positionCS;
            }

            half4 Frag() : SV_Target
            {
                return 0;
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
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformObjectToHClip(input.positionOS.xyz);
            }

            half Frag() : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
