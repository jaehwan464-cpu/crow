Shader "Crow/2D/DashAfterimage"
{
    Properties
    {
        [PerRendererData] _MainTex("Diffuse", 2D) = "white" {}
        _BodyColor("Afterimage Silhouette Color", Color) = (0.15, 0.90, 1.0, 1.0)
        _CoreColor("Visor & Blade Highlight Color", Color) = (0.85, 1.0, 1.0, 1.0)
        _GlowBoost("Glow Multiplier", Range(0.5, 4.0)) = 1.05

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
        ZWrite Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            half4 _BodyColor;
            half4 _CoreColor;
            half _GlowBoost;
        CBUFFER_END

        half4 ComputeAfterimageSample(half4 rawTex, half4 vertexTint)
        {
            if (rawTex.a <= 0.001h)
            {
                return half4(0, 0, 0, 0);
            }

            half3 srgb = pow(max(rawTex.rgb, 0.0001h), 1.0h / 2.2h);
            half luma = max(srgb.r, max(srgb.g, srgb.b));
            half chroma = min(srgb.g - srgb.r, srgb.b - srgb.r);

            // Preserve suit fold contrast cleanly while lifting dark suit pixels subtly for translucent readability
            half bodyShade = lerp(0.58h, 1.00h, saturate(luma * 1.35h));
            half3 silhouetteRgb = _BodyColor.rgb * _GlowBoost * bodyShade;

            // Visor, glowing blade, and bright silver tie/rim accents stand out cleanly
            half coreMask = saturate(max((luma - 0.38h) * 2.1h, (chroma - 0.08h) * 4.5h));
            half3 coreRgb = _CoreColor.rgb * (_GlowBoost * 1.15h);

            half3 finalRgb = lerp(silhouetteRgb, coreRgb, coreMask);
            return half4(finalRgb, rawTex.a * vertexTint.a);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex AfterimageLitPosVertex
            #pragma fragment AfterimageFragment

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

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

            Varyings AfterimageLitPosVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonUnlitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 AfterimageFragment(Varyings input) : SV_Target
            {
                half4 rawTex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                return ComputeAfterimageSample(rawTex, input.color);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" "Queue"="Transparent" "RenderType"="Transparent"}

            HLSLPROGRAM
            #pragma vertex AfterimageFwdVertex
            #pragma fragment AfterimageFwdFragment

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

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

            Varyings AfterimageFwdVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonUnlitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 AfterimageFwdFragment(Varyings input) : SV_Target
            {
                half4 rawTex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                return ComputeAfterimageSample(rawTex, input.color);
            }
            ENDHLSL
        }
    }
}
