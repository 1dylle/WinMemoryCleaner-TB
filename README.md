# WinMemoryCleaner-TB

一个托盘图标同时显示物理内存占用率、提供内存清理，并随 Windows 任务栏切换配色。桌面上使用透明底色的模糊任务栏；有窗口最大化时恢复系统原生背景。适用于 Windows x64，已在 Windows 11 家庭版 24H2（26100.3476）上试用，包括快速连续按 Win+D 的场景。

**下载安装**　下载 ZIP，退出正在运行的 Windows Memory Cleaner 和 TranslucentTB，完整解压到固定目录，普通双击 WinMemoryCleaner.exe。主程序以普通权限连接资源管理器，执行受保护的清理操作时单独请求 UAC 授权。建议将内存图标固定在主任务栏。[下载 Windows x64 版](https://github.com/Idylle271/WinMemoryCleaner-TB/releases/latest/download/WinMemoryCleaner-TB-Alerts-x64.zip)

## 使用效果

| 场景 | 任务栏外观 |
| --- | --- |
| 桌面或普通窗口 | 透明底色、模糊、细线，时钟和支持主题的系统图标使用白色 |
| 所在屏幕有可见的最大化窗口 | 原生背景、细线和黑色前景。打开开始菜单、搜索或把普通窗口切到前面时，继续保持此样式 |
| 展开隐藏图标面板 | 面板保持浅色。内存数字的普通配色以主任务栏为准 |

托盘数字显示**物理内存占用率**，悬停可查看物理内存和虚拟内存的明细。双击左键清理；右键菜单提供「主页」「优化」「刷新」「退出」。「刷新」会重新识别任务栏并应用当前外观。

数字背景始终透明，颜色按以下顺序决定：

1. 清理中显示绿色。清理结束后按最新用量和当前任务栏主题重新判断。
2. 达到危险阈值时使用危险色，默认 90%、深红色。
3. 达到提醒阈值时使用提醒色，默认 80%、暗金色。两档阈值和颜色都可以在主页设置中修改。
4. 平时与任务栏前景同步，桌面白字、最大化黑字。

## 实现方式

主程序沿用 Windows Memory Cleaner 的 C# / WPF 界面、内存采样和清理逻辑。它在自己的进程内加载由 TranslucentTB 源码构建的原生 DLL。TB 工作线程监听窗口事件，按显示器维护可见最大化窗口的状态，并通过 Explorer 的 XAML 外观服务应用背景与前景。连续窗口事件会合并处理，相同的目标样式可跳过重复应用。

原生模块将主任务栏主题回传给内存清理器，托盘图标用同一个主题选择普通数字颜色。主题变化可以立即触发重绘；内存采样负责更新百分比，两档告警和清理状态只影响数字。首次取得任务栏主题和有效内存样本后显示数字。

## 从源码构建

在 Windows x64 上安装 Visual Studio 2026 的 C++ 桌面及 UWP C++ 工具、NuGet、vcpkg 和 .NET SDK 8 或更高版本。在仓库根目录打开 x64 Developer PowerShell 并运行：

```powershell
.\Build-Windows.ps1
```

程序输出到 `build/WinMemoryCleaner`。仓库的 Windows 工作流另行检查原生 DLL 加载、导出接口、托盘颜色优先级和透明像素。

## 源码来源与许可

- 内存管理和托盘应用基于 Igor Mundstein 的 Windows Memory Cleaner。[原项目](https://github.com/IgorMundstein/WinMemoryCleaner) · [许可证](memory/LICENSE)
- 任务栏外观基于 TranslucentTB，并沿用本项目作者先前试验的前景色切换实现。[原项目](https://github.com/TranslucentTB/TranslucentTB) · [配色试验仓库](https://github.com/Idylle271/TranslucentTB-with-text-color-switching) · [许可证](taskbar/LICENSE.md)
- 两个主要组件采用 GNU GPL v3。NUnit 等第三方依赖沿用各自许可。[GPL v3](LICENSE) · [NUnit 许可](memory/NUnit-LICENSE.txt)
