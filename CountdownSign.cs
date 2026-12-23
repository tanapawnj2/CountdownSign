// ป้ายจับเวลา - โปรแกรม Windows (คอมไพล์ด้วย build.bat ใช้ .NET Framework ที่มากับ Windows)
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
[assembly: AssemblyTitle("ป้ายจับเวลา")]
[assembly: AssemblyProduct("ป้ายจับเวลา")]
[assembly: AssemblyVersion("1.0.1.0")]

// ตัวจับเวลา: นับจากนาฬิกาจริง จึงไม่คลาดแม้หน้าจอวาดช้า และเดินต่อเป็นค่าติดลบเมื่อหมดเวลา
class Countdown {
    public Func<DateTime> Now = () => DateTime.UtcNow;
    public TimeSpan Total, WarnAt;
    public bool Started { get; private set; }
    public bool Running { get; private set; }
    DateTime end; TimeSpan left;
    public TimeSpan Remaining { get { return Running ? end - Now() : Started ? left : Total; } }
    public bool Over { get { return Started && Remaining <= TimeSpan.Zero; } }
    public bool Warn { get { return Started && !Over && Remaining <= WarnAt; } }
    public void Toggle() {
        if (!Started && Total <= TimeSpan.Zero) return;
        if (Running) { left = Remaining; Running = false; }
        else { end = Now() + Remaining; Started = Running = true; }
    }
    public void Reset() { Started = Running = false; }
    public void Add(TimeSpan t) { if (!Started) return; if (Running) end += t; else left += t; }
    public string Text { get {
        double s = Remaining.TotalSeconds; long n = s > 0 ? (long)Math.Ceiling(s) : (long)Math.Floor(-s), h = n / 3600;
        return (s <= 0 && n > 0 ? "\u2212" : "") + (h > 0 ? h + ":" : "") + (n / 60 % 60).ToString("00") + ":" + (n % 60).ToString("00");
    } }
}

// แถบปุ่ม: ปล่อยให้ขอบหน้าต่างรับเมาส์แทน จะได้ลากขอบย่อขยายได้
class Bar : FlowLayoutPanel { protected override void WndProc(ref Message m) { if (!MainForm.PassEdge(this, ref m)) base.WndProc(ref m); } }

// ปุ่มที่ยังกดไม่ได้ให้ตัวหนังสือเป็นสีเทาอ่านออก (ของเดิมของ Windows เป็นสีดำ กลืนกับพื้น)
class DarkButton : Button {
    protected override void OnPaint(PaintEventArgs e) {
        base.OnPaint(e); if (Enabled) return;
        using (var b = new SolidBrush(BackColor)) e.Graphics.FillRectangle(b, 2, 2, Width - 4, Height - 4);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Color.FromArgb(125, 136, 150), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

class Sign : Control {
    protected override void WndProc(ref Message m) { if (!MainForm.PassEdge(this, ref m)) base.WndProc(ref m); }
    public string Time = "", Status = "";
    public Sign() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); SetStyle(ControlStyles.Selectable, false); }
    protected override void OnPaint(PaintEventArgs e) {
        Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        if (Width < 20 || Height < 20 || Time == "") return;
        float st = Math.Max(12, Math.Min(Width, Height) * .065f), top = st * 1.9f;
        using (var br = new SolidBrush(ForeColor)) using (var ff = new FontFamily("Arial")) using (var sf = new StringFormat(StringFormat.GenericTypographic))
        using (var a = new GraphicsPath()) using (var p = new GraphicsPath()) {
            // วัดจากเลข 0 เสมอ ตัวเลขจะได้ไม่ขยับไปมาเมื่อเปลี่ยนวินาที
            string mold = System.Text.RegularExpressions.Regex.Replace(Time, "[0-9]", "0");
            a.AddString(mold, ff, (int)FontStyle.Bold, 100, PointF.Empty, sf); p.AddString(Time, ff, (int)FontStyle.Bold, 100, PointF.Empty, sf);
            RectangleF b = a.GetBounds(); float k = Math.Min(Width * .93f / b.Width, (Height - top) * .86f / b.Height), y = (Height - top - b.Height * k) / 2;
            using (var m = new Matrix()) { m.Translate((Width - b.Width * k) / 2 - b.X * k, y + top - b.Y * k); m.Scale(k, k); p.Transform(m); }
            g.FillPath(br, p);
            using (var f = new Font("Leelawadee UI", st, FontStyle.Bold, GraphicsUnit.Pixel)) using (var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(Status, f, br, new RectangleF(0, y, Width, top), c);
        }
    }
}

class MainForm : Form {
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint f);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    static readonly Color Dark = Color.FromArgb(11, 15, 20), BarColor = Color.FromArgb(22, 28, 36), Btn = Color.FromArgb(35, 44, 55), Line = Color.FromArgb(74, 86, 101),
        Amber = Color.FromArgb(255, 176, 0), Red = Color.FromArgb(212, 0, 0), Yellow = Color.FromArgb(255, 224, 0);
    public readonly Countdown C = new Countdown();
    public readonly Sign S = new Sign { Dock = DockStyle.Fill };
    public readonly FlowLayoutPanel P = new Bar { Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = BarColor, ForeColor = Color.White, Padding = new Padding(10, 8, 10, 8) };
    public readonly NumericUpDown H, M, Sec, WM, WS;
    readonly Button go, reset, minus, plus, full; readonly CheckBox topMost; readonly Label msg, close, min;
    readonly Timer tick = new Timer { Interval = 50 };
    public string SettingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CountdownSign", "settings.txt");
    Point lastPos; int lastMove = Environment.TickCount; bool isFull, cursorHidden; Rectangle oldBounds; Rectangle saved;

