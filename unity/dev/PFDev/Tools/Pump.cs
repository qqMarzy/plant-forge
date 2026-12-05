// Кадры игры по одному (EditorApplication.Step), когда редактор сам игровой цикл не гонит: окно не в фокусе,
// экран выключен. Каждый шаг — полный кадр (обновление, LateUpdate, отрисовка), время шага — стоимость кадра.
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEditor;

namespace PFDev
{
    public static class Pump
    {
        static int left;
        static readonly List<double> ms = new List<double>();
        static readonly Stopwatch step = new Stopwatch();
        const double SliceMs = 200;      // столько шагов за один такт редактора, чтобы харнесс оставался отзывчивым

        /// <summary>Прогнать frames кадров (игра должна быть запущена).</summary>
        public static string Start(int frames)
        {
            if (!EditorApplication.isPlaying) return "not playing";
            EditorApplication.isPaused = true;
            left = frames;
            ms.Clear();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            return $"pumping {frames} frames";
        }

        public static bool Running => left > 0;

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { left = 0; EditorApplication.update -= Tick; return; }
            var slice = Stopwatch.StartNew();
            while (left > 0 && slice.Elapsed.TotalMilliseconds < SliceMs)
            {
                step.Restart();
                EditorApplication.Step();
                step.Stop();
                ms.Add(step.Elapsed.TotalMilliseconds);
                left--;
            }
            if (left > 0) return;
            EditorApplication.update -= Tick;
            Harness.Append("result.log", Report() + "\n");
        }

        public static string Report()
        {
            if (ms.Count == 0) return "PUMP: no frames";
            var s = ms.OrderBy(x => x).ToList();
            double P(double q) => s[System.Math.Min(s.Count - 1, (int)(q * s.Count))];
            return $"PUMP: {s.Count} frames, ms avg {s.Average():F2} p50 {P(0.5):F2} p95 {P(0.95):F2} p99 {P(0.99):F2} max {s[s.Count - 1]:F2}";
        }

        public static string Stop() { left = 0; EditorApplication.update -= Tick; return Report(); }
    }
}
