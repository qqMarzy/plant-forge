// Сборка игры (сад) для проверки API вне редактора и запуск проверки: PlayerBuild.Build, затем PlayerBuild.Smoke.
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PFDev
{
    public static class PlayerBuild
    {
        static string Exe => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "ApiSmoke", "PlantForgeLab.exe"));

        public static string Build()
        {
            if (EditorApplication.isPlaying) return "stop play mode first";
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Сад.unity" },
                locationPathName = Exe,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
            });
            var s = r.summary;
            return $"build {s.result}: {s.totalErrors} errors, {s.totalWarnings} warnings, {s.totalTime.TotalSeconds:F0} s, {s.totalSize / 1048576.0:F0} MB → {Exe}";
        }

        /// <summary>С графикой, в окне: снимки сада (PFDev/player-shots) и те же проверки.</summary>
        public static string SmokeGraphics()
        {
            string log = Path.Combine(Harness.Root, "api-smoke.log"), plog = Path.Combine(Harness.Root, "api-smoke-player.log"), shots = Path.Combine(Harness.Root, "player-shots");
            if (File.Exists(log)) File.Delete(log);
            if (Directory.Exists(shots)) Directory.Delete(shots, true);
            if (!File.Exists(Exe)) return "no build at " + Exe;
            var p = Process.Start(new ProcessStartInfo(Exe, $"-screen-fullscreen 0 -screen-width 1600 -screen-height 900 -logFile \"{plog}\" -pfApiSmoke \"{log}\" -pfShots \"{shots}\"") { UseShellExecute = false });
            return "started (graphics) pid " + p.Id;
        }

        public static string Smoke()
        {
            string log = Path.Combine(Harness.Root, "api-smoke.log"), plog = Path.Combine(Harness.Root, "api-smoke-player.log");
            if (File.Exists(log)) File.Delete(log);
            if (!File.Exists(Exe)) return "no build at " + Exe;
            var p = Process.Start(new ProcessStartInfo(Exe, $"-batchmode -nographics -logFile \"{plog}\" -pfApiSmoke \"{log}\"") { UseShellExecute = false, CreateNoWindow = true });
            return "started pid " + p.Id;
        }
    }
}
