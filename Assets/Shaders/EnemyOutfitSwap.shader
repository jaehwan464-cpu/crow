Shader "Crow/2D/Sprite-Lit-EnemyOutfit"
{
    Properties
    {
        [PerRendererData] _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        [MaterialToggle] _ZWrite("ZWrite", Float) = 0

        _OutfitMode("Outfit Mode (0=Default, 1=Workwear, 2=Military)", Float) = 0
        _WoundLevel("Wound Level (0=Intact, 1=Wounded)", Float) = 0
        _FlashColor("Flash Overlay (RGB + Alpha)", Color) = (1, 1, 1, 0)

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
            half4 _FlashColor;
            half _OutfitMode;
            half _WoundLevel;
        CBUFFER_END
        float4 _MainTex_TexelSize;

        half4 ApplyEnemyOutfitPalette(half4 rawTex, float2 uv, half4 vertexTint, float2 localPos)
        {
            if (rawTex.a <= 0.001h)
            {
                return half4(0, 0, 0, 0);
            }

            half3 srgb = pow(max(rawTex.rgb, 0.0001h), 1.0h / 2.2h);
            half maxC = max(srgb.r, max(srgb.g, srgb.b));
            half minC = min(srgb.r, min(srgb.g, srgb.b));
            half sat = maxC > 0.001h ? (maxC - minC) / maxC : 0.0h;

            // Preserve dark pixel outlines, skin tones, bright red visors, and neutral light metal
            bool isOutline = maxC < 0.145h;
            bool isSkin = (srgb.r > 0.58h && srgb.g > 0.38h && (srgb.r - srgb.b) > 0.20h && (srgb.g - srgb.b) > 0.08h && srgb.r > srgb.g);
            bool isBrightVisor = (srgb.r > 0.72h && srgb.g < 0.26h && srgb.b < 0.28h);
            bool isLightMetal = (sat < 0.09h && maxC > 0.52h);

            half3 outSrgb = srgb;

            if (!isOutline && !isSkin && !isBrightVisor && !isLightMetal && _OutfitMode > 0.5h)
            {
                half lum = dot(srgb, half3(0.299h, 0.587h, 0.114h));
                half shade = saturate((lum - 0.10h) / 0.55h);

                // Detect secondary clothing accent region (e.g. hood/vest/jacket contrast vs base pants/sleeves)
                bool isAccentPart = ((srgb.r - srgb.b) > 0.08h) || ((srgb.g - srgb.b) > 0.06h && lum > 0.26h);

                float2 pixelCoord = floor(uv * max(_MainTex_TexelSize.zw, float2(64.0, 64.0)));

                if (_OutfitMode < 1.5h)
                {
                    // Mode 1: Factory Workwear (Industrial Navy Jumpsuit + Hi-Vis Orange/Yellow Safety Vest)
                    half3 navyDark = half3(0.11h, 0.19h, 0.34h);
                    half3 navyLight = half3(0.24h, 0.39h, 0.62h);
                    half3 vestDark = half3(0.72h, 0.32h, 0.06h);
                    half3 vestLight = half3(0.98h, 0.58h, 0.12h);
                    half3 reflectiveStripe = half3(0.98h, 0.90h, 0.28h);

                    bool isReflectiveBand = isAccentPart && (fmod(abs(pixelCoord.y), 11.0) < 1.5);
                    if (isReflectiveBand)
                    {
                        outSrgb = reflectiveStripe * lerp(0.80h, 1.05h, shade);
                    }
                    else if (isAccentPart)
                    {
                        outSrgb = lerp(vestDark, vestLight, shade);
                    }
                    else
                    {
                        outSrgb = lerp(navyDark, navyLight, shade);
                    }
                }
                else
                {
                    // Mode 2: Military Uniform (Olive Drab / Tactical Khaki + Camo Dither + Charcoal Webbing)
                    float2 camoCell = floor(pixelCoord * 0.5);
                    float camoHash = frac(sin(dot(camoCell, float2(12.9898, 78.233))) * 43758.5453);

                    half3 oliveDark = half3(0.15h, 0.22h, 0.13h);
                    half3 oliveLight = half3(0.35h, 0.46h, 0.27h);
                    half3 khakiPatch = half3(0.42h, 0.40h, 0.26h);
                    half3 charcoalArmor = lerp(half3(0.14h, 0.17h, 0.16h), half3(0.28h, 0.33h, 0.30h), shade);

                    if (isAccentPart)
                    {
                        outSrgb = (camoHash > 0.62) ? lerp(oliveDark, khakiPatch, shade) : lerp(oliveDark, oliveLight, shade);
                    }
                    else
                    {
                        outSrgb = (camoHash > 0.72) ? lerp(oliveDark, oliveLight, shade * 0.85h) : charcoalArmor;
                    }
                }
            }

            if (_WoundLevel > 0.5h && rawTex.a > 0.5h && !isOutline && !isBrightVisor && !isLightMetal)
            {
                float2 p = floor(float2((localPos.x + 0.5) * 64.0, localPos.y * 64.0));

                // 1) Torso vest wound (chest diagonal katana cut + kevlar tear + blood)
                bool inVestArea = !isSkin && (p.x >= 27.5 && p.x <= 35.5 && p.y >= 27.0 && p.y <= 38.5);
                // 2) Arm wound (1 small diagonal slash across trailing arm)
                bool inArmArea = (p.x >= 23.0 && p.x <= 27.0 && p.y >= 30.5 && p.y <= 35.5);
                // 3) Leg wound (1 diagonal cut across front thigh/shin)
                bool inLegArea = !isSkin && (p.x >= 32.5 && p.x <= 37.5 && p.y >= 13.0 && p.y <= 18.5);

                if (inVestArea)
                {
                    float d = (p.y - 33.0) + 1.05 * (p.x - 31.5);
                    bool isDrip = (abs(p.x - 32.0) < 0.6 && p.y >= 27.0 && p.y <= 30.0) ||
                                  (abs(p.x - 33.0) < 0.6 && p.y >= 27.0 && p.y <= 29.0);

                    if (abs(d) < 0.55)
                    {
                        outSrgb = half3(0.18h, 0.04h, 0.05h);
                    }
                    else if (d >= 0.55 && d < 1.35)
                    {
                        outSrgb = lerp(outSrgb, half3(0.70h, 0.66h, 0.56h), 0.78h);
                    }
                    else if (d <= -0.55 && d > -1.35)
                    {
                        outSrgb = half3(0.62h, 0.12h, 0.14h);
                    }
                    else if (isDrip)
                    {
                        outSrgb = lerp(outSrgb, half3(0.46h, 0.08h, 0.10h), 0.85h);
                    }
                    else
                    {
                        outSrgb *= half3(0.86h, 0.82h, 0.82h);
                    }
                }
                else if (inArmArea)
                {
                    float armD = (p.y - 33.0) + 0.90 * (p.x - 25.0);
                    if (abs(armD) < 0.52)
                    {
                        outSrgb = half3(0.20h, 0.04h, 0.05h);
                    }
                    else if (armD >= 0.52 && armD < 1.20 && !isSkin)
                    {
                        outSrgb = lerp(outSrgb, half3(0.66h, 0.62h, 0.54h), 0.68h);
                    }
                    else if (armD <= -0.52 && armD > -1.25)
                    {
                        outSrgb = half3(0.66h, 0.13h, 0.15h);
                    }
                }
                else if (inLegArea)
                {
                    float legD = (p.y - 15.8) - 0.85 * (p.x - 35.0);
                    if (abs(legD) < 0.52)
                    {
                        outSrgb = half3(0.18h, 0.04h, 0.05h);
                    }
                    else if (legD >= 0.52 && legD < 1.25)
                    {
                        outSrgb = lerp(outSrgb, half3(0.68h, 0.64h, 0.55h), 0.72h);
                    }
                    else if (legD <= -0.52 && legD > -1.25)
                    {
                        outSrgb = half3(0.62h, 0.12h, 0.14h);
                    }
                }
            }

            half3 linearRgb = pow(max(outSrgb, 0.0001h), 2.2h) * vertexTint.rgb;
            linearRgb = lerp(linearRgb, _FlashColor.rgb, saturate(_FlashColor.a));
            return half4(linearRgb, rawTex.a * vertexTint.a);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex LitVertex
            #pragma fragment EnemyLitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color : COLOR;
                float2 localPos : TEXCOORD7;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"

            Varyings LitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonLitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                o.localPos = input.positionOS.xy;
                return o;
            }

            half4 EnemyLitFragment(Varyings input) : SV_Target
            {
                const half4 rawTex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                const half4 main = ApplyEnemyOutfitPalette(rawTex, input.uv, input.color, input.localPos);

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

                return CombinedShapeLightShared(surfaceData, inputData);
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
                float4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
                half4 color : COLOR;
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
            #pragma fragment EnemyUnlitFragment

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
                float2 localPos : TEXCOORD7;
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
                o.localPos = input.positionOS.xy;
                return o;
            }

            half4 EnemyUnlitFragment(Varyings input) : SV_Target
            {
                half4 rawTex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                return ApplyEnemyOutfitPalette(rawTex, input.uv, input.color, input.localPos);
            }
            ENDHLSL
        }
    }
}
