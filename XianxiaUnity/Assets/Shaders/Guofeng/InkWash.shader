// 水墨后处理（全屏）：
//   1. 墨线：按深度找轮廓（物体边缘）和折线（山棱、石棱），近处粗、远处细淡，线条带一点手绘抖动
//   2. 色阶：亮度压成几档，让树、草、石头的明暗也变成卡通色块
//   3. 调色：略降饱和、偏暖，暗部不是死黑而是墨青
//   4. 远景：先褪成黛青色（远山），再化进宣纸色的雾里（留白），低处雾更浓
//   5. 宣纸纹理和四周淡淡的晕染
// 由 URP 自带的"全屏渲染特性"在后期处理之前调用，_BlitTexture 是当前画面。
Shader "Xianxia/InkWash"
{
    Properties
    {
        _InkColor("墨色", Color) = (0.13,0.15,0.17,1)
        _InkShadow("暗部墨青", Color) = (0.2,0.27,0.32,1)
        _ShadowLift("暗部提亮", Range(0,1)) = 0.25
        _LineWidth("线宽（像素）", Range(0.5,4)) = 1.4
        _LineStrength("线条浓度", Range(0,1)) = 0.8
        _DepthThresh("轮廓灵敏度", Range(0.005,0.5)) = 0.05
        _CreaseThresh("折线灵敏度", Range(0.0005,0.05)) = 0.004
        _CreaseStrength("折线浓度", Range(0,1)) = 0.55
        _LineFadeStart("线条开始变淡（米）", Float) = 60
        _LineFadeEnd("线条最淡（米）", Float) = 700
        _Wobble("手绘抖动", Range(0,2)) = 0.7
        _Bands("色阶档数", Range(2,8)) = 4
        _BandSoft("色阶过渡", Range(0.01,0.5)) = 0.12
        _Posterize("色阶强度", Range(0,1)) = 0.55
        _Desat("降饱和", Range(0,1)) = 0.12
        _Warm("偏暖", Range(-0.2,0.2)) = 0.03
        _FarInk("远景黛色", Color) = (0.42,0.52,0.56,1)
        _FarInkStart("远景开始（米）", Float) = 180
        _FarInkEnd("远景完全（米）", Float) = 1100
        _FarInkAmt("远景褪色", Range(0,1)) = 0.6
        _MistColor("雾（宣纸色）", Color) = (0.9,0.89,0.84,1)
        _MistStart("雾起（米）", Float) = 60
        _MistDensity("雾浓度", Float) = 0.0011
        _MistBase("雾底海拔", Float) = 0
        _MistHeightFalloff("雾随高度变淡", Float) = 0.006
        _MistMax("雾最大浓度", Range(0,1)) = 0.92
        _Grain("宣纸纹理", Range(0,0.3)) = 0.05
        _Vignette("四周晕染", Range(0,1)) = 0.35
        _VignetteColor("晕染颜色", Color) = (0.78,0.72,0.6,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off
        Pass
        {
            Name "InkWash"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "GuofengNoise.hlsl"

            half4 _InkColor, _InkShadow, _FarInk, _MistColor, _VignetteColor;
            float _ShadowLift, _LineWidth, _LineStrength, _DepthThresh, _CreaseThresh, _CreaseStrength, _LineFadeStart, _LineFadeEnd, _Wobble;
            float _Bands, _BandSoft, _Posterize, _Desat, _Warm, _FarInkStart, _FarInkEnd, _FarInkAmt;
            float _MistStart, _MistDensity, _MistBase, _MistHeightFalloff, _MistMax, _Grain, _Vignette;

            static const half3 kLum = half3(0.2126, 0.7152, 0.0722);

            bool IsSky(float raw)
            {
                #if UNITY_REVERSED_Z
                return raw <= 1e-6;
                #else
                return raw >= 1 - 1e-6;
                #endif
            }

            float Eye(float2 uv) { return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams); }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half3 c = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
                float raw = SampleSceneDepth(uv);
                bool sky = IsSky(raw);
                float d = LinearEyeDepth(raw, _ZBufferParams);
                float2 res = _ScreenParams.xy;
                float2 px = 1.0 / res;

                // ---- 墨线 ----
                float2 wob = (float2(GfNoise(uv * res / 37.0), GfNoise(uv * res / 41.0 + 9.1)) - 0.5) * 2.0 * _Wobble * px;
                float w = _LineWidth * lerp(1.5, 0.8, saturate(d / 150.0));
                // 采样点对齐到深度图像素中心、左右等距（深度图是点采样，偏移不是整像素会左右不等，平地斜看时会误判成线）
                float2 dpx = _CameraDepthTexture_TexelSize.xy;
                float2 uv2 = (floor((uv + wob) * _CameraDepthTexture_TexelSize.zw) + 0.5) * dpx;
                float n = max(1.0, round(w));
                float2 ox = float2(n * dpx.x, 0), oy = float2(0, n * dpx.y);
                float d0 = Eye(uv2);
                float d1 = Eye(uv2 + ox), d2 = Eye(uv2 - ox), d3 = Eye(uv2 + oy), d4 = Eye(uv2 - oy);
                // 1/深度 在任何平面上都随屏幕位置线性变化，所以用二阶差分判断，平地再怎么斜看都是 0：
                //   正值 = 中心比两侧"该有的位置"更近 → 物体轮廓（只描近处一侧，线落在物体上）
                //   绝对值 = 有棱（山棱、石棱、屋檐）
                float i0 = 1.0 / d0;
                float sx = (2.0 * i0 - 1.0 / d1 - 1.0 / d2) / i0;
                float sy = (2.0 * i0 - 1.0 / d3 - 1.0 / d4) / i0;
                float eDepth = smoothstep(_DepthThresh, _DepthThresh * 2.5, max(sx, sy));
                float eCrease = smoothstep(_CreaseThresh, _CreaseThresh * 3.0, abs(sx) + abs(sy)) * _CreaseStrength;
                float edge = saturate(max(eDepth, eCrease));
                if (IsSky(SampleSceneDepth(uv2))) edge = 0;
                edge *= 1.0 - 0.85 * smoothstep(_LineFadeStart, _LineFadeEnd, d0);
                // 墨色浓淡不匀（干笔飞白）
                edge *= lerp(0.65, 1.0, GfNoise(uv * res / 6.0));

                if (!sky)
                {
                    // ---- 色阶 ----
                    half L = dot(c, kLum);
                    float q = L * _Bands;
                    float fq = floor(q);
                    float Lq = (fq + smoothstep(0.5 - _BandSoft, 0.5 + _BandSoft, q - fq)) / _Bands;
                    c = lerp(c, c * (Lq / max(L, 1e-4)), _Posterize);

                    // ---- 远景褪成黛青 ----
                    float fi = smoothstep(_FarInkStart, _FarInkEnd, d) * _FarInkAmt;
                    c = lerp(c, dot(c, kLum) * _FarInk.rgb * 1.7, fi);

                    // ---- 雾（留白）：低处浓、高处淡 ----
                    float3 wp = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                    float dist = distance(wp, _WorldSpaceCameraPos);
                    float hf = exp(-max(0, wp.y - _MistBase) * _MistHeightFalloff);
                    float fog = 1 - exp(-max(0, dist - _MistStart) * _MistDensity * (0.3 + 0.7 * hf));
                    fog = saturate(fog) * _MistMax;
                    c = lerp(c, _MistColor.rgb, fog);
                    edge *= 1 - fog;
                }

                // ---- 调色 ----
                half Lc = dot(c, kLum);
                c = lerp(c, Lc.xxx, _Desat);
                c *= 1 + _Warm * half3(1, 0.2, -1);
                c += _InkShadow.rgb * _ShadowLift * saturate(1 - Lc * 2.2);

                // ---- 墨线叠上去 ----
                c = lerp(c, _InkColor.rgb, edge * _LineStrength);

                // ---- 宣纸纹理、四周晕染 ----
                float grain = GfNoise(uv * res / 2.2) * 0.5 + GfNoise(uv * res / 9.0) * 0.3 + GfNoise(float2(uv.x * res.x / 1.5, uv.y * res.y / 28.0)) * 0.2;
                c *= 1 - _Grain * (grain - 0.5) * 2.0;
                float2 vv = (uv - 0.5) * float2(1.0, 0.85);
                float vig = smoothstep(0.32, 0.8, length(vv));
                c = lerp(c, c * _VignetteColor.rgb, vig * _Vignette);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
