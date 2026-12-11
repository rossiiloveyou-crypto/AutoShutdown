using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using System.Xml.Serialization;

namespace AutoShutdown
{
    public class Settings
    {
        public int Hours = 1;
        public int Minutes = 0;
        public int Seconds = 0;
        public string Command = "shutdown -s -t 0";
        public string Message = "请不要关闭电脑电源，倒计时结束后自动关机";
    }

    internal static class Native
    {
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("kernel32.dll")] internal static extern uint SetThreadExecutionState(uint flags);
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
        internal const int HotkeyId = 0x4A17;
        internal const uint Continuous = 0x80000000;
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length > 0 && args[0] == "--self-test")
            {
                try
                {
                    if (ClockText(TimeSpan.FromSeconds(3661)) != "01:01:01") throw new Exception("Clock format");
                    if (ClockText(TimeSpan.FromMilliseconds(1)) != "00:00:01") throw new Exception("Rounding");
                    if (ClockText(TimeSpan.FromSeconds(-1)) != "00:00:00") throw new Exception("Zero clamp");
                    if (ClockText(TimeSpan.FromHours(120)) != "120:00:00") throw new Exception("Long duration");
                    using (Form form = new Form())
                    {
                        if (!Native.RegisterHotKey(form.Handle, Native.HotkeyId, 0x4001, (uint)Keys.G)) throw new Exception("Alt+G unavailable");
                        Native.UnregisterHotKey(form.Handle, Native.HotkeyId);
                    }
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "self-test.log"), "PASS: clock formatting, rounding, zero clamp, long duration, global Alt+G registration. No command executed.");
                }
                catch (Exception ex)
                {
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "self-test.log"), "FAIL: " + ex);
                    Environment.ExitCode = 1;
                }
                return;
            }
            Application.Run(new ConfigForm());
        }

        internal static string ClockText(TimeSpan remaining)
        {
            long seconds = (long)Math.Ceiling(Math.Max(0, remaining.TotalSeconds));
            return string.Format("{0:00}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60);
        }
    }

    internal static class UI
    {
        internal static readonly Color Muted = Color.FromArgb(123, 136, 156);
        internal static Label Text(string text, float size, FontStyle style, Rectangle bounds, Color color)
        {
            return new Label { Text = text, Font = new Font("Microsoft YaHei UI", size, style), Bounds = bounds, ForeColor = color, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
        }
        internal static GraphicsPath Rounded(Rectangle rect, int radius)
        {
            int d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
            var path = new GraphicsPath();
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class CardPanel : Panel
    {
        internal Color BorderColor = Color.FromArgb(226, 232, 242);
        internal CardPanel() { DoubleBuffered = true; BackColor = Color.White; }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent == null ? BackColor : Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (Width < 2 || Height < 2) return;
            using (var path = UI.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), 14))
            using (var brush = new SolidBrush(BackColor))
            using (var pen = new Pen(BorderColor)) { e.Graphics.FillPath(brush, path); e.Graphics.DrawPath(pen, path); }
        }
    }

    internal sealed class ModernButton : Button
    {
        internal bool Primary;
        private bool hover;
        internal ModernButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = new Font("Microsoft YaHei UI", 11, FontStyle.Bold);
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = Primary ? (hover ? Color.FromArgb(48, 84, 213) : Color.FromArgb(64, 107, 237)) : (hover ? Color.FromArgb(44, 57, 80) : Color.FromArgb(31, 43, 63));
            using (var path = UI.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), 11))
            using (var brush = new SolidBrush(fill)) e.Graphics.FillPath(brush, path);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (Focused) ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -5, -5), Color.White, fill);
        }
    }

    internal sealed class ConfigForm : Form
    {
        private readonly NumericUpDown hours = Number(999), minutes = Number(59), seconds = Number(59);
        private readonly TextBox command = new TextBox(), message = new TextBox();
        private readonly Label status = new Label();
        private readonly string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutoShutdown", "settings.xml");
        private CountdownForm countdown;
        private bool hotkey;
        internal static readonly Color BackgroundColor = Color.FromArgb(17, 24, 39);
        internal static readonly Color ForegroundColor = Color.FromArgb(235, 240, 250);

        internal ConfigForm()
        {
            Text = "自动关机";
            using (var iconStream = typeof(Program).Assembly.GetManifestResourceStream("AutoShutdown.AppIcon"))
                Icon = new Icon(iconStream, 32, 32);
            ClientSize = new Size(860, 680);
            MinimumSize = new Size(800, 700);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(243, 246, 251);
            ForeColor = Color.FromArgb(29, 40, 62);
            Font = new Font("Microsoft YaHei UI", 10);
            AutoScaleMode = AutoScaleMode.Dpi;
            DoubleBuffered = true;
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(32, 24, 32, 22), ColumnCount = 1, RowCount = 5 };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 84, 170, 230, 70, 48 }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            Controls.Add(root);
            var header = new Panel { Dock = DockStyle.Fill };
            var logo = new PictureBox { Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom, Bounds = new Rectangle(0, 3, 48, 48) };
            header.Controls.Add(logo);
            header.Controls.Add(UI.Text("自动关机", 23, FontStyle.Bold, new Rectangle(60, 0, 400, 42), ForeColor));
            header.Controls.Add(UI.Text("设好时间，剩下的交给倒计时。", 10, FontStyle.Regular, new Rectangle(62, 44, 500, 25), UI.Muted));
            root.Controls.Add(header, 0, 0);

            var durationCard = new CardPanel { Size = new Size(796, 154), Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 16) };
            durationCard.Controls.Add(UI.Text("01   倒计时时长", 11, FontStyle.Bold, new Rectangle(24, 16, 400, 28), ForeColor));
            var values = new TableLayoutPanel { Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Location = new Point(24, 52), Size = new Size(744, 82), ColumnCount = 3, RowCount = 1 };
            for (int i = 0; i < 3; i++) values.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333f));
            NumericUpDown[] numbers = { hours, minutes, seconds };
            string[] units = { "小时", "分钟", "秒" };
            for (int i = 0; i < 3; i++)
            {
                var box = new CardPanel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(244, 247, 252), Margin = new Padding(0, 0, i == 2 ? 0 : 14, 0), BorderColor = Color.FromArgb(230, 235, 244) };
                numbers[i].Location = new Point(18, 16);
                numbers[i].Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
                numbers[i].Width = 132;
                box.Controls.Add(numbers[i]);
                var unit = UI.Text(units[i], 10, FontStyle.Regular, new Rectangle(164, 26, 56, 24), UI.Muted);
                unit.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                box.Controls.Add(unit);
                values.Controls.Add(box, i, 0);
            }
            durationCard.Controls.Add(values);
            root.Controls.Add(durationCard, 0, 1);

            var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.Controls.Add(InputCard("02   结束后执行", "倒计时归零时执行以下命令", command, true), 0, 0);
            fields.Controls.Add(InputCard("03   屏幕提示", "全屏和小窗中显示的文字", message, false), 1, 0);
            root.Controls.Add(fields, 0, 2);

            var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 8, 0, 0) };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
            var help = new Label { Dock = DockStyle.Fill, Text = "保持系统唤醒，让后台任务继续运行。\nAlt + G  切换小窗，倒计时不中断。", ForeColor = UI.Muted, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Microsoft YaHei UI", 9) };
            actions.Controls.Add(help, 0, 0);
            var begin = new ModernButton { Text = "开始倒计时   →", Dock = DockStyle.Fill, Margin = new Padding(0, 3, 0, 3), Primary = true };
            begin.Click += StartCountdown;
            actions.Controls.Add(begin, 1, 0);
            root.Controls.Add(actions, 0, 3);
            status.Dock = DockStyle.Fill;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.ForeColor = Color.FromArgb(166, 100, 31);
            status.Font = new Font("Microsoft YaHei UI", 9);
            root.Controls.Add(status, 0, 4);
            LoadSettings();
        }

        private static Control InputCard(string title, string description, TextBox input, bool isCommand)
        {
            var card = new CardPanel { Size = new Size(390, 230), Dock = DockStyle.Fill, Margin = isCommand ? new Padding(0, 0, 8, 0) : new Padding(8, 0, 0, 0) };
            card.Controls.Add(UI.Text(title, 11, FontStyle.Bold, new Rectangle(22, 16, 330, 28), Color.FromArgb(29, 40, 62)));
            card.Controls.Add(UI.Text(description, 9, FontStyle.Regular, new Rectangle(22, 49, 330, 24), UI.Muted));
            var box = new CardPanel { Location = new Point(22, 86), Size = new Size(338, 112), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.FromArgb(244, 247, 252), BorderColor = Color.FromArgb(230, 235, 244), Padding = new Padding(12) };
            input.Dock = DockStyle.Fill;
            input.Multiline = true;
            input.ScrollBars = ScrollBars.None;
            input.BackColor = box.BackColor;
            input.ForeColor = Color.FromArgb(43, 57, 82);
            input.BorderStyle = BorderStyle.None;
            input.Font = new Font(isCommand ? "Consolas" : "Microsoft YaHei UI", isCommand ? 12 : 10);
            input.MaxLength = 16000;
            box.Controls.Add(input);
            card.Controls.Add(box);
            return card;
        }

        private static NumericUpDown Number(int maximum)
        {
            return new NumericUpDown { Minimum = 0, Maximum = maximum, Width = 132, Font = new Font("Segoe UI", 25, FontStyle.Bold), BackColor = Color.FromArgb(244, 247, 252), ForeColor = Color.FromArgb(35, 54, 88), BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center };
        }

        private void LoadSettings()
        {
            Settings settings = new Settings();
            try
            {
                if (File.Exists(settingsPath))
                    using (var stream = File.OpenRead(settingsPath)) settings = (Settings)new XmlSerializer(typeof(Settings)).Deserialize(stream);
            }
            catch { status.Text = "上次配置读取失败，已恢复默认值。"; }
            if (settings == null) settings = new Settings();
            hours.Value = Math.Max(0, Math.Min(999, settings.Hours));
            minutes.Value = Math.Max(0, Math.Min(59, settings.Minutes));
            seconds.Value = Math.Max(0, Math.Min(59, settings.Seconds));
            command.Text = settings.Command ?? "shutdown -s -t 0";
            message.Text = settings.Message ?? "请不要关闭电脑电源，倒计时结束后自动关机";
        }

        private void SaveSettings()
        {
            var settings = new Settings { Hours = (int)hours.Value, Minutes = (int)minutes.Value, Seconds = (int)seconds.Value, Command = command.Text, Message = message.Text };
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                using (var stream = File.Create(settingsPath)) new XmlSerializer(typeof(Settings)).Serialize(stream, settings);
            }
            catch (Exception ex) { status.Text = "配置未能保存：" + ex.Message; }
        }

        private void StartCountdown(object sender, EventArgs e)
        {
            if (countdown != null) return;
            var duration = TimeSpan.FromSeconds((double)hours.Value * 3600 + (double)minutes.Value * 60 + (double)seconds.Value);
            if (duration <= TimeSpan.Zero) { status.Text = "请设置大于 0 秒的倒计时时长。"; return; }
            if (string.IsNullOrWhiteSpace(command.Text)) { status.Text = "请输入结束后执行的命令。"; return; }
            if (command.Text.IndexOf('\0') >= 0) { status.Text = "命令包含无效字符。"; return; }
            if (!Native.RegisterHotKey(Handle, Native.HotkeyId, 0x4001, (uint)Keys.G))
            {
                status.Text = "Alt+G 已被其他程序占用，无法安全进入全屏。请先释放该快捷键。";
                return;
            }
            hotkey = true;
            if (Native.SetThreadExecutionState(Native.Continuous | 0x1 | 0x2) == 0)
            {
                ReleaseResources();
                status.Text = "无法设置系统唤醒状态，倒计时未启动。";
                return;
            }
            status.Text = "";
            SaveSettings();
            try
            {
                countdown = new CountdownForm(duration, message.Text, command.Text, Screen.FromControl(this).Bounds, FinishCountdown);
                countdown.Show();
                Hide();
            }
            catch (Exception ex)
            {
                if (countdown != null) countdown.Dispose();
                countdown = null;
                ReleaseResources();
                Show();
                status.Text = "无法启动全屏：" + ex.Message;
            }
        }

        private void ReleaseResources()
        {
            if (hotkey) Native.UnregisterHotKey(Handle, Native.HotkeyId);
            hotkey = false;
            Native.SetThreadExecutionState(Native.Continuous);
        }

        private void FinishCountdown(bool execute, string selectedCommand)
        {
            if (countdown == null) return;
            var old = countdown;
            countdown = null;
            old.AllowClose = true;
            old.Close();
            old.Dispose();
            ReleaseResources();
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            if (!execute) { status.Text = "已取消倒计时，未执行命令。"; return; }
            try
            {
                string commandFile = Path.Combine(Path.GetTempPath(), "AutoShutdown-" + Guid.NewGuid().ToString("N") + ".cmd");
                // Use the Windows OEM encoding expected by cmd.exe and a batch file for multiline commands.
                File.WriteAllText(commandFile, "@echo off\r\n" + selectedCommand + "\r\n", Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage));
                var process = Process.Start(new ProcessStartInfo {
                    FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe",
                    Arguments = "/d /s /c \"\"" + commandFile + "\"\"",
                    UseShellExecute = false, CreateNoWindow = true,
                    WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory
                });
                status.Text = "倒计时已结束，命令已启动。";
                if (process != null)
                {
                    process.EnableRaisingEvents = true;
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                        try
                        {
                            process.WaitForExit();
                            int code = process.ExitCode;
                            try { File.Delete(commandFile); } catch { }
                            if (!IsDisposed && IsHandleCreated) BeginInvoke((Action)delegate { status.Text = code == 0 ? "命令执行完毕。" : "命令退出码：" + code + "。请检查命令或所需权限。"; });
                        }
                        catch { }
                        finally { process.Dispose(); }
                    });
                }
            }
            catch (Exception ex) { status.Text = "命令执行失败：" + ex.Message; }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == Native.HotkeyId && countdown != null)
                countdown.ToggleMode();
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (countdown != null && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; return; }
            ReleaseResources();
            base.OnFormClosing(e);
        }
    }

    internal sealed class CountdownForm : Form
    {
        private readonly Stopwatch stopwatch = new Stopwatch();
        private readonly TimeSpan duration;
        private readonly Timer timer = new Timer();
        private readonly Label clock = new Label(), prompt = new Label(), hint = new Label(), caption = new Label();
        private readonly Action<bool, string> finish;
        private readonly string command;
        private bool finished;
        private bool fullscreen = true;
        private Rectangle fullscreenBounds;
        private readonly Button restore = new ModernButton { Primary = true }, cancel = new ModernButton();
        private readonly Panel progress = new Panel();
        private readonly Label completion = new Label();
        internal bool AllowClose;

        internal CountdownForm(TimeSpan time, string text, string selectedCommand, Rectangle bounds, Action<bool, string> callback)
        {
            duration = time;
            command = selectedCommand;
            finish = callback;
            Text = "自动关机 · 倒计时";
            using (var iconStream = typeof(Program).Assembly.GetManifestResourceStream("AutoShutdown.AppIcon"))
                Icon = new Icon(iconStream, 32, 32);
            DoubleBuffered = true;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            fullscreenBounds = bounds;
            Bounds = bounds;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = ConfigForm.BackgroundColor;
            ForeColor = ConfigForm.ForegroundColor;
            AutoScaleMode = AutoScaleMode.None;
            caption.Text = "●   倒计时进行中";
            caption.ForeColor = Color.FromArgb(135, 164, 213);
            clock.Text = Program.ClockText(duration);
            prompt.Text = text;
            hint.Text = "Alt + G  切换到小窗，倒计时继续";
            hint.ForeColor = Color.FromArgb(125, 145, 170);
            completion.Text = "预计完成  " + DateTime.Now.Add(duration).ToString("HH:mm");
            completion.ForeColor = Color.FromArgb(127, 146, 175);
            completion.Font = new Font("Microsoft YaHei UI", 11);
            progress.BackColor = Color.FromArgb(72, 119, 247);
            Controls.Add(progress);
            foreach (Label label in new[] { caption, clock, prompt, hint, completion })
            {
                label.TextAlign = ContentAlignment.MiddleCenter;
                Controls.Add(label);
            }
            restore.Text = "恢复全屏";
            cancel.Text = "取消任务";
            foreach (Button button in new[] { restore, cancel })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = Color.FromArgb(30, 41, 59);
                button.ForeColor = Color.White;
                button.Visible = false;
                Controls.Add(button);
            }
            restore.Click += delegate { ToggleMode(); };
            cancel.Click += delegate { timer.Stop(); finished = true; finish(false, null); };
            Resize += delegate { Arrange(); };
            Arrange();
            timer.Interval = 100;
            timer.Tick += delegate {
                var remaining = duration - stopwatch.Elapsed;
                clock.Text = Program.ClockText(remaining);
                progress.Width = (int)((ClientSize.Width * .60) * Math.Max(0, Math.Min(1, remaining.TotalMilliseconds / duration.TotalMilliseconds)));
                if (remaining <= TimeSpan.Zero && !finished)
                {
                    finished = true;
                    timer.Stop();
                    finish(true, command);
                }
            };
            Shown += delegate { stopwatch.Start(); timer.Start(); Activate(); };
        }

        internal void ToggleMode()
        {
            if (fullscreen)
            {
                fullscreenBounds = Bounds;
                fullscreen = false;
                FormBorderStyle = FormBorderStyle.Sizable;
                ShowInTaskbar = true;
                MinimumSize = new Size(540, 400);
                Size = new Size(640, 460);
                Location = new Point(fullscreenBounds.Left + (fullscreenBounds.Width - Width) / 2, fullscreenBounds.Top + (fullscreenBounds.Height - Height) / 2);
                hint.Text = "倒计时继续 · Alt + G 恢复全屏";
            }
            else
            {
                fullscreen = true;
                fullscreenBounds = Screen.FromControl(this).Bounds;
                MinimumSize = Size.Empty;
                FormBorderStyle = FormBorderStyle.None;
                WindowState = FormWindowState.Normal;
                ShowInTaskbar = false;
                Bounds = fullscreenBounds;
                hint.Text = "Alt + G 切换到小窗，倒计时继续";
            }
            restore.Visible = cancel.Visible = !fullscreen;
            Arrange();
            Activate();
        }

        private void Arrange()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            float promptSize = fullscreen ? Math.Max(32, Math.Min(64, Math.Min(w / 24f, h / 13f))) : 22;
            float clockSize = fullscreen ? Math.Max(20, Math.Min(32, w / 60f)) : 16;
            clock.ForeColor = Color.FromArgb(160, 177, 201);
            ReplaceFont(prompt, new Font("Microsoft YaHei UI", promptSize, FontStyle.Bold));
            ReplaceFont(clock, new Font("Consolas", clockSize, FontStyle.Regular));
            ReplaceFont(caption, new Font("Microsoft YaHei UI", fullscreen ? 12 : 10));
            ReplaceFont(hint, new Font("Microsoft YaHei UI", fullscreen ? 11 : 9));
            int middle = (int)(h * (fullscreen ? .42 : .37));
            caption.SetBounds(20, middle - (int)(h * .26), w - 40, 32);
            prompt.SetBounds(w / 10, middle - (int)(h * .18), w * 8 / 10, (int)(h * (fullscreen ? .25 : .22)));
            clock.SetBounds(10, middle + (int)(h * .09), w - 20, (int)(h * .11));
            completion.SetBounds(20, middle + (int)(h * .21), w - 40, 26);
            progress.SetBounds(w / 5, middle + (int)(h * .27), (int)(w * .60 * Math.Max(0, 1 - stopwatch.Elapsed.TotalMilliseconds / duration.TotalMilliseconds)), 3);
            hint.SetBounds(20, h - (fullscreen ? 64 : 106), w - 40, 30);
            if (!fullscreen)
            {
                restore.SetBounds(w / 2 - 154, h - 60, 146, 40);
                cancel.SetBounds(w / 2 + 8, h - 60, 146, 40);
            }
        }

        private static void ReplaceFont(Control control, Font font)
        {
            var old = control.Font;
            control.Font = font;
            if (old != null && old != Control.DefaultFont) old.Dispose();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!AllowClose && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Stop(); timer.Dispose(); stopwatch.Stop(); }
            base.Dispose(disposing);
        }
    }
}