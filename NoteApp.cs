using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DeskNote
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            try { SetProcessDPIAware(); }
            catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new NoteForm());
        }
    }

    class NoteForm : Form
    {
        // ---------- Win32 ----------
        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")]
        static extern IntPtr SetFocus(IntPtr hWnd);
        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr hWnd);

        const int WM_SYSCOMMAND = 0x0112;
        const int WM_SIZE = 0x0005;
        const int SIZE_MINIMIZED = 1;
        const int SC_MINIMIZE_MASK = 0xFFF0;
        const int SC_MINIMIZE = 0xF020;
        const int WS_EX_TOOLWINDOW = 0x00000080;
        const int WS_MINIMIZEBOX = 0x00020000;
        const int WS_MAXIMIZEBOX = 0x00010000;
        const int SW_RESTORE = 9;
        const int SW_SHOW = 5;

        // ---------- 配色 ----------
        static readonly Color PageColor = Color.FromArgb(255, 253, 242);
        static readonly Color BarColor = Color.FromArgb(255, 240, 196);
        static readonly Color BarHot = Color.FromArgb(250, 226, 150);
        static readonly Color InkColor = Color.FromArgb(58, 54, 44);
        static readonly Color HintColor = Color.FromArgb(168, 159, 134);
        static readonly Color BarInk = Color.FromArgb(140, 112, 54);

        // ---------- 控件 ----------
        Panel header;
        Panel editHost;
        TextBox box;
        Label status;
        Label btnMin;
        Label title;
        Timer saveTimer;
        NotifyIcon tray;
        ToolStripMenuItem itemAuto;
        ToolStripMenuItem itemTop;

        // ---------- 状态 ----------
        float sf = 1f;
        string dataDir;
        string dataFile;
        string cfgFile;
        bool dirty;
        bool dragging;
        bool alwaysTop;
        Point dragFrom;

        public NoteForm()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                sf = g.DpiX / 96f;
            }
            if (sf < 1f) sf = 1f;

            ResolveDataDir();

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(S(340), S(460));
            BackColor = PageColor;
            ShowInTaskbar = false;
            TopMost = false;
            Text = "桌面速记";
            DoubleBuffered = true;
            KeyPreview = true;

            BuildUi();
            LoadAll();
            ApplyRoundRegion();

            saveTimer = new Timer();
            saveTimer.Interval = 900;
            saveTimer.Tick += SaveTimerTick;
            saveTimer.Start();

            BuildTray();

            bool firstRun = !File.Exists(cfgFile);
            if (firstRun) SetAutoStart(true);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_TOOLWINDOW;   // 不出现在 Alt+Tab
                cp.Style &= ~WS_MINIMIZEBOX;
                cp.Style &= ~WS_MAXIMIZEBOX;
                return cp;
            }
        }

        int S(int v)
        {
            return (int)Math.Round(v * sf);
        }

        void ResolveDataDir()
        {
            dataDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            try
            {
                string probe = Path.Combine(dataDir, ".w_" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "1");
                File.Delete(probe);
            }
            catch
            {
                dataDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "DesktopNote");
                try { Directory.CreateDirectory(dataDir); }
                catch { }
            }
            dataFile = Path.Combine(dataDir, "速记内容.txt");
            cfgFile = Path.Combine(dataDir, "布局.ini");
        }

        // ---------------- UI ----------------
        void BuildUi()
        {
            editHost = new Panel();
            editHost.Dock = DockStyle.Fill;
            editHost.Padding = new Padding(S(16), S(8), S(6), S(2));
            editHost.BackColor = PageColor;

            box = new TextBox();
            box.Multiline = true;
            box.BorderStyle = BorderStyle.None;
            box.Dock = DockStyle.Fill;
            box.ScrollBars = ScrollBars.Vertical;
            box.BackColor = PageColor;
            box.ForeColor = InkColor;
            box.Font = new Font("微软雅黑", 10.5f);
            box.AcceptsTab = true;
            box.TextChanged += delegate { dirty = true; status.Text = "编辑中…"; };
            box.KeyDown += BoxKeyDown;
            box.MouseDown += delegate { SetFocus(box.Handle); };
            editHost.Controls.Add(box);

            status = new Label();
            status.Dock = DockStyle.Bottom;
            status.Height = S(22);
            status.TextAlign = ContentAlignment.MiddleRight;
            status.Padding = new Padding(0, 0, S(16), S(4));
            status.ForeColor = HintColor;
            status.Font = new Font("微软雅黑", 8f);
            status.Text = "本地保存";
            status.BackColor = PageColor;

            header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = S(34);
            header.BackColor = BarColor;

            title = new Label();
            title.Text = "速  记";
            title.AutoSize = false;
            title.Dock = DockStyle.Left;
            title.Width = S(110);
            title.TextAlign = ContentAlignment.MiddleLeft;
            title.Padding = new Padding(S(16), 0, 0, 0);
            title.Font = new Font("微软雅黑", 9f, FontStyle.Bold);
            title.ForeColor = BarInk;
            title.BackColor = BarColor;
            title.Cursor = Cursors.SizeAll;

            btnMin = new Label();
            btnMin.Text = "—";
            btnMin.Dock = DockStyle.Right;
            btnMin.Width = S(38);
            btnMin.TextAlign = ContentAlignment.MiddleCenter;
            btnMin.Font = new Font("微软雅黑", 9f);
            btnMin.ForeColor = BarInk;
            btnMin.BackColor = BarColor;
            btnMin.Cursor = Cursors.Hand;
            btnMin.MouseEnter += delegate { btnMin.BackColor = BarHot; };
            btnMin.MouseLeave += delegate { btnMin.BackColor = BarColor; };
            btnMin.Click += delegate { SaveAll(true); Visible = false; };

            header.Controls.Add(title);
            header.Controls.Add(btnMin);

            MouseEventHandler down = HeaderDown;
            MouseEventHandler move = HeaderMove;
            MouseEventHandler up = HeaderUp;
            header.MouseDown += down;
            header.MouseMove += move;
            header.MouseUp += up;
            title.MouseDown += down;
            title.MouseMove += move;
            title.MouseUp += up;
            title.DoubleClick += delegate { box.Focus(); };

            Controls.Add(editHost);
            Controls.Add(status);
            Controls.Add(header);
        }

        void BoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.S)
            {
                SaveAll(false);
                e.SuppressKeyPress = true;
            }
        }

        void HeaderDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            dragFrom = Cursor.Position;
            SetFocus(box.Handle);
        }

        void HeaderMove(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            Point now = Cursor.Position;
            Location = new Point(Location.X + (now.X - dragFrom.X), Location.Y + (now.Y - dragFrom.Y));
            dragFrom = now;
        }

        void HeaderUp(object sender, MouseEventArgs e)
        {
            if (!dragging) return;
            dragging = false;
            SaveAll(true);
        }

        void ApplyRoundRegion()
        {
            int r = S(10);
            Rectangle rect = new Rectangle(0, 0, Width, Height);
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddArc(rect.X, rect.Y, r, r, 180f, 90f);
                path.AddArc(rect.Right - r, rect.Y, r, r, 270f, 90f);
                path.AddArc(rect.Right - r, rect.Bottom - r, r, r, 0f, 90f);
                path.AddArc(rect.X, rect.Bottom - r, r, r, 90f, 90f);
                path.CloseFigure();
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        protected override void WndProc(ref Message m)
        {
            // 拒绝最小化命令（零成本，不涉及轮询）
            if (m.Msg == WM_SYSCOMMAND && ((int)m.WParam & SC_MINIMIZE_MASK) == SC_MINIMIZE)
            {
                return;
            }

            base.WndProc(ref m);

            // 万一被系统改成最小化状态，立即恢复
            if (m.Msg == WM_SIZE && (int)m.WParam == SIZE_MINIMIZED)
            {
                try { BeginInvoke(new MethodInvoker(RecoverFromMinimize)); }
                catch { }
            }
        }

        void RecoverFromMinimize()
        {
            if (!IsHandleCreated) return;
            try
            {
                if (WindowState == FormWindowState.Minimized)
                    WindowState = FormWindowState.Normal;
                if (IsIconic(Handle))
                    ShowWindow(Handle, SW_RESTORE);
            }
            catch { }
        }

        // ---------------- 存取 ----------------
        void LoadAll()
        {
            try
            {
                if (File.Exists(dataFile))
                    box.Text = File.ReadAllText(dataFile, Encoding.UTF8);
            }
            catch { }

            Point p = DefaultSpot();
            try
            {
                if (File.Exists(cfgFile))
                {
                    string[] lines = File.ReadAllLines(cfgFile);
                    if (lines.Length >= 2)
                    {
                        int x, y;
                        if (int.TryParse(lines[0], out x) && int.TryParse(lines[1], out y))
                            p = new Point(x, y);
                        if (lines.Length >= 4)
                        {
                            int w, h;
                            if (int.TryParse(lines[2], out w) && int.TryParse(lines[3], out h)
                                && w > S(150) && h > S(100))
                                ClientSize = new Size(w, h);
                        }
                    }
                }
            }
            catch { }
            Location = ClampToScreen(p);
            dirty = false;
            status.Text = "本地保存";
        }

        Point DefaultSpot()
        {
            Rectangle wa;
            try { wa = Screen.PrimaryScreen.WorkingArea; }
            catch { wa = new Rectangle(0, 0, 1280, 800); }
            return new Point(wa.Right - Width - S(48), wa.Top + S(64));
        }

        Point ClampToScreen(Point p)
        {
            Rectangle v = SystemInformation.VirtualScreen;
            if (p.X < v.Left) p.X = v.Left;
            if (p.Y < v.Top) p.Y = v.Top;
            if (p.X > v.Right - S(80)) p.X = v.Right - S(80);
            if (p.Y > v.Bottom - S(80)) p.Y = v.Bottom - S(80);
            return p;
        }

        void SaveTimerTick(object sender, EventArgs e)
        {
            if (dirty) SaveAll(false);
        }

        void SaveAll(bool saveLayout)
        {
            try
            {
                File.WriteAllText(dataFile, box.Text, new UTF8Encoding(true));
                dirty = false;
                status.Text = "已保存 " + DateTime.Now.ToString("HH:mm:ss");
            }
            catch
            {
                status.Text = "保存失败：目录不可写";
            }

            if (!saveLayout) return;
            try
            {
                string s = Location.X + "\r\n" + Location.Y + "\r\n"
                         + ClientSize.Width + "\r\n" + ClientSize.Height;
                File.WriteAllText(cfgFile, s, new UTF8Encoding(false));
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveAll(true);
            base.OnFormClosing(e);
        }

        // ---------------- 托盘 ----------------
        void BuildTray()
        {
            tray = new NotifyIcon();
            tray.Icon = MakeIcon();
            tray.Text = "桌面速记";
            tray.Visible = true;

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("微软雅黑", 9f);

            ToolStripMenuItem itemShow = new ToolStripMenuItem("显示便签");
            itemShow.Click += delegate { ShowNote(); };

            ToolStripMenuItem itemHide = new ToolStripMenuItem("隐藏便签");
            itemHide.Click += delegate { SaveAll(true); Visible = false; };

            itemTop = new ToolStripMenuItem("始终显示在最前面");
            itemTop.CheckOnClick = true;
            itemTop.Checked = false;
            itemTop.Click += delegate
            {
                alwaysTop = itemTop.Checked;
                TopMost = alwaysTop;
            };

            itemAuto = new ToolStripMenuItem("开机自动启动");
            itemAuto.CheckOnClick = true;
            itemAuto.Checked = IsAutoStart();
            itemAuto.Click += delegate { SetAutoStart(itemAuto.Checked); };

            ToolStripMenuItem itemDir = new ToolStripMenuItem("打开内容存放目录");
            itemDir.Click += delegate
            {
                try { System.Diagnostics.Process.Start("explorer.exe", "\"" + dataDir + "\""); }
                catch { }
            };

            ToolStripMenuItem itemQuit = new ToolStripMenuItem("退出");
            itemQuit.Click += delegate
            {
                SaveAll(true);
                tray.Visible = false;
                Application.Exit();
            };

            menu.Items.Add(itemShow);
            menu.Items.Add(itemHide);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(itemTop);
            menu.Items.Add(itemAuto);
            menu.Items.Add(itemDir);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(itemQuit);

            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (Visible) { SaveAll(true); Visible = false; }
                    else ShowNote();
                }
            };
        }

        void ShowNote()
        {
            if (!Visible) Visible = true;
            if (WindowState == FormWindowState.Minimized)
                WindowState = FormWindowState.Normal;
            ShowWindow(Handle, SW_SHOW);
            Location = ClampToScreen(Location);
            try { SetForegroundWindow(Handle); }
            catch { }
            Activate();
            SetFocus(box.Handle);
        }

        Icon MakeIcon()
        {
            Bitmap bmp = new Bitmap(32, 32);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 210, 74)))
                    g.FillRectangle(b, 2, 2, 28, 28);
                using (Pen p = new Pen(Color.FromArgb(150, 112, 20), 2.2f))
                {
                    g.DrawLine(p, 8, 12, 24, 12);
                    g.DrawLine(p, 8, 17, 24, 17);
                    g.DrawLine(p, 8, 22, 18, 22);
                }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }

        // ---------------- 开机自启 ----------------
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "DesktopNote";

        bool IsAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (k == null) return false;
                    return k.GetValue(RunName) != null;
                }
            }
            catch { return false; }
        }

        void SetAutoStart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (on)
                        k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else
                        k.DeleteValue(RunName, false);
                }
                if (itemAuto != null) itemAuto.Checked = on;
            }
            catch { }
        }
    }
}
