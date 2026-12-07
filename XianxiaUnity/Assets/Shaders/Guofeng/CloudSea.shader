// 云海：一大片缓慢流动的云层（两层噪声反向漂移），受光面暖白、背光面淡青；
// 和地面相交处按深度柔化，远处淡出，避免硬边。
Shader "Xianxia/CloudSea"
{
    Properties
    {
        _Lit("受光", Color) = (0.97,0.96,0.92,1)
        _Shade("背光", Color) = (0.7,0.76,0.83,1)
        _Scale("云团尺寸（越小越大）", Float) = 0.006
        _Cover("云量（越小越满）", Range(0,1)) = 0.38
        _Soft("云边柔和", Range(0.01,0.5)) = 0.14
        _Speed("流速", Float) = 0.6
        _DepthFade("贴地柔化（米）", Float) = 25
        _FarFade("远处淡出（米）", Float) = 4000
        _Opacity("不透明度", Range(0,1)) = 0.95
        _Hole("中间留空（xmin zmin xmax zmax）", Vector) = (0,0,0,0)
        _HoleSoft("留空边缘（米）", Float) = 250
    }
    SubShader
    {
        Tags { "Queue"="Transparent-50" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            Name "CloudSea"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "GuofengNoise.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Lit, _Shade;
                float4 _Hole;
                float _Scale, _Cover, _Soft, _Speed, _DepthFade, _FarFade, _Opacity, _HoleSoft;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float4 screen : TEXCOORD1; };

            V vert(A i)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.screen = ComputeScreenPos(p.positionCS);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                float t = _Time.y * _Speed;
                float2 p = i.positionWS.xz * _Scale;
                float n = GfFbm(p + float2(t, t * 0.4) * 0.05, 5) * 0.65 + GfFbm(p * 2.3 - float2(t * 0.7, -t) * 0.05, 4) * 0.35;
                half a = smoothstep(_Cover, _Cover + _Soft, n);
                // 受光：朝太阳一侧的云团边更亮
                float3 s = _MainLightPosition.xyz;
                float n2 = GfFbm(p + float2(t, t * 0.4) * 0.05 - s.xz * 0.08, 5) * 0.65 + GfFbm(p * 2.3 - float2(t * 0.7, -t) * 0.05, 4) * 0.35;
                half litSide = smoothstep(-0.015, 0.015, n - n2 + 0.01);
                half3 col = lerp(_Shade.rgb, _Lit.rgb, litSide) * lerp(1, _MainLightColor.rgb, 0.3);

                float2 suv = i.screen.xy / i.screen.w;
                float sceneZ = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                float myZ = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                a *= saturate((sceneZ - myZ) / _DepthFade);
                float dist = distance(i.positionWS, _WorldSpaceCameraPos);
                a *= 1 - smoothstep(_FarFade * 0.6, _FarFade, dist);
                a *= saturate(dist / 30);   // 镜头钻进云里时不糊一脸
                // 可玩的盆地上方不铺云：离留空矩形越远云越满
                float2 q = i.positionWS.xz;
                float2 outside = max(_Hole.xy - q, q - _Hole.zw);
                a *= smoothstep(0, _HoleSoft, max(outside.x, outside.y));
                return half4(col, a * _Opacity);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
