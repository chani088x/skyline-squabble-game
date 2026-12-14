// Story 091 (Claude Code for Skyline Squabble): the soap bubble each thing on the ground rises in, drawn as a cartoon
// like the rest of the game (the user, 2026-12-03: "좀 더 카툰 느낌나게", "터지는것도 만화식으로"). The navy outline
// the toon models wear (same colour, same width in pixels at 720p); a nearly clear middle and two rim bands that end
// sharply; rainbow film colours cut into clear bands that slowly step round; a white crescent and a small dot at the
// upper left as the camera sees them, off the thing inside; a slow wobble of the outline. While it pops (_Pop 0..1)
// the fill and the highlights go at once and the rim thins to an outlined ring that vanishes.
//
// The sphere is worked out per pixel from a ray to the camera, not taken from the mesh: a see-through bubble cannot
// wear the toon models' inverted-hull outline (its inside would show as a navy disc), so the mesh (Unity's sphere,
// radius 0.5) is only pushed out a little to cover the outline, and each pixel finds how far its ray passes from the
// centre. That gives a round silhouette, an outline of the same width at any size, and bands that do not alias.
//
// Pipeline: URP, Forward, one unlit transparent pass on the front faces. Budget: phones (Android) included; no
// texture reads, two sqrt per pixel, one sin for the wobble, one cos per film channel, derivatives for the edges, no
// branches; variants only those of multi_compile_fog. Night darkens it like the scene, but the rim bands keep a share
// of their light and the outline stays, so a bubble still reads.
Shader "SkylineSquabble/Bubble"
{
    Properties
    {
        [Header(Outline)]
        _OutlineWidth ("Outline width (pixels at 720p, as the toon models)", Range(0, 6)) = 1.6
        _OutlineColor ("Outline colour (as the toon models)", Color) = (0.2, 0.15, 0.27, 1)

        [Header(Fill and rim bands)]
        _CentreOpacity ("Opacity in the middle", Range(0, 1)) = 0.1
        _InnerBand ("Inner rim band starts at (share of the radius)", Range(0, 1)) = 0.74
        _InnerOpacity ("Inner rim band opacity", Range(0, 1)) = 0.35
        _OuterBand ("Outer rim band starts at (share of the radius)", Range(0, 1)) = 0.9
        _OuterOpacity ("Outer rim band opacity", Range(0, 1)) = 0.7

        [Header(Film colours)]
        _FilmStrength ("How coloured the bands are (0 white, 1 full rainbow)", Range(0, 1)) = 0.55
        _FilmSteps ("Colours in the rainbow", Range(2, 12)) = 6
        _FilmSpeed ("Colour steps a second", Float) = 0.25

        [Header(Highlight)]
        _HighlightOpacity ("Crescent and dot opacity", Range(0, 1)) = 0.95

        [Header(Wobble)]
        _WobbleAmount ("Wobble of the outline, as a share of the radius", Range(0, 0.1)) = 0.03
        _WobbleSpeed ("Wobble speed (radians a second)", Float) = 3.2

        [Header(Night)]
        _NightRim ("Share of the rim bands' light kept at night", Range(0, 1)) = 0.45

        [Header(Pop)]
        _Pop ("Pop (0 whole, 1 gone)", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Bubble"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // The mesh is a 0.5 radius sphere; its flat faces fall short of the round sphere by under 1%.
            #define MESH_RADIUS 0.5
            #define FACET_ROOM 0.015

            // Pixels the mesh is pushed out past the outline, so the outline's soft edge is never cut.
            #define OUTLINE_ROOM 1.5

            // The film's three channels peak a third of a step apart (a cosine rainbow, TWO_PI from Macros.hlsl);
            // the colour steps round the ring with height on screen, so the bands are not plain circles. The middle
            // is a pale sky tint.
            #define CHANNEL_OFFSETS half3(0.0, 0.33, 0.67)
            #define FILM_AROUND 0.6
            #define FILM_MIDDLE half3(0.88, 0.97, 1.0)

            // The outer band is the film colour taken this far towards white.
            #define OUTER_WHITENESS 0.4

            // The wobble's waves across the bubble.
            #define WOBBLE_WAVES_X 5.0
            #define WOBBLE_WAVES_Y 7.0

            // The crescent: inside a circle of CRESCENT_RADIUS round the middle and outside a bigger one of
            // CRESCENT_CUT whose centre sits CRESCENT_SHIFT towards the lower right. That leaves a moon about 110
            // degrees long at the upper left, 0.15 of the radius at its thickest (from 0.67 to 0.82). The dot sits
            // past its upper end. All in shares of the radius, x right and y up as the camera sees it.
            #define CRESCENT_RADIUS 0.82
            #define CRESCENT_SHIFT float2(0.354, -0.354)
            #define CRESCENT_CUT 1.172
            #define DOT_CENTRE float2(0.37, 0.64)
            #define DOT_RADIUS 0.075

            // While it pops: the fill and highlights are gone by POP_FILL_GONE of the pop; the outer band thins
            // towards the outline (POP_RING_THIN of the way by the end) and the ring fades out from POP_RING_FADE_FROM.
            #define POP_FILL_GONE 0.4
            #define POP_RING_THIN 0.82
            #define POP_RING_FADE_FROM 0.75

            CBUFFER_START(UnityPerMaterial)
                float _OutlineWidth;
                half4 _OutlineColor;
                half _CentreOpacity;
                half _InnerBand;
                half _InnerOpacity;
                half _OuterBand;
                half _OuterOpacity;
                half _FilmStrength;
                half _FilmSteps;
                half _FilmSpeed;
                half _HighlightOpacity;
                half _WobbleAmount;
                half _WobbleSpeed;
                half _NightRim;
                half _Pop;
            CBUFFER_END

            // Set by EnvironmentDirector: how much light the time of day removes from the scene.
            half3 _SceneShade;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half fogFactor : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;

                // Out past the facets and the wobble in the object, then past the outline in pixels at its distance.
                // The projection's y scale is taken without its sign: URP flips it when it draws into a texture on
                // Direct3D, and a negative one would pull the mesh in and cut the outline off.
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz * (1.0 + FACET_ROOM + _WobbleAmount));
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float depth = -TransformWorldToView(positionWS).z;
                float metresPerPixel = 2.0 * depth / (abs(UNITY_MATRIX_P._m11) * _ScreenParams.y);
                float pixels = (_OutlineWidth * (_ScreenParams.y / 720.0)) + OUTLINE_ROOM;
                positionWS += normalWS * pixels * metresPerPixel;

                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            // 1 where the distance to an edge is positive (inside), 0 where negative, softened over one pixel.
            half Inside(float distance, float pixel)
            {
                return saturate((distance / max(pixel, 1e-5)) + 0.5);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // How far the ray through this pixel passes from the centre, as a share of the radius: `reach` is 0 at
                // the middle and 1 at the silhouette. `across` is the same point as the camera sees it (x right, y up),
                // as long as `reach`: the way from the middle seen on screen, for the highlight and the colours. (The
                // 3D length, not the on-screen one: a bubble off the middle of the screen is seen at a slant.)
                float3 ray = normalize(input.positionWS - _WorldSpaceCameraPos);
                float3 centre = UNITY_MATRIX_M._m03_m13_m23;
                float radius = length(UNITY_MATRIX_M._m00_m10_m20) * MESH_RADIUS;
                float3 nearest = _WorldSpaceCameraPos + (ray * dot(centre - _WorldSpaceCameraPos, ray));
                float3 offset = (nearest - centre) / radius;
                float reach = length(offset);
                float2 seen = TransformWorldToViewDir(offset, false).xy;
                float2 across = seen * (reach / max(length(seen), 1e-4));

                // The wobble moves the silhouette in and out a little.
                float wave = sin((_Time.y * _WobbleSpeed) + (across.x * WOBBLE_WAVES_X) + (across.y * WOBBLE_WAVES_Y));
                reach /= 1.0 + (wave * _WobbleAmount);
                float pixel = fwidth(reach);

                // While popping the fill goes early and the rim thins towards the outline.
                half pop = _Pop;
                half filled = 1.0 - saturate(pop / POP_FILL_GONE);
                half outerStart = lerp(_OuterBand, 1.0, pop * POP_RING_THIN);
                half innerStart = lerp(_InnerBand, 1.0, 1.0 - filled);

                // The regions: the middle, the inner and outer rim bands (together the body), the outline outside it.
                float outlinePixels = _OutlineWidth * (_ScreenParams.y / 720.0);
                half body = Inside(1.0 - reach, pixel);
                half outline = saturate(Inside((1.0 - reach) + (outlinePixels * pixel), pixel) - body);
                half outerBand = Inside(reach - outerStart, pixel) * body;
                half innerBand = saturate((Inside(reach - innerStart, pixel) * body) - outerBand);
                half middle = saturate(body - outerBand - innerBand);

                // Rainbow bands: a cosine rainbow cut into steps, stepping round with time and height on screen.
                half hue = floor((((reach + (across.y * FILM_AROUND)) * 2.0) + (_Time.y * _FilmSpeed)) * _FilmSteps) / _FilmSteps;
                half3 rainbow = 0.5 + (0.5 * cos(TWO_PI * (hue + CHANNEL_OFFSETS)));
                half3 film = lerp(half3(1.0, 1.0, 1.0), rainbow, _FilmStrength);

                // Night darkens the middle like the scene; the bands keep a share of their light.
                half3 shade = 1.0 - _SceneShade;
                half3 bandShade = 1.0 - (_SceneShade * (1.0 - _NightRim));
                half3 colour = (FILM_MIDDLE * shade * middle) + (film * bandShade * innerBand)
                    + (lerp(film, half3(1.0, 1.0, 1.0), OUTER_WHITENESS) * bandShade * outerBand);
                half alpha = (((_CentreOpacity * middle) + (_InnerOpacity * innerBand)) * filled) + (_OuterOpacity * outerBand);

                // The outline round it, unshaded like the toon models' outline.
                colour = lerp(colour, _OutlineColor.rgb, outline);
                alpha += outline;

                // The crescent and the dot (white, sharp) on top, gone as soon as it pops.
                half moon = min(CRESCENT_RADIUS - reach, length(across - CRESCENT_SHIFT) - CRESCENT_CUT);
                half spot = DOT_RADIUS - length(across - DOT_CENTRE);
                half shine = saturate(Inside(moon, pixel) + Inside(spot, pixel)) * body * filled * _HighlightOpacity;
                colour = lerp(colour, bandShade, shine);
                alpha = max(alpha, shine);

                // The ring vanishes at the end of the pop.
                alpha *= 1.0 - smoothstep(POP_RING_FADE_FROM, 1.0, pop);
                return half4(MixFog(colour, input.fogFactor), saturate(alpha));
            }
            ENDHLSL
        }
    }
}
