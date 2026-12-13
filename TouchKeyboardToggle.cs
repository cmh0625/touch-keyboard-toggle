using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyCompany("TouchKeyboardToggle")]
[assembly: RuntimeCompatibility(WrapNonExceptionThrows = true)]
[assembly: AssemblyTitle("触摸键盘开关")]
[assembly: AssemblyDescription("切换触屏或远程多点触控点击输入框时，是否自动弹出 Windows 触摸键盘")]
[assembly: AssemblyProduct("触摸键盘开关")]
[assembly: AssemblyCopyright("Copyright © 2026 TouchKeyboardToggle")]
[assembly: AssemblyTrademark("")]
[assembly: ComVisible(false)]
[assembly: Guid("8f3b2a1c-6d4e-4b9a-9c1f-7e5d3a2b6c4d")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]
[assembly: CompilationRelaxations(8)]
[assembly: AssemblyVersion("1.0.0.0")]
namespace TouchKeyboardToggle
{

internal static class Profile
{
	private const string SubKey = "Software\\Microsoft\\TabletTip\\1.7";

	private const string BackupDirName = "TouchKeyboardToggle";

	private const string BackupFileName = "backup.txt";

	public const string Show = "ShowTouchKeyboard";

	public const string Desktop = "EnableDesktopModeAutoInvoke";

	public const string Tap = "TouchKeyboardTapInvoke";

	private static readonly string[,] Table = new string[6, 2]
	{
		{ "ShowTouchKeyboard", "0" },
		{ "EnableDesktopModeAutoInvoke", "0" },
		{ "TouchKeyboardTapInvoke", "1" },
		{ "ShowTouchKeyboard", "2" },
		{ "EnableDesktopModeAutoInvoke", "1" },
		{ "TouchKeyboardTapInvoke", "2" }
	};

	public static string LastError = "";

	public static bool _relaunchAttempted = false;

	public static int Get(string name, int fallback)
	{
		try
		{
			using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\TabletTip\\1.7", writable: false))
			{
			if (registryKey == null)
			{
				return fallback;
			}
			object value = registryKey.GetValue(name, null);
			if (value == null)
			{
				return fallback;
			}
			return Convert.ToInt32(value);
			}
		}
		catch
		{
			return fallback;
		}
	}

	public static int ShowValue()
	{
		return Get("ShowTouchKeyboard", 1);
	}

	public static bool IsOn()
	{
		return ShowValue() == 2;
	}

	public static bool Apply(bool on)
	{
		LastError = "";
		if (!CanWrite())
		{
			LastError = "无法写入注册表（需要管理员权限）";
			return false;
		}
		BackupIfFirstRun();
		try
		{
			using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\TabletTip\\1.7"))
			{
				if (registryKey == null)
				{
					LastError = "cannot open key";
					return false;
				}
				int num = (on ? 1 : 0);
				for (int i = 0; i < 3; i++)
				{
					string name = Table[num * 3 + i, 0];
					int num2 = Convert.ToInt32(Table[num * 3 + i, 1]);
					registryKey.SetValue(name, num2, RegistryValueKind.DWord);
				}
				registryKey.Flush();
			}
			Broadcast();
			return true;
		}
		catch (Exception ex)
		{
			LastError = ex.GetType().Name + ": " + ex.Message;
			return false;
		}
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);

	private static void Broadcast()
	{
		try
		{
			IntPtr result;
			SendMessageTimeout(new IntPtr(65535), 26u, IntPtr.Zero, "Software\\Microsoft\\TabletTip\\1.7", 2u, 1000u, out result);
		}
		catch
		{
		}
	}

	private static string BackupPath()
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TouchKeyboardToggle");
		Directory.CreateDirectory(text);
		return Path.Combine(text, "backup.txt");
	}

	public static bool HasBackup()
	{
		try
		{
			return File.Exists(BackupPath());
		}
		catch
		{
			return false;
		}
	}

