// 灵气丝：肉眼看到的灵气是丝丝缕缕的轻烟（「粒子」只是设定上的微观本质，画面上不画成一颗颗光点）
// 一条朝向镜头的带子：横向两边柔和淡出，中间几缕细丝随噪声左右摆动、沿长度时断时续，整体顺着丝的方向流动
// 顶点数据：位置 = 丝的中线点（两侧两个顶点同一位置）、法线 = 丝的走向、颜色（含透明度）；
//   uv0 = (沿丝的长度 米, 横向 0..1, 随机种子, 流速 米/秒)、uv1.x = 半宽；在顶点着色器里朝当前相机展开，哪个相机看都是正面
// 叠加混合，不写深度；_ZTest = Always 时透过身体可见（内视用）
Shader "Xianxia/QiSilk"
{
    Properties
    {
        _Intensity ("亮度", Float) = 1.6
        _Freq ("纹理密度（每米）", Float) = 4
        _Fibers ("丝数", Float) = 4
        _Haze ("烟雾底子", Range(0, 1)) = 0.35
        _Near ("贴近镜头淡出：起点 米, 渐变 米", Vector) = (1, 3, 0, 0)
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("深度测试", Float) = 4
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Silk"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            ZTest [_ZTest]
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half _Intensity, _Freq, _Fibers, _Haze, _ZTest;
                float4 _Near;
            CBUFFER_END
            struct A { float4 pos : POSITION; float3 tan : NORMAL; half4 col : COLOR; float4 uv : TEXCOORD0; float2 hw : TEXCOORD1; };
            struct V { float4 pos : SV_POSITION; half4 col : COLOR; float4 uv : TEXCOORD0; float near : TEXCOORD1; };

            V vert(A i)
            {
                V o;
                float3 wp = TransformObjectToWorld(i.pos.xyz);
                float3 tw = TransformObjectToWorldDir(i.tan);
                float3 toCam = GetCameraPositionWS() - wp;
                o.near = saturate((length(toCam) - _Near.x) / max(1e-3, _Near.y));   // 贴着镜头的烟缕淡掉，免得糊满屏幕
                float3 side = cross(tw, toCam);
                float l = length(side);
                side = l > 1e-5 ? side / l : UNITY_MATRIX_V[0].xyz;
                wp += side * ((i.uv.y * 2 - 1) * i.hw.x);
                o.pos = TransformWorldToHClip(wp);
                o.col = i.col;
                o.uv = i.uv;
                return o;
            }

            float h1(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float vn(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(h1(i), h1(i + float2(1, 0)), f.x), lerp(h1(i + float2(0, 1)), h1(i + float2(1, 1)), f.x), f.y);
            }

            half4 frag(V i) : SV_Target
            {
                float s = i.uv.x, v = i.uv.y, seed = i.uv.z, flow = i.uv.w;
                float t = (s - _Time.y * flow) * _Freq;                  // 纹理随丝流动
                // 细丝横向摆动：低频噪声扭一扭横坐标
                float w = v + (vn(float2(t * 0.35, seed * 17.3)) - 0.5) * 0.5 + (vn(float2(t * 1.1 + 7.7, seed * 5.1)) - 0.5) * 0.18;
                float tri = abs(frac(w * _Fibers + seed) - 0.5) * 2;       // 1 在丝与丝之间，0 在丝的正中
                float fib = pow(saturate(1 - tri), 6);
                // 沿长度时断时续
                float brk = smoothstep(0.15, 0.8, vn(float2(t * 0.9 + 3.1, floor(w * _Fibers) * 3.7 + seed * 2.3)));
                float edge = sin(saturate(v) * PI);
                edge *= edge;                                             // 两边柔和淡出
                float a = i.col.a * i.near * edge * (_Haze * (0.6 + 0.4 * vn(float2(t * 0.5, seed))) + (1 - _Haze) * fib * brk);
                half3 c = i.col.rgb * _Intensity * (0.85 + 0.5 * fib * brk);
                return half4(c, saturate(a));
            }
            ENDHLSL
        }
    }
}
