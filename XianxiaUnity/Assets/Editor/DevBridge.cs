// 开发遥控：开发者（AI 助手）往 Temp/xx_bridge/cmd.txt 写指令，编辑器每半秒读一次并执行，结果追加到 out.txt。
// 只认下面几种指令，只在本机项目目录里读写文件：
//   refresh                      重新导入改过的文件（脚本会重新编译）
//   menu Xianxia/xxx             执行一个菜单项
//   shot 文件名 [x y z 偏航 俯仰] [宽 高]   用主相机（或指定机位）拍一张图存到 Logs/
//   play / stop                  进入、退出运行
//   probe 名称                   执行 DevProbe 里的一个诊断函数（只读，返回文字）
using System;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Xianxia.EditorTools
{
    [InitializeOnLoad]
    public static class DevBridge
    {
        static readonly string Dir = Path.GetFullPath("Temp/xx_bridge");
        static double _next;

        static DevBridge()
        {
            Directory.CreateDirectory(Dir);
            EditorApplication.update += Tick;
            Out("ready");
        }

        static void Out(string s) => File.AppendAllText(Path.Combine(Dir, "out.txt"), $"{DateTime.Now:HH:mm:ss} {s}\n");

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup < _next) return;
            _next = EditorApplication.timeSinceStartup + 0.5;
            string f = Path.Combine(Dir, "cmd.txt");
            if (!File.Exists(f)) return;
            string[] lines;
            try { lines = File.ReadAllLines(f); File.Delete(f); } catch { return; }
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                try { Out($"{line} -> {Run(line)}"); }
                catch (Exception e) { Out($"{line} -> ERROR {e.GetType().Name}: {e.Message}"); }
            }
        }

        static string Run(string line)
        {
            int sp = line.IndexOf(' ');
            string cmd = sp < 0 ? line : line.Substring(0, sp), arg = sp < 0 ? "" : line.Substring(sp + 1).Trim();
            switch (cmd)
            {
                case "refresh": AssetDatabase.Refresh(); return "ok";
                case "menu": return EditorApplication.ExecuteMenuItem(arg) ? "ok" : "菜单不存在或执行失败";
                case "play": EditorApplication.isPlaying = true; return "ok";
                case "stop": EditorApplication.isPlaying = false; return "ok";
                case "shot": return Shot(arg.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
                case "probe":
                    var mi = typeof(DevProbe).GetMethod(arg, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                    return mi == null ? "没有这个诊断" : (string)mi.Invoke(null, null);
                default: return "未知指令";
            }
        }

        static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        static string Shot(string[] a)
        {
            if (a.Length < 1) return "缺文件名";
            string path = Path.GetFullPath(Path.Combine("Logs", a[0]));
            int w = 1280, h = 720;
            if (a.Length >= 8) { w = int.Parse(a[6]); h = int.Parse(a[7]); }
            if (EditorApplication.isPlaying && a.Length < 6)
            {
                ScreenCapture.CaptureScreenshot(path);
                return "已请求运行画面截图 " + path;
            }
            var cam = Camera.main;
            if (cam == null) return "场景里没有主相机";
            var t = cam.transform;
            Vector3 p0 = t.position; Quaternion r0 = t.rotation;
            var tex0 = cam.targetTexture;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            bool async0 = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;   // 截图时等 Shader 编译完，不拍到青色占位
            try
            {
                if (a.Length >= 6)
                {
                    t.position = new Vector3(F(a[1]), F(a[2]), F(a[3]));
                    t.rotation = Quaternion.Euler(F(a[5]), F(a[4]), 0);
                }
                cam.targetTexture = rt;
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                return $"已保存 {path}（相机 {t.position} 朝向 {t.eulerAngles}）";
            }
            finally
            {
                ShaderUtil.allowAsyncCompilation = async0;
                cam.targetTexture = tex0;
                t.position = p0; t.rotation = r0;
                rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
            }
        }
    }
}
