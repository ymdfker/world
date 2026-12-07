// 青绿山水地形：不直接用照片贴图的颜色，而是按地表层（草/岩/雪/土）和海拔上"颜料"——
// 山脚赭石、山腰石绿、峰顶石青，积雪留白；照片贴图只取明暗当作笔触纹理。灵脉附近透出五行颜色。
// 地形一共 9 层：_Control（第 0–3 层，地形自己传）+ _Ctrl1（4–7 层）+ _Ctrl2（第 8 层），后两张由编辑器菜单填进材质。
Shader "Xianxia/ToonTerrain"
{
    Properties
    {
        [HideInInspector] _Control("Control", 2D) = "red" {}
        [HideInInspector] _Splat0("L0", 2D) = "grey" {}
        [HideInInspector] _Splat1("L1", 2D) = "grey" {}
        [HideInInspector] _Splat2("L2", 2D) = "grey" {}
        [HideInInspector] _Splat3("L3", 2D) = "grey" {}
        _Ctrl1("五行层 1", 2D) = "black" {}
        _Ctrl2("五行层 2", 2D) = "black" {}
        _GrassLow("草地·平地（淡赭）", Color) = (0.78,0.76,0.55,1)
        _GrassMid("草地·山腰（石绿）", Color) = (0.47,0.66,0.45,1)
        _GrassHigh("草地·峰顶（石青）", Color) = (0.25,0.5,0.58,1)
        _Patch("色块斑驳", Range(0,1)) = 0.35
        _RockLow("山石·山脚（赭石）", Color) = (0.62,0.5,0.36,1)
        _RockHigh("山石·峰顶（石青）", Color) = (0.27,0.45,0.55,1)
        _Snow("积雪", Color) = (0.93,0.92,0.88,1)
        _Dirt("泥土", Color) = (0.66,0.56,0.42,1)
        _E0("金", Color) = (0.95,0.9,0.7,1)
        _E1("木", Color) = (0.35,0.9,0.35,1)
        _E2("水", Color) = (0.3,0.6,1,1)
        _E3("火", Color) = (1,0.38,0.2,1)
        _E4("土", Color) = (0.85,0.65,0.3,1)
        _QiTint("灵气染色", Range(0,1)) = 0.55
        _QiGlow("灵气微光", Range(0,1)) = 0.12
        _HeightLow("海拔·低", Float) = 0
        _HeightHigh("海拔·高", Float) = 300
        _Detail("笔触纹理强度", Range(0,1)) = 0.45
        _DetailBias("笔触模糊", Range(0,6)) = 1.5
        _ShadeColor("暗部颜色", Color) = (0.6,0.66,0.82,1)
        _ShadeStep("明暗分界", Range(-1,1)) = 0.12
        _ShadeSoft("分界柔和", Range(0.001,0.5)) = 0.08
        _AmbientK("环境光", Range(0,1)) = 0.3
    }

    SubShader
    {
        Tags { "Queue"="Geometry-100" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "TerrainCompatible"="True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _Control_ST, _Control_TexelSize, _Splat0_ST, _Splat1_ST, _Splat2_ST, _Splat3_ST;
            half4 _GrassLow, _GrassMid, _GrassHigh, _RockLow, _RockHigh, _Snow, _Dirt, _E0, _E1, _E2, _E3, _E4, _ShadeColor;
            half _Patch, _QiTint, _QiGlow, _Detail, _DetailBias, _ShadeStep, _ShadeSoft, _AmbientK;
            float _HeightLow, _HeightHigh;
        CBUFFER_END
        struct TAttr { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "GuofengNoise.hlsl"

            TEXTURE2D(_Control); SAMPLER(sampler_Control);
            TEXTURE2D(_Ctrl1); TEXTURE2D(_Ctrl2);
            TEXTURE2D(_Splat0); SAMPLER(sampler_Splat0);
            TEXTURE2D(_Splat1); TEXTURE2D(_Splat2); TEXTURE2D(_Splat3);

            struct V
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            V vert(TAttr i)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                o.uv = i.uv;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half Lum(half3 c) { return dot(c, half3(0.3, 0.59, 0.11)); }

            // 笔触纹理：贴图明暗相对它自身平均亮度的起伏
            half Stroke(TEXTURE2D_PARAM(t, s), float2 uv, half amt)
            {
                half a = Lum(SAMPLE_TEXTURE2D_BIAS(t, s, uv, _DetailBias).rgb);
                half m = Lum(SAMPLE_TEXTURE2D_LOD(t, s, uv, 11).rgb);
                return lerp(1, clamp(a / max(m, 0.02), 0.5, 1.5), amt);
            }

            half4 frag(V i) : SV_Target
            {
                float2 cuv = (i.uv * (_Control_TexelSize.zw - 1.0) + 0.5) * _Control_TexelSize.xy;
                half4 c0 = SAMPLE_TEXTURE2D(_Control, sampler_Control, cuv);
                half4 c1 = SAMPLE_TEXTURE2D(_Ctrl1, sampler_Control, cuv);
                half c2 = SAMPLE_TEXTURE2D(_Ctrl2, sampler_Control, cuv).r;
                float3 n = normalize(i.normalWS);

                // 山势：海拔越高、坡越陡，越往石绿、石青走；大块斑驳让颜色不死板
                float h = saturate((i.positionWS.y - _HeightLow) / max(1, _HeightHigh - _HeightLow));
                float slope = 1 - n.y;
                float patch = (GfFbm(i.positionWS.xz / 140.0, 3) - 0.5) * _Patch;
                float mtn = saturate(smoothstep(0.0, 0.75, h) + smoothstep(0.12, 0.5, slope) * 0.45 + patch);
                half amt = _Detail * (0.5 + smoothstep(0.25, 0.55, slope) * 1.5);   // 只有真正的陡坡（山崖）皴擦笔触才加重
                half3 grass = lerp(_GrassLow.rgb, _GrassMid.rgb, smoothstep(0.0, 0.5, mtn));
                grass = lerp(grass, _GrassHigh.rgb, smoothstep(0.5, 1.0, mtn));
                grass *= Stroke(TEXTURE2D_ARGS(_Splat0, sampler_Splat0), i.uv * _Splat0_ST.xy + _Splat0_ST.zw, amt);
                half3 rock = lerp(_RockLow.rgb, _RockHigh.rgb, smoothstep(0.1, 0.8, mtn)) * Stroke(TEXTURE2D_ARGS(_Splat1, sampler_Splat0), i.uv * _Splat1_ST.xy + _Splat1_ST.zw, amt);
                half3 snow = _Snow.rgb * Stroke(TEXTURE2D_ARGS(_Splat2, sampler_Splat0), i.uv * _Splat2_ST.xy + _Splat2_ST.zw, amt * 0.4);
                half3 dirt = _Dirt.rgb * Stroke(TEXTURE2D_ARGS(_Splat3, sampler_Splat0), i.uv * _Splat3_ST.xy + _Splat3_ST.zw, amt);

                half qi = saturate(c1.r + c1.g + c1.b + c1.a + c2);
                half3 qiCol = _E0.rgb * c1.r + _E1.rgb * c1.g + _E2.rgb * c1.b + _E3.rgb * c1.a + _E4.rgb * c2;
                half baseW = max(1e-3, c0.r + c0.g + c0.b + c0.a);
                half3 baseCol = (grass * c0.r + rock * c0.g + snow * c0.b + dirt * c0.a) / baseW;
                // 灵脉处：底色仍是草地，叠上五行颜色
                half3 albedo = baseCol * (1 - qi) + (grass * qi * (1 - _QiTint) + qiCol * _QiTint);

                Light L = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half lit = smoothstep(_ShadeStep - _ShadeSoft, _ShadeStep + _ShadeSoft, dot(n, L.direction));
                lit = min(lit, smoothstep(0.3, 0.7, L.shadowAttenuation));
                half3 col = albedo * lerp(_ShadeColor.rgb, 1, lit) * L.color;
                col += albedo * SampleSH(n) * _AmbientK;
                col += qiCol * _QiGlow;
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            float4 vert(TAttr i) : SV_POSITION
            {
                float3 p = TransformObjectToWorld(i.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(i.normalOS);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection)));
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert(TAttr i) : SV_POSITION { return TransformObjectToHClip(i.positionOS.xyz); }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct V { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            V vert(TAttr i) { V o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(i.normalOS); return o; }
            half4 frag(V i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }
    }
    FallBack Off
}
