// Plant Forge · проверка API в собранной игре, вне редактора:
//   PlantForgeLab.exe -batchmode -nographics -pfApiSmoke <файл отчёта>
//   PlantForgeLab.exe -pfApiSmoke <файл отчёта> -pfShots <папка>   — с графикой: сперва снимки сада, потом проверки
// Без ключа -pfApiSmoke ничего не делает.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using PlantForge;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PFDev
{
    public class PlayerApiSmoke : MonoBehaviour
    {
        string logPath, shotDir;
        readonly StringBuilder log = new StringBuilder();
        int pass, fail;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-pfApiSmoke");
            if (i < 0) return;
            var s = new GameObject("Plant Forge API smoke").AddComponent<PlayerApiSmoke>();
            s.logPath = i + 1 < args.Length ? args[i + 1] : "api-smoke.log";
            int j = Array.IndexOf(args, "-pfShots");
            if (j >= 0 && j + 1 < args.Length) s.shotDir = args[j + 1];
        }

        /// <summary>Снимки сада в собранной игре: обзор игрока и три вида крупнее (эхеверии, томаты, ромашки).</summary>
        IEnumerator GardenShots()
        {
            Directory.CreateDirectory(shotDir);
            yield return new WaitForSeconds(3f);                 // растения дособираются, ветер идёт
            var cam = Camera.main;
            if (!cam) { log.Append("  no camera for shots\n"); yield break; }
            foreach (var b in cam.GetComponentsInParent<Behaviour>())
                if (b.GetType().Name == "FirstPersonController") b.enabled = false;
            // сад в игре растёт с семечка — для снимка взрослых растений возраст задаётся через API
            foreach (var gp in Object.FindObjectsByType<GrowingPlant>()) gp.SetGrowth(1f, immediate: true);
            var views = new (string name, Vector3 pos, Vector3 look)[]
            {
                ("overview", cam.transform.position, cam.transform.position + cam.transform.forward),
                ("echeveria", new Vector3(2.0f, 1.05f, 7.1f), new Vector3(1.9f, 0.45f, 5.3f)),
                ("tomato", new Vector3(-1.9f, 1.35f, 2.6f), new Vector3(-4.2f, 0.75f, 0.3f)),
                ("daisy", new Vector3(3.2f, 0.95f, 4.1f), new Vector3(3.0f, 0.35f, 1.8f)),
            };
            foreach (var v in views)
            {
                cam.transform.SetPositionAndRotation(v.pos, Quaternion.LookRotation(v.look - v.pos));
                for (int f = 0; f < 20; f++) yield return null;   // уровни и тени успевают смениться
                ScreenCapture.CaptureScreenshot(Path.Combine(shotDir, v.name + ".png"));
                yield return null; yield return null;
                log.Append($"  shot {v.name}.png ({Screen.width}x{Screen.height}, {SystemInfo.graphicsDeviceName})\n");
            }
        }

        void Check(bool ok, string what, string detail = null)
        {
            if (ok) pass++; else fail++;
            log.Append(ok ? "  OK   " : "  FAIL ").Append(what);
            if (!string.IsNullOrEmpty(detail)) log.Append(" — ").Append(detail);
            log.Append('\n');
        }

        IEnumerator Start()
        {
            log.Append($"PLAYER API SMOKE · Unity {Application.unityVersion} · {Application.platform} · editor={Application.isEditor} · {SystemInfo.processorType} · graphics {SystemInfo.graphicsDeviceType}\n");
            if (shotDir != null) yield return GardenShots();
            var scene = Object.FindObjectsByType<GrowingPlant>().ToList();
            var species = scene.Select(p => p.species).Where(s => s).Distinct().OrderBy(s => s.name, StringComparer.Ordinal).ToList();
            foreach (var p in scene) p.gameObject.SetActive(false);
            Check(species.Count == 8, "виды из сцены", string.Join(", ", species.Select(s => s.name)));
            var origin = new Vector3(1000, 0, 1000);
            float x = 0;
            foreach (var sp in species)
            {
                Exception error = null;
                IEnumerator run = null;
                try { run = One(sp, origin + new Vector3(x, 0, 4)); } catch (Exception e) { error = e; }
                x += 6;
                if (error != null) { Check(false, sp.name, error.ToString()); continue; }
                while (true)
                {
                    object cur;
                    try { if (!run.MoveNext()) break; cur = run.Current; }
                    catch (Exception e) { Check(false, sp.name, e.ToString()); break; }
                    yield return cur;
                }
            }
            log.Append($"PLAYER API SMOKE: {pass} passed, {fail} failed\n");
            File.WriteAllText(logPath, log.ToString(), new UTF8Encoding(false));
            Application.Quit(fail == 0 ? 0 : 1);
        }

        IEnumerator One(PlantSpecies sp, Vector3 at)
        {
            var made = new List<GameObject>();
            int ini = 0, full = 0;
            var a = GrowingPlant.Create(sp, 11, 0.5f, GrowthMode.External, at, Quaternion.identity);
            var b = GrowingPlant.Create(sp, 11, 0f, GrowthMode.External, at + Vector3.right * 2, Quaternion.Euler(0, 90, 0));
            made.Add(a.gameObject); made.Add(b.gameObject);
            b.Initialized += _ => ini++;
            b.FullyGrown += _ => full++;
            for (int i = 1; i <= 90; i++) { b.SetGrowth(0.5f * i / 90); yield return null; }   // рост ступенями каждый кадр
            yield return new WaitForSecondsRealtime(0.8f);
            for (int i = 0; i < 400 && !Exact(b, b.LodForCamera(Camera.main)); i++) yield return null;
            var st = JsonUtility.FromJson<PlantState>(JsonUtility.ToJson(a.GetState()));
            st.species = null;
            var r = GrowingPlant.Create(st, at + Vector3.right * 4, Quaternion.identity, null, sp);
            made.Add(r.gameObject);
            var ha = Enumerable.Range(0, 4).Select(l => BakeHash(a, l)).ToArray();
            bool same = Enumerable.Range(0, 4).All(l => BakeHash(b, l) == ha[l] && BakeHash(r, l) == ha[l]);
            int lb = b.LodForCamera(Camera.main);
            bool shown = Exact(b, lb) && Hash(b.GetMesh(lb)) == ha[lb];
            yield return null;
            b.SetGrowth(1f, immediate: true);
            var d = b.GetDevelopment();
            Check(same && shown && ini == 1 && full == 1 && d.IsFullyGrown, sp.name,
                $"вид {PlantState.HashOf(sp)} · LOD0–3 при 50 %, зерно 11: {string.Join(" ", ha.Select(h => h.ToString("x16")))}");
            foreach (var g in made) Destroy(g);
            yield return null;
        }

        static readonly FieldInfo fBuilt = F("builtAge"), fMorphA = F("morphA"), fPendB = F("pendB"), fDirty = F("dirty");
        static FieldInfo F(string n) => typeof(GrowingPlant).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic);

        static bool Exact(GrowingPlant p, int lod)
        {
            if (fBuilt == null) return p.IsGeometryCurrent;
            var T = (double[])fBuilt.GetValue(p); var a = (double[])fMorphA.GetValue(p);
            var pb = (double[])fPendB.GetValue(p); var d = (bool[])fDirty.GetValue(p);
            return !d[lod] && Math.Abs(T[lod] - p.AgeDays) < 1e-9 && double.IsNaN(a[lod]) && double.IsNaN(pb[lod]);
        }

        static ulong BakeHash(GrowingPlant p, int lod)
        {
            var m = p.BakeLod(lod);
            ulong h = Hash(m);
            if (m) Destroy(m);
            return h;
        }

        static readonly List<Vector4> uv = new List<Vector4>();
        static ulong Hash(Mesh m)
        {
            if (!m || m.vertexCount == 0) return 0;
            ulong h = 14695981039346656037UL;
            void Mix(int v) { unchecked { h ^= (uint)v; h *= 1099511628211UL; } }
            void V3(Vector3 v) { Mix(BitConverter.SingleToInt32Bits(v.x)); Mix(BitConverter.SingleToInt32Bits(v.y)); Mix(BitConverter.SingleToInt32Bits(v.z)); }
            Mix(m.vertexCount);
            foreach (var v in m.vertices) V3(v);
            foreach (var v in m.normals) V3(v);
            foreach (var c in m.colors32) Mix(c.r | c.g << 8 | c.b << 16 | c.a << 24);
            for (int ch = 0; ch < 8; ch++)
            {
                if (!m.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0 + ch)) continue;
                Mix(100 + ch);
                m.GetUVs(ch, uv);
                foreach (var v in uv) { V3(v); Mix(BitConverter.SingleToInt32Bits(v.w)); }
            }
            foreach (var i in m.triangles) Mix(i);
            return h;
        }
    }
}