	private static void BackupIfFirstRun()
	{
		try
		{
			string path = BackupPath();
			if (!File.Exists(path))
			{
				StringBuilder stringBuilder = new StringBuilder();
				string[] array = new string[3] { "ShowTouchKeyboard", "EnableDesktopModeAutoInvoke", "TouchKeyboardTapInvoke" };
				foreach (string text in array)
				{
					bool exists;
					int num = ReadRaw(text, out exists);
					stringBuilder.AppendLine(text + "=" + (exists ? num.ToString() : "absent"));
				}
				File.WriteAllText(path, stringBuilder.ToString(), Encoding.UTF8);
			}
		}
		catch
		{
		}
	}

	private static int ReadRaw(string name, out bool exists)
	{
		exists = false;
		try
		{
			using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\TabletTip\\1.7", writable: false))
			{
			if (registryKey == null)
			{
				return 0;
			}
			object value = registryKey.GetValue(name, null);
			if (value == null)
			{
				return 0;
			}
			exists = true;
			return Convert.ToInt32(value);
			}
		}
		catch
		{
			return 0;
		}
	}

	public static bool Restore()
	{
		LastError = "";
		if (!CanWrite())
		{
			LastError = "无法写入注册表（需要管理员权限）";
			return false;
		}
		try
		{
			string path = BackupPath();
			if (!File.Exists(path))
			{
				LastError = "no backup";
				return false;
			}
			using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\TabletTip\\1.7"))
			{
				if (registryKey == null)
				{
					LastError = "cannot open key";
					return false;
				}
				string[] array = File.ReadAllLines(path);
				foreach (string text in array)
				{
					if (text.Length == 0)
					{
						continue;
					}
					int num = text.IndexOf('=');
					if (num <= 0)
					{
						continue;
					}
					string name = text.Substring(0, num).Trim();
					string text2 = text.Substring(num + 1).Trim();
					if (text2 == "absent")
					{
						try
						{
							registryKey.DeleteValue(name, throwOnMissingValue: false);
						}
						catch
						{
						}
					}
					else
					{
						registryKey.SetValue(name, Convert.ToInt32(text2), RegistryValueKind.DWord);
					}
				}
				registryKey.Flush();
			}
			Broadcast();
			return true;
		}
		catch (Exception ex)
		{
			LastError = ex.GetType().Name + ": " + ex.Message;
			return false;
		}
	}

	public static bool IsElevated()
	{
		try
		{
			return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
		}
		catch
		{
			return false;
		}
	}

	public static bool CanWrite()
	{
		try
		{
			using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\TabletTip\\1.7", writable: true))
			{
				if (registryKey != null)
				{
					return true;
				}
			}
			using (RegistryKey registryKey2 = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\TabletTip\\1.7"))
			{
			return registryKey2 != null;
			}
		}
		catch
		{
			return false;
		}
	}

	public static bool RelaunchElevated(string[] args)
	{
		if (_relaunchAttempted)
		{
			return false;
		}
		_relaunchAttempted = true;
		try
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo(Application.ExecutablePath, string.Join(" ", args));
			processStartInfo.Verb = "runas";
			processStartInfo.UseShellExecute = true;
			Process.Start(processStartInfo);
			return true;
		}
		catch
		{
			LastError = "需要管理员权限，但提权被拒绝";
			return false;
		}
	}

	public static bool TouchPresent()
	{
		try
		{
			return (GetSystemMetrics(94) & 0xC0) != 0;
		}
		catch
		{
			return false;
		}
	}

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int index);
}
internal static class Theme
{
	public static bool IsLight()
	{
		try
		{
			using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize", writable: false))
			{
			if (registryKey == null)
			{
				return true;
			}
			object value = registryKey.GetValue("AppsUseLightTheme", null);
			if (value == null)
			{
				return true;
			}
			return Convert.ToInt32(value) != 0;
			}
		}
		catch
		{
			return true;
		}
	}

	public static Color Window(bool light)
	{
		if (!light)
		{
			return Color.FromArgb(32, 32, 32);
		}
		return SystemColors.Control;
	}

	public static Color Text(bool light)
	{
		if (!light)
		{
			return Color.FromArgb(240, 240, 240);
		}
		return SystemColors.ControlText;
	}

	public static Color Subtle(bool light)
	{
		if (!light)
		{
			return Color.FromArgb(160, 160, 160);
		}
		return SystemColors.GrayText;
	}

