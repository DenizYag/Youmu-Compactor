namespace YoumuCompactor;

/// Youmu: Chibi-Figur unten in der Seitenleiste, spricht per Sprechblase mit dem Nutzer.
/// Bild über YoumuArt (eingebettetes assets/youmu.png oder eigenes mascot.png). Ohne Bild: Geister-Wisp + Sprechblase.
class Mascot : PaintedControl
{
    /// Surprised = staunen (große Funde, viel Platz, Warnungen), Sly = verschmitzt (Tipps). Neue Werte nur hinten anfügen.
    public enum Mood { Normal, Happy, Worried, Busy, Surprised, Sly }

    /// Stimmung aus dem Text verfeinern: Tipps wirken verschmitzt, »Fertig«/»erledigt« fröhlich.
    /// Besorgt und Staunen bleiben, wie sie sind.
    public static Mood Infer(string text, Mood m)
    {
        if (string.IsNullOrWhiteSpace(text) || m is Mood.Worried or Mood.Surprised or Mood.Sly) return m;
        var t = text.TrimStart();
        if (t.StartsWith("Tipp", StringComparison.OrdinalIgnoreCase)) return Mood.Sly;
        if (m == Mood.Normal && System.Text.RegularExpressions.Regex.IsMatch(t, @"\b(Fertig|erledigt|geschafft)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return Mood.Happy;
        return m;
    }

    string text = "";
    Mood mood = Mood.Normal;
    float t;
    readonly System.Windows.Forms.Timer anim = new() { Interval = 50 };
    int tipIndex = -1;
    public Func<string> ContextTip;

    public static readonly string[] Tips =
    {
        "Aufgabe anklicken = Details.",
        "Alles lässt sich unter »Rückgängig« zurückholen.",
        "Oft gespielte Spiele gehören auf die SSD.",
        "Ein Neustart pro Woche hält Windows frisch.",
        "Staub = heiße CPU. Ab und zu auspusten!",
        "»Behalten« markieren = ich frag nicht mehr.",
        "BIOS-Aufgaben: Ich kann direkt ins BIOS neu starten.",
        "Eigene Bilder für mich: PNGs in %LOCALAPPDATA%\\YoumuCompactor\\figuren.",
    };

    // Pose (welches Bild, gespiegelt, Tönung) und weiche Überblendung beim Wechsel
    (int Pose, bool Flip, int Tint) shown = (-1, false, 0), prev = (-1, false, 0);
    float fadeAt = -10;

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

    protected override void OnVisibleChanged(EventArgs e) { AnimUpdate(); base.OnVisibleChanged(e); }
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (FindForm() is { } f) f.SizeChanged += (_, _) => AnimUpdate(); // minimiert = Zeitgeber aus, Zurückholen = wieder an
        AnimUpdate();
    }
    void AnimUpdate() => anim.Enabled = Visible && FindForm() is { WindowState: not FormWindowState.Minimized };
    protected override void Dispose(bool disposing) { if (disposing) anim.Dispose(); base.Dispose(disposing); }

    public void Say(string s, Mood m = Mood.Normal) { text = s ?? ""; mood = Infer(text, m); Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        var c = ContextTip?.Invoke();
        if (!string.IsNullOrEmpty(c) && tipIndex == -1) { tipIndex = 0; Say(c, mood == Mood.Busy ? Mood.Busy : Mood.Sly); return; }
        tipIndex = (tipIndex + 1) % Tips.Length;
        Say("Tipp: " + Tips[tipIndex], Mood.Sly);
        if (tipIndex == Tips.Length - 1) tipIndex = -1;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Hq(g); Deco.Backdrop(g, this);
        Theme.Petals(g, new RectangleF(0, 0, Width, Height), t, 6);
        Deco.FallingLeaves(g, new RectangleF(0, 0, Width, Height), t, 6);
        // Figur passt sich der verfügbaren Höhe an (kleines Fenster: kleiner bzw. nur Sprechblase)
        int figH = !YoumuArt.Has ? 0 : Height >= 340 ? 200 : Height >= 250 ? 130 : 0;
        // ---- Sprechblase vorab einpassen: erst Schrift verkleinern, dann Figur kleiner, zuletzt kürzt Bubble mit »…«
        Font bf = null; int bh = 0, bw = Width - 28;
        if (text.Length > 0)
        {
            (bf, bh) = Deco.FitBubble(text, bw, Height - figH - 20);
            if (bh > Height - figH - 20 && figH > 130 && Height >= 250) { figH = 130; bf.Dispose(); (bf, bh) = Deco.FitBubble(text, bw, Height - figH - 20); }
            bh = Math.Min(bh, Height - figH - 20);
        }
        var want = PoseNow();
        if (want != shown) { prev = shown; shown = want; fadeAt = t; }
        Bitmap Fig((int Pose, bool Flip, int Tint) k) => figH > 0 && k.Pose >= 0 ? YoumuArt.Figure(figH - 14, k.Flip, Theme.Cyan, false, k.Pose, Color.FromArgb(k.Tint)) : null;
        var fig = Fig(shown);
        float fade = Math.Clamp((t - fadeAt) / 0.6f, 0, 1);
        var old = fade < 1 ? Fig(prev) : null;
        // ---- Sprechblase (Kristallglas)
        if (bf != null)
        {
            if (bh > 50)
                Deco.Bubble(g, new RectangleF(14, Height - figH - 14 - bh, bw, bh), text, mood == Mood.Worried ? Theme.Amber : Theme.Cyan, fig != null ? 'B' : 'N', bf);
            bf.Dispose();
        }
        // ---- Figur (schwebt leicht) bzw. Geister-Wisp ohne Bild
        float speed = mood == Mood.Busy ? 3.2f : 1.6f, bob = (float)Math.Sin(t * speed) * 4f;
        if (fig != null)
        {
            float x = 22 - YoumuArt.Pad, y = Height - figH + 2 + bob - YoumuArt.Pad;
            float sw = (fig.Width - YoumuArt.Pad * 2) * 0.55f - bob * 2;
            using (var sb = new SolidBrush(Theme.A(Theme.Cyan, 26))) g.FillEllipse(sb, x + fig.Width / 2f - sw / 2, Height - 12, sw, 6);
            if (old != null)
            {
                Faded(g, old, (int)x, (int)(Height - figH + 2 + bob - YoumuArt.Pad - (old.Height - fig.Height)), 1 - fade);
                Faded(g, fig, (int)x, (int)y, fade);
            }
            else g.DrawImageUnscaled(fig, (int)x, (int)y);
            Emote(g, new PointF(x + fig.Width - YoumuArt.Pad + 6, y + YoumuArt.Pad + 18));
        }
        else if (Height > 120) Deco.Wisp(g, new PointF(48, Height - 70 + bob), 8, Theme.Silver, 140, t);
        using var vf = Theme.Ui(7.5f);
        Txt.Draw(g, "v" + Application.ProductVersion.Split('+')[0], vf, new Rectangle(Width - 70, Height - 22, 56, 16), Theme.Dim, TextFormatFlags.Right);
        using var lp = new Pen(Theme.Line); g.DrawLine(lp, Width - 1, 0, Width - 1, Height);
    }

    /// Welches Bild gerade gezeigt wird: fröhlich/verschmitzt/staunend = passende Pose (YoumuArt.PoseFor), besorgt =
    /// staunende Pose (sonst erstes Bild) leicht bernstein getönt,
    /// beschäftigt = alle ~8 s Wechsel durch alle Bilder (auch eigene Figuren), dabei abwechselnd gespiegelt,
    /// normal = meist erstes Bild, alle ~14 s kurz ein anderes.
    (int, bool, int) PoseNow()
    {
        int n = YoumuArt.Count;
        if (n == 0) return (-1, false, 0);
        switch (mood)
        {
            case Mood.Happy: case Mood.Sly: case Mood.Surprised: return (YoumuArt.PoseFor(mood, text), false, 0);
            case Mood.Worried: return (YoumuArt.PoseFor(mood, text), false, Theme.A(Theme.Amber, 80).ToArgb());
            case Mood.Busy:
                {
                    int k = (int)(t / 8);
                    return (k % n, n == 1 ? k % 2 == 1 : k / n % 2 == 1, 0);
                }
            default:
                {
                    int k = (int)(t / 14);
                    return (n > 1 && (t % 14) > 10 ? 1 + k % (n - 1) : 0, false, 0);
                }
        }
    }

    static void Faded(Graphics g, Bitmap b, int x, int y, float a)
    {
        if (a <= 0.01f) return;
        if (a >= 0.99f) { g.DrawImageUnscaled(b, x, y); return; }
        using var ia = new System.Drawing.Imaging.ImageAttributes();
        ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = a });
        g.DrawImage(b, new Rectangle(x, y, b.Width, b.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel, ia);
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
                // kleines Herz (eigene Form), steigt langsam auf
                {
                    float hy = p.Y - 6 - (t * 6 % 14), hs = 5.5f;
                    using var hp = new System.Drawing.Drawing2D.GraphicsPath();
                    float hx = p.X + 22;
                    hp.AddBezier(hx, hy + hs * 0.4f, hx - hs * 1.1f, hy - hs * 0.5f, hx - hs * 0.4f, hy - hs * 1.2f, hx, hy - hs * 0.45f);
                    hp.AddBezier(hx, hy - hs * 0.45f, hx + hs * 0.4f, hy - hs * 1.2f, hx + hs * 1.1f, hy - hs * 0.5f, hx, hy + hs * 0.4f);
                    using var hb = new SolidBrush(Theme.A(Theme.Magenta, 200)); g.FillPath(hb, hp);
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
            case Mood.Surprised:
                // drei kurze Staun-Striche über dem Kopf (eigene einfache Form)
                using (var sp = new Pen(Theme.A(Theme.Cyan, 220), 2f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                {
                    float j = (float)Math.Sin(t * 6) * 1.5f;
                    g.DrawLine(sp, p.X - 2, p.Y - 4 + j, p.X - 6, p.Y - 14 + j);
                    g.DrawLine(sp, p.X + 6, p.Y - 2 + j, p.X + 8, p.Y - 13 + j);
                    g.DrawLine(sp, p.X + 12, p.Y + 4 + j, p.X + 20, p.Y - 4 + j);
                }
                break;
            case Mood.Sly:
                {
                    float a = 0.55f + 0.45f * (float)Math.Sin(t * 4);
                    Deco.Sparkle(g, new PointF(p.X + 4, p.Y + 2), 3.2f * a + 0.8f, Theme.Magenta, 220);
                }
                break;
            case Mood.Busy:
                using (var bb = new SolidBrush(Theme.A(Theme.Text, 200)))
                    for (int i = 0; i < 3; i++) { float a = (float)Math.Max(0, Math.Sin(t * 4 - i * 0.8)); g.FillEllipse(bb, p.X + i * 9, p.Y + 4 - a * 4, 5, 5); }
                break;
        }
    }
}
