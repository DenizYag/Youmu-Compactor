namespace YoumuCompactor;

/// Youmu: Chibi-Figur unten in der Seitenleiste, spricht per Sprechblase mit dem Nutzer.
/// Bild über YoumuArt (eingebettetes assets/youmu.png oder eigenes mascot.png). Ohne Bild: Geister-Wisp + Sprechblase.
class Mascot : PaintedControl
{
    public enum Mood { Normal, Happy, Worried, Busy }

    string text = "";
    Mood mood = Mood.Normal;
    float t;
    readonly System.Windows.Forms.Timer anim = new() { Interval = 50 };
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
        "Bei BIOS-Aufgaben kann ich den PC direkt ins BIOS neu starten – Knopf in der Aufgabe.",
    };

    public Mascot()
    {
        Dock = DockStyle.Bottom; Height = 380; BackColor = Theme.Bg; Cursor = Cursors.Hand;
        anim.Tick += (_, _) =>
        {
            // nichts zeichnen, wenn unsichtbar oder minimiert (spart CPU)
            if (!Visible || FindForm() is not { } f || f.WindowState == FormWindowState.Minimized) return;
            t += 0.05f; Invalidate();
        };
        anim.Start();
    }

    protected override void OnVisibleChanged(EventArgs e) { anim.Enabled = Visible; base.OnVisibleChanged(e); }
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
        Theme.Petals(g, new RectangleF(0, 0, Width, Height), t, 7);
        // Figur passt sich der verfügbaren Höhe an (kleines Fenster: kleiner bzw. nur Sprechblase)
        int figH = !YoumuArt.Has ? 0 : Height >= 340 ? 200 : Height >= 250 ? 130 : 0;
        var fig = figH > 0 ? YoumuArt.Figure(figH - 14, false, Theme.Cyan) : null;
        // ---- Sprechblase (Kristallglas)
        if (text.Length > 0)
        {
            using var f = Theme.Ui(9f);
            int bw = Width - 28;
            int bh = Math.Min(Height - figH - 20, Deco.BubbleHeight(text, bw, f));
            if (bh > 50)
                Deco.Bubble(g, new RectangleF(14, Height - figH - 14 - bh, bw, bh), text, mood == Mood.Worried ? Theme.Amber : Theme.Cyan, fig != null ? 'B' : 'N', f);
        }
        // ---- Figur (schwebt leicht) bzw. Geister-Wisp ohne Bild
        float speed = mood == Mood.Busy ? 3.2f : 1.6f, bob = (float)Math.Sin(t * speed) * 4f;
        if (fig != null)
        {
            float x = 22 - YoumuArt.Pad, y = Height - figH + 2 + bob - YoumuArt.Pad;
            float sw = (fig.Width - YoumuArt.Pad * 2) * 0.55f - bob * 2;
            using (var sb = new SolidBrush(Theme.A(Theme.Cyan, 26))) g.FillEllipse(sb, x + fig.Width / 2f - sw / 2, Height - 12, sw, 6);
            g.DrawImageUnscaled(fig, (int)x, (int)y);
            Emote(g, new PointF(x + fig.Width - YoumuArt.Pad + 6, y + YoumuArt.Pad + 18));
        }
        else if (Height > 120) Deco.Wisp(g, new PointF(48, Height - 70 + bob), 8, Theme.Silver, 140, t);
        using var vf = Theme.Ui(7.5f);
        Txt.Draw(g, "v" + Application.ProductVersion.Split('+')[0], vf, new Rectangle(Width - 70, Height - 22, 56, 16), Theme.Dim, TextFormatFlags.Right);
        using var lp = new Pen(Theme.Line); g.DrawLine(lp, Width - 1, 0, Width - 1, Height);
    }

    /// Kleine Stimmungs-Zeichen neben der Figur (Funkeln, Tropfen, Punkte) – eigene einfache Formen.
    void Emote(Graphics g, PointF p)
    {
        switch (mood)
        {
            case Mood.Happy:
                foreach (var (dx, dy, k) in new[] { (0f, 0f, 0f), (18f, 22f, 1.4f), (4f, 46f, 2.6f) })
                {
                    float a = 0.55f + 0.45f * (float)Math.Sin(t * 5 + k);
                    Deco.Sparkle(g, new PointF(p.X + dx, p.Y + dy), 2.6f * a + 0.6f, Theme.Cyan, 220);
                }
                break;
            case Mood.Worried:
                using (var dp = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    float y = p.Y + (float)Math.Sin(t * 3) * 2;
                    dp.AddBezier(p.X + 6, y, p.X + 14, y + 10, p.X + 12, y + 18, p.X + 6, y + 18);
                    dp.AddBezier(p.X + 6, y + 18, p.X, y + 18, p.X - 2, y + 10, p.X + 6, y);
                    using var db = new SolidBrush(Theme.A(Theme.Silver, 200)); g.FillPath(db, dp);
                }
                break;
            case Mood.Busy:
                using (var bb = new SolidBrush(Theme.A(Theme.Text, 200)))
                    for (int i = 0; i < 3; i++) { float a = (float)Math.Max(0, Math.Sin(t * 4 - i * 0.8)); g.FillEllipse(bb, p.X + i * 9, p.Y + 4 - a * 4, 5, 5); }
                break;
        }
    }
}
