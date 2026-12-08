// 噪声：坐标哈希、梯度噪声（Perlin）、分形叠加（fBm）、脊状噪声。全是「种子 + 坐标」的纯函数：
// 任何区块单独生成都与整体一致，与生成顺序无关。纯 C#，不依赖 Unity。
using System;

namespace Xianxia.Rules
{
    public static class Noise
    {
        public static uint Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B1u ^ (uint)x * 0x85EBCA6Bu ^ (uint)y * 0xC2B2AE35u;
                h ^= h >> 16; h *= 0x7FEB352Du; h ^= h >> 15; h *= 0x846CA68Bu; h ^= h >> 16;
                return h;
            }
        }
        public static float Rand01(int x, int y, int seed) => Hash(x, y, seed) / 4294967296f;

        static float Grad(int ix, int iy, int seed, float dx, float dy)
        {
            float a = (Hash(ix, iy, seed) & 1023) / 1024f * 6.2831853f;
            return dx * MathF.Cos(a) + dy * MathF.Sin(a);
        }
        static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);

        // 约在 [-0.71, 0.71]
        public static float Perlin(float x, float y, int seed)
        {
            int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
            float fx = x - x0, fy = y - y0, u = Fade(fx), v = Fade(fy);
            float a = Grad(x0, y0, seed, fx, fy), b = Grad(x0 + 1, y0, seed, fx - 1, fy);
            float c = Grad(x0, y0 + 1, seed, fx, fy - 1), d = Grad(x0 + 1, y0 + 1, seed, fx - 1, fy - 1);
            float ab = a + (b - a) * u, cd = c + (d - c) * u;
            return ab + (cd - ab) * v;
        }

        // 分形叠加，归一到约 [-0.71, 0.71]
        public static float Fbm(float x, float y, int seed, int octaves)
        {
            float s = 0, amp = 1, f = 1, norm = 0;
            for (int i = 0; i < octaves; i++) { s += amp * Perlin(x * f, y * f, seed + i * 1013); norm += amp; amp *= 0.5f; f *= 2; }
            return s / norm;
        }

        // 脊状：山脊处接近 1，[0, 1]
        public static float Ridged(float x, float y, int seed, int octaves)
        {
            float s = 0, amp = 1, f = 1, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                float r = 1 - Math.Min(1, MathF.Abs(Perlin(x * f, y * f, seed + i * 7919)) / 0.71f);
                s += amp * r * r; norm += amp; amp *= 0.5f; f *= 2;
            }
            return s / norm;
        }
    }
}
