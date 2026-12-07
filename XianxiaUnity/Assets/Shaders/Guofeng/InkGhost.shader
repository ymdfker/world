// 内视时的身体：中心几乎透明、边缘一圈淡墨（菲涅尔），不写深度，不挡后面的窍穴光点
Shader "Xianxia/InkGhost"
{
    Properties
    {
        _Color ("墨色", Color) = (0.62, 0.68, 0.8, 1)
        _Rim ("边缘浓度", Range(0, 1)) = 0.55
        _Core ("中心浓度", Range(0, 1)) = 0.04
        _Power ("边缘收紧", Range(0.5, 6)) = 2.2
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Ghost"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color; half _Rim, _Core, _Power;
            CBUFFER_END
            struct A { float4 pos : POSITION; float3 n : NORMAL; };
            struct V { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 v : TEXCOORD1; };
            V vert(A i)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(i.pos.xyz);
                o.pos = p.positionCS;
                o.n = TransformObjectToWorldNormal(i.n);
                o.v = GetWorldSpaceViewDir(p.positionWS);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half f = 1 - saturate(dot(normalize(i.n), normalize(i.v)));
                return half4(_Color.rgb, lerp(_Core, _Rim, pow(f, _Power)));
            }
            ENDHLSL
        }
    }
}
