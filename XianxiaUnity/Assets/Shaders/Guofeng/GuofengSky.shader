// 国风天空：宣纸色地平线渐变到淡青天顶；成块的卡通云（受光面暖白、背光面淡青灰）；
// 地平线上三层水墨远山，越远越淡，山脚化进雾里（留白）。
Shader "Xianxia/GuofengSky"
{
    Properties
    {
        _Zenith("天顶", Color) = (0.55,0.68,0.78,1)
        _Horizon("地平线", Color) = (0.92,0.9,0.84,1)
        _Ground("地平线以下", Color) = (0.82,0.82,0.78,1)
        _ZenithPow("渐变曲线", Range(0.2,3)) = 0.7
        _SunColor("太阳", Color) = (1,0.93,0.78,1)
        _SunSize("太阳大小", Range(0.0005,0.02)) = 0.003
        _CloudLit("云·受光", Color) = (0.98,0.97,0.93,1)
        _CloudShade("云·背光", Color) = (0.72,0.78,0.84,1)
        _CloudScale("云尺寸", Float) = 1.4
        _CloudCover("云量（越小越多）", Range(0,1)) = 0.52
        _CloudSpeed("云速", Float) = 0.004
        _CloudSoft("云边柔和", Range(0.01,0.3)) = 0.1
        _Mtn0("远山·近", Color) = (0.42,0.5,0.54,1)
        _Mtn1("远山·中", Color) = (0.58,0.65,0.68,1)
        _Mtn2("远山·远", Color) = (0.72,0.77,0.78,1)
        _MtnHeight("远山高度", Range(0,0.3)) = 0.09
        _MtnFade("山脚雾高", Range(0.005,0.2)) = 0.05
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "GuofengNoise.hlsl"

            half4 _Zenith, _Horizon, _Ground, _SunColor, _CloudLit, _CloudShade, _Mtn0, _Mtn1, _Mtn2;
            float _ZenithPow, _SunSize, _CloudScale, _CloudCover, _CloudSpeed, _CloudSoft, _MtnHeight, _MtnFade;

            struct A { float4 positionOS : POSITION; };
            struct V { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            V vert(A i)
            {
                V o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.dir = i.positionOS.xyz;
                return o;
            }

            // 一层远山：方位角上的起伏山脊（用圆周采样，360° 首尾相接）
            half Ridge(float3 d, float freq, float seed, float height)
            {
                float2 az = normalize(d.xz + 1e-5);
                float r = GfFbm(az * freq + seed, 5);
                float peak = pow(GfNoise(az * freq * 0.35 + seed * 3.1), 2.0);
                return height * (0.25 + 0.75 * r) * (0.5 + 1.1 * peak);
            }

            half3 Mountain(half3 col, float3 d, float freq, float seed, float hgt, half3 ink)
            {
                float top = Ridge(d, freq, seed, hgt);
                float y = d.y + 0.006;
                half inside = smoothstep(top + 0.0015, top - 0.0015, y);
                // 山体上浓下淡：山脚化进雾里
                half density = smoothstep(top - _MtnFade * (0.6 + top * 6), top, y);
                // 山脊上一笔深墨
                half ridgeLine = smoothstep(top - 0.006, top - 0.0005, y);
                half3 c = lerp(ink, ink * 0.75, ridgeLine * 0.6);
                return lerp(col, c, inside * (0.25 + 0.75 * density));
            }

            half4 frag(V i) : SV_Target
            {
                float3 d = normalize(i.dir);
                half3 col = d.y >= 0 ? lerp(_Horizon.rgb, _Zenith.rgb, pow(saturate(d.y), _ZenithPow))
                                     : lerp(_Horizon.rgb, _Ground.rgb, saturate(-d.y * 6));
                float3 s = _MainLightPosition.xyz;
                float sd = dot(d, s);
                col += _SunColor.rgb * (smoothstep(1 - _SunSize, 1 - _SunSize * 0.6, sd) * 1.5 + pow(saturate(sd), 48) * 0.25);

                if (d.y > 0)
                {
                    float2 uv = d.xz / (d.y + 0.12) * _CloudScale + _Time.y * _CloudSpeed;
                    float n = GfFbm(uv, 5);
                    float n2 = GfFbm(uv + s.xz * 0.06, 5);
                    half a = smoothstep(_CloudCover, _CloudCover + _CloudSoft, n) * smoothstep(0.04, 0.3, d.y);
                    half litSide = smoothstep(-0.01, 0.01, n - n2 + 0.02);
                    half3 cc = lerp(_CloudShade.rgb, _CloudLit.rgb, litSide);
                    col = lerp(col, cc, a * 0.92);
                }

                col = Mountain(col, d, 2.2, 31.7, _MtnHeight * 1.25, _Mtn2.rgb);
                col = Mountain(col, d, 3.1, 7.3, _MtnHeight * 0.9, _Mtn1.rgb);
                col = Mountain(col, d, 4.3, 3.9, _MtnHeight * 0.6, _Mtn0.rgb);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
