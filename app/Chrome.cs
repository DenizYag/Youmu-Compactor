using System.Runtime.InteropServices;

namespace YoumuCompactor;

static class Win
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    /// Windows-11-Rundung und dezenter Neon-Rand für randlose Fenster.
    public static void Round(Form f)
    {
        f.HandleCreated += (_, _) =>
        {
            try
            {
                int round = 2; DwmSetWindowAttribute(f.Handle, 33, ref round, 4);
                int border = 0x00504610; // COLORREF (BGR): dunkles Cyan
                DwmSetWindowAttribute(f.Handle, 34, ref border, 4);
                int dark = 1; DwmSetWindowAttribute(f.Handle, 20, ref dark, 4);
            }
            catch { }
        };
    }

    public static void DragWindow(Form f)
    {
        ReleaseCapture();
        SendMessage(f.Handle, 0xA1, (IntPtr)2, IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
    }
}

/// Eigene Titelleiste: Logo, Neon-Schriftzug, Fenster-Knöpfe.
class TitleBar : Control
{
    readonly Form form;
    int hoverBtn = -1;
    const int BtnW = 48;
    public string Badge { get; set; }
    public string Status { get; set; }
    public double Progress { get; set; } = -1;
    /// Knopf links neben den Fensterknöpfen: fliegende Blätter an/aus.
    public Action LeafToggle;
    public bool LeafOn = true;

    public TitleBar(Form f)
    {
        form = f; Dock = DockStyle.Top; Height = 48;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        f.Resize += (_, _) => Invalidate();
    }

    Rectangle Btn(int i) => new(Width - BtnW * (4 - i), 0, BtnW, Height - 2);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = -1; for (int i = 0; i < 4; i++) if (Btn(i).Contains(e.Location)) h = i;
        if (h != hoverBtn) { hoverBtn = h; Invalidate(); }
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { hoverBtn = -1; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && hoverBtn < 0)
        {
            if (e.Clicks == 2) ToggleMax();
            else Win.DragWindow(form);
        }
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
            switch (hoverBtn)
            {
                case 0: LeafOn = !LeafOn; LeafToggle?.Invoke(); Invalidate(); break;
                case 1: form.WindowState = FormWindowState.Minimized; break;
                case 2: ToggleMax(); break;
                case 3: form.Close(); break;
            }
        base.OnMouseUp(e);
    }
    void ToggleMax()
    {
        form.WindowState = form.WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; Theme.Hq(g); g.Clear(Theme.Bg);
        // Logo + Schriftzug
        if (YoumuArt.Has) YoumuArt.Avatar(g, new RectangleF(15, 9, 30, 30), Theme.Cyan);
        else IconArt.Draw(g, new RectangleF(16, 10, 28, 28), false);
        using var f1 = Theme.Display(13f, FontStyle.Bold);
        using var f2 = Theme.Display(13f, FontStyle.Regular);
        Theme.GlowText(g, "YOUMU", f1, Theme.Cyan, new PointF(54, 14), 5);
        var w = Theme.Measure(g, "YOUMU", f1).Width;
        Theme.GlowText(g, "COMPACTOR", f2, Theme.Magenta, new PointF(58 + w, 14), 5);
        float x = 62 + w + Theme.Measure(g, "COMPACTOR", f2).Width + 14;
        if (!string.IsNullOrEmpty(Badge))
        {
            using var bf = Theme.Ui(7.5f, FontStyle.Bold);
            var bs = TextRenderer.MeasureText(Badge, bf);
            var br = new RectangleF(x, 16, bs.Width + 10, 18);
            using var bp = Theme.Round(br, 9);
            var bc = Badge == "ADMIN" ? Theme.Lime : Theme.Amber;
            using (var bb = new SolidBrush(Theme.A(bc, 30))) g.FillPath(bb, bp);
            using (var pen = new Pen(Theme.A(bc, 160))) g.DrawPath(pen, bp);
            Txt.Draw(g, Badge, bf, Rectangle.Round(br), bc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        // Status (z. B. laufender Scan) mittig
        if (!string.IsNullOrEmpty(Status))
        {
            using var sf = Theme.Ui(9f, FontStyle.Bold);
            var sw = TextRenderer.MeasureText(Status, sf).Width;
            int cx = Width / 2 - 150;
            Txt.Draw(g, Status, sf, new Rectangle(cx, 8, 300, 20), Theme.Cyan, TextFormatFlags.HorizontalCenter);
            if (Progress >= 0) Theme.Bar(g, new RectangleF(cx + 30, 30, 240, 5), Progress, Theme.Cyan, Theme.Magenta);
        }
        // Fensterknöpfe
        string[] glyph = { "", "", form.WindowState == FormWindowState.Maximized ? "" : "", "" };
        using var gf = Theme.Icon(9.5f);
        for (int i = 0; i < 4; i++)
        {
            var r = Btn(i);
            if (i == hoverBtn) { using var hb = new SolidBrush(i == 3 ? Theme.Red : Theme.Hover); g.FillRectangle(hb, r); }
            if (i == 0)
            {
                // eigenes Ahornblatt als Schalter (bunt = Blätter fliegen)
                Deco.Leaf(g, new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f - 1), 9, -20, LeafOn ? Theme.LeafOrange : Theme.Dim, LeafOn ? 240 : 150);
                if (!LeafOn) { using var xp = new Pen(Theme.Mute, 1.4f); g.DrawLine(xp, r.X + 15, r.Bottom - 14, r.Right - 15, r.Y + 13); }
                continue;
            }
            Txt.Draw(g, glyph[i], gf, r, i == hoverBtn ? Color.White : Theme.Mute, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        // Neon-Trennlinie
        using var lg = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, Height - 2, Math.Max(1, Width), 2), Theme.A(Theme.Cyan, 140), Theme.A(Theme.Magenta, 140), 0f);
        g.FillRectangle(lg, 0, Height - 1, Width, 1);
    }
}
