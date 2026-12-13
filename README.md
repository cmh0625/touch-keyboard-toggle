# 触摸键盘开关 (TouchKeyboardToggle) — v1.0.0（已归档）

一个单文件小工具，用来切换 **触屏 / 远程多点触控点击输入框时，Windows 是否自动弹出触摸键盘**。

> **本版本已归档。** 这是 1.0 的存档版本，功能可用但存在若干健壮性问题，
> 后续改进见 [v2.0.0](https://github.com/你的用户名/touch-keyboard-toggle/releases)。

---

## 适用场景

- 带触摸屏的笔记本、平板
- **没有触摸屏、但通过远程软件做多点触控的台式机**（远程桌面、ToDesk、RustDesk、AnyDesk 等）

**开**：触屏点输入框弹键盘。**关**：恢复普通台式机的默认行为，不再自动弹。

---

## 问题背景

Windows 默认策略是「接有物理键盘时不自动弹出触摸键盘」。

在台式机上用远程软件做多点触控时，系统检测到物理键盘存在，点输入框永远不弹键盘——
但远程操作又确实需要屏幕键盘输入。这个工具给这类场景提供一个显式开关。

---

## 使用方法

1. 双击 `TouchKeyboardToggle.exe`（**默认不需要管理员权限**）
2. 拨动开关
3. **注销或重启电脑**

> ⚠️ **第 3 步必须做。** 该设置被 Windows 外壳在登录时读取并缓存，
> 改注册表不会立即生效；重启 `TabTip` / `TextInputHost` 进程**也无效**。

界面中有「还原原始设置」链接，可回到第一次修改之前的状态。

---

## 它改了什么

同时写入注册表 `HKCU\Software\Microsoft\TabletTip\1.7` 下三个值
（不同 Windows 版本判定逻辑不一致，单改一个在某些版本不生效）：

| 注册表值 | 打开 | 关闭 | 含义 |
|---|---|---|---|
| `ShowTouchKeyboard` | `2` | `0` | 0=从不，1=未接键盘时，2=始终 |
| `EnableDesktopModeAutoInvoke` | `1` | `0` | 桌面模式下是否自动唤起 |
| `TouchKeyboardTapInvoke` | `2` | `1` | 点击唤起的许可等级 |

- 只写 **HKCU**（当前用户），不碰 HKLM
- 首次修改前自动备份到 `%LOCALAPPDATA%\TouchKeyboardToggle\backup.txt`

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

不带参数则打开图形界面。

`status` 输出示例：

```
ShowTouchKeyboard=0
EnableDesktopModeAutoInvoke=0
TouchKeyboardTapInvoke=1
state=off
touch_present=True
backup=True
```

---

## 权限说明

- 默认 **不需要管理员权限**，清单是 `asInvoker`
- 少数机器普通用户令牌对 `TabletTip` 键无写权限时，程序会**自动请求提权**

> **1.0 已知缺陷**：用户在 UAC 弹窗点「取消」后，同一进程内无法再次触发提权，
> 需重新打开程序。该问题在 v2.0 已修复。

---

## 从源码构建

直接用 Windows 自带的 .NET Framework 编译器，无需安装任何 SDK：

```cmd
build.cmd
```

依赖：Windows 10/11 自带的 .NET Framework 4.x（`csc.exe`）。

发布前建议把源码顶部的 `AssemblyCompany` / `AssemblyCopyright` 改成你自己的信息。

---

## 文件说明

| 文件 | 说明 |
|---|---|
| `TouchKeyboardToggle.exe` | 成品（见 Release，未随源码提交） |
| `TouchKeyboardToggle.cs` | 源码（约 850 行） |
| `app.ico` | 图标（16–256 多尺寸） |
| `app.manifest` | 清单（asInvoker + 高 DPI 感知） |
| `build.cmd` | 一键编译 |
| `CHANGELOG.md` | 版本变更记录 |

---

## 已知情况

- 修改后必须注销或重启才能生效
- 远程软件的多点触控通过虚拟数字化仪注入，PnP 设备管理器里看不到触摸屏，
  但 `SM_DIGITIZER` 会报告触摸就绪，工具能正确识别
- 任务管理器「应用分组」行可能不显示图标，窗口与任务栏按钮图标正常

## 许可证

MIT License，见 [LICENSE](LICENSE)。
