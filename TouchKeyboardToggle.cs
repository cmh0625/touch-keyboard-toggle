using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TouchKeyboardToggle
{
    // ---------------------------------------------------------------- types

    internal enum Mode
    {
        /// <summary>Never auto-show: stock desktop behaviour.</summary>
        Off,

        /// <summary>Always show: the touch keyboard pops on touch, even with a keyboard attached.</summary>
        On
    }

    /// <summary>Outcome of a registry operation, carried back instead of a shared global field.</summary>
    internal struct ProfileResult
    {
        public bool Ok;
        public string Error;

        public static ProfileResult Success() { return new ProfileResult { Ok = true }; }
        public static ProfileResult Failure(string error) { return new ProfileResult { Ok = false, Error = error }; }
        public override string ToString() { return Ok ? "ok" : ("error=" + Error); }
    }

    /// <summary>One registry value and its intended value in each mode.</summary>
    internal sealed class SettingDef
    {
        public string Name;
        public int OnValue;
        public int OffValue;

        public SettingDef(string name, int onValue, int offValue)
        {
            Name = name;
            OnValue = onValue;
            OffValue = offValue;
        }
    }

    /// <summary>A value read from the registry, whether or not it existed.</summary>
    internal struct SettingRead
    {
        public bool Exists;
        public int Value;

        public static SettingRead Absent() { return new SettingRead { Exists = false, Value = 0 }; }
        public static SettingRead Of(int value) { return new SettingRead { Exists = true, Value = value }; }
    }

    // ------------------------------------------------------------- constants

    internal static class Constants
    {
        public const string SubKey = @"Software\Microsoft\TabletTip\1.7";
        public const string ShowTouchKeyboard = "ShowTouchKeyboard";
        public const string EnableDesktopModeAutoInvoke = "EnableDesktopModeAutoInvoke";
        public const string TouchKeyboardTapInvoke = "TouchKeyboardTapInvoke";

        public const int Never = 0;
        public const int OnlyWithoutKeyboard = 1;
        public const int Always = 2;

        public const string BackupDir = "TouchKeyboardToggle";
        public const string BackupFile = "backup.txt";
        public const int BackupFormatVersion = 1;

        // SM_DIGITIZER bit flags
        public const int NIDIntegratedTouch = 0x01;
        public const int NIDExternalTouch = 0x02;
        public const int NIDIntegratedPen = 0x04;
        public const int NIDExternalPen = 0x08;
        public const int NIDMultiInput = 0x40;
        public const int NIDReady = 0x80;
    }

    // ------------------------------------------------------------------ profile

    /// <summary>
    /// Registry layer. Owns every read/write of the touch-keyboard settings,
    /// the backup file, and elevation helpers. No method throws; results are
    /// returned as <see cref="ProfileResult"/> so callers can tell "no write
    /// permission" from "key missing" from "corrupt value".
    /// </summary>
    internal static class Profile
    {
        /// <summary>The three values the shell consults. Order is presentation order only.</summary>
        private static readonly SettingDef[] Settings =
        {
            new SettingDef(Constants.ShowTouchKeyboard, Constants.Always, Constants.Never),
            new SettingDef(Constants.EnableDesktopModeAutoInvoke, 1, Constants.Never),
            new SettingDef(Constants.TouchKeyboardTapInvoke, Constants.Always, Constants.OnlyWithoutKeyboard),
        };

        // ------------------------------------------------------------- reading

        /// <summary>
        /// Reads one value. Accepts whatever type Windows actually stored
        /// (DWORD, string, binary containing a number) and falls back on
        /// anything it cannot interpret, so a malformed value never crashes
        /// the UI.
        /// </summary>
        public static SettingRead Read(string name)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Constants.SubKey, false))
                {
                    if (k == null) return SettingRead.Absent();
                    object v = k.GetValue(name, null);
                    if (v == null) return SettingRead.Absent();

                    int n;
                    if (v is int) return SettingRead.Of((int)v);
                    if (v is long) return SettingRead.Of((int)(long)v);
                    if (v is uint) return SettingRead.Of((int)(uint)v);
                    if (v is byte) return SettingRead.Of((int)(byte)v);
                    if (v is bool) return SettingRead.Of(Convert.ToInt32(v));
                    if (v is string && int.TryParse((string)v, out n)) return SettingRead.Of(n);
                    if (v is byte[] && ((byte[])v).Length == 4)
                    {
                        int raw = BitConverter.ToInt32((byte[])v, 0);
                        return SettingRead.Of(raw);
                    }
                    return SettingRead.Absent();
                }
            }
            catch
            {
                return SettingRead.Absent();
            }
        }

        public static int Get(string name, int fallback)
        {
            SettingRead r = Read(name);
            return r.Exists ? r.Value : fallback;
        }

        /// <summary>True when <see cref="ShowTouchKeyboard"/> is 2 (always).</summary>
        public static bool IsOn()
        {
            return Get(Constants.ShowTouchKeyboard, Constants.OnlyWithoutKeyboard) == Constants.Always;
        }

        // ------------------------------------------------------------- writing

        /// <summary>
        /// True when this process can write the key: it already exists and opens
        /// with write access, or it can be created right now. Used to decide
        /// whether elevation is required before a write.
        /// </summary>
        public static bool CanWriteKey()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Constants.SubKey, true))
                {
                    if (k != null) return true;
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Constants.SubKey))
                {
                    return k != null;
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Writes the three values for the requested mode.</summary>
        public static ProfileResult Apply(Mode mode)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Constants.SubKey))
                {
                    if (k == null) return ProfileResult.Failure("无法打开注册表键");
                    foreach (SettingDef s in Settings)
                    {
                        int value = (mode == Mode.On) ? s.OnValue : s.OffValue;
                        k.SetValue(s.Name, value, RegistryValueKind.DWord);
                    }
                    k.Flush();
                }
            }
            catch (UnauthorizedAccessException)
            {
                return ProfileResult.Failure("权限不足，需要管理员权限");
            }
            catch (SecurityException)
            {
                return ProfileResult.Failure("安全策略阻止写入该注册表键");
            }
            catch (IOException ex)
            {
                return ProfileResult.Failure("写入注册表失败：" + ex.Message);
            }
            catch (Exception ex)
            {
                return ProfileResult.Failure("写入注册表失败：" + ex.GetType().Name + "：" + ex.Message);
            }

            EnsureBackup();
            Broadcast();
            return ProfileResult.Success();
        }

        /// <summary>
        /// Applies a mode, raising elevation once when the current token cannot
        /// write the key. Returns a descriptive result either way so the caller
        /// can tell the user why a change did not happen.
        /// </summary>
        public static ProfileResult ApplyWithElevation(Mode mode, string[] relaunchArgs)
        {
            if (CanWriteKey()) return Apply(mode);

            if (IsElevated())
                return ProfileResult.Failure("已是管理员权限，但仍无法写入该注册表键（键的 ACL 可能被限制）");

            ProfileResult relaunch = RelaunchElevated(relaunchArgs);
            if (relaunch.Ok)
                return ProfileResult.Success();

            return ProfileResult.Failure("无法写入注册表：" + relaunch.Error);
        }

        // ------------------------------------------------------------- broadcast

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam,
            string lParam, uint flags, uint timeout, out IntPtr result);

        /// <summary>
        /// Notifies the shell of the change. A failure is not fatal: the shell
        /// re-reads the value at the next logon, so we only log the outcome.
        /// </summary>
        private static void Broadcast()
        {
            try
            {
                IntPtr res;
                IntPtr sent = SendMessageTimeout(new IntPtr(0xffff), 0x001A, IntPtr.Zero,
                    Constants.SubKey, 0x2, 1000, out res);
                if (sent == IntPtr.Zero) Marshal.GetLastWin32Error();   // non-fatal: the shell re-reads at logon
            }
            catch
            {
            }
        }

        // ------------------------------------------------------------- backup

        private static string BackupPath()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Constants.BackupDir);
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, Constants.BackupFile);
        }

        public static bool HasBackup()
        {
            try { return File.Exists(BackupPath()); }
            catch { return false; }
        }

        /// <summary>
        /// Backs up the current values the first time, and again only when the
        /// existing file is missing or unusable. A deleted-then-rewritten file
        /// therefore never loses the original state it was meant to restore.
        /// </summary>
        public static void EnsureBackup()
        {
            try
            {
                string p = BackupPath();
                if (File.Exists(p) && HasValidBackup(p)) return;

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("# TouchKeyboardToggle backup");
                sb.AppendLine("# format=" + Constants.BackupFormatVersion);
                sb.AppendLine("# created=" + DateTime.Now.ToString("o"));
                foreach (SettingDef s in Settings)
                {
                    SettingRead r = Read(s.Name);
                    sb.AppendLine(s.Name + "=" + (r.Exists ? r.Value.ToString() : "absent"));
                }
                File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        /// <summary>True when the backup parses into all three known values.</summary>
        private static bool HasValidBackup(string path)
        {
            int found = 0;
            foreach (string line in File.ReadLines(path))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                if (IsKnownName(line.Substring(0, eq).Trim())) found++;
            }
            return found == Settings.Length;
        }

        private static bool IsKnownName(string name)
        {
            foreach (SettingDef s in Settings)
                if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Put the machine back to the state captured before the first change.</summary>
        public static ProfileResult Restore()
        {
            string p;
            try
            {
                p = BackupPath();
                if (!File.Exists(p)) return ProfileResult.Failure("没有可用的备份文件");
            }
            catch (Exception ex)
            {
                return ProfileResult.Failure("读取备份失败：" + ex.Message);
            }

            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Constants.SubKey))
                {
                    if (k == null) return ProfileResult.Failure("无法打开注册表键");

                    foreach (string line in File.ReadLines(p))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;

                        string name = line.Substring(0, eq).Trim();
                        string raw = line.Substring(eq + 1).Trim();
                        if (!IsKnownName(name)) continue;

                        if (raw == "absent")
                        {
                            try { k.DeleteValue(name, false); } catch { }
                            continue;
                        }

                        int value;
                        if (int.TryParse(raw, out value))
                            k.SetValue(name, value, RegistryValueKind.DWord);
                        // unparsable lines are skipped: a bad line must not abort the whole restore
                    }
                    k.Flush();
                }
            }
            catch (UnauthorizedAccessException)
            {
                return ProfileResult.Failure("权限不足，需要管理员权限");
            }
            catch (SecurityException)
            {
                return ProfileResult.Failure("安全策略阻止写入该注册表键");
            }
            catch (IOException ex)
            {
                return ProfileResult.Failure("还原失败：" + ex.Message);
            }
            catch (Exception ex)
            {
                return ProfileResult.Failure("还原失败：" + ex.GetType().Name + "：" + ex.Message);
            }

            Broadcast();
            return ProfileResult.Success();
        }

        /// <summary>Applies the backup, raising elevation when needed.</summary>
        public static ProfileResult RestoreWithElevation()
        {
            if (CanWriteKey()) return Restore();

            if (IsElevated())
                return ProfileResult.Failure("已是管理员权限，但仍无法写入该注册表键");

            ProfileResult relaunch = RelaunchElevated(new string[] { "--restore" });
            if (relaunch.Ok) return ProfileResult.Success();
            return ProfileResult.Failure("还原失败：" + relaunch.Error);
        }

        // ------------------------------------------------------------- elevation

        /// <summary>True when this process runs with the administrator role.</summary>
        public static bool IsElevated()
        {
            try
            {
                return new WindowsPrincipal(WindowsIdentity.GetCurrent())
                    .IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        private static bool _relaunched;

        /// <summary>
        /// Re-launches this executable elevated. The retry guard is only set
        /// after a successful start, so cancelling the UAC prompt leaves the
        /// user free to try again.
        /// </summary>
        public static ProfileResult RelaunchElevated(string[] args)
        {
            if (_relaunched)
                return ProfileResult.Failure("本进程已尝试过提权，请以管理员身份重新运行");

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(
                    Application.ExecutablePath, JoinArgs(args));
                psi.Verb = "runas";
                psi.UseShellExecute = true;

                using (System.Diagnostics.Process.Start(psi))
                {
                    _relaunched = true;
                    return ProfileResult.Success();
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return ProfileResult.Failure("用户取消或拒绝了提权，请以管理员身份重新运行");
            }
            catch (Exception ex)
            {
                return ProfileResult.Failure("提权失败：" + ex.GetType().Name + "：" + ex.Message);
            }
        }

        /// <summary>Joins arguments into a command line, quoting any token with a space.</summary>
        private static string JoinArgs(string[] args)
        {
            if (args.Length == 0) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                if (args[i].IndexOf(' ') >= 0)
                    sb.Append('"').Append(args[i]).Append('"');
                else
                    sb.Append(args[i]);
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------- touch probe

        /// <summary>
        /// True when a touch-capable digitizer is present.
        ///
        /// SM_DIGITIZER (94) returns a flags word, not a BOOL: any of the
        /// MULTI_INPUT / READY bits means a digitizer is wired up. SM_TOUCHPRESENT
        /// (95) is the plain BOOL check, so both are consulted.
        /// </summary>
        public static bool TouchPresent()
        {
            try
            {
                int digitizer = GetSystemMetrics(94);
                if ((digitizer & (Constants.NIDMultiInput | Constants.NIDReady)) != 0)
                    return true;
                return GetSystemMetrics(95) != 0;
            }
            catch
            {
                return false;
            }
        }

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);
    }

    // ------------------------------------------------------------------- theme

    internal static class Theme
    {
        public static bool IsLight()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (k == null) return true;
                    object v = k.GetValue("AppsUseLightTheme", null);
                    if (v == null) return true;
                    return Convert.ToInt32(v) != 0;
                }
            }
            catch
            {
                return true;
            }
        }

        public static Color Window(bool light) { return light ? SystemColors.Control : Color.FromArgb(32, 32, 32); }
        public static Color Text(bool light) { return light ? SystemColors.ControlText : Color.FromArgb(240, 240, 240); }
        public static Color Subtle(bool light) { return light ? SystemColors.GrayText : Color.FromArgb(160, 160, 160); }
        public static Color On(bool light) { return light ? Color.FromArgb(16, 124, 16) : Color.FromArgb(108, 203, 95); }
        public static Color Off(bool light) { return light ? SystemColors.GrayText : Color.FromArgb(160, 160, 160); }
        public static Color TrackOn(bool light) { return light ? Color.FromArgb(0, 95, 184) : Color.FromArgb(76, 194, 255); }
        public static Color TrackOff(bool light) { return light ? Color.FromArgb(138, 138, 138) : Color.FromArgb(96, 96, 96); }
        public static Color Knob(bool light) { return Color.White; }
        public static Color Link(bool light) { return light ? Color.FromArgb(0, 90, 170) : Color.FromArgb(120, 190, 255); }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static void TitleBar(IntPtr hwnd, bool light)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int dark = light ? 0 : 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref dark, sizeof(int));
            }
            catch
            {
            }
        }
    }

    // ----------------------------------------------------------- toggle control

    internal sealed class ToggleSwitch : Control
    {
        private bool _checked;
        private bool _light = true;

        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Size = new Size(44, 24);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;   // avoid a self-triggering loop
                _checked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        public bool LightTheme
        {
            get { return _light; }
            set { _light = value; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { Checked = !Checked; Focus(); }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int w = Width, h = Height;
            using (GraphicsPath track = Round(new Rectangle(0, 0, w - 1, h - 1), (h - 1) / 2))
            using (SolidBrush b = new SolidBrush(_checked ? Theme.TrackOn(_light) : Theme.TrackOff(_light)))
            {
                g.FillPath(b, track);
            }

            int pad = 3;
            int d = h - pad * 2 - 1;
            int kx = _checked ? w - d - pad - 1 : pad;
            using (SolidBrush b = new SolidBrush(Theme.Knob(_light)))
            {
                g.FillEllipse(b, kx, pad, d, d);
            }

            if (Focused)
            {
                using (Pen p = new Pen(Theme.Text(_light)))
                {
                    p.DashStyle = DashStyle.Dot;
                    using (GraphicsPath focus = Round(new Rectangle(0, 0, w - 1, h - 1), (h - 1) / 2))
                    {
                        g.DrawPath(p, focus);
                    }
                }
            }
        }

        private static GraphicsPath Round(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    // ------------------------------------------------------------------ strings

    /// <summary>Every user-visible string, collected here so they are easy to localise.</summary>
    internal static class UiText
    {
        public const string WindowTitle = "触摸键盘设置";
        public const string GroupTitle = "触摸键盘";
        public const string RowLabel = "触屏点输入框时弹出键盘";
        public const string Description = "开启后，触屏或远程多点触控点击输入框会弹键盘；关闭后完全恢复系统默认，不再自动弹出。";
        public const string StatusOn = "当前：已开启";
        public const string StatusOff = "当前：已关闭";
        public const string DevicePresent = "本机触摸设备：已检测到";
        public const string DeviceAbsent = "本机未检测到触摸设备，远程多点触控接入后才会生效";
        public const string RebootHint = "修改后需注销或重启电脑才会生效。";
        public const string RestoreLink = "还原原始设置";
        public const string Close = "关闭";
        public const string ApplyFailed = "修改设置失败。\r\n";
        public const string RestoreConfirm = "要恢复到第一次修改之前的状态吗？";
        public const string RestoreFailed = "还原失败。\r\n";
    }

    // ------------------------------------------------------------------ form

    internal sealed class MainForm : Form
    {
        private readonly GroupBox _group;
        private readonly Label _rowLabel;
        private readonly Label _desc;
        private readonly Label _status;
        private readonly Label _device;
        private readonly Label _rebootHint;
        private readonly LinkLabel _restore;
        private readonly ToggleSwitch _toggle;
        private readonly Button _close;
        private bool _loading;

        public MainForm()
        {
            Font = SystemFonts.MessageBoxFont;
            Text = UiText.WindowTitle;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ShowIcon = true;
            // the taskbar button takes its image from Form.Icon; set it explicitly
            // so the button shows our keyboard icon instead of a blank default
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch
            {
            }

            // Layout follows the original hand-placed coordinates.
            _group = new GroupBox { Text = UiText.GroupTitle, Location = new Point(12, 8), Size = new Size(406, 140) };

            _rowLabel = new Label { Text = UiText.RowLabel, AutoSize = true, Location = new Point(14, 24) };
            _toggle = new ToggleSwitch { Location = new Point(360, 18), LightTheme = Theme.IsLight() };
            _toggle.CheckedChanged += OnToggleChanged;
            _desc = new Label
            {
                Text = UiText.Description,
                AutoSize = true,
                MaximumSize = new Size(370, 0),
                Location = new Point(14, 58)
            };

            _group.Controls.Add(_rowLabel);
            _group.Controls.Add(_toggle);
            _group.Controls.Add(_desc);

            _status = new Label { Text = "", AutoSize = true, Location = new Point(14, 160) };
            _device = new Label { Text = "", AutoSize = true, Location = new Point(14, 182) };
            _rebootHint = new Label
            {
                Text = UiText.RebootHint,
                AutoSize = true,
                Location = new Point(14, 206)
            };

            _restore = new LinkLabel { Text = UiText.RestoreLink, AutoSize = true, Location = new Point(14, 232) };
            _restore.LinkClicked += delegate { RestoreOriginal(); };

            _close = new Button
            {
                Text = UiText.Close,
                Size = new Size(80, 26),
                Location = new Point(338, 228),
                FlatStyle = FlatStyle.System
            };
            _close.Click += delegate { Close(); };

            Controls.Add(_group);
            Controls.Add(_status);
            Controls.Add(_device);
            Controls.Add(_rebootHint);
            Controls.Add(_restore);
            Controls.Add(_close);

            ClientSize = new Size(430, 264);

            AcceptButton = _close;
            CancelButton = _close;

            Load += delegate { ApplyTheme(); Reload(); };
            Activated += delegate { Reload(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.TitleBar(Handle, Theme.IsLight());
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x001A) ApplyTheme();
        }

        private void ApplyTheme()
        {
            bool light = Theme.IsLight();
            BackColor = Theme.Window(light);
            ForeColor = Theme.Text(light);
            _group.ForeColor = Theme.Text(light);
            _group.BackColor = Theme.Window(light);
            _rowLabel.ForeColor = Theme.Text(light);
            _rowLabel.BackColor = Theme.Window(light);
            _desc.ForeColor = Theme.Subtle(light);
            _desc.BackColor = Theme.Window(light);
            _status.ForeColor = Theme.Subtle(light);
            _device.ForeColor = Theme.Subtle(light);
            _rebootHint.ForeColor = Theme.Subtle(light);
            _rebootHint.BackColor = Theme.Window(light);
            _restore.LinkColor = Theme.Link(light);
            _restore.ActiveLinkColor = Theme.Link(light);
            _toggle.LightTheme = light;
            Theme.TitleBar(Handle, light);
            Reload();
        }

        private void Reload()
        {
            _loading = true;
            bool on = Profile.IsOn();
            _toggle.Checked = on;
            _status.Text = on ? UiText.StatusOn : UiText.StatusOff;
            _status.ForeColor = on ? Theme.On(Theme.IsLight()) : Theme.Off(Theme.IsLight());
            _device.Text = Profile.TouchPresent() ? UiText.DevicePresent : UiText.DeviceAbsent;
            _restore.Visible = Profile.HasBackup();
            _loading = false;
        }

        private void OnToggleChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            Mode mode = _toggle.Checked ? Mode.On : Mode.Off;
            ProfileResult r = Profile.ApplyWithElevation(mode, new string[] { "--" + mode.ToString().ToLowerInvariant() });
            if (!r.Ok)
            {
                MessageBox.Show(this, UiText.ApplyFailed + r.Error, UiText.WindowTitle,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            Reload();
        }

        private void RestoreOriginal()
        {
            if (MessageBox.Show(this, UiText.RestoreConfirm, UiText.WindowTitle,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            ProfileResult r = Profile.RestoreWithElevation();
            if (!r.Ok)
            {
                MessageBox.Show(this, UiText.RestoreFailed + r.Error, UiText.WindowTitle,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            Reload();
        }
    }

    // ------------------------------------------------------------------ entry

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            string mode = args.Length > 0 ? args[0].TrimStart('-', '/').ToLowerInvariant() : "gui";

            if (mode == "help" || mode == "-h" || mode == "--help" || mode == "/help")
            {
                ConsoleHelper.Attach();
                PrintUsage();
                ConsoleHelper.Detach();
                return 0;
            }

            if (mode == "version" || mode == "--version")
            {
                ConsoleHelper.Attach();
                Console.WriteLine("触摸键盘开关 " + AssemblyVersionText);
                ConsoleHelper.Detach();
                return 0;
            }

            if (mode == "layout")
            {
                ConsoleHelper.Attach();
                Form probe = new MainForm();
                probe.Show();
                probe.Refresh();
                Console.WriteLine("client=" + probe.ClientSize.Width + "x" + probe.ClientSize.Height);
                bool clipped = false;
                foreach (Control c in probe.Controls)
                {
                    Rectangle b = c.Bounds;
                    bool over = b.Right > probe.ClientSize.Width || b.Bottom > probe.ClientSize.Height
                                || b.Left < 0 || b.Top < 0;
                    if (over) clipped = true;
                    Console.WriteLine("  " + c.GetType().Name + " '" + c.Text + "' " +
                        b.Left + "," + b.Top + " " + b.Width + "x" + b.Height +
                        (over ? "  << OUT OF BOUNDS" : ""));
                    foreach (Control n in c.Controls)
                    {
                        Rectangle nb = n.Bounds;
                        bool nover = nb.Right > b.Width || nb.Bottom > b.Height;
                        if (nover) clipped = true;
                        Console.WriteLine("    " + n.GetType().Name + " '" + n.Text + "' " +
                            nb.Left + "," + nb.Top + " " + nb.Width + "x" + nb.Height +
                            (nover ? "  << CLIPPED IN PARENT" : ""));
                    }
                }
                Console.WriteLine("clipped=" + clipped);
                probe.Close();
                ConsoleHelper.Detach();
                return clipped ? 1 : 0;
            }

            if (mode == "status" || mode == "on" || mode == "off" || mode == "restore")
            {
                ConsoleHelper.Attach();

                if (mode == "status")
                {
                    PrintStatus();
                    ConsoleHelper.Detach();
                    return 0;
                }

                Mode target = (mode == "on") ? Mode.On : Mode.Off;
                ProfileResult r = (mode == "restore")
                    ? Profile.RestoreWithElevation()
                    : Profile.ApplyWithElevation(target, new string[] { "--" + mode });

                if (r.Ok)
                {
                    Console.WriteLine(mode + ": ok（需注销或重启电脑后生效）");
                    ConsoleHelper.Detach();
                    return 0;
                }

                Console.WriteLine(mode + ": 失败 - " + r.Error);
                ConsoleHelper.Detach();
                return 1;
            }

            if (mode != "gui")
            {
                ConsoleHelper.Attach();
                Console.WriteLine("未知参数：" + args[0]);
                PrintUsage();
                ConsoleHelper.Detach();
                return 2;
            }

            // GUI: if this token cannot write the key, start the elevated copy
            // and tell the user what happened, never silently doing nothing.
            if (!Profile.CanWriteKey() && !Profile.IsElevated())
            {
                ProfileResult r = Profile.RelaunchElevated(new string[0]);
                if (!r.Ok)
                {
                    MessageBox.Show(null, UiText.ApplyFailed + r.Error, UiText.WindowTitle,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                return r.Ok ? 0 : 1;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        private static string AssemblyVersionText
        {
            get
            {
                try { return Assembly.GetExecutingAssembly().GetName().Version.ToString(); }
                catch { return ""; }
            }
        }

        private static void PrintStatus()
        {
            Console.WriteLine(Constants.ShowTouchKeyboard + "=" +
                Profile.Get(Constants.ShowTouchKeyboard, Constants.OnlyWithoutKeyboard));
            Console.WriteLine(Constants.EnableDesktopModeAutoInvoke + "=" +
                Profile.Get(Constants.EnableDesktopModeAutoInvoke, 1));
            Console.WriteLine(Constants.TouchKeyboardTapInvoke + "=" +
                Profile.Get(Constants.TouchKeyboardTapInvoke, Constants.OnlyWithoutKeyboard));
            Console.WriteLine("state=" + (Profile.IsOn() ? "on" : "off"));
            Console.WriteLine("touch_present=" + Profile.TouchPresent());
            Console.WriteLine("can_write_key=" + Profile.CanWriteKey());
            Console.WriteLine("elevated=" + Profile.IsElevated());
            Console.WriteLine("backup=" + Profile.HasBackup());
            Console.WriteLine("note=修改后需注销或重启电脑才会生效");
        }

        private static void PrintUsage()
        {
            Console.WriteLine("触摸键盘开关 — 切换触屏/远程多点触控时是否自动弹出触摸键盘");
            Console.WriteLine();
            Console.WriteLine("用法：TouchKeyboardToggle.exe [命令]");
            Console.WriteLine();
            Console.WriteLine("  status      显示当前设置（不修改任何东西）");
            Console.WriteLine("  on          开启：触屏点输入框弹触摸键盘");
            Console.WriteLine("  off         关闭：恢复系统默认，不再自动弹出");
            Console.WriteLine("  restore     还原到第一次修改之前的状态");
            Console.WriteLine("  help        显示本帮助");
            Console.WriteLine("  version     显示版本");
            Console.WriteLine();
            Console.WriteLine("不带参数则打开图形界面。修改后需注销或重启电脑才会生效。");
        }
    }

    /// <summary>Attaches to the parent console for CLI modes and restores it afterwards.</summary>
    internal static class ConsoleHelper
    {
        private static TextWriter _originalOut;
        private static Encoding _originalEncoding;

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int processId);

        public static void Attach()
        {
            try { _originalOut = Console.Out; } catch { }
            try { _originalEncoding = Console.OutputEncoding; } catch { }

            try { AttachConsole(-1); } catch
            {
            }
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch
            {
            }
            try
            {
                StreamWriter o = new StreamWriter(Console.OpenStandardOutput());
                o.AutoFlush = true;
                Console.SetOut(o);
            }
            catch
            {
            }
        }

        public static void Detach()
        {
            try
            {
                if (_originalOut != null) Console.SetOut(_originalOut);
            }
            catch
            {
            }
            try
            {
                if (_originalEncoding != null) Console.OutputEncoding = _originalEncoding;
            }
            catch
            {
            }
            try { _originalOut = null; } catch { }
        }
    }
}