	public static Color On(bool light)
	{
		if (!light)
		{
			return Color.FromArgb(108, 203, 95);
		}
		return Color.FromArgb(16, 124, 16);
	}

	public static Color Off(bool light)
	{
		if (!light)
		{
			return Color.FromArgb(160, 160, 160);
		}
		return SystemColors.GrayText;
	}

	public static Color TrackOn(bool light)
	{
		if (!light)
		{
			return Color.FromArgb(76, 194, 255);
		}
		return Color.FromArgb(0, 95, 184);
	}

	public static Color TrackOff(bool light)
	{
		if (!light)
		{
			return Color.FromArgb(96, 96, 96);
		}
		return Color.FromArgb(138, 138, 138);
	}

	public static Color Knob(bool light)
	{
		return Color.White;
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

	public static void TitleBar(IntPtr hwnd, bool light)
	{
		if (hwnd == IntPtr.Zero)
		{
			return;
		}
		try
		{
			int value = ((!light) ? 1 : 0);
			if (DwmSetWindowAttribute(hwnd, 20, ref value, 4) != 0)
			{
				DwmSetWindowAttribute(hwnd, 19, ref value, 4);
			}
		}
		catch
		{
		}
	}
}
internal sealed class ToggleSwitch : Control
{
	private bool _checked;

	private bool _light = true;

	public bool Checked
	{
		get
		{
			return _checked;
		}
		set
		{
			if (_checked != value)
			{
				_checked = value;
				Invalidate();
				if (this.CheckedChanged != null)
				{
					this.CheckedChanged(this, EventArgs.Empty);
				}
			}
		}
	}

	public bool LightTheme
	{
		get
		{
			return _light;
		}
		set
		{
			_light = value;
			Invalidate();
		}
	}

	public event EventHandler CheckedChanged;

	public ToggleSwitch()
	{
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
		base.Size = new Size(44, 24);
		Cursor = Cursors.Hand;
		base.TabStop = true;
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		base.OnMouseDown(e);
		if (e.Button == MouseButtons.Left)
		{
			Checked = !Checked;
			Focus();
		}
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		base.OnKeyDown(e);
		if (e.KeyCode == Keys.Space)
		{
			Checked = !Checked;
			e.Handled = true;
		}
	}

	protected override void OnGotFocus(EventArgs e)
	{
		base.OnGotFocus(e);
		Invalidate();
	}

	protected override void OnLostFocus(EventArgs e)
	{
		base.OnLostFocus(e);
		Invalidate();
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		Graphics graphics = e.Graphics;
		graphics.SmoothingMode = SmoothingMode.AntiAlias;
		int num = base.Width;
		int num2 = base.Height;
		using (GraphicsPath path = Round(new Rectangle(0, 0, num - 1, num2 - 1), (num2 - 1) / 2))
		{
			using (SolidBrush brush = new SolidBrush(_checked ? Theme.TrackOn(_light) : Theme.TrackOff(_light)))
			{
			graphics.FillPath(brush, path);
			}
		}
		int num3 = 3;
		int num4 = num2 - num3 * 2 - 1;
		int num5 = (_checked ? (num - num4 - num3 - 1) : num3);
		using (SolidBrush brush2 = new SolidBrush(Theme.Knob(_light)))
		{
			graphics.FillEllipse(brush2, num5, num3, num4, num4);
		}
		if (!Focused)
		{
			return;
		}
		using (Pen pen = new Pen(Theme.Text(_light)))
		{
		pen.DashStyle = DashStyle.Dot;
		using (GraphicsPath path2 = Round(new Rectangle(0, 0, num - 1, num2 - 1), (num2 - 1) / 2))
		{
		graphics.DrawPath(pen, path2);
		}
		}
	}

	private static GraphicsPath Round(Rectangle r, int radius)
	{
		GraphicsPath graphicsPath = new GraphicsPath();
		int num = radius * 2;
		graphicsPath.AddArc(r.X, r.Y, num, num, 180f, 90f);
		graphicsPath.AddArc(r.Right - num, r.Y, num, num, 270f, 90f);
		graphicsPath.AddArc(r.Right - num, r.Bottom - num, num, num, 0f, 90f);
		graphicsPath.AddArc(r.X, r.Bottom - num, num, num, 90f, 90f);
		graphicsPath.CloseFigure();
		return graphicsPath;
	}
}
internal sealed class MainForm : Form
{
	private readonly GroupBox _group;

