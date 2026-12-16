using System.Drawing.Drawing2D;

namespace YoumuCompactor;

/// »Kiri«: eigenes Maskottchen – ein kleiner Gartengeist mit Kirschblüte und Mini-Besen.
/// Wohnt unten in der Seitenleiste und spricht per Sprechblase mit dem Nutzer.
class Mascot : PaintedControl
{
    public enum Mood { Normal, Happy, Worried, Busy }

    string text = "";
    Mood mood = Mood.Normal;
    float t;                       // Animationszeit
    int blink;                     // Frames bis Augen wieder auf
    readonly System.Windows.Forms.Timer anim = new() { Interval = 40 };
    readonly Random rnd = new();
    int tipIndex = -1;
    public Func<string> ContextTip;   // liefert einen passenden Tipp zur aktuellen Seite/Lage

    static readonly string[] Tips =
    {
        "Klick auf eine Aufgabe – dann klappt sie auf und ich erklär sie dir genauer.",
        "Alles, was ich ändere, kannst du unter »Rückgängig« zurückholen.",
        "Spiele, die du oft spielst, gehören auf die SSD. Alte Spiele dürfen auf die HDD.",
        "Ein Neustart pro Woche hält Windows frisch.",
        "Staub = heiße CPU. Einmal im Jahr den PC vorsichtig auspusten!",
        "Unter »Sensoren« siehst du live, wie warm dein PC ist.",
        "Was du behalten willst, markierst du mit »Behalten« – dann frag ich nicht mehr.",
        "C: sollte nur Windows und Programme tragen. Fotos & Downloads ziehen um.",
    };

    public Mascot()
    {
        Dock = DockStyle.Bottom; Height = 300; BackColor = Theme.Bg; Cursor = Cursors.Hand;
        anim.Tick += (_, _) =>
        {
            t += 0.04f;
            if (blink > 0) blink--; else if (rnd.Next(110) == 0) blink = 4;
            Invalidate(new Rectangle(0, Height - 130, Width, 130));
        };
        anim.Start();
    }

    protected override void Dispose(bool disposing) { if (disposing) anim.Dispose(); base.Dispose(disposing); }

