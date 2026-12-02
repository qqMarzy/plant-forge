// Plant Forge · редактор кривой: точки (x 0…1, y — множитель) с гладкой линией через них.
// Тянуть точку — двигать; двойной щелчок по пустому месту — добавить; правый щелчок по точке — удалить.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace PlantForge.Editor
{
    public sealed class CurveEditor : VisualElement
    {
        List<double[]> pts = new List<double[]>();
        readonly float yMax;
        int drag = -1;
        public event Action<List<double[]>, bool> Changed;   // (точки, закончили ли тянуть)

        public CurveEditor(float yMax = 2f)
        {
            this.yMax = yMax;
            AddToClassList("pf-curve");
            style.height = 90;
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
        }

        public void SetPoints(List<double[]> p)
        {
            pts = p != null ? p.ConvertAll(q => new[] { q[0], q[1] }) : new List<double[]> { new[] { 0.0, 1.0 }, new[] { 1.0, 1.0 } };
            MarkDirtyRepaint();
        }
        public List<double[]> Points => pts.ConvertAll(q => new[] { q[0], q[1] });

        Vector2 ToPx(double x, double y)
        {
            var r = contentRect;
            return new Vector2((float)(x * (r.width - 12) + 6), (float)((1 - y / yMax) * (r.height - 12) + 6));
        }
        (double x, double y) FromPx(Vector2 p)
        {
            var r = contentRect;
            double x = (p.x - 6) / Math.Max(1, r.width - 12), y = (1 - (p.y - 6) / Math.Max(1, r.height - 12)) * yMax;
            return (Math.Max(0, Math.Min(1, x)), Math.Max(0, Math.Min(yMax, y)));
        }
        int Hit(Vector2 p)
        {
            for (int i = 0; i < pts.Count; i++) if ((ToPx(pts[i][0], pts[i][1]) - p).sqrMagnitude < 64) return i;
            return -1;
        }

        void OnDown(PointerDownEvent e)
        {
            int h = Hit(e.localPosition);
            if (e.button == 1)
            {
                if (h >= 0 && pts.Count > 1) { pts.RemoveAt(h); MarkDirtyRepaint(); Changed?.Invoke(Points, true); }
                e.StopPropagation();
                return;
            }
            if (e.button != 0) return;
            if (h < 0 && e.clickCount >= 2)
            {
                var (x, y) = FromPx(e.localPosition);
                int at = pts.FindIndex(q => q[0] > x);
                if (at < 0) at = pts.Count;
                pts.Insert(at, new[] { x, y });
                h = at;
                Changed?.Invoke(Points, false);
            }
            if (h >= 0) { drag = h; this.CapturePointer(e.pointerId); }
            MarkDirtyRepaint();
            e.StopPropagation();
        }
        void OnMove(PointerMoveEvent e)
        {
            if (drag < 0 || !this.HasPointerCapture(e.pointerId)) return;
            var (x, y) = FromPx(e.localPosition);
            double lo = drag > 0 ? pts[drag - 1][0] + 0.01 : 0, hi = drag < pts.Count - 1 ? pts[drag + 1][0] - 0.01 : 1;
            if (drag == 0 && pts.Count > 1) x = Math.Min(x, hi);
            pts[drag][0] = Math.Round(Math.Max(lo, Math.Min(hi, x)), 3);
            pts[drag][1] = Math.Round(y, 3);
            MarkDirtyRepaint();
            Changed?.Invoke(Points, false);
        }
        void OnUp(PointerUpEvent e)
        {
            if (drag < 0) return;
            drag = -1;
            this.ReleasePointer(e.pointerId);
            Changed?.Invoke(Points, true);
        }

        void Draw(MeshGenerationContext ctx)
        {
            var r = contentRect;
            if (r.width < 20 || r.height < 20) return;
            var p = ctx.painter2D;
            // сетка: уровень 1 и половинки
            p.lineWidth = 1;
            p.strokeColor = new Color(1, 1, 1, 0.08f);
            for (int i = 0; i <= 4; i++)
            {
                float x = ToPx(i / 4.0, 0).x;
                p.BeginPath(); p.MoveTo(new Vector2(x, 4)); p.LineTo(new Vector2(x, r.height - 4)); p.Stroke();
            }
            p.strokeColor = new Color(1, 1, 1, 0.22f);
            float y1 = ToPx(0, 1).y;
            p.BeginPath(); p.MoveTo(new Vector2(4, y1)); p.LineTo(new Vector2(r.width - 4, y1)); p.Stroke();
            // кривая — так же, как её считает ядро
            p.strokeColor = new Color(0.62f, 0.85f, 0.45f, 1);
            p.lineWidth = 2;
            p.BeginPath();
            int n = Mathf.Max(16, (int)(r.width / 4));
            for (int i = 0; i <= n; i++)
            {
                double x = i / (double)n, y = M.EvalCurve(pts, x);
                var q = ToPx(x, Math.Max(0, Math.Min(yMax, y)));
                if (i == 0) p.MoveTo(q); else p.LineTo(q);
            }
            p.Stroke();
            // точки
            for (int i = 0; i < pts.Count; i++)
            {
                var q = ToPx(pts[i][0], pts[i][1]);
                p.fillColor = i == drag ? new Color(1, 0.9f, 0.5f) : new Color(0.9f, 0.95f, 0.85f);
                p.BeginPath(); p.Arc(q, 4.5f, 0, 360); p.Fill();
            }
        }
    }
}
