// 开天结果存档：地形、气候、水、灵气空跑完的状态整份存成文件，下次同一种子、同一尺寸、同一版规则直接读回，省掉一两分钟。
//   存的是这几个对象里所有数值字段（按字段名对上），规则代码一改，调用方给的指纹就变，旧档自动作废。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Xianxia.Rules
{
    public static class WorldCache
    {
        const int Magic = 0x58585744;   // "XXWD"（地形改多噪声后换代，旧档作废）
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static IEnumerable<FieldInfo> Fields(object o) => o.GetType().GetFields(All)
            .Where(f => f.FieldType == typeof(float[]) || f.FieldType == typeof(int[]) || f.FieldType == typeof(double) || f.FieldType == typeof(double[])
                     || f.FieldType == typeof(float[][]) || f.FieldType == typeof(RockKind[]))
            .OrderBy(f => f.Name, StringComparer.Ordinal);

        // 代码一改（重新编译）旧档就作废：防止调地形参数后还读旧档
        static readonly string Build = typeof(WorldCache).Assembly.ManifestModule.ModuleVersionId.ToString();

        static object[] Parts(WorldField w) => new object[] { w.Terrain, w.Climate, w.Water, w };

        public static void Save(WorldField w, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            using (var fs = File.Create(tmp)) Save(w, fs);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public static void Save(WorldField w, Stream s)
        {
            using (var bw = new BinaryWriter(s, System.Text.Encoding.UTF8, true))
            {
                bw.Write(Magic); bw.Write(Build); bw.Write(WorldField.GW); bw.Write(WorldField.GH); bw.Write(w.Seed);
                foreach (var part in Parts(w))
                {
                    var fs = Fields(part).ToList();
                    bw.Write(fs.Count);
                    foreach (var f in fs) { bw.Write(f.Name); WriteValue(bw, f.GetValue(part)); }
                }
            }
        }

        // 读回到已 new 好（未 Build）的对象上；对不上就返回 false，调用方照常重新生成
        public static bool TryLoad(WorldField w, string path)
        {
            if (!File.Exists(path)) return false;
            using var fs = File.OpenRead(path);
            return TryLoad(w, fs);
        }

        public static bool TryLoad(WorldField w, Stream s)
        {
            try
            {
                using var br = new BinaryReader(s);
                if (br.ReadInt32() != Magic || br.ReadString() != Build || br.ReadInt32() != WorldField.GW || br.ReadInt32() != WorldField.GH || br.ReadInt32() != w.Seed) return false;
                foreach (var part in Parts(w))
                {
                    var byName = Fields(part).ToDictionary(f => f.Name);
                    int n = br.ReadInt32();
                    if (n != byName.Count) return false;
                    for (int k = 0; k < n; k++)
                    {
                        string name = br.ReadString();
                        if (!byName.TryGetValue(name, out var f)) return false;
                        var v = ReadValue(br, f.FieldType);
                        if (f.FieldType == typeof(float[][]) && f.GetValue(part) is float[][] dst && v is float[][] src && dst.Length == src.Length)
                            for (int e = 0; e < dst.Length; e++) dst[e] = src[e];   // 只读的 float[5][]：逐份换进去
                        else f.SetValue(part, v);
                    }
                }
                return true;
            }
            catch (Exception) { return false; }
        }

        static void WriteValue(BinaryWriter bw, object v)
        {
            switch (v)
            {
                case double d: bw.Write(d); break;
                case float[] a: WriteFloats(bw, a); break;
                case double[] a: bw.Write(a == null ? -1 : a.Length); if (a != null) { var b = new byte[a.Length * 8]; Buffer.BlockCopy(a, 0, b, 0, b.Length); bw.Write(b); } break;
                case int[] a: bw.Write(a == null ? -1 : a.Length); if (a != null) { var b = new byte[a.Length * 4]; Buffer.BlockCopy(a, 0, b, 0, b.Length); bw.Write(b); } break;
                case RockKind[] a: bw.Write(a == null ? -1 : a.Length); if (a != null) bw.Write(Array.ConvertAll(a, r => (byte)r)); break;
                case float[][] j: bw.Write(j == null ? -1 : j.Length); if (j != null) foreach (var a in j) WriteFloats(bw, a); break;
                case null: bw.Write(-1); break;
            }
        }
        static void WriteFloats(BinaryWriter bw, float[] a)
        {
            bw.Write(a == null ? -1 : a.Length);
            if (a == null) return;
            var b = new byte[a.Length * 4]; Buffer.BlockCopy(a, 0, b, 0, b.Length); bw.Write(b);
        }
        static float[] ReadFloats(BinaryReader br)
        {
            int n = br.ReadInt32(); if (n < 0) return null;
            var a = new float[n]; Buffer.BlockCopy(br.ReadBytes(n * 4), 0, a, 0, n * 4); return a;
        }
        static object ReadValue(BinaryReader br, Type t)
        {
            if (t == typeof(double)) return br.ReadDouble();
            if (t == typeof(float[])) return ReadFloats(br);
            if (t == typeof(double[])) { int n = br.ReadInt32(); if (n < 0) return null; var a = new double[n]; Buffer.BlockCopy(br.ReadBytes(n * 8), 0, a, 0, n * 8); return a; }
            if (t == typeof(int[])) { int n = br.ReadInt32(); if (n < 0) return null; var a = new int[n]; Buffer.BlockCopy(br.ReadBytes(n * 4), 0, a, 0, n * 4); return a; }
            if (t == typeof(RockKind[])) { int n = br.ReadInt32(); if (n < 0) return null; return Array.ConvertAll(br.ReadBytes(n), b => (RockKind)b); }
            if (t == typeof(float[][])) { int n = br.ReadInt32(); if (n < 0) return null; var j = new float[n][]; for (int e = 0; e < n; e++) j[e] = ReadFloats(br); return j; }
            throw new InvalidDataException(t.Name);
        }
    }
}
