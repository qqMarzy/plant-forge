// Plant Forge · стенд разработчика (только для лаборатории, в пакет не входит).
// Читает команды из PFDev/cmd.txt рядом с папкой Assets и пишет журналы:
//   compile.log — ошибки компиляции, console.log — консоль, result.log — ответы на команды.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace PFDev
{
    [InitializeOnLoad]
    public static class Harness
    {
        public static readonly string Root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "PFDev"));
        static double nextPoll, nextBeat, loadedAt = -1;
        static readonly object Gate = new object();

        static Harness()
        {
            Directory.CreateDirectory(Root);
            CompilationPipeline.compilationStarted += _ => Append("compile.log", $"=== {Now} compile started");
            CompilationPipeline.assemblyCompilationFinished += OnAssembly;
            CompilationPipeline.compilationFinished += _ => Append("compile.log", $"=== {Now} compile finished");
            Application.logMessageReceivedThreaded += OnLog;
            EditorApplication.update += Poll;
            Append("result.log", $"[{Now}] harness loaded");
        }

        public static string Now => DateTime.Now.ToString("HH:mm:ss.fff");
        public static void Append(string file, string text)
        {
            lock (Gate) { try { File.AppendAllText(Path.Combine(Root, file), text + "\n", new UTF8Encoding(false)); } catch { } }
        }
        public static void Write(string file, string text)
        {
            lock (Gate) { try { File.WriteAllText(Path.Combine(Root, file), text, new UTF8Encoding(false)); } catch { } }
        }

        static void OnAssembly(string asm, CompilerMessage[] msgs)
        {
            var sb = new StringBuilder();
            int e = 0, w = 0;
            foreach (var m in msgs)
            {
                bool err = m.type == CompilerMessageType.Error;
                if (err) e++; else w++;
                if (!err && w > 40) continue;
                sb.Append(err ? "E " : "W ").Append(m.file).Append(':').Append(m.line).Append(':').Append(m.column).Append(' ').Append(m.message).Append('\n');
            }
            Append("compile.log", $"--- {Path.GetFileName(asm)}: {e} errors, {w} warnings\n{sb}");
        }

        static void OnLog(string cond, string stack, LogType type)
        {
            string t = type == LogType.Log ? "I" : type == LogType.Warning ? "W" : "E";
            var s = $"[{Now}] {t} {cond}";
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) s += "\n" + stack;
            Append("console.log", s);
        }

        static void Poll()
        {
            double t = EditorApplication.timeSinceStartup;
            if (t >= nextBeat)
            {
                nextBeat = t + 3;
                Write("beat.txt", $"{Now} compiling={EditorApplication.isCompiling} updating={EditorApplication.isUpdating} playing={EditorApplication.isPlaying}");
            }
            if (loadedAt < 0) loadedAt = t;
            if (t < nextPoll || t - loadedAt < 5) return;     // после перезагрузки кода Unity иногда перезагружает его ещё раз — подождать
            nextPoll = t + 0.4;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            string path = Path.Combine(Root, "cmd.txt");
            if (!File.Exists(path)) return;
            string[] lines;
            try { lines = File.ReadAllLines(path); File.Delete(path); } catch { return; }
            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                Append("result.log", $"[{Now}] > {line}");
                string res;
                try { res = Run(line); }
                catch (Exception ex) { res = "EXCEPTION " + (ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex); }
                Append("result.log", res ?? "ok");
                // после refresh / recompile код может перезагрузиться: остаток выполним уже в новом домене
                if ((line == "refresh" || line == "recompile") && i + 1 < lines.Length)
                {
                    try { File.WriteAllLines(path, lines.Skip(i + 1)); } catch { }
                    nextPoll = t + 1.5;
                    return;
                }
            }
            Append("result.log", $"[{Now}] done");
        }

        static List<string> Split(string line)
        {
            var r = new List<string>();
            var sb = new StringBuilder();
            bool q = false;
            foreach (char c in line)
            {
                if (c == '"') { q = !q; continue; }
                if (c == ' ' && !q) { if (sb.Length > 0) { r.Add(sb.ToString()); sb.Clear(); } continue; }
                sb.Append(c);
            }
            if (sb.Length > 0) r.Add(sb.ToString());
            return r;
        }

        static string Run(string line)
        {
            var a = Split(line);
            switch (a[0])
            {
                case "ping": return "pong";
                case "refresh": return Sync();
                case "reimport": AssetDatabase.ImportAsset(a[1], ImportAssetOptions.ForceUpdate | ImportAssetOptions.ImportRecursive); return "reimported " + a[1];
                case "recompile": CompilationPipeline.RequestScriptCompilation(); return "compile requested";
                case "menu": return EditorApplication.ExecuteMenuItem(a[1]) ? "menu ok" : "menu not found";
                case "shaders": return Shaders(a.Skip(1));
                case "console": return DumpConsole(a.Count > 1 && a[1] == "all");
                case "clear": return ClearConsole();
                case "invoke": return Invoke(a[1], a[2], a.Skip(3).ToArray());
                case "play": EditorApplication.isPlaying = true; return "play";
                case "stop": EditorApplication.isPlaying = false; return "stop";
                case "save": UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes(); AssetDatabase.SaveAssets(); return "saved";
                // убрать свой черновик из папки разработки (в корзину системы — восстановимо); чужое не трогаем
                case "trash":
                    if (a.Count < 2 || !a[1].StartsWith("Assets/PFDev/") || a[1].Contains("..")) return "refused: only Assets/PFDev/…";
                    return AssetDatabase.MoveAssetToTrash(a[1]) ? "trashed " + a[1] : "not found " + a[1];
                default: return "unknown command " + a[0];
            }
        }

        // Обычный Refresh иногда не замечает только что записанные файлы: импортируем изменённые сами (по времени изменения)
        static readonly string[] Watched = { "Assets", "Packages/com.qqmarzy.plantforge" };
        static string Sync()
        {
            var stampPath = Path.Combine(Root, "sync.stamp");
            DateTime since = File.Exists(stampPath) ? File.GetLastWriteTimeUtc(stampPath) : DateTime.UtcNow.AddMinutes(-10);
            var now = DateTime.UtcNow;
            var changed = new List<string>();
            foreach (var w in Watched)
            {
                if (!Directory.Exists(w)) continue;
                foreach (var f in Directory.EnumerateFiles(w, "*", SearchOption.AllDirectories))
                {
                    if (f.EndsWith(".meta") || f.EndsWith(".unity") || f.EndsWith(".mat") || f.EndsWith(".prefab") || f.EndsWith(".asset")) continue;
                    if (File.GetLastWriteTimeUtc(f) > since.AddSeconds(-2)) changed.Add(f.Replace('\\', '/'));
                }
            }
            File.WriteAllText(stampPath, now.ToString("o"));
            File.SetLastWriteTimeUtc(stampPath, now);
            AssetDatabase.StartAssetEditing();
            try { foreach (var f in changed) AssetDatabase.ImportAsset(f, ImportAssetOptions.ForceUpdate); }
            finally { AssetDatabase.StopAssetEditing(); }
            AssetDatabase.Refresh();
            return $"synced {changed.Count}: " + string.Join(", ", changed.Select(Path.GetFileName));
        }

        static string Invoke(string typeName, string method, string[] args)
        {
            // после перезагрузки кода в домене могут остаться и старые сборки: берём самую свежую, где метод есть
            MethodInfo m = null;
            int types = 0;
            var asms = AppDomain.CurrentDomain.GetAssemblies();
            for (int k = asms.Length - 1; k >= 0 && m == null; k--)
            {
                Type type;
                try { type = asms[k].GetType(typeName); } catch { continue; }
                if (type == null) continue;
                types++;
                m = type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                    .FirstOrDefault(x => x.Name == method && x.GetParameters().Length == args.Length);
            }
            if (m == null) return types == 0 ? "type not found: " + typeName : $"method not found: {method}/{args.Length} (types seen: {types})";
            var ps = m.GetParameters();
            var vals = new object[args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                var pt = ps[i].ParameterType;
                vals[i] = pt == typeof(string) ? args[i] : Convert.ChangeType(args[i], pt, System.Globalization.CultureInfo.InvariantCulture);
            }
            var r = m.Invoke(null, vals);
            return r == null ? "ok" : r.ToString();
        }

        static string Shaders(IEnumerable<string> names)
        {
            var sb = new StringBuilder();
            var get = typeof(ShaderUtil).GetMethod("GetShaderMessages", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(Shader) }, null);
            var hasErr = typeof(ShaderUtil).GetMethod("ShaderHasError", BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(Shader) }, null);
            foreach (var n in names)
            {
                var sh = Shader.Find(n);
                if (!sh) { sb.Append(n).Append(": NOT FOUND\n"); continue; }
                sb.Append(n).Append(": supported=").Append(sh.isSupported).Append(" passes=").Append(sh.passCount);
                if (hasErr != null) sb.Append(" error=").Append(hasErr.Invoke(null, new object[] { sh }));
                sb.Append('\n');
                if (get == null) continue;
                if (get.Invoke(null, new object[] { sh }) is Array msgs)
                    foreach (var m in msgs)
                    {
                        sb.Append("   ");
                        foreach (var f in m.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                            sb.Append(f.Name).Append('=').Append(f.GetValue(m)).Append(" | ");
                        sb.Append('\n');
                    }
            }
            return sb.ToString();
        }

        static Type EditorType(string n) => typeof(EditorWindow).Assembly.GetType(n);

        static string ClearConsole()
        {
            var le = EditorType("UnityEditor.LogEntries");
            le?.GetMethod("Clear", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(null, null);
            return le == null ? "LogEntries not found" : "cleared";
        }

        static string DumpConsole(bool all)
        {
            var le = EditorType("UnityEditor.LogEntries");
            var et = EditorType("UnityEditor.LogEntry");
            if (le == null || et == null) return "LogEntries not found";
            const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var start = le.GetMethod("StartGettingEntries", S);
            var end = le.GetMethod("EndGettingEntries", S);
            var get = le.GetMethod("GetEntryInternal", S);
            if (start == null || end == null || get == null) return "LogEntries API changed";
            var sb = new StringBuilder();
            int count = (int)start.Invoke(null, null);
            try
            {
                var e = Activator.CreateInstance(et);
                var fMsg = et.GetField("message");
                var fMode = et.GetField("mode");
                for (int i = 0; i < count; i++)
                {
                    get.Invoke(null, new object[] { i, e });
                    string msg = fMsg?.GetValue(e) as string ?? "";
                    int mode = fMode != null ? Convert.ToInt32(fMode.GetValue(e)) : 0;
                    if (!all && msg.Length > 1500) msg = msg.Substring(0, 1500) + " …";
                    sb.Append('#').Append(i).Append(" mode=").Append(mode).Append(' ').Append(msg).Append('\n');
                }
            }
            finally { end.Invoke(null, null); }
            return $"{count} entries\n{sb}";
        }
    }
}
