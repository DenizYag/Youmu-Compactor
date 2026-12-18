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
            catch (Exception ex) { Protokoll.Fehler("Fensterrand setzen", ex); }
        };
    }

    /// Zeigt den Fokusrahmen sofort (sonst erst nach der ersten Tastenbewegung): für Dialoge, deren Standardknopf Enter auslöst.
    public static void FokusZeigen(Form f) => SendMessage(f.Handle, 0x128, (IntPtr)((1 << 16) | 2), IntPtr.Zero); // WM_UPDATEUISTATE: UIS_CLEAR, UISF_HIDEFOCUS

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
    const int BtnW = 48, AnleitungW = 124, Anz = 5;   // Knöpfe von links: Anleitung, Blätter, Minimieren, Maximieren, Schließen
    public string Badge { get; set; }
    public string Status { get; set; }
    public double Progress { get; set; } = -1;
    /// Knopf ganz links in der Knopfreihe: öffnet die Anleitung.
    public Action AnleitungOeffnen;
    /// Knopf links neben den Fensterknöpfen: fliegende Blätter an/aus.
    public Action LeafToggle;
    public bool LeafOn = true;

    readonly ToolTip tip = new();
    int fokusBtn;              // Knopf, den die Tastatur gerade ansteuert (Pfeiltasten links/rechts)
    Keys tasteGedrueckt;

    public TitleBar(Form f)
    {
        form = f; Dock = DockStyle.Top; Height = 48;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        f.Resize += (_, _) => Invalidate();
        TabStop = true; AccessibleName = "Fensterleiste"; AccessibleRole = AccessibleRole.TitleBar;
        f.Load += (_, _) => TabReihenfolge(f);
    }

    /// Tab-Reihenfolge = sichtbare Reihenfolge: Titelleiste, Navigation, dann der übrige Fensterinhalt.
    static void TabReihenfolge(Form f)
    {
        int n = 2;
        foreach (Control c in f.Controls) c.TabIndex = c is TitleBar ? 0 : c is NavBar ? 1 : n++;
    }

    Rectangle Btn(int i)
    {
        int x = Width;
        for (int k = Anz - 1; k >= i; k--) x -= k == 0 ? AnleitungW : BtnW;
        return new(x, 0, i == 0 ? AnleitungW : BtnW, Height - 2);
    }

    string BtnName(int i) => i switch
    {
        0 => "Anleitung",
        1 => LeafOn ? "Fliegende Blätter ausschalten" : "Fliegende Blätter einschalten",
        2 => "Minimieren",
        3 => form.WindowState == FormWindowState.Maximized ? "Wiederherstellen" : "Maximieren",
        _ => "Schließen",
    };

    void Aktion(int i)
    {
        switch (i)
        {
            case 0: AnleitungOeffnen?.Invoke(); break;
            case 1: LeafOn = !LeafOn; LeafToggle?.Invoke(); Invalidate(); break;
            case 2: form.WindowState = FormWindowState.Minimized; break;
            case 3: ToggleMax(); break;
            case 4: form.Close(); break;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = -1; for (int i = 0; i < Anz; i++) if (Btn(i).Contains(e.Location)) h = i;
        if (h != hoverBtn) { hoverBtn = h; tip.SetToolTip(this, h >= 0 ? BtnName(h) : ""); Invalidate(); }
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
        if (e.Button == MouseButtons.Left && hoverBtn >= 0) Aktion(hoverBtn);
        base.OnMouseUp(e);
    }

    // ---- Tastatur: Tab erreicht die Leiste, Pfeiltasten wählen den Knopf, Enter/Leertaste lösen aus
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right || base.IsInputKey(k);
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { tasteGedrueckt = Keys.None; Invalidate(); base.OnLostFocus(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left && fokusBtn > 0) { fokusBtn--; Invalidate(); e.Handled = true; }
        else if (e.KeyCode == Keys.Right && fokusBtn < Anz - 1) { fokusBtn++; Invalidate(); e.Handled = true; }
        else if (e.KeyCode is Keys.Enter or Keys.Space) { tasteGedrueckt = e.KeyCode; e.Handled = e.SuppressKeyPress = true; }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode == tasteGedrueckt && tasteGedrueckt != Keys.None) { tasteGedrueckt = Keys.None; e.Handled = true; Aktion(fokusBtn); }
        base.OnKeyUp(e);
    }

    // ---- Vorlesen: die gezeichneten Knöpfe als Kinder der Leiste
    protected override AccessibleObject CreateAccessibilityInstance() => new ZeichenTeile(this, () =>
        Enumerable.Range(0, Anz).Select(i => new ZeichenTeile.Teil(BtnName(i), AccessibleRole.PushButton, Btn(i), AccessibleStates.Focusable, () => Aktion(i))).ToList());

    protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }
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
        string[] glyph = { "\uE897", "", "\uE921", form.WindowState == FormWindowState.Maximized ? "\uE923" : "\uE922", "\uE8BB" };
        using var gf = Theme.Icon(9.5f);
        for (int i = 0; i < Anz; i++)
        {
            var r = Btn(i);
            if (i == hoverBtn) { using var hb = new SolidBrush(i == Anz - 1 ? Theme.Red : Theme.Hover); g.FillRectangle(hb, r); }
            if (i == 0)
            {
                // Symbol mit Beschriftung: die Anleitung ist der einzige Knopf mit Text
                var farbe = i == hoverBtn ? Color.White : Theme.Mute;
                Txt.Draw(g, glyph[0], gf, new Rectangle(r.X + 8, r.Y, 24, r.Height), farbe, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                using var tf = Theme.Ui(9f, FontStyle.Bold);
                Txt.Draw(g, "Anleitung", tf, new Rectangle(r.X + 34, r.Y, r.Width - 38, r.Height), farbe, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                continue;
            }
            if (i == 1)
            {
                // eigenes Ahornblatt als Schalter (bunt = Blätter fliegen)
                Deco.Leaf(g, new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f - 1), 9, -20, LeafOn ? Theme.LeafOrange : Theme.Dim, LeafOn ? 240 : 150);
                if (!LeafOn) { using var xp = new Pen(Theme.Mute, 1.4f); g.DrawLine(xp, r.X + 15, r.Bottom - 14, r.Right - 15, r.Y + 13); }
                continue;
            }
            Txt.Draw(g, glyph[i], gf, r, i == hoverBtn ? Color.White : Theme.Mute, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        if (Focused && ShowFocusCues) Theme.FocusRing(g, RectangleF.Inflate(Btn(fokusBtn), -5, -7), 6);
        // Neon-Trennlinie
        using var lg = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, Height - 2, Math.Max(1, Width), 2), Theme.A(Theme.Cyan, 140), Theme.A(Theme.Magenta, 140), 0f);
        g.FillRectangle(lg, 0, Height - 1, Width, 1);
    }
}

