// 国风画面共用的噪声函数（云、远山、纸纹、笔触抖动）
#ifndef XIANXIA_GUOFENG_NOISE
#define XIANXIA_GUOFENG_NOISE

float GfHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float GfNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = GfHash(i), b = GfHash(i + float2(1, 0)), c = GfHash(i + float2(0, 1)), d = GfHash(i + float2(1, 1));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float GfFbm(float2 p, int octaves)
{
    float s = 0, a = 0.5;
    for (int i = 0; i < octaves; i++) { s += a * GfNoise(p); p = p * 2.03 + 17.17; a *= 0.5; }
    return s;
}

#endif
