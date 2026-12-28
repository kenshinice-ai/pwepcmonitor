<div align="center">

# PWE PC MONITOR

[English](README.md)

**PWE 出品的 Windows 硬件监视器，安静地待在任务栏右下角。**

</div>

PWE PC MONITOR 是 Mac 版 [PWE Monitor](https://github.com/kenshinice-ai/pwemacmonitor) 的 Windows 同伴。它显示 CPU、显卡、内存、磁盘、网络、电池、风扇和最忙的程序。免费，不锁功能，不联网上传任何数据。

## 能看到什么

- 右下角的图标：下面的线是 CPU 占用，颜色是温度状态。
- 点图标打开主面板，点别处就收起。
- 可选的悬浮窗，始终在最前，指上去展开详情。
- CPU 和显卡的占用、频率、温度、功耗。电脑没有提供的项目不显示，也不估算。
- 手动整理内存。它只收回其他程序暂时不用的内存，不结束任何程序。
- 只读取硬件，没有风扇控制。
- 中文或英文界面，默认跟随 Windows。在菜单的 **Language · 语言** 里切换。

## 下载和安装

需要 Windows 10 2004 以上或 Windows 11，64 位。

1. 打开 [Releases](https://github.com/kenshinice-ai/pwepcmonitor/releases)，下载最新的 `…-setup.exe`。
2. 运行它，在 Windows 的询问里点「是」。
3. 在任务栏右下角找 PWE 翅膀图标。看不到就点小箭头，新图标常常先收在里面。

升级：直接运行新的安装文件，设置会保留。
卸载：在 **Windows 设置 → 应用** 里卸载。

不想安装就下载 `.zip`，解压后运行 `PwePcMonitor.exe`。要删掉它，先在菜单里关掉开机启动，退出程序，再删文件夹。

### 如果 Windows 拦下了文件

目前的发布没有代码签名，所以 Windows 认不出发布者。

如果看到「Windows 已保护你的电脑」：

1. 在下载文件夹打开 PowerShell，运行 `Get-FileHash .\pwe-pc-monitor-win-x64-<版本>-setup.exe`。
2. 和同一个 Release 里的 `.sha256` 文件对比，大小写不影响。如果不一样，就删掉文件。
3. 点「更多信息」，再点「仍要运行」。

如果是「智能应用控制」拦下的，这台电脑要等到我们有签名之后才能用。Windows 11 不能只放行一个程序，我们也不请你为此关掉这项保护。

## CPU 温度看不到

不少电脑要走两步：

1. 点 **获取 PawnIO**，安装 PawnIO。它是另一家开发的免费 Windows 驱动，不随本程序附带。
2. 点 **以管理员重启**，在 Windows 的询问里点「是」。

权限在程序退出时就结束。每次登录后要看 CPU 温度，就再做一次第 2 步。有些笔记本不提供这些读数，做完两步也没有。

## 遇到问题

点 **设置 → 传感器诊断 → 复制诊断信息**，把文字贴到 [Issues](https://github.com/kenshinice-ai/pwepcmonitor/issues)。里面只有硬件和读数，没有电脑名、用户名、地址和序列号。

程序打不开时，用 `PwePcMonitor.exe --safe-mode` 启动一次。日志在 `%LOCALAPPDATA%\PWE\PC Monitor\logs`，`previous.log` 是上一次的。

## 隐私

程序不会自己联网。只有你点菜单里的链接时，它才打开网页。

## 支持

这个工具一直免费。如果它对你有用，[pwestudio.site/support](https://pwestudio.site/support) 写着怎样支持我们。

源码用 MIT 许可证。其他组件见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