/// Vorlesen für gezeichnete Bedienelemente, die aus mehreren Rechtecken bestehen (Titelleistenknöpfe, Navigation, Kacheln):
/// jedes Rechteck wird ein Kind des Steuerelements mit Namen, Rolle und Standardaktion.
class ZeichenTeile : Control.ControlAccessibleObject
{
    public record Teil(string Name, AccessibleRole Rolle, Rectangle Rect, AccessibleStates Zustand, Action Aktion);

    readonly Func<List<Teil>> teile;
    public ZeichenTeile(Control besitzer, Func<List<Teil>> teile) : base(besitzer) { this.teile = teile; }

    public override int GetChildCount() => teile().Count;
    public override AccessibleObject GetChild(int index) => index >= 0 && index < teile().Count ? new Kind(this, Owner, teile, index) : null;

    class Kind : AccessibleObject
    {
        readonly AccessibleObject eltern; readonly Control besitzer; readonly Func<List<Teil>> teile; readonly int index;
        public Kind(AccessibleObject eltern, Control besitzer, Func<List<Teil>> teile, int index) { this.eltern = eltern; this.besitzer = besitzer; this.teile = teile; this.index = index; }

        Teil T => teile()[index];
        public override string Name { get => T.Name; set { } }
        public override AccessibleRole Role => T.Rolle;
        public override AccessibleStates State => T.Zustand;
        public override Rectangle Bounds => besitzer.RectangleToScreen(T.Rect);
        public override AccessibleObject Parent => eltern;
        public override string DefaultAction => "Drücken";
        public override void DoDefaultAction() => T.Aktion?.Invoke();
    }
}