    public MainForm(string settings = null) {
        if (settings != null) SettingsFile = settings;
        Text = "ป้ายจับเวลา"; BackColor = Dark; Font = new Font("Leelawadee UI", 11); AutoScaleMode = AutoScaleMode.Dpi; KeyPreview = true;
        ClientSize = new Size(1100, 640); MinimumSize = new Size(180, 100); FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        Label("เวลาทั้งหมด"); H = Num(99, "ชั่วโมง"); Label("ชม."); M = Num(59, "นาที"); Label("นาที"); Sec = Num(59, "วินาที"); Label("วิ", 22);
        Label("เตือนเมื่อเหลือ"); WM = Num(999, "เตือนเมื่อเหลือ นาที"); Label("นาที"); WS = Num(59, "เตือนเมื่อเหลือ วินาที"); P.SetFlowBreak(Label("วิ"), true);
        go = Button("เริ่ม", Toggle); go.BackColor = Color.FromArgb(27, 127, 59); reset = Button("ตั้งใหม่", () => { C.Reset(); Tick(); });
        minus = Button("\u22121 นาที", () => { C.Add(TimeSpan.FromMinutes(-1)); Tick(); }); plus = Button("+1 นาที", () => { C.Add(TimeSpan.FromMinutes(1)); Tick(); }); full = Button("เต็มจอ", Full); Button("ย่อ", () => Zoom(1 / 1.2)); Button("ขยาย", () => Zoom(1.2));
        topMost = new CheckBox { Text = "อยู่หน้าสุดเสมอ", AutoSize = true, Margin = new Padding(8, 11, 14, 0), TabStop = false }; topMost.CheckedChanged += (o, e) => TopMost = topMost.Checked; P.Controls.Add(topMost);
        msg = Label(""); msg.ForeColor = Color.FromArgb(195, 204, 214); msg.Margin = new Padding(3, 13, 3, 0);
        Controls.Add(S); Controls.Add(P);
        close = Corner("\u00D7", 1, Close); min = Corner("\u2013", 2, () => WindowState = FormWindowState.Minimized);
        var menu = new ContextMenuStrip(); S.ContextMenuStrip = menu; menu.Opening += (o, e) => { e.Cancel = false; menu.Items.Clear();
            menu.Items.Add(C.Running ? "หยุด" : C.Started ? "เดินต่อ" : "เริ่ม", null, (a, b) => Toggle()); menu.Items.Add("ตั้งใหม่", null, (a, b) => { C.Reset(); Tick(); }); menu.Items.Add("-");
            menu.Items.Add("ขยาย", null, (a, b) => Zoom(1.2)); menu.Items.Add("ย่อ", null, (a, b) => Zoom(1 / 1.2)); menu.Items.Add(isFull ? "ออกจากเต็มจอ" : "เต็มจอ", null, (a, b) => Full());
            menu.Items.Add(new ToolStripMenuItem("อยู่หน้าสุดเสมอ", null, (a, b) => topMost.Checked = !topMost.Checked) { Checked = topMost.Checked }); menu.Items.Add("-");
            menu.Items.Add("พับลงแถบงาน", null, (a, b) => WindowState = FormWindowState.Minimized); menu.Items.Add("ปิดโปรแกรม", null, (a, b) => Close()); };
        S.MouseDown += (o, e) => { if (e.Button == MouseButtons.Left && e.Clicks == 2) Full(); else if (e.Button == MouseButtons.Left && !isFull) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } };   // ลากที่ตัวป้ายเพื่อย้ายหน้าต่าง
        LoadSettings(); foreach (var n in Nums) n.ValueChanged += (o, e) => { Read(); Tick(); };
        Read(); tick.Tick += (o, e) => Tick(); tick.Start(); Tick(); ActiveControl = go;
    }
    // ปุ่มมุมขวาบน แทนแถบชื่อหน้าต่างที่เอาออกไป
    Label Corner(string t, int n, Action a) {
        var l = new Label { Text = t, AutoSize = false, Size = new Size(34, 30), Font = new Font("Segoe UI", 15), TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.Transparent, Cursor = Cursors.Hand, AccessibleName = n == 1 ? "ปิดโปรแกรม" : "พับลงแถบงาน" };
        l.Click += (o, e) => a(); S.Controls.Add(l); S.Resize += (o, e) => l.Location = new Point(S.Width - n * l.Width - 8, 8); return l;
    }
    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.Style |= 0x20000; return c; } }   // WS_MINIMIZEBOX: คลิกไอคอนที่แถบงานเพื่อพับได้
    static Point ScreenPoint(Message m) { long v = m.LParam.ToInt64(); return new Point((short)(v & 0xFFFF), (short)(v >> 16 & 0xFFFF)); }
    int Edge(Point p) {
        if (isFull) return 0; int g = 8 * DeviceDpi / 96; Rectangle b = Bounds;
        int x = p.X < b.Left + g ? 1 : p.X >= b.Right - g ? 2 : 0, y = p.Y < b.Top + g ? 3 : p.Y >= b.Bottom - g ? 6 : 0;
        return x + y == 0 ? 0 : 9 + x + y;   // HTLEFT=10 ... HTBOTTOMRIGHT=17
    }
    public static bool PassEdge(Control c, ref Message m) {
        if (m.Msg != 0x84) return false; var f = c.FindForm() as MainForm; if (f == null || f.Edge(ScreenPoint(m)) == 0) return false;
        m.Result = (IntPtr)(-1); return true;
    }
    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x231) dragSign = S.Height;                      // เริ่มลากขอบหรือย้าย
        if (m.Msg == 0x214) { Sizing(ref m); return; }                // กำลังลากขอบ
        if (m.Msg == 0x84) { int e = Edge(ScreenPoint(m)); if (e != 0) { m.Result = (IntPtr)e; return; } }
        base.WndProc(ref m);
    }
    NumericUpDown[] Nums { get { return new[] { H, M, Sec, WM, WS }; } }
    Label Label(string t, int right = 6) { var l = new Label { Text = t, AutoSize = true, Margin = new Padding(3, 9, right, 0) }; P.Controls.Add(l); return l; }
    NumericUpDown Num(int max, string name) {
        var n = new NumericUpDown { Maximum = max, Width = 66, Font = new Font("Arial", 14, FontStyle.Bold), TextAlign = HorizontalAlignment.Center, BackColor = Dark, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, AccessibleName = name, Margin = new Padding(3, 4, 3, 4) };
        n.Enter += (o, e) => n.Select(0, n.Text.Length); n.Leave += (o, e) => Fill(n); P.Controls.Add(n); return n;
    }
    Button Button(string t, Action a) {
        var b = new DarkButton { Text = t, AutoSize = true, MinimumSize = new Size(92, 38), FlatStyle = FlatStyle.Flat, BackColor = Btn, ForeColor = Color.White, Margin = new Padding(3, 4, 5, 4) };
        b.FlatAppearance.BorderColor = Line; b.Click += (o, e) => a(); P.Controls.Add(b); return b;
    }
    void Read() { C.Total = new TimeSpan((int)H.Value, (int)M.Value, (int)Sec.Value); C.WarnAt = TimeSpan.FromSeconds((double)(WM.Value * 60 + WS.Value)); }
    // ลบเลขจนช่องว่างแล้วไปทำอย่างอื่น ให้เลขเดิมกลับมา ไม่ปล่อยช่องว่างไว้
    static void Fill(NumericUpDown n) { decimal v = n.Value; if (n.Text.Trim() == "") n.Text = v.ToString(); }
    public void Toggle() { if (!C.Started) { foreach (var n in Nums) Fill(n); Read(); SaveSettings(); } C.Toggle(); lastMove = Environment.TickCount; Tick(); }
    public void Tick() {
        bool over = C.Over, warn = C.Warn, odd = C.Running && Environment.TickCount / 500 % 2 != 0;   // กะพริบ 1 รอบต่อวินาที หยุดชั่วคราวแล้วค้างสีไว้
        Color bg = over ? (odd ? Yellow : Red) : warn ? (odd ? Dark : Amber) : Dark, fg = over ? (odd ? Color.Black : Color.White) : warn ? (odd ? Amber : Color.Black) : Color.White;
        string st = (!C.Started && C.Total <= TimeSpan.Zero ? "ใส่เวลาก่อนเริ่ม" : over ? "หมดเวลา" : warn ? "ใกล้หมดเวลา" : C.Started ? "เหลือเวลา" : "พร้อมเริ่ม") + (C.Started && !C.Running ? " (หยุดชั่วคราว)" : ""), t = C.Text;
        if (S.Time != t || S.Status != st || S.BackColor != bg) { S.Time = t; S.Status = st; S.BackColor = bg; S.ForeColor = fg; S.Invalidate(); }
        Set(go, C.Running ? "หยุด" : C.Started ? "เดินต่อ" : "เริ่ม"); go.Enabled = C.Started || C.Total > TimeSpan.Zero; minus.Enabled = plus.Enabled = C.Started; Set(full, isFull ? "ออกจากเต็มจอ" : "เต็มจอ");
        foreach (var n in Nums) if (n.Enabled == C.Started) n.Enabled = !C.Started;
        Set(msg, !C.Started && C.Total <= TimeSpan.Zero ? "ใส่เวลาก่อนเริ่ม" : !C.Started && C.WarnAt >= C.Total ? "เวลาเตือนไม่น้อยกว่าเวลาทั้งหมด ป้ายจะกระพริบตั้งแต่เริ่ม" : "Spacebar เริ่ม/หยุด   R ตั้งใหม่   F เต็มจอ   + \u2212 หรือล้อเมาส์ ขยาย/ย่อ");
        SetThreadExecutionState(C.Running ? 0x80000003u : 0x80000000u);   // กันจอดับระหว่างจับเวลา
        // ซ่อนแถบปุ่มเมื่อเมาส์ไม่ขยับบนป้าย 3 วินาที ใช้เมาส์บนจออื่นไม่ทำให้แถบโผล่
        Point pos = Cursor.Position; if (pos != lastPos) { lastPos = pos; if (Bounds.Contains(pos)) lastMove = Environment.TickCount; }
        // แถบตั้งค่าซ่อนเฉพาะตอนเต็มจอ ในหน้าต่างปกติต้องอยู่ตลอด ไม่งั้นตัวป้ายจะยืดลงไปแทนที่ แล้วตัวเลขตกขอบจอเมื่อวางป้ายชิดล่าง
        bool idle = C.Running && Environment.TickCount - lastMove > 3000, hide = idle && isFull, corner = !idle && ClientSize.Width >= 300 * DeviceDpi / 96;
        if (P.Visible == hide) P.Visible = !hide; if (close.Visible != corner) close.Visible = min.Visible = corner; if (close.ForeColor != fg) close.ForeColor = min.ForeColor = fg;
        if (hide != cursorHidden) { cursorHidden = hide; if (hide) Cursor.Hide(); else Cursor.Show(); }
    }
    static void Set(Control c, string t) { if (c.Text != t) c.Text = t; }
    const int MinSign = 60;   // ความสูงต่ำสุดของตัวป้าย ไม่นับแถบตั้งค่า
    bool compact;
    // หน้าต่างแคบให้แถบตั้งค่าใช้ตัวหนังสือและปุ่มเล็กลง
    void Compact(int width) {
        bool c = width < 760 * DeviceDpi / 96; if (c == compact) return; compact = c; float k = DeviceDpi / 96f; P.SuspendLayout();
        P.Font = new Font("Leelawadee UI", c ? 8.5f : 11); P.Padding = new Padding((int)((c ? 8 : 10) * k), (int)(6 * k), (int)(8 * k), (int)(8 * k)); msg.Visible = !c;
        foreach (var n in Nums) { n.Font = new Font("Arial", c ? 10 : 14, FontStyle.Bold); n.Width = (int)((c ? 46 : 66) * k); n.Margin = new Padding(2, c ? 2 : 4, 2, c ? 2 : 4); }
        foreach (Control x in P.Controls) {
            if (x is Button) { x.MinimumSize = new Size((int)((c ? 58 : 92) * k), (int)((c ? 27 : 38) * k)); x.Size = x.MinimumSize; x.Margin = new Padding(2, c ? 2 : 4, c ? 2 : 5, c ? 2 : 4); }
            else if (x is Label && x != msg) x.Margin = new Padding(c ? 1 : 3, c ? 6 : 9, c ? 1 : 6, 0);
        }
        topMost.Margin = new Padding(c ? 3 : 8, c ? 6 : 11, c ? 2 : 14, 0); P.ResumeLayout(true);
    }
    int PanelHeight(int width) { Compact(width); return P.GetPreferredSize(new Size(width, 0)).Height; }
    // ย่อขยายเฉพาะตัวป้ายโดยคงสัดส่วน แถบตั้งค่าต่ออยู่ข้างล่างเสมอ
    // ถ้าวางให้ขอบจอบังแถบตั้งค่าไว้ จะตรึงขอบล่างของป้ายกับขอบจอด้านที่ชิดอยู่ ตัวเลขจึงไม่ตกจอ
    public void Zoom(double k) {
        if (isFull) return;
        if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
        Rectangle a = Screen.FromControl(this).WorkingArea, b = Bounds; int sh = S.Height, near = 24 * DeviceDpi / 96;
        if (k > 1) k = Math.Max(1, Math.Min(k, Math.Min((double)a.Width / b.Width, (double)a.Height / sh)));
        else k = Math.Min(1, Math.Max(k, Math.Max((double)MinimumSize.Width / b.Width, (double)MinSign / sh)));
        int w = (int)Math.Round(b.Width * k), s = (int)Math.Round(sh * k), h = s + PanelHeight(w), x = b.X + (b.Width - w) / 2, y;
        if (b.Right >= a.Right - near) x = b.Right - w; else if (b.Left <= a.Left + near) x = b.Left;
        if (b.Bottom > a.Bottom) y = b.Y + sh - s; else y = Math.Max(a.Top, Math.Min(b.Y + (b.Height - h) / 2, a.Bottom - h));
        Bounds = new Rectangle(x, y, w, h); Tick();
    }
    // กันตัวป้ายโดนแถบตั้งค่าเบียดจนไม่เหลือที่วาดตัวเลข
    void KeepSign() { int need = PanelHeight(Width) + MinSign; if (!isFull && WindowState == FormWindowState.Normal && Height < need) Height = need; }
    int dragSign;
    void Sizing(ref Message m) {
        var q = (Edges)Marshal.PtrToStructure(m.LParam, typeof(Edges)); int side = m.WParam.ToInt32(), panel = PanelHeight(q.R - q.L);
        bool top = side == 3 || side == 4 || side == 5; int h = side <= 2 ? dragSign + panel : Math.Max(q.B - q.T, panel + MinSign);
        if (top) q.T = q.B - h; else q.B = q.T + h;
        Marshal.StructureToPtr(q, m.LParam, false); m.Result = (IntPtr)1;
    }
    struct Edges { public int L, T, R, B; public Edges(int l, int t, int r, int b) { L = l; T = t; R = r; B = b; } }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); if (e.Delta != 0 && S.ClientRectangle.Contains(S.PointToClient(Cursor.Position))) Zoom(e.Delta > 0 ? 1.1 : 1 / 1.1); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); if (tick != null && WindowState != FormWindowState.Minimized) Compact(ClientSize.Width); if (tick != null && tick.Enabled && WindowState != FormWindowState.Minimized) Tick(); }
    protected override void OnLoad(EventArgs e) {
        base.OnLoad(e);
        if (saved.Width > 0) {
            // กลับไปที่เดิม แม้แถบตั้งค่าจะอยู่นอกจอ ขอแค่ตัวป้ายยังอยู่บนจอ
            Rectangle a = Screen.FromRectangle(saved).WorkingArea; saved.Width = Math.Min(saved.Width, a.Width); saved.Height = Math.Min(saved.Height, a.Height + PanelHeight(saved.Width)); Bounds = saved; KeepSign(); PerformLayout();
            Rectangle v = Rectangle.Intersect(new Rectangle(Left, Top, Width, S.Height), a);
            if (v.Width < Width * .6 || v.Height < S.Height * .6) Location = new Point(a.X + (a.Width - Width) / 2, a.Y + Math.Max(0, (a.Height - Height) / 2));
        } else KeepSign();
    }
    public void Full() {
        SuspendLayout();
        if (!isFull) { WindowState = FormWindowState.Normal; oldBounds = Bounds; WindowState = FormWindowState.Maximized; }
        else { WindowState = FormWindowState.Normal; Bounds = oldBounds; }
        isFull = !isFull; ResumeLayout(); Tick();
    }
    protected override bool ProcessCmdKey(ref Message m, Keys k) {
        bool repeat = ((long)m.LParam & 0x40000000) != 0;
        if (k == Keys.Space || k == Keys.R || k == Keys.F || k == Keys.F11 || (k == Keys.Escape && isFull)) {
            if (!repeat) { if (k == Keys.Space) Toggle(); else if (k == Keys.R) { C.Reset(); Tick(); } else Full(); }
            return true;
        }
        Keys key = k & Keys.KeyCode;
        if ((k & (Keys.Control | Keys.Alt)) == 0 && (key == Keys.Oemplus || key == Keys.Add || key == Keys.OemMinus || key == Keys.Subtract)) { Zoom(key == Keys.Oemplus || key == Keys.Add ? 1.1 : 1 / 1.1); return true; }
        return base.ProcessCmdKey(ref m, k);
    }
    protected override void OnFormClosing(FormClosingEventArgs e) {
        if (C.Running && e.CloseReason == CloseReason.UserClosing) {
            lastMove = Environment.TickCount; Tick();
            if (MessageBox.Show(this, "กำลังจับเวลาอยู่ ปิดโปรแกรมเลยไหม", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) { e.Cancel = true; return; }
        }
        SaveSettings(); base.OnFormClosing(e);
    }
    void LoadSettings() {
        decimal[] v = { 0, 5, 0, 1, 0 };
        try { var a = File.ReadAllText(SettingsFile).Trim().Split(' '); for (int i = 0; i < 5; i++) v[i] = int.Parse(a[i]); if (a.Length > 8) saved = new Rectangle(int.Parse(a[7]), int.Parse(a[8]), int.Parse(a[5]), int.Parse(a[6])); } catch { v = new decimal[] { 0, 5, 0, 1, 0 }; }
        for (int i = 0; i < 5; i++) Nums[i].Value = Math.Max(0, Math.Min(Nums[i].Maximum, v[i]));
    }
    void SaveSettings() { Rectangle z = isFull ? oldBounds : WindowState == FormWindowState.Normal ? Bounds : RestoreBounds; try { Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)); File.WriteAllText(SettingsFile, string.Join(" ", Array.ConvertAll(Nums, n => ((int)n.Value).ToString())) + " " + z.Width + " " + z.Height + " " + z.X + " " + z.Y); } catch { } }
}

static class Program {
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread] static void Main() {
        SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new MainForm());
    }
}
