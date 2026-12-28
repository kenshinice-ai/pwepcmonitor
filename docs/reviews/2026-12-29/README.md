# PWE PC MONITOR 0.9.0 审计（2026-12-29）

结论：架构是稳的，安装、升级、卸载有自动测试，可以继续在上面做。要先修的是读数：0.9.0 有几处显示的数和真实值对不上，还有一个按钮点了不会起作用。

基线：`main` / `baa7377`，发布版 0.9.0。只写了文档和图，没有改产品代码。

## 从哪里看

| 文件 | 内容 |
|---|---|
| [audit.md](audit.md) | 36 条发现，代码负责人 18 条、用户 18 条，每条带文件和行号 |
| [plan.md](plan.md) | 每条怎么改、改多大、怎么验、先后顺序 |
| [HANDOFF.md](HANDOFF.md) | 等 Lee 定的事，和接手的人从哪里开始 |

## 图

| 图 | 说什么 |
|---|---|
| [01-architecture.svg](01-architecture.svg) | 程序怎么组成，问题落在哪一层 |
| [02-user-path.svg](02-user-path.svg) | 从下载到卸载的八步，每步的薄弱点 |
| [03-readings.svg](03-readings.svg) | 真实值和 0.9.0 显示的值 |
| [04-pawnio-flow.svg](04-pawnio-flow.svg) | 想看 CPU 温度的流程，现在和改后 |
| [05-before-after.svg](05-before-after.svg) | 主面板改前和改后（示意图，不是截图） |
| [06-roadmap.svg](06-roadmap.svg) | 四批的执行顺序 |

![读数对不对](03-readings.svg)

## 依据和边界

- 读过：全部产品源码、安装脚本、两套测试、自动构建、仓库里的文档；0.9.0 发布页和下载包；工具站的 Windows 页面和支持页（12-29 读的）。
- 跑过：0.9.0 发布包里的 `PwePcMonitor.dll`。云端是 Linux，所以只调用了「汇总传感器」和「换算单位」这两段代码，传感器是按 LibreHardwareMonitor 0.9.6 的命名模拟的。
- 核对过：两个下载文件的 SHA-256 和 GitHub 记录一致。反编译了 LibreHardwareMonitor 和 WinForms，确认传感器名字、历史记录和菜单配色的行为。
- 看过记录：2026-12-25 `main` 的自动构建，48 项逻辑、46 项 Windows、28 项安装检查全部通过。
- 没做：没有在 Windows 上打开过这个程序，也没有真机读数。凡是标「待真机」的，代码上成立，但要在 Windows 上看一眼再动手。
