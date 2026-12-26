using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace RescueCity.UI
{
    public enum IconKind
    {
        None, Police, Fire, Medic, Sun, Moon, Rain, Star, StarOutline, Timer, Radio, Siren, Walk, Car, Lock, Check,
        Info, Warn, Pin, Gear, Play, Save, Trophy, Help, Back, Trash, Plus, Exit, Pause, Gamepad, Keyboard, Heart, Map, Bolt, Shield,
    }

    /// <summary>
    /// Vector icon drawn with Painter2D on a 24x24 design grid (no textures or emoji fonts needed).
    /// Color: <see cref="Tint"/> if set, else the USS custom property --icon-color, else the element's text color.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class Icon : VisualElement
    {
        static readonly CustomStyleProperty<Color> IconColorProp = new CustomStyleProperty<Color>("--icon-color");
        static readonly CustomStyleProperty<Color> IconColor2Prop = new CustomStyleProperty<Color>("--icon-color-2");

        IconKind _kind;
        Color? _tint;
        Color _ussColor = Color.white;
        Color _ussColor2 = new Color(0, 0, 0, 0.35f);

        public Icon() : this(IconKind.None) { }

        public Icon(IconKind kind)
        {
            _kind = kind;
            AddToClassList("icon");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyle);
        }

        public IconKind Kind
        {
            get => _kind;
            set
            {
                if (_kind == value) return;
                _kind = value;
                MarkDirtyRepaint();
            }
        }

        public Color? Tint
        {
            get => _tint;
            set
            {
                _tint = value;
                MarkDirtyRepaint();
            }
        }

        void OnCustomStyle(CustomStyleResolvedEvent e)
        {
            if (e.customStyle.TryGetValue(IconColorProp, out var c)) _ussColor = c;
            if (e.customStyle.TryGetValue(IconColor2Prop, out var c2)) _ussColor2 = c2;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext mgc)
        {
            var r = contentRect;
            if (r.width < 1 || r.height < 1 || _kind == IconKind.None) return;
            float s = Mathf.Min(r.width, r.height) / 24f;
            var o = new Vector2(r.x + (r.width - 24 * s) / 2f, r.y + (r.height - 24 * s) / 2f);
            var main = _tint ?? _ussColor;
            IconPainter.Draw(mgc.painter2D, _kind, o, s, main, _ussColor2);
        }
    }

    /// <summary>The actual icon shapes. Shared with the map views so markers and the legend match.</summary>
    public static class IconPainter
    {
        public static void Draw(Painter2D p, IconKind kind, Vector2 o, float s, Color c, Color c2)
        {
            Vector2 P(float x, float y) => o + new Vector2(x, y) * s;
            void Begin(Color fill)
            {
                p.BeginPath();
                p.fillColor = fill;
            }
            void StrokeStyle(Color col, float w)
            {
                p.strokeColor = col;
                p.lineWidth = w * s;
                p.lineCap = LineCap.Round;
                p.lineJoin = LineJoin.Round;
            }
            void Circle(float x, float y, float rad, Color col)
            {
                Begin(col);
                p.Arc(P(x, y), rad * s, Angle.Degrees(0), Angle.Degrees(360), ArcDirection.Clockwise);
                p.ClosePath();
                p.Fill();
            }
            void Ring(float x, float y, float rad, Color col, float w)
            {
                p.BeginPath();
                StrokeStyle(col, w);
                p.Arc(P(x, y), rad * s, Angle.Degrees(0), Angle.Degrees(360), ArcDirection.Clockwise);
                p.ClosePath();
                p.Stroke();
            }
            void Poly(Color col, params float[] xy)
            {
                Begin(col);
                p.MoveTo(P(xy[0], xy[1]));
                for (int i = 2; i < xy.Length; i += 2) p.LineTo(P(xy[i], xy[i + 1]));
                p.ClosePath();
                p.Fill();
            }
            void Line(Color col, float w, params float[] xy)
            {
                p.BeginPath();
                StrokeStyle(col, w);
                p.MoveTo(P(xy[0], xy[1]));
                for (int i = 2; i < xy.Length; i += 2) p.LineTo(P(xy[i], xy[i + 1]));
                p.Stroke();
            }
            void RoundRect(float x, float y, float w, float h, float rad, Color col)
            {
                rad = Mathf.Min(rad, w / 2, h / 2);
                Begin(col);
                p.MoveTo(P(x + rad, y));
                p.ArcTo(P(x + w, y), P(x + w, y + h), rad * s);
                p.ArcTo(P(x + w, y + h), P(x, y + h), rad * s);
                p.ArcTo(P(x, y + h), P(x, y), rad * s);
                p.ArcTo(P(x, y), P(x + w, y), rad * s);
                p.ClosePath();
                p.Fill();
            }
            void StarShape(float cx, float cy, float outer, float inner, Color col)
            {
                Begin(col);
                for (int i = 0; i < 10; i++)
                {
                    float a = -Mathf.PI / 2 + i * Mathf.PI / 5;
                    float rr = i % 2 == 0 ? outer : inner;
                    var pt = P(cx + Mathf.Cos(a) * rr, cy + Mathf.Sin(a) * rr);
                    if (i == 0) p.MoveTo(pt);
                    else p.LineTo(pt);
                }
                p.ClosePath();
                p.Fill();
            }

            switch (kind)
            {
                case IconKind.Police:
                case IconKind.Shield:
                    Begin(c);
                    p.MoveTo(P(12, 1.5f));
                    p.LineTo(P(20.5f, 4.5f));
                    p.LineTo(P(20.5f, 11));
                    p.BezierCurveTo(P(20.5f, 16.5f), P(16.8f, 20.2f), P(12, 22.5f));
                    p.BezierCurveTo(P(7.2f, 20.2f), P(3.5f, 16.5f), P(3.5f, 11));
                    p.LineTo(P(3.5f, 4.5f));
                    p.ClosePath();
                    p.Fill();
                    if (kind == IconKind.Police) StarShape(12, 11.5f, 5.2f, 2.2f, c2);
                    break;
                case IconKind.Fire:
                    Begin(c);
                    p.MoveTo(P(12.5f, 1.5f));
                    p.BezierCurveTo(P(13.5f, 6), P(19.5f, 8.5f), P(19.5f, 14.5f));
                    p.BezierCurveTo(P(19.5f, 19), P(16.2f, 22.5f), P(12, 22.5f));
                    p.BezierCurveTo(P(7.8f, 22.5f), P(4.5f, 19.2f), P(4.5f, 15));
                    p.BezierCurveTo(P(4.5f, 11.5f), P(6.5f, 9.5f), P(8.5f, 7.5f));
                    p.BezierCurveTo(P(8.5f, 10), P(9.5f, 11.8f), P(11, 12.3f));
                    p.BezierCurveTo(P(10.3f, 8.5f), P(10.8f, 4.5f), P(12.5f, 1.5f));
                    p.ClosePath();
                    p.Fill();
                    Begin(c2);
                    p.MoveTo(P(12, 12.5f));
                    p.BezierCurveTo(P(13, 15), P(15.8f, 16), P(15.8f, 18.5f));
                    p.BezierCurveTo(P(15.8f, 20.5f), P(14, 21.5f), P(12, 21.5f));
                    p.BezierCurveTo(P(10, 21.5f), P(8.3f, 20.3f), P(8.3f, 18.4f));
                    p.BezierCurveTo(P(8.3f, 16.2f), P(11, 15.2f), P(12, 12.5f));
                    p.ClosePath();
                    p.Fill();
                    break;
                case IconKind.Medic:
                    RoundRect(8.5f, 2.5f, 7, 19, 1.8f, c);
                    RoundRect(2.5f, 8.5f, 19, 7, 1.8f, c);
                    break;
                case IconKind.Sun:
                    Circle(12, 12, 4.8f, c);
                    for (int i = 0; i < 8; i++)
                    {
                        float a = i * Mathf.PI / 4;
                        Line(c, 2.2f, 12 + Mathf.Cos(a) * 7.6f, 12 + Mathf.Sin(a) * 7.6f, 12 + Mathf.Cos(a) * 10.4f, 12 + Mathf.Sin(a) * 10.4f);
                    }
                    break;
                case IconKind.Moon:
                    Crescent(p, P(12, 12), 9 * s, P(17, 8), 7.5f * s, c);
                    break;
                case IconKind.Rain:
                    Circle(8, 11, 4, c);
                    Circle(13, 8.5f, 5.2f, c);
                    Circle(17.5f, 11.5f, 3.5f, c);
                    RoundRect(4, 10.5f, 17, 4.5f, 2.2f, c);
                    Line(c, 2, 8, 17.5f, 6.8f, 21);
                    Line(c, 2, 12.5f, 17.5f, 11.3f, 21);
                    Line(c, 2, 17, 17.5f, 15.8f, 21);
                    break;
                case IconKind.Star:
                    StarShape(12, 12.8f, 10.5f, 4.6f, c);
                    break;
                case IconKind.StarOutline:
                    p.BeginPath();
                    StrokeStyle(c, 1.8f);
                    for (int i = 0; i < 10; i++)
                    {
                        float a = -Mathf.PI / 2 + i * Mathf.PI / 5;
                        float rr = i % 2 == 0 ? 9.8f : 4.3f;
                        var pt = P(12 + Mathf.Cos(a) * rr, 12.8f + Mathf.Sin(a) * rr);
                        if (i == 0) p.MoveTo(pt);
                        else p.LineTo(pt);
                    }
                    p.ClosePath();
                    p.Stroke();
                    break;
                case IconKind.Timer:
                    Ring(12, 13.5f, 8, c, 2.4f);
                    Line(c, 2.4f, 12, 13.5f, 12, 9);
                    Line(c, 2.4f, 12, 13.5f, 15, 15.5f);
                    Line(c, 2.6f, 9.5f, 2.5f, 14.5f, 2.5f);
                    break;
                case IconKind.Radio:
                    RoundRect(5, 7, 14, 15, 2.5f, c);
                    Line(c, 2, 8, 7, 8, 1.8f);
                    Circle(12, 16, 3, c2);
                    RoundRect(8, 9.5f, 8, 2.2f, 1, c2);
                    break;
                case IconKind.Siren:
                    Begin(c);
                    p.MoveTo(P(6, 18));
                    p.LineTo(P(6, 13));
                    p.Arc(P(12, 13), 6 * s, Angle.Degrees(180), Angle.Degrees(360), ArcDirection.Clockwise);
                    p.LineTo(P(18, 18));
                    p.ClosePath();
                    p.Fill();
                    RoundRect(3.5f, 18, 17, 3.5f, 1.2f, c);
                    Line(c, 2, 12, 1.5f, 12, 4);
                    Line(c, 2, 3, 6, 4.8f, 7.6f);
                    Line(c, 2, 21, 6, 19.2f, 7.6f);
                    break;
                case IconKind.Walk:
                    Circle(13, 4, 2.6f, c);
                    Line(c, 2.6f, 12.5f, 8, 11, 14.5f, 14.5f, 21.5f);
                    Line(c, 2.6f, 11, 14.5f, 7.5f, 21.5f);
                    Line(c, 2.4f, 12.3f, 9, 8, 12, 6.5f, 15);
                    Line(c, 2.4f, 12.3f, 9, 15.5f, 12.5f, 18, 13);
                    break;
                case IconKind.Car:
                    Begin(c);
                    p.MoveTo(P(3, 16));
                    p.LineTo(P(3, 12.5f));
                    p.LineTo(P(6.5f, 6.5f));
                    p.LineTo(P(17.5f, 6.5f));
                    p.LineTo(P(21, 12.5f));
                    p.LineTo(P(21, 16));
                    p.ClosePath();
                    p.Fill();
                    Poly(c2, 7.8f, 8.5f, 16.2f, 8.5f, 18.4f, 12, 5.6f, 12);
                    Circle(7.5f, 17, 2.8f, c);
                    Circle(16.5f, 17, 2.8f, c);
                    Circle(7.5f, 17, 1.2f, c2);
                    Circle(16.5f, 17, 1.2f, c2);
                    break;
                case IconKind.Lock:
                    p.BeginPath();
                    StrokeStyle(c, 2.6f);
                    p.MoveTo(P(7.5f, 11));
                    p.LineTo(P(7.5f, 8));
                    p.Arc(P(12, 8), 4.5f * s, Angle.Degrees(180), Angle.Degrees(360), ArcDirection.Clockwise);
                    p.LineTo(P(16.5f, 11));
                    p.Stroke();
                    RoundRect(4.5f, 10.5f, 15, 11.5f, 2.2f, c);
                    Circle(12, 15.5f, 1.8f, c2);
                    break;
                case IconKind.Check:
                    Line(c, 3.4f, 4.5f, 12.5f, 9.5f, 17.5f, 19.5f, 6.5f);
                    break;
                case IconKind.Info:
                    Circle(12, 12, 10, c);
                    Circle(12, 7.2f, 1.6f, c2);
                    Line(c2, 2.8f, 12, 11, 12, 17.5f);
                    break;
                case IconKind.Warn:
                    Begin(c);
                    p.MoveTo(P(12, 2.5f));
                    p.LineTo(P(22.5f, 21));
                    p.LineTo(P(1.5f, 21));
                    p.ClosePath();
                    p.Fill();
                    Line(c2, 2.6f, 12, 9, 12, 14.5f);
                    Circle(12, 18, 1.5f, c2);
                    break;
                case IconKind.Pin:
                    Begin(c);
                    p.MoveTo(P(12, 22.5f));
                    p.BezierCurveTo(P(7, 16), P(4.5f, 12.5f), P(4.5f, 9.5f));
                    p.Arc(P(12, 9.5f), 7.5f * s, Angle.Degrees(180), Angle.Degrees(360), ArcDirection.Clockwise);
                    p.BezierCurveTo(P(19.5f, 12.5f), P(17, 16), P(12, 22.5f));
                    p.ClosePath();
                    p.Fill();
                    Circle(12, 9.5f, 3, c2);
                    break;
                case IconKind.Gear:
                    Begin(c);
                    for (int i = 0; i < 16; i++)
                    {
                        float a0 = i * Mathf.PI / 8 - Mathf.PI / 32;
                        float rr = i % 2 == 0 ? 10.5f : 7.8f;
                        var p0 = P(12 + Mathf.Cos(a0) * rr, 12 + Mathf.Sin(a0) * rr);
                        var p1 = P(12 + Mathf.Cos(a0 + Mathf.PI / 8) * rr, 12 + Mathf.Sin(a0 + Mathf.PI / 8) * rr);
                        if (i == 0) p.MoveTo(p0);
                        else p.LineTo(p0);
                        p.LineTo(p1);
                    }
                    p.ClosePath();
                    p.Fill();
                    Circle(12, 12, 3.4f, c2);
                    break;
                case IconKind.Play:
                    Poly(c, 7, 3.5f, 20, 12, 7, 20.5f);
                    break;
                case IconKind.Pause:
                    RoundRect(5.5f, 4, 4.5f, 16, 1.2f, c);
                    RoundRect(14, 4, 4.5f, 16, 1.2f, c);
                    break;
                case IconKind.Save:
                    RoundRect(3.5f, 3.5f, 17, 17, 2.5f, c);
                    RoundRect(7, 3.5f, 9, 6, 1, c2);
                    Circle(12, 15, 3, c2);
                    break;
                case IconKind.Trophy:
                    Begin(c);
                    p.MoveTo(P(6.5f, 3));
                    p.LineTo(P(17.5f, 3));
                    p.LineTo(P(17.5f, 9));
                    p.BezierCurveTo(P(17.5f, 12.5f), P(15, 15), P(12, 15));
                    p.BezierCurveTo(P(9, 15), P(6.5f, 12.5f), P(6.5f, 9));
                    p.ClosePath();
                    p.Fill();
                    Line(c, 2, 6.5f, 5, 3.5f, 5, 3.5f, 8, 6.8f, 11);
                    Line(c, 2, 17.5f, 5, 20.5f, 5, 20.5f, 8, 17.2f, 11);
                    RoundRect(10.8f, 14, 2.4f, 4.5f, 0.5f, c);
                    RoundRect(7, 18.5f, 10, 3.2f, 1, c);
                    break;
                case IconKind.Help:
                    Circle(12, 12, 10.5f, c);
                    p.BeginPath();
                    StrokeStyle(c2, 2.6f);
                    p.Arc(P(12, 9.3f), 3.3f * s, Angle.Degrees(200), Angle.Degrees(430), ArcDirection.Clockwise);
                    p.LineTo(P(12, 14));
                    p.Stroke();
                    Circle(12, 18, 1.6f, c2);
                    break;
                case IconKind.Back:
                    Line(c, 3, 20, 12, 5, 12);
                    Line(c, 3, 11, 5.5f, 4.5f, 12, 11, 18.5f);
                    break;
                case IconKind.Trash:
                    RoundRect(3.5f, 5, 17, 2.6f, 1, c);
                    RoundRect(9, 2.5f, 6, 3, 1, c);
                    Poly(c, 5.5f, 8.5f, 18.5f, 8.5f, 17.2f, 21.5f, 6.8f, 21.5f);
                    Line(c2, 1.8f, 10, 11.5f, 10.3f, 18.5f);
                    Line(c2, 1.8f, 14, 11.5f, 13.7f, 18.5f);
                    break;
                case IconKind.Plus:
                    Line(c, 3.4f, 12, 4, 12, 20);
                    Line(c, 3.4f, 4, 12, 20, 12);
                    break;
                case IconKind.Exit:
                    Line(c, 2.6f, 13, 3.5f, 4.5f, 3.5f, 4.5f, 20.5f, 13, 20.5f);
                    Line(c, 2.8f, 10, 12, 21, 12);
                    Line(c, 2.8f, 16.5f, 7.5f, 21, 12, 16.5f, 16.5f);
                    break;
                case IconKind.Gamepad:
                    RoundRect(2, 7, 20, 11, 5.5f, c);
                    Line(c2, 2, 5.5f, 12.5f, 9.5f, 12.5f);
                    Line(c2, 2, 7.5f, 10.5f, 7.5f, 14.5f);
                    Circle(15.5f, 11, 1.4f, c2);
                    Circle(18, 13.8f, 1.4f, c2);
                    break;
                case IconKind.Keyboard:
                    RoundRect(1.5f, 6, 21, 12.5f, 2.2f, c);
                    for (int row = 0; row < 2; row++)
                    for (int k = 0; k < 5; k++)
                        RoundRect(3.6f + k * 3.6f, 8 + row * 3.2f, 2.4f, 2.2f, 0.5f, c2);
                    RoundRect(6.5f, 14.6f, 11, 2.2f, 0.6f, c2);
                    break;
                case IconKind.Heart:
                    Begin(c);
                    p.MoveTo(P(12, 21));
                    p.BezierCurveTo(P(4, 15.5f), P(2, 12), P(2, 8.5f));
                    p.BezierCurveTo(P(2, 5.5f), P(4.4f, 3.2f), P(7.2f, 3.2f));
                    p.BezierCurveTo(P(9.3f, 3.2f), P(11, 4.3f), P(12, 6.2f));
                    p.BezierCurveTo(P(13, 4.3f), P(14.7f, 3.2f), P(16.8f, 3.2f));
                    p.BezierCurveTo(P(19.6f, 3.2f), P(22, 5.5f), P(22, 8.5f));
                    p.BezierCurveTo(P(22, 12), P(20, 15.5f), P(12, 21));
                    p.ClosePath();
                    p.Fill();
                    break;
                case IconKind.Map:
                    Poly(c, 2.5f, 5.5f, 8.5f, 3, 8.5f, 18.5f, 2.5f, 21);
                    Poly(c, 9.5f, 3, 14.5f, 5.5f, 14.5f, 21, 9.5f, 18.5f);
                    Poly(c, 15.5f, 5.5f, 21.5f, 3, 21.5f, 18.5f, 15.5f, 21);
                    break;
                case IconKind.Bolt:
                    Poly(c, 13.5f, 1.5f, 4.5f, 13.5f, 11, 13.5f, 9.5f, 22.5f, 19.5f, 9.5f, 13, 9.5f);
                    break;
            }
        }

        /// <summary>Fills circle 1 minus circle 2 (used for the moon).</summary>
        static void Crescent(Painter2D p, Vector2 c1, float r1, Vector2 c2, float r2, Color col)
        {
            float d = Vector2.Distance(c1, c2);
            float a = (r1 * r1 - r2 * r2 + d * d) / (2 * d);
            float h = Mathf.Sqrt(Mathf.Max(0, r1 * r1 - a * a));
            var dir = (c2 - c1) / d;
            var mid = c1 + dir * a;
            var perp = new Vector2(-dir.y, dir.x);
            var i1 = mid + perp * h;
            var i2 = mid - perp * h;
            var pts = new List<Vector2>();
            float a1 = Mathf.Atan2(i1.y - c1.y, i1.x - c1.x), a2 = Mathf.Atan2(i2.y - c1.y, i2.x - c1.x);
            float away = Mathf.Atan2(-dir.y, -dir.x);
            AppendArc(pts, c1, r1, a1, a2, away);
            float b2 = Mathf.Atan2(i2.y - c2.y, i2.x - c2.x), b1 = Mathf.Atan2(i1.y - c2.y, i1.x - c2.x);
            float toward = Mathf.Atan2(-dir.y, -dir.x);
            AppendArc(pts, c2, r2, b2, b1, toward);
            p.BeginPath();
            p.fillColor = col;
            p.MoveTo(pts[0]);
            for (int i = 1; i < pts.Count; i++) p.LineTo(pts[i]);
            p.ClosePath();
            p.Fill();
        }

        /// <summary>Samples the arc from angle a to b that passes through angle 'via'.</summary>
        static void AppendArc(List<Vector2> pts, Vector2 c, float r, float a, float b, float via)
        {
            float Norm(float x) => Mathf.Repeat(x, Mathf.PI * 2);
            float sweepCcw = Norm(b - a);
            bool useCcw = Norm(via - a) <= sweepCcw;
            float sweep = useCcw ? sweepCcw : -(Mathf.PI * 2 - sweepCcw);
            const int n = 20;
            for (int i = 0; i <= n; i++)
            {
                float t = a + sweep * i / n;
                pts.Add(c + new Vector2(Mathf.Cos(t), Mathf.Sin(t)) * r);
            }
        }
    }
}
