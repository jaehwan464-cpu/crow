Shader "Crow/2D/Sprite-Lit-VisorAccent"
{
    Properties
    {
        [PerRendererData] _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        [MaterialToggle] _ZWrite("ZWrite", Float) = 0

        _AccentColor("Visor & Scabbard Accent Color", Color) = (0.15, 0.90, 1.0, 1.0)
        _AccentGlow("Accent Glow Multiplier", Range(0.5, 3.0)) = 1.45
        _ChromaThreshold("Cyan Chroma Threshold (sRGB)", Range(0.05, 0.25)) = 0.11
        _FlashColor("Flash Overlay (RGB + Blend Alpha)", Color) = (1, 1, 1, 0)
        _OverloadGlow("Overload Rim & Glow (0-1)", Range(0.0, 1.0)) = 0.0
        _ReadyRim("Overload Ready Subtle Rim (0-1)", Range(0.0, 1.0)) = 0.0
        _CooldownDim("Overload Cooldown Visor Dim (0-1)", Range(0.0, 1.0)) = 0.0

        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags {"Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite [_ZWrite]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half4 _AccentColor;
            half4 _FlashColor;
            half _AccentGlow;
            half _ChromaThreshold;
            half _OverloadGlow;
            half _ReadyRim;
            half _CooldownDim;
        CBUFFER_END
        float4 _MainTex_TexelSize;

        half4 ComputeCrowSpriteSampleWithOutline(
            half4 rawTex,
            TEXTURE2D_PARAM(mainTex, mainSamp),
            float2 uv,
            half4 vertexTint,
            out half isOuterOutline)
        {
            isOuterOutline = 0.0h;

            if (rawTex.a <= 0.001h)
            {
                half rimLevel = max(_OverloadGlow, _ReadyRim);
                if (rimLevel > 0.01h)
                {
                    float2 ts = _MainTex_TexelSize.xy;
                    half aL = SAMPLE_TEXTURE2D(mainTex, mainSamp, uv + float2(-ts.x, 0.0)).a;
                    half aR = SAMPLE_TEXTURE2D(mainTex, mainSamp, uv + float2(ts.x, 0.0)).a;
                    half aU = SAMPLE_TEXTURE2D(mainTex, mainSamp, uv + float2(0.0, ts.y)).a;
                    half aD = SAMPLE_TEXTURE2D(mainTex, mainSamp, uv + float2(0.0, -ts.y)).a;
                    half maxNeighbor = max(max(aL, aR), max(aU, aD));
                    if (maxNeighbor > 0.1h)
                    {
                        isOuterOutline = 1.0h;
                        if (_OverloadGlow > 0.01h)
                        {
                            half3 rimCol = _AccentColor.rgb * lerp(1.15h, 1.90h, _OverloadGlow);
                            half rimAlpha = saturate(maxNeighbor) * lerp(0.32h, 0.90h, _OverloadGlow) * vertexTint.a;
                            return half4(rimCol, rimAlpha);
                        }
                        else
                        {
                            // Subtle breathing rim when Overload is ready (or ready-flash peak)
                            half3 readyCol = _AccentColor.rgb * lerp(0.95h, 1.35h, _ReadyRim);
                            half readyAlpha = saturate(maxNeighbor) * lerp(0.14h, 0.65h, _ReadyRim) * vertexTint.a;
                            return half4(readyCol, readyAlpha);
                        }
                    }
                }
                return half4(0, 0, 0, 0);
            }

            // Convert sampled linear RGB -> approximate sRGB so dim teal scabbard/visor rim pixels
            // stay cleanly separated from blue-slate helmet & suit highlights.
            half3 srgb = pow(max(rawTex.rgb, 0.0001h), 1.0h / 2.2h);
            half chroma = min(srgb.g - srgb.r, srgb.b - srgb.r);
            half accentMask = step(_ChromaThreshold, chroma);

            half origVal = max(srgb.r, max(srgb.g, srgb.b));
            // Preserve two-tone shading depth between scabbard/rim (~0.24..0.51) and visor core (~0.98..1.0)
            half shadeSrgb = saturate(lerp(0.62h, 1.05h, saturate((origVal - 0.20h) / 0.65h)));
            half shadeLinear = pow(shadeSrgb, 2.2h);

            half overloadBoost = 1.0h + saturate(_OverloadGlow) * 0.85h;
            half cooldownScale = 1.0h - saturate(_CooldownDim) * 0.48h;
            half3 accentRgb = _AccentColor.rgb * (_AccentGlow * overloadBoost * cooldownScale) * shadeLinear;
            half3 baseRgb = rawTex.rgb * vertexTint.rgb;

            // Inner 1px pixel rim highlight during Overload
            if (_OverloadGlow > 0.01h)
            {
                float2 ts = _MainTex_TexelSize.xy;
                half aL = SAMPLE_TEXTURE2D(mainTex, mainSamp, uv + float2(-ts.x, 0.0)).a;
                half aR = SAMPLE_TEXTURE2D(mainTex, mainSamp, uv + float2(ts.x, 0.0)).a;
                half aU = SAMPLE_TEXTURE2D(mainTex, mainSamp, uv + float2(0.0, ts.y)).a;
                half aD = SAMPLE_TEXTURE2D(mainTex, mainSamp, uv + float2(0.0, -ts.y)).a;
                half minNeighbor = min(min(aL, aR), min(aU, aD));
                half innerEdge = step(minNeighbor, 0.1h);
                baseRgb = lerp(baseRgb, _AccentColor.rgb * 1.25h, innerEdge * saturate(_OverloadGlow) * 0.42h);
            }

            half3 composedRgb = lerp(baseRgb, accentRgb, accentMask);

            // Additive-weighted flash overlay (hurt / clash / recharge completion)
            composedRgb = lerp(composedRgb, _FlashColor.rgb, saturate(_FlashColor.a));

            return half4(composedRgb, rawTex.a * vertexTint.a);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex LitVertex
            #pragma fragment CrowLitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color        : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color        : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"

            Varyings LitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonLitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 CrowLitFragment(Varyings input) : SV_Target
            {
                const half4 rawTex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half isOuterOutline = 0.0h;
                const half4 main = ComputeCrowSpriteSampleWithOutline(rawTex, TEXTURE2D_ARGS(_MainTex, sampler_MainTex), input.uv, input.color, isOuterOutline);
                if (isOuterOutline > 0.5h)
                {
                    return main;
                }

                const half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
                const half3 normalTS = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, input.uv));

                SurfaceData2D surfaceData;
                InputData2D inputData;

                InitializeSurfaceData(main.rgb, main.a, mask, normalTS, surfaceData);
                InitializeInputData(input.uv, input.lightingUV, inputData);

            #if defined(DEBUG_DISPLAY)
                SETUP_DEBUG_TEXTURE_DATA_2D_NO_TS(inputData, input.positionWS, input.positionCS, _MainTex);
                surfaceData.normalWS = input.normalWS;
            #endif

                half4 lit = CombinedShapeLightShared(surfaceData, inputData);
                if (_OverloadGlow > 0.01h)
                {
                    lit.rgb = max(lit.rgb, main.rgb * (_OverloadGlow * 0.55h));
                }
                return lit;
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering"}

            HLSLPROGRAM
            #pragma vertex NormalsRenderingVertex
            #pragma fragment NormalsRenderingFragment

            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
                float4 color        : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
                half4   color           : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            Varyings NormalsRenderingVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonNormalsVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 NormalsRenderingFragment(Varyings input) : SV_Target
            {
                return CommonNormalsFragment(input, input.color);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" "Queue"="Transparent" "RenderType"="Transparent"}

            HLSLPROGRAM
            #pragma vertex UnlitVertex
            #pragma fragment CrowUnlitFragment

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonUnlitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 CrowUnlitFragment(Varyings input) : SV_Target
            {
                half4 rawTex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half isOuterOutline = 0.0h;
                return ComputeCrowSpriteSampleWithOutline(rawTex, TEXTURE2D_ARGS(_MainTex, sampler_MainTex), input.uv, input.color, isOuterOutline);
            }
            ENDHLSL
        }
    }
}