    public void Say(string s, Mood m = Mood.Normal) { text = s ?? ""; mood = m; Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        var c = ContextTip?.Invoke();
        if (!string.IsNullOrEmpty(c) && tipIndex == -1) { tipIndex = 0; Say(c, mood == Mood.Busy ? Mood.Busy : Mood.Normal); return; }
        tipIndex = (tipIndex + 1) % Tips.Length;
        Say("Tipp: " + Tips[tipIndex], mood == Mood.Busy ? Mood.Busy : Mood.Happy);
        if (tipIndex == Tips.Length - 1) tipIndex = -1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Hq(g); g.Clear(BackColor);
        // ---- Sprechblase
        if (text.Length > 0)
        {
            using var f = Theme.Ui(9f);
            using var nf = Theme.Ui(8f, FontStyle.Bold);
            int bw = Width - 28;
            var sz = TextRenderer.MeasureText(text, f, new Size(bw - 24, 400), TextFormatFlags.WordBreak);
            int bh = Math.Min(Height - 150, sz.Height + 40);
            var br = new RectangleF(14, Height - 132 - bh, bw, bh);
            using (var bp = Theme.Round(br, 14))
            {
                using var bb = new SolidBrush(Theme.Surface2); g.FillPath(bb, bp);
                using var pen = new Pen(Theme.A(Theme.Cyan, 110), 1.2f); g.DrawPath(pen, bp);
            }
            // Spitze zum Geist
            var tip = new[] { new PointF(56, br.Bottom - 1), new PointF(76, br.Bottom - 1), new PointF(60, br.Bottom + 12) };
            using (var tb = new SolidBrush(Theme.Surface2)) g.FillPolygon(tb, tip);
            using (var tp = new Pen(Theme.A(Theme.Cyan, 110), 1.2f)) { g.DrawLine(tp, tip[0], tip[2]); g.DrawLine(tp, tip[1], tip[2]); }
            Txt.Draw(g, "KIRI", nf, new Point((int)br.X + 12, (int)br.Y + 9), Theme.Magenta);
            Txt.Draw(g, text, f, new Rectangle((int)br.X + 12, (int)br.Y + 26, bw - 24, bh - 30), Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
        // ---- Geist
        float bob = (float)Math.Sin(t * (mood == Mood.Busy ? 3.2f : 1.6f)) * 4f;
        DrawGhost(g, new RectangleF(30, Height - 118 + bob, 96, 104), mood, blink > 0, t);
        // Schatten
        float sw = 50 - bob * 2;
        using (var sb = new SolidBrush(Theme.A(Theme.Cyan, 22))) g.FillEllipse(sb, 78 - sw / 2, Height - 12, sw, 6);
        // Version klein rechts unten
        using var vf = Theme.Ui(7.5f);
        Txt.Draw(g, "v" + Application.ProductVersion.Split('+')[0], vf, new Rectangle(Width - 70, Height - 22, 56, 16), Theme.Dim, TextFormatFlags.Right);
        using var lp = new Pen(Theme.Line); g.DrawLine(lp, Width - 1, 0, Width - 1, Height);
    }

    /// Zeichnet Kiri in ein Rechteck (auch fürs App-Icon nutzbar).
    public static void DrawGhost(Graphics g, RectangleF r, Mood mood, bool eyesClosed, float time = 0)
    {
        float s = r.Width, x0 = r.X, y0 = r.Y, h = r.Height;
        PointF P(float fx, float fy) => new(x0 + fx * s, y0 + fy * h);

        // Leuchten
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(x0 - s * 0.15f, y0 - h * 0.1f, s * 1.3f, h * 1.2f);
            using var pg = new PathGradientBrush(gp) { CenterColor = Theme.A(Theme.Cyan, 46), SurroundColors = new[] { Color.Transparent } };
            g.FillPath(pg, gp);
        }

        // Körper: runder Tropfen mit geschwungenem Schweif rechts unten
        using var body = new GraphicsPath();
        float wag = (float)Math.Sin(time * 2.4f) * 0.03f;
        body.AddBezier(P(0.5f, 0.04f), P(0.80f, 0.04f), P(0.95f, 0.28f), P(0.94f, 0.52f));
        body.AddBezier(P(0.94f, 0.52f), P(0.93f, 0.74f), P(0.82f, 0.86f), P(0.70f, 0.90f));
        body.AddBezier(P(0.70f, 0.90f), P(0.80f + wag, 0.94f), P(0.92f + wag, 0.95f), P(0.98f + wag, 0.90f));
        body.AddBezier(P(0.98f + wag, 0.90f), P(0.92f + wag, 1.02f), P(0.70f, 1.03f), P(0.55f, 0.96f));
        body.AddBezier(P(0.55f, 0.96f), P(0.25f, 0.94f), P(0.06f, 0.78f), P(0.06f, 0.52f));
        body.AddBezier(P(0.06f, 0.52f), P(0.06f, 0.26f), P(0.22f, 0.04f), P(0.5f, 0.04f));
        body.CloseFigure();
        using (var pg = new PathGradientBrush(body) { CenterPoint = P(0.42f, 0.38f), CenterColor = Color.FromArgb(255, 255, 255), SurroundColors = new[] { Color.FromArgb(196, 238, 226) } })
            g.FillPath(pg, body);
        using (var op = new Pen(Color.FromArgb(150, 120, 214, 186), Math.Max(1f, s * 0.018f))) g.DrawPath(op, body);

        // Ärmchen
        using (var ab = new SolidBrush(Color.FromArgb(232, 248, 242)))
        using (var ap = new Pen(Color.FromArgb(140, 120, 214, 186), Math.Max(1f, s * 0.014f)))
        {
            float wave = mood == Mood.Happy ? (float)Math.Sin(time * 6f) * 0.04f : 0;
            var la = new RectangleF(P(0.0f, 0.56f - wave).X, P(0, 0.56f - wave).Y, s * 0.14f, h * 0.11f);
            g.FillEllipse(ab, la); g.DrawEllipse(ap, la);
        }

        // Mini-Besen rechts (Aufräum-Geist)
        using (var stick = new Pen(Color.FromArgb(196, 150, 110), Math.Max(1.4f, s * 0.035f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(stick, P(0.98f, 0.34f), P(0.86f, 0.80f));
        using (var bristle = new GraphicsPath())
        {
            bristle.AddPolygon(new[] { P(0.84f, 0.74f), P(0.92f, 0.77f), P(0.93f, 0.95f), P(0.74f, 0.90f) });
            using var bb = new SolidBrush(Theme.Amber); g.FillPath(bb, bristle);
            using var bp = new Pen(Color.FromArgb(160, 150, 100, 30), Math.Max(1f, s * 0.012f)); g.DrawPath(bp, bristle);
        }
        using (var hb = new SolidBrush(Color.FromArgb(232, 248, 242)))
        {
            var ha = new RectangleF(P(0.86f, 0.50f).X, P(0, 0.50f).Y, s * 0.13f, h * 0.10f);
            g.FillEllipse(hb, ha);
        }

        // Augen
        using var eye = new SolidBrush(Color.FromArgb(28, 34, 66));
        using var eyePen = new Pen(Color.FromArgb(28, 34, 66), Math.Max(1.4f, s * 0.035f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        foreach (var ex in new[] { 0.36f, 0.62f })
        {
            var c = P(ex, 0.46f);
            float ew = s * 0.11f, eh = h * 0.15f;
            if (eyesClosed || mood == Mood.Happy)
                g.DrawArc(eyePen, c.X - ew / 2, c.Y - eh * 0.1f, ew, eh * 0.5f, 200, 140);
            else
            {
                g.FillEllipse(eye, c.X - ew / 2, c.Y - eh / 2, ew, eh);
                using var hl = new SolidBrush(Color.White);
                g.FillEllipse(hl, c.X - ew * 0.25f, c.Y - eh * 0.36f, ew * 0.4f, ew * 0.4f);
                g.FillEllipse(hl, c.X + ew * 0.08f, c.Y + eh * 0.12f, ew * 0.18f, ew * 0.18f);
            }
        }
        if (mood == Mood.Worried)
            foreach (var (a, b) in new[] { (P(0.29f, 0.32f), P(0.41f, 0.35f)), (P(0.69f, 0.32f), P(0.57f, 0.35f)) })
            { using var bp = new Pen(Color.FromArgb(28, 34, 66), Math.Max(1f, s * 0.02f)) { StartCap = LineCap.Round, EndCap = LineCap.Round }; g.DrawLine(bp, a, b); }

        // Bäckchen
        using (var blush = new SolidBrush(Color.FromArgb(110, 255, 140, 180)))
        {
            g.FillEllipse(blush, P(0.20f, 0.56f).X, P(0, 0.56f).Y, s * 0.12f, h * 0.06f);
            g.FillEllipse(blush, P(0.67f, 0.56f).X, P(0, 0.56f).Y, s * 0.12f, h * 0.06f);
        }
        // Mund
        using (var mp = new Pen(Color.FromArgb(28, 34, 66), Math.Max(1f, s * 0.022f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            var m = P(0.49f, 0.60f);
            if (mood == Mood.Worried) g.DrawArc(mp, m.X - s * 0.04f, m.Y + h * 0.01f, s * 0.08f, h * 0.05f, 200, 140);
            else if (mood == Mood.Busy) g.DrawEllipse(mp, m.X - s * 0.02f, m.Y, s * 0.04f, h * 0.04f);
            else g.DrawArc(mp, m.X - s * 0.05f, m.Y - h * 0.03f, s * 0.10f, h * 0.06f, 20, 140);
        }

        // Kirschblüte auf dem Kopf
        var fc = P(0.30f, 0.12f); float pr = s * 0.075f;
        using (var pb = new SolidBrush(Theme.Magenta))
        using (var pl = new SolidBrush(Color.FromArgb(255, 214, 230)))
            for (int i = 0; i < 5; i++)
            {
                double a = Math.PI * 2 * i / 5 - Math.PI / 2 + 0.3;
                float px = fc.X + (float)Math.Cos(a) * pr * 0.9f, py = fc.Y + (float)Math.Sin(a) * pr * 0.9f;
                g.FillEllipse(pb, px - pr * 0.62f, py - pr * 0.62f, pr * 1.24f, pr * 1.24f);
                g.FillEllipse(pl, px - pr * 0.3f, py - pr * 0.3f, pr * 0.6f, pr * 0.6f);
            }
        using (var cb = new SolidBrush(Theme.Amber)) g.FillEllipse(cb, fc.X - pr * 0.32f, fc.Y - pr * 0.32f, pr * 0.64f, pr * 0.64f);

        // Funken bei guter Laune
        if (mood == Mood.Happy)
            using (var sp = new SolidBrush(Theme.A(Theme.Cyan, 200)))
                foreach (var (fx, fy, k) in new[] { (0.02f, 0.18f, 0f), (1.02f, 0.10f, 1.3f), (0.98f, 0.62f, 2.1f) })
                {
                    float a = 0.5f + 0.5f * (float)Math.Sin(time * 5 + k), rr = s * 0.035f * a;
                    var c = P(fx, fy);
                    g.FillPolygon(sp, new[] { new PointF(c.X, c.Y - rr * 2), new PointF(c.X + rr * 0.5f, c.Y), new PointF(c.X, c.Y + rr * 2), new PointF(c.X - rr * 0.5f, c.Y) });
                }
    }
}
