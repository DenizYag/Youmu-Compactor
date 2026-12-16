using System.Drawing.Drawing2D;
using System.Reflection;

namespace YoumuCompactor;

/// Youmu: kleine Chibi-Figur unten in der Seitenleiste, spricht per Sprechblase mit dem Nutzer.
/// Das Bild kommt aus app/assets/youmu.png (eingebettet) oder – falls vorhanden – aus
/// %LOCALAPPDATA%\YoumuCompactor\mascot.png. Ohne Bild erscheint nur die Sprechblase.
class Mascot : PaintedControl
{
    public enum Mood { Normal, Happy, Worried, Busy }

    string text = "";
    Mood mood = Mood.Normal;
    float t;
    readonly System.Windows.Forms.Timer anim = new() { Interval = 40 };
    readonly Image img = LoadImage();
    int tipIndex = -1;
    public Func<string> ContextTip;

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

    static Image LoadImage()
    {
        try
        {
            var own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YoumuCompactor", "mascot.png");
            if (File.Exists(own)) { using var fs = File.OpenRead(own); return Image.FromStream(new MemoryStream(ReadAll(fs))); }
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("assets\\youmu.png");
            return s == null ? null : Image.FromStream(new MemoryStream(ReadAll(s)));
        }
        catch { return null; }
    }
    static byte[] ReadAll(Stream s) { using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }

    public Mascot()
    {
        Dock = DockStyle.Bottom; Height = 380; BackColor = Theme.Bg; Cursor = Cursors.Hand;
        anim.Tick += (_, _) => { t += 0.04f; Invalidate(new Rectangle(0, Height - 190, Width, 190)); };
        anim.Start();
    }

    protected override void Dispose(bool disposing) { if (disposing) { anim.Dispose(); img?.Dispose(); } base.Dispose(disposing); }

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
        Theme.Petals(g, new RectangleF(0, 0, Width, Height), t, 7);
        int figH = img != null ? 200 : 0;
        // ---- Sprechblase (Kristallglas)
        if (text.Length > 0)
        {
            using var f = Theme.Ui(9f);
            using var nf = Theme.Ui(8f, FontStyle.Bold);
            int bw = Width - 28;
            var sz = TextRenderer.MeasureText(text, f, new Size(bw - 24, 400), TextFormatFlags.WordBreak);
            int bh = Math.Min(Height - figH - 20, sz.Height + 40);
            var br = new RectangleF(14, Height - figH - 14 - bh, bw, bh);
            Theme.Glass(g, br, 14, Theme.Cyan);
            if (img != null)
            {
                var tip = new[] { new PointF(70, br.Bottom - 1), new PointF(90, br.Bottom - 1), new PointF(76, br.Bottom + 12) };
                using (var tb = new SolidBrush(Theme.Surface2)) g.FillPolygon(tb, tip);
                using var tp = new Pen(Theme.A(Theme.Cyan, 120), 1.2f); g.DrawLine(tp, tip[0], tip[2]); g.DrawLine(tp, tip[1], tip[2]);
            }
            Txt.Draw(g, "YOUMU", nf, new Point((int)br.X + 12, (int)br.Y + 9), Theme.Magenta);
            Txt.Draw(g, text, f, new Rectangle((int)br.X + 12, (int)br.Y + 26, bw - 24, bh - 30), Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
        // ---- Figur (schwebt leicht)
        if (img != null)
        {
            float speed = mood == Mood.Busy ? 3.2f : 1.6f, bob = (float)Math.Sin(t * speed) * 4f;
            float h = figH - 14, w = h * img.Width / img.Height;
            var r = new RectangleF(22, Height - figH + 2 + bob, w, h);
            float sw = w * 0.55f - bob * 2;
            using (var sb = new SolidBrush(Theme.A(Theme.Cyan, 26))) g.FillEllipse(sb, r.X + w / 2 - sw / 2, Height - 12, sw, 6);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(img, r);
            Emote(g, new PointF(r.Right + 6, r.Y + 18));
        }
        using var vf = Theme.Ui(7.5f);
        Txt.Draw(g, "v" + Application.ProductVersion.Split('+')[0], vf, new Rectangle(Width - 70, Height - 22, 56, 16), Theme.Dim, TextFormatFlags.Right);
        using var lp = new Pen(Theme.Line); g.DrawLine(lp, Width - 1, 0, Width - 1, Height);
    }

    /// Kleine Stimmungs-Zeichen neben der Figur (Funkeln, Schweißtropfen, Punkte).
    void Emote(Graphics g, PointF p)
    {
        switch (mood)
        {
            case Mood.Happy:
                using (var sp = new SolidBrush(Theme.A(Theme.Cyan, 220)))
                    foreach (var (dx, dy, k) in new[] { (0f, 0f, 0f), (18f, 22f, 1.4f), (4f, 46f, 2.6f) })
                    {
                        float a = 0.55f + 0.45f * (float)Math.Sin(t * 5 + k), rr = 4f * a;
                        var c = new PointF(p.X + dx, p.Y + dy);
                        g.FillPolygon(sp, new[] { new PointF(c.X, c.Y - rr * 2), new PointF(c.X + rr * 0.5f, c.Y), new PointF(c.X, c.Y + rr * 2), new PointF(c.X - rr * 0.5f, c.Y) });
                    }
                break;
            case Mood.Worried:
                using (var dp = new GraphicsPath())
                {
                    float y = p.Y + (float)Math.Sin(t * 3) * 2;
                    dp.AddBezier(p.X + 6, y, p.X + 14, y + 10, p.X + 12, y + 18, p.X + 6, y + 18);
                    dp.AddBezier(p.X + 6, y + 18, p.X, y + 18, p.X - 2, y + 10, p.X + 6, y);
                    using var db = new SolidBrush(Theme.A(Color.FromArgb(150, 200, 255), 200)); g.FillPath(db, dp);
                }
                break;
            case Mood.Busy:
                using (var bb = new SolidBrush(Theme.A(Theme.Text, 200)))
                    for (int i = 0; i < 3; i++) { float a = (float)Math.Max(0, Math.Sin(t * 4 - i * 0.8)); g.FillEllipse(bb, p.X + i * 9, p.Y + 4 - a * 4, 5, 5); }
                break;
        }
    }
}