	private readonly Label _rowLabel;

	private readonly Label _desc;

	private readonly Label _status;

	private readonly Label _device;

	private readonly Label _rebootHint;

	private readonly ToggleSwitch _toggle;

	private readonly Button _close;

	private readonly LinkLabel _restore;

	private bool _loading;

	public MainForm()
	{
		Font = SystemFonts.MessageBoxFont;
		Text = "触摸键盘设置";
		base.ClientSize = new Size(430, 252);
		base.FormBorderStyle = FormBorderStyle.FixedDialog;
		base.MaximizeBox = false;
		base.MinimizeBox = false;
		base.StartPosition = FormStartPosition.CenterScreen;
		base.ShowIcon = true;
		try
		{
			base.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
		}
		catch
		{
		}
		_group = new GroupBox();
		_group.Text = "触摸键盘";
		_group.Location = new Point(12, 8);
		_group.Size = new Size(406, 128);
		_rowLabel = new Label();
		_rowLabel.Text = "触屏点输入框时弹出键盘";
		_rowLabel.AutoSize = true;
		_rowLabel.Location = new Point(14, 24);
		_toggle = new ToggleSwitch();
		_toggle.Location = new Point(360, 18);
		_toggle.CheckedChanged += OnToggleChanged;
		_desc = new Label();
		_desc.AutoSize = true;
		_desc.MaximumSize = new Size(370, 0);
		_desc.Location = new Point(14, 58);
		_desc.Text = "开启后，触屏或远程多点触控点击输入框会弹键盘；关闭后完全恢复系统默认，不再自动弹出。";
		_group.Controls.Add(_rowLabel);
		_group.Controls.Add(_toggle);
		_group.Controls.Add(_desc);
		_status = new Label();
		_status.AutoSize = true;
		_status.Location = new Point(14, 148);
		_device = new Label();
		_device.AutoSize = true;
		_device.Location = new Point(14, 170);
		_rebootHint = new Label();
		_rebootHint.AutoSize = true;
		_rebootHint.Location = new Point(14, 194);
		_rebootHint.Text = "修改后需注销或重启电脑才会生效。";
		_restore = new LinkLabel();
		_restore.Text = "还原原始设置";
		_restore.AutoSize = true;
		_restore.Location = new Point(14, 220);
		_restore.LinkClicked += delegate
		{
			RestoreOriginal();
		};
		_close = new Button();
		_close.Text = "关闭";
		_close.Size = new Size(80, 26);
		_close.Location = new Point(338, 216);
		_close.FlatStyle = FlatStyle.System;
		_close.Click += delegate
		{
			Close();
		};
		base.Controls.Add(_group);
		base.Controls.Add(_status);
		base.Controls.Add(_device);
		base.Controls.Add(_rebootHint);
		base.Controls.Add(_restore);
		base.Controls.Add(_close);
		base.AcceptButton = _close;
		base.CancelButton = _close;
		base.Load += delegate
		{
			ApplyTheme();
			Reload();
		};
		base.Activated += delegate
		{
			Reload();
		};
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		Theme.TitleBar(base.Handle, Theme.IsLight());
	}

	protected override void WndProc(ref Message m)
	{
		base.WndProc(ref m);
		if (m.Msg == 26)
		{
			ApplyTheme();
		}
	}

	private void ApplyTheme()
	{
		bool flag = Theme.IsLight();
		BackColor = Theme.Window(flag);
		ForeColor = Theme.Text(flag);
		_group.ForeColor = Theme.Text(flag);
		_group.BackColor = Theme.Window(flag);
		_rowLabel.ForeColor = Theme.Text(flag);
		_rowLabel.BackColor = Theme.Window(flag);
		_desc.ForeColor = Theme.Subtle(flag);
		_desc.BackColor = Theme.Window(flag);
		_status.ForeColor = Theme.Subtle(flag);
		_device.ForeColor = Theme.Subtle(flag);
		_rebootHint.ForeColor = Theme.Subtle(flag);
		_rebootHint.BackColor = Theme.Window(flag);
		_restore.LinkColor = (flag ? Color.FromArgb(0, 90, 170) : Color.FromArgb(120, 190, 255));
		_restore.ActiveLinkColor = _restore.LinkColor;
		_toggle.LightTheme = flag;
		Theme.TitleBar(base.Handle, flag);
		Reload();
	}

