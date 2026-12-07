// 卡通光照（角色、石头、道具）：明暗两色硬分界 + 冷色阴影 + 轮廓光；贴图细节可以"压平"成色块。
// 属性名和 URP/Lit 一样（_BaseMap/_BaseColor/_Cutoff/_AlphaClip），直接换 Shader 不丢贴图，换回 Lit 也不丢。
Shader "Xianxia/Toon"
{
    Properties
    {
        [MainTexture] _BaseMap("贴图", 2D) = "white" {}
        [MainColor] _BaseColor("颜色", Color) = (1,1,1,1)
        _Cutoff("透明裁剪阈值", Range(0,1)) = 0.5
        [Toggle(_ALPHATEST_ON)] _AlphaClip("透明裁剪", Float) = 0
        _ShadeColor("暗部颜色", Color) = (0.62,0.66,0.8,1)
        _ShadeStep("明暗分界", Range(-1,1)) = 0.05
        _ShadeSoft("分界柔和", Range(0.001,0.5)) = 0.04
        _Flatten("贴图压平", Range(0,1)) = 0.4
        _FlattenMip("压平程度", Range(0,10)) = 5
        _AmbientK("环境光", Range(0,1)) = 0.35
        _RimColor("轮廓光颜色", Color) = (1,0.96,0.88,1)
        _RimPower("轮廓光宽度", Range(1,10)) = 4
        _RimStrength("轮廓光强度", Range(0,1)) = 0.2
        [HDR] _EmissionColor("自发光", Color) = (0,0,0,1)
        _TexColor("贴图颜色占比", Range(0,1)) = 1
        _Wind("风摆幅度", Range(0,0.5)) = 0
        _FadeEnd("远处缩进地面（米，0 关）", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("剔除", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "UniversalMaterialType"="Unlit" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor, _ShadeColor, _RimColor, _EmissionColor;
            half _Cutoff, _ShadeStep, _ShadeSoft, _Flatten, _FlattenMip, _AmbientK, _RimPower, _RimStrength, _AlphaClip, _Cull, _TexColor, _Wind;
            float _FadeEnd;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

        struct ToonAttr { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

        // 草木随风摆（越高摆得越多）、远处缩进地面（代替突然消失）
        float3 ToonDeform(float3 positionOS)
        {
            float3 wp = TransformObjectToWorld(float3(0, 0, 0));
            if (_FadeEnd > 0)
            {
                float dist = distance(wp, _WorldSpaceCameraPos);
                positionOS *= 1 - smoothstep(_FadeEnd * 0.4, _FadeEnd, dist);   // 整株缩小（只压扁会平铺在地上显出浅色斑）
            }
            if (_Wind > 0)
            {
                float t = _Time.y * 1.8 + wp.x * 0.21 + wp.z * 0.17;
                float sway = (sin(t) * 0.7 + sin(t * 2.3 + 1.7) * 0.3) * _Wind * max(0, positionOS.y);
                positionOS.xz += float2(sway, sway * 0.6);
            }
            return positionOS;
        }

        void ToonClip(float2 uv)
        {
            #ifdef _ALPHATEST_ON
            clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * _BaseColor.a - _Cutoff);
            #endif
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct V
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                half fog : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            V vert(ToonAttr i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                VertexPositionInputs p = GetVertexPositionInputs(ToonDeform(i.positionOS.xyz));
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                #ifdef _ALPHATEST_ON
                clip(tex.a * _BaseColor.a - _Cutoff);
                #endif
                half3 flat = SAMPLE_TEXTURE2D_LOD(_BaseMap, sampler_BaseMap, i.uv, _FlattenMip).rgb;
                half3 albedo = lerp(1, lerp(tex.rgb, flat, _Flatten), _TexColor) * _BaseColor.rgb;

                float3 n = normalize(i.normalWS);
                if (!front) n = -n;
                Light L = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half ndl = dot(n, L.direction);
                half lit = smoothstep(_ShadeStep - _ShadeSoft, _ShadeStep + _ShadeSoft, ndl);
                lit = min(lit, smoothstep(0.35, 0.65, L.shadowAttenuation));

                half3 col = albedo * lerp(_ShadeColor.rgb, 1, lit) * L.color;
                col += albedo * SampleSH(n) * _AmbientK;
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                half rim = pow(1 - saturate(dot(n, v)), _RimPower) * _RimStrength * (0.4 + 0.6 * lit);
                col += _RimColor.rgb * rim;
                col += _EmissionColor.rgb;
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            V vert(ToonAttr i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                float3 p = TransformObjectToWorld(ToonDeform(i.positionOS.xyz));
                float3 n = TransformObjectToWorldNormal(i.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 ld = normalize(_LightPosition - p);
                #else
                float3 ld = _LightDirection;
                #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p, n, ld)));
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }
            half4 frag(V i) : SV_Target { ToonClip(i.uv); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            V vert(ToonAttr i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                o.positionCS = TransformObjectToHClip(ToonDeform(i.positionOS.xyz));
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }
            half frag(V i) : SV_Target { ToonClip(i.uv); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
            V vert(ToonAttr i)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                o.positionCS = TransformObjectToHClip(ToonDeform(i.positionOS.xyz));
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = TRANSFORM_TEX(i.uv, _BaseMap);
                return o;
            }
            half4 frag(V i) : SV_Target { ToonClip(i.uv); return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
