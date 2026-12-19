# 触摸键盘开关 (TouchKeyboardToggle)

一个 46 KB 的单文件小工具，用来切换 **触屏 / 远程多点触控点击输入框时，Windows 是否自动弹出触摸键盘**。

适用于：

- 带触摸屏的笔记本、平板
- **没有触摸屏、但通过远程软件做多点触控的台式机**（远程桌面、ToDesk、RustDesk、AnyDesk 等）

开关打开，点输入框就弹键盘；开关关掉，恢复成普通台式机的默认行为，不再自动弹。

---

## 问题背景

Windows 默认策略是「**接有物理键盘时不自动弹出触摸键盘**」。

在台式机上用远程软件做多点触控时，系统检测到物理键盘存在，于是点输入框永远不弹键盘——但远程的多点触控操作又确实需要一个屏幕键盘来输入。

这个工具就是给这类场景提供一个显式开关：

- **开** → 无论是否接着键盘，触屏点输入框都弹键盘
- **关** → 恢复默认，接键盘时不弹

---

## 快速开始

1. 下载 `TouchKeyboardToggle.exe`
2. 双击运行（**默认不需要管理员权限**）
3. 拨动开关
4. **注销或重启电脑**

> ⚠️ **第 4 步是必须的。**
> 这个设置被 Windows 外壳在**登录时读取并缓存在内存里**，改注册表不会立即生效。
> 实测重启 `TabTip` / `TextInputHost` 进程**也没有用**，必须注销或重启。

界面底部有「还原原始设置」链接，可回到第一次修改之前的状态。

---

## 它到底改了什么

同时写入注册表 `HKCU\Software\Microsoft\TabletTip\1.7` 下的三个值。

之所以要写三个而不是一个，是因为不同 Windows 版本的判定逻辑不一致，单改一个在某些版本上不生效：

| 注册表值 | 打开（ON） | 关闭（OFF） | 含义 |
|---|---|---|---|
| `ShowTouchKeyboard` | `2` | `0` | 0=从不，1=未接键盘时，2=始终 |
| `EnableDesktopModeAutoInvoke` | `1` | `0` | 桌面模式下是否自动唤起 |
| `TouchKeyboardTapInvoke` | `2` | `1` | 点击唤起的许可等级 |

- 只写 **HKCU**（当前用户），不碰 HKLM，不影响系统其他用户
- 首次修改前自动备份原始值到 `%LOCALAPPDATA%\TouchKeyboardToggle\backup.txt`
- 备份带格式版本和时间戳，损坏的行会被跳过而不会中断还原

---

## 命令行

```
TouchKeyboardToggle.exe [命令]
```

| 命令 | 说明 |
|---|---|
| `status` | 显示当前设置（不修改任何东西） |
| `on` | 开启 |
| `off` | 关闭 |
| `restore` | 还原到第一次修改之前 |
| `help` | 帮助 |
| `version` | 版本 |
| `layout` | 布局自检（开发用，检查控件是否越界） |

不带参数则打开图形界面。

`status` 的输出示例：

```
ShowTouchKeyboard=0
EnableDesktopModeAutoInvoke=0
TouchKeyboardTapInvoke=1
state=off
touch_present=True
can_write_key=False
elevated=False
backup=True
note=修改后需注销或重启电脑才会生效
```

`can_write_key=False` 表示当前令牌无法直接写该注册表键，程序会自动请求提权，这不是故障。

---

## 权限说明

- **默认不需要管理员权限**，清单是 `asInvoker`，普通双击即可
- 少数机器（部分品牌机 / 精简系统）普通用户令牌对 `TabletTip` 键没有写权限，
  此时程序会**自动请求提权并重启自身**，用户只需在弹出的 UAC 里点「是」
- 取消 UAC 后仍可再次尝试，不会被永久锁死

---

## 从源码构建

不需要安装任何 SDK，用 Windows 自带的 .NET Framework 编译器即可：

```cmd
build.cmd
```

依赖：Windows 10/11 自带的 .NET Framework 4.x（`csc.exe`）。

发布前建议把 `AssemblyInfo.cs` 里的 `AssemblyCompany` / `AssemblyCopyright` 改成你自己的信息。

> 仓库的 `.gitignore` 排除了 `*.exe`，编译产物不提交进 Git。
> 建议把构建好的 `TouchKeyboardToggle.exe` 作为 **Release 附件**上传，
> 用户从 Releases 页面下载即可。

---

## 文件说明

| 文件 | 说明 |
|---|---|
| `TouchKeyboardToggle.exe` | 成品，可直接分发 |
| `TouchKeyboardToggle.cs` | 全部源码（C# / WinForms，约 1000 行） |
| `AssemblyInfo.cs` | 版本与版权信息 |
| `app.ico` | 图标（16–256 多尺寸） |
| `app.manifest` | 清单（asInvoker + 高 DPI 感知） |
| `build.cmd` | 一键编译 |
| `CHANGELOG.md` | 版本变更记录 |

---

## 代码结构

| 类型 | 职责 |
|---|---|
| `Constants` | 注册表路径、值名、位标志、常量 |
| `Profile` | 注册表读写、备份/还原、提权、触摸检测 |
| `SettingDef` / `SettingRead` | 注册表值定义与读取结果 |
| `ProfileResult` | 操作结果（含错误原因，替代全局状态） |
| `Theme` | 深浅色主题、DWM 标题栏 |
| `ToggleSwitch` | 自绘开关控件 |
| `MainForm` | 主界面 |
| `UiText` | 全部界面文字（便于本地化） |
| `Program` | 入口：GUI + 命令行 |
| `ConsoleHelper` | 控制台附加与现场恢复 |

设计要点：

- **不抛异常**：所有注册表操作返回 `ProfileResult`，调用方可以区分「权限不足」「键不存在」「值损坏」
- **类型容错**：读取兼容 DWORD / QWORD / 字符串 / 4 字节二进制
- **可重试提权**：只有启动成功才置防重入标志，取消 UAC 后可再试

---

## 已知情况

- **改完不重启不会生效**，这是 Windows 的行为，不是工具的问题
- 远程软件的多点触控是通过**虚拟数字化仪**注入的，PnP 设备管理器里看不到触摸屏，
  但 `SM_DIGITIZER` 仍会报告触摸就绪，所以工具能正确识别
- 部分机器的任务管理器「应用分组」行不显示图标，属于该进程的外观瑕疵，
  窗口和任务栏按钮图标正常

---

## 免责声明

本工具仅修改当前用户的注册表项（HKCU），不涉及系统文件、不安装服务、不写自启动。
首次修改前会自动备份，可随时一键还原。

在受管企业环境中，组策略可能覆盖这些设置，此时修改可能无效。

## 许可证

MIT License，见 [LICENSE](LICENSE)。