	private void Reload()
	{
		_loading = true;
		bool flag = Profile.IsOn();
		_toggle.Checked = flag;
		_status.Text = (flag ? "当前：已开启" : "当前：已关闭");
		_status.ForeColor = (flag ? Theme.On(Theme.IsLight()) : Theme.Off(Theme.IsLight()));
		if (Profile.TouchPresent())
		{
			_device.Text = "本机触摸设备：已检测到";
		}
		else
		{
			_device.Text = "本机未检测到触摸设备，远程多点触控接入后才会生效";
		}
		_restore.Visible = Profile.HasBackup();
		_loading = false;
	}

	private void OnToggleChanged(object sender, EventArgs e)
	{
		if (!_loading)
		{
			bool @checked = _toggle.Checked;
			if (!Profile.Apply(@checked))
			{
				MessageBox.Show(this, "修改设置失败。\r\n" + Profile.LastError, "触摸键盘设置", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			}
			Reload();
		}
	}

	private void RestoreOriginal()
	{
		if (MessageBox.Show(this, "要恢复到第一次修改之前的状态吗？", "触摸键盘设置", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
		{
			if (!Profile.Restore())
			{
				MessageBox.Show(this, "还原失败。\r\n" + Profile.LastError, "触摸键盘设置", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			}
			Reload();
		}
	}
}
internal static class Program
{
	[STAThread]
	private static int Main(string[] args)
	{
		string text = ((args.Length > 0) ? args[0].TrimStart('-', '/').ToLowerInvariant() : "");
		switch (text)
		{
		case "status":
		case "on":
		case "off":
		case "restore":
		{
			ConsoleHelper.Attach();
			if (text == "status")
			{
				Console.WriteLine("ShowTouchKeyboard=" + Profile.Get("ShowTouchKeyboard", 1));
				Console.WriteLine("EnableDesktopModeAutoInvoke=" + Profile.Get("EnableDesktopModeAutoInvoke", 1));
				Console.WriteLine("TouchKeyboardTapInvoke=" + Profile.Get("TouchKeyboardTapInvoke", 1));
				Console.WriteLine("state=" + (Profile.IsOn() ? "on" : "off"));
				Console.WriteLine("touch_present=" + Profile.TouchPresent());
				Console.WriteLine("backup=" + Profile.HasBackup());
				return 0;
			}
			bool flag = ((!(text == "restore")) ? Profile.Apply(text == "on") : Profile.Restore());
			if (!flag && !Profile.IsElevated() && Profile.RelaunchElevated(new string[1] { "--" + text }))
			{
				Console.WriteLine("已请求管理员权限，设置将在提权窗口中完成");
				return 0;
			}
			Console.WriteLine("applied " + text + " ok=" + flag + (flag ? "" : ("  error=" + Profile.LastError)));
			if (!flag)
			{
				return 1;
			}
			return 0;
		}
		default:
			if (!Profile.CanWrite() && !Profile.IsElevated())
			{
				Profile.RelaunchElevated(new string[0]);
				return 0;
			}
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(defaultValue: false);
			Application.Run(new MainForm());
			return 0;
		}
	}
}
internal static class ConsoleHelper
{
	[DllImport("kernel32.dll")]
	private static extern bool AttachConsole(int processId);

	public static void Attach()
	{
		try
		{
			AttachConsole(-1);
		}
		catch
		{
		}
		try
		{
			Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
		}
		catch
		{
		}
		try
		{
			StreamWriter streamWriter = new StreamWriter(Console.OpenStandardOutput());
			streamWriter.AutoFlush = true;
			Console.SetOut(streamWriter);
		}
		catch
		{
		}
	}
}
}