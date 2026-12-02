// Проверка игрока в Play Mode без клавиатуры: ввод из кода, замеры скорости, прыжка, приседания.
using System;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PFDev
{
    public static class PlayerTest
    {
        static Component pc;
        static CharacterController cc;
        static Type T;
        static double t0;
        static int phase;
        static Vector3 p0;
        static float maxY, groundY;
        static readonly StringBuilder log = new StringBuilder();

        static void F(string name, object v) => T.GetField(name).SetValue(pc, v);

        public static string Run()
        {
            if (!EditorApplication.isPlaying) return "not playing";
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                T = asm.GetType("PlantForge.Samples.FirstPersonController");
                if (T != null && UnityEngine.Object.FindAnyObjectByType(T) != null) break;
            }
            pc = T != null ? (Component)UnityEngine.Object.FindAnyObjectByType(T) : null;
            if (!pc) return "no controller";
            cc = pc.GetComponent<CharacterController>();
            log.Clear();
            phase = 0; t0 = Time.timeAsDouble;
            p0 = pc.transform.position;
            groundY = p0.y;
            log.Append($"start {p0} grounded={cc.isGrounded} h={cc.height:F2}\n");
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            return "test started";
        }

        static void Next(string msg)
        {
            log.Append($"[{Time.timeAsDouble - t0:F2}s] {msg}\n");
            phase++;
            t0 = Time.timeAsDouble;
            p0 = pc.transform.position;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || !pc) { EditorApplication.update -= Tick; return; }
            double t = Time.timeAsDouble - t0;
            var pos = pc.transform.position;
            float planar = new Vector2(pos.x - p0.x, pos.z - p0.z).magnitude;
            switch (phase)
            {
                case 0: // постоять: должен стоять на земле
                    if (t > 1.0) { groundY = pos.y; Next($"landed y={pos.y:F3} grounded={cc.isGrounded}"); F("scriptedMove", new Vector2(0, 1)); }
                    break;
                case 1: // шаг вперёд 2 с
                    if (t > 2.0) { Next($"walk {planar / t:F2} m/s (dist {planar:F2})"); F("scriptedSprint", true); }
                    break;
                case 2: // бег 2 с
                    if (t > 2.0) { Next($"sprint {planar / t:F2} m/s"); F("scriptedSprint", false); F("scriptedMove", Vector2.zero); }
                    break;
                case 3: // остановиться
                    if (t > 0.8) { Next($"stopped, residual {planar:F2} m"); maxY = pos.y; F("scriptedJump", true); }
                    break;
                case 4: // прыжок
                    maxY = Mathf.Max(maxY, pos.y);
                    if (t > 1.2) { Next($"jump peak {maxY - groundY:F2} m, back on ground y={pos.y:F3} grounded={cc.isGrounded}"); F("scriptedCrouch", true); }
                    break;
                case 5: // присесть
                    if (t > 0.8) { var cam = pc.GetComponentInChildren<Camera>(); Next($"crouch h={cc.height:F2} eye={cam.transform.localPosition.y:F2}"); F("scriptedMove", new Vector2(0, 1)); }
                    break;
                case 6: // гусиный шаг
                    if (t > 1.5) { Next($"crouch walk {planar / t:F2} m/s"); F("scriptedMove", Vector2.zero); F("scriptedCrouch", false); }
                    break;
                case 7: // встать
                    if (t > 0.8) { var cam = pc.GetComponentInChildren<Camera>(); Next($"stand h={cc.height:F2} eye={cam.transform.localPosition.y:F2}"); }
                    break;
                default:
                    EditorApplication.update -= Tick;
                    Harness.Append("result.log", "PLAYER TEST\n" + log);
                    break;
            }
        }
    }
}
