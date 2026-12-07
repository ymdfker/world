// 灵气光点（粒子用）：叠加发光的柔和圆点，中心一点亮芯；颜色来自粒子顶点色 × 强度（超过 1 会被泛光放大）。
// _ZTest = Always 时可以透过身体看到（打坐"内视"窍穴、周天运行用）。
// 在水墨后处理之后才画（透明队列），不会被雾、色阶吃掉。
Shader "Xianxia/QiGlow"
{
    Properties
    {
        _Intensity("强度", Range(0,8)) = 2
        _Core("亮芯", Range(0,1)) = 0.5
        _Soft("边缘柔和", Range(0.5,4)) = 2
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest("深度测试", Float) = 4
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Blend SrcAlpha One
        ZWrite Off
        ZTest [_ZTest]
        Cull Off
        Pass
        {
            Name "QiGlow"
            Tags { "LightMode"="SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Intensity, _Core, _Soft, _ZTest;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            V vert(A i)
            {
                V o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.color = i.color;
                o.uv = i.uv;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                float r = length(i.uv * 2 - 1);
                half glow = pow(saturate(1 - r), _Soft);
                half core = smoothstep(0.35, 0.0, r) * _Core;
                half3 c = i.color.rgb * _Intensity * glow + core * _Intensity * 0.6;
                return half4(c, saturate(glow + core) * i.color.a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
