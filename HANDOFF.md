# PWE PC MONITOR — handoff

This file holds what waits on Lee; PWE Desk reads its `## 等 Lee` section every morning.

## 等 Lee

- **[决定] 要不要合并这批代码** — 分支 `claude/fixes-2026-12-29-x9ypk7`，39 个代码提交，没有开 PR，main 没动 · 推荐：先在你的 Windows 电脑上走完下面的真机清单，再合并 · 不合并则用户看不到任何变化 · 自 2026-12-29
- **[决定] WARM 和 HOT 只看温度** — 提交 `7d6e323` · 推荐：就这样，磁盘和内存在自己的卡片上变色 · 不要则让会话换成频道文件夹 `options/` 里的补丁，它保留旧算法并写出原因 · 自 2026-12-29
- **[决定] 从悬浮窗整理内存也先确认** — 提交 `cff4f32` · 推荐：要，两个入口一样 · 不要则 `git revert cff4f32` · 自 2026-10-07
- **[决定] 中文界面** — 提交 `391d76d`，默认跟随 Windows，菜单里能切换 · 推荐：要，请你读一遍 `src/Pwe.PcMonitor/Resources/zh-Hans.json` 的措辞 · 不要则 `git revert 391d76d` · 自 2026-12-29
- **[决定] 签名走哪条路** — SignPath 免费，但要「可核实的知名度」；Azure Artifact Signing 收费，2026-07-23 起接受澳大利亚的公司 · 涉及花钱，不给推荐 · 没有签名，开着智能应用控制的电脑装不了 · 自 2026-12-29
- **[操作] 提交 SignPath 免费签名申请** — 要填的内容在 docs/signpath-application.md；要你本人勾选条款、过人机验证，并用公司邮箱 · 不挡发布 · 自 2026-12-25

## 2026-12-29 的代码

编号对应分支 `claude/audit-plan-2026-12-29-x9ypk7` 里的 `docs/reviews/2026-12-29/audit.md`。提交按发布顺序排，一条一个提交。

### 0.9.1：读数说真话（到 `b8aa8ed` 为止）

| 提交 | # | 用户看到什么 |
|---|---|---|
| `1df9497` | C14 | 没有变化。读数规则拆出来，第一次有了测试 |
| `fd9d6f0` | C1 | Intel 的 CPU 温度不再虚高 |
| `051c1fc` | C3 | CPU 频率只算核心自己的时钟 |
| `8e47828` | C16 | 每条柱子配自己核心的频率 |
| `ad2f057` | C4 | Intel Arc 的功耗不再算两遍 |
| `794584c` | C5 | 主板上没接的测点不再让电脑变 HOT |
| `484742e` | C2 | 装好 PawnIO 后点 Recheck 就能查到，并给一句结果 |
| `bd4354f` | U1 | 16 GB 显示 16 GB，磁盘和资源管理器一致 |
| `7d6e323` | U2 | WARM、HOT 只看温度，并写出是谁。**等 Lee 定** |
| `1cbad69` | U3 | 右键菜单在深色主题下看得清，勾也看得到 |
| `03b5e44` | C13 | 压缩包里每个第三方组件都有声明；缺一个就停止打包 |
| `b8aa8ed` | C15 | 版本号三处不同就停止发布；发布说明移到 `docs/release-notes/` |

### 0.10.0：日常使用（到最后一个提交为止）

| 提交 | # | 用户看到什么 |
|---|---|---|
| `9756330` | C7 | 设置文件坏了也继续采样 |
| `1eaec1f` | C10 | 退出时图标先消失，不再弹错误框 |
| `40dc9d2` | C6 | 网络显示真正上网的那块网卡 |
| `0475015` | C11 | 电量未知时不再显示 100% 充电中 |
| `a4c642e` | C12 | 上一次的日志留作 `previous.log` |
| `f55c969` | C8 | 驱动卡住时写出读数是多久前的 |
| `bfd9d67` | U12 | 小屏和大缩放时，主面板完整留在屏幕里 |
| `bf5fcb0` | U6 | 再点一次图标，主面板收起 |
| `f58399d` | U7 | 第一次收起时提示一次「还在右下角」 |
| `d88e63e` | U5 | 确认整理内存时，主面板不收起 |
| `cff4f32` | U5 | 悬浮窗整理内存也先确认。**等 Lee 定** |
| `eef154b` | U11 | 风扇名字分得清，没接的接口不显示 |
| `725d0d9` | U13 | 传感器诊断说实话，可以复制 |
| `d57931b` | U4 | 看 CPU 温度的两步一次写清 |
| `344013c` | U15 | 在任务管理器关掉的开机启动不再打勾 |
| `eb17b17` | C9 | 日志里每十分钟记一次自身开销 |
| `7088b8c` | C9 | 不再为每个传感器留 24 小时记录 |
| `78f6b77` | U14 | 进程榜包含系统服务和杀毒软件 |
| `085a70f` | C17 | 没有变化。删掉用不到的代码 |
| `b339c00` | C18 | 没有变化。每周检查依赖更新，合并到 main 后才生效 |
| `e6bd6b4` | U9 | 菜单显示版本号，点了打开发布页 |
| `c35d88b` | U17 | 每个动作只有一种叫法 |
| `006ab48` | U16 | 读屏能读曲线，浅色任务栏看得到图标的线 |
| `7d800db` | U8 U18 | README 写清 Windows 拦下时怎么办，加中文 README |
| `71423e3` | U10 | 安装程序有中文 |
| `391d76d` | U10 | 简体中文界面。**等 Lee 定** |
| `b968b54` | C15 | 0.10.0 的发布说明 |

另有一组补丁没有放进这个分支，在频道的共享文件夹里。发布前先问 Lee。

## 在 Windows 电脑上编译和测试

需要 .NET 10 SDK 和 PowerShell 7。

1. 运行 `git fetch origin`，再运行 `git switch claude/fixes-2026-12-29-x9ypk7`。成功标志：`git status` 显示在这个分支，没有改动。
2. 运行 `dotnet run --project tests/Pwe.Regression -c Release`。成功标志：最后一行是 `144 regression checks passed.`
3. 运行 `dotnet run --project tests/Pwe.WindowsRegression -c Release`。成功标志：最后一行是 `74 Windows regression checks passed.` 期间会闪过几个窗口。
4. 退出正在运行的 PWE PC MONITOR。成功标志：右下角没有 PWE 翅膀。
5. 运行 `./scripts/build-windows.ps1 -Runtime win-x64 -PackageVersion fixes`。成功标志：输出里有 `Licence notices cover every bundled library` 和 `Packaged`。
6. 运行 `artifacts/win-x64/PwePcMonitor.exe`。成功标志：主面板出现在右下角，菜单里写着版本 0.9.0。

## 真机清单

自动检查碰不到这些。每条不符时，在菜单里点「传感器诊断 → 复制诊断信息」，把文字发给会话。

1. 打开右键菜单，深色、浅色、高对比主题各一次（U3）。成功标志：文字看得清，开着的选项有勾。
2. 连点图标五次（U6）。成功标志：主面板开关交替。
3. 从主面板整理一次内存（U5）。成功标志：确认后主面板还在，内存卡片上写着结果。
4. 从悬浮窗整理一次内存（U5）。成功标志：先出现确认框，确认后详情里写着结果。
5. 启动后立刻退出，同时连点图标（C10）。成功标志：图标先消失，没有错误框。
6. 把缩放调到 175%，打开主面板（U12）。成功标志：标题栏完整可见。
7. 把主面板的 CPU 温度和 HWiNFO 对照，空闲和满载各一次（C1）。成功标志：相差不超过 5 °C。最好在 Intel 电脑上做。
8. 把 CPU 频率和任务管理器对照（C3）。成功标志：相差不超过 10%。
9. 在没装 PawnIO 的电脑上装好它，点「重新检查传感器」（C2）。成功标志：卡片写「PawnIO 已装好。还差一步」。
10. 在任务管理器停用本程序的开机启动，打开菜单（U15）。成功标志：「开机启动」没有勾，点它会说明原因。
11. 在菜单里把语言换成 English，再换回来（U10）。成功标志：打开着的主面板立刻变，两种语言都没有截断的字。
12. 点菜单里的版本号、GitHub 和 Support 各一次。成功标志：各打开对应的网页。
13. 合上笔记本再打开（C8）。成功标志：几秒内恢复读数，「多久前」的提示消失。
14. 让程序开着 24 小时，看日志里的 `Own cost`（C9）。成功标志：内存没有持续上涨。

## 发布 0.9.1 或 0.10.0

> ⚠️ 不要在 Lee 点头前推标签。推标签会立刻公开发布。原因：`build.yml` 对每个 `v*` 标签都建 Release。

1. 如果只发 0.9.1，就从 `b8aa8ed` 开一个新分支。如果直接发 0.10.0，就用 `claude/fixes-2026-12-29-x9ypk7`。成功标志：`git log -1` 显示选定的提交。
2. 把 `src/Pwe.PcMonitor/Pwe.PcMonitor.csproj` 和 `README.md` 的版本改成新版本号。成功标志：`./scripts/Assert-Version.ps1 -Tag v<版本>` 输出 `Version <版本> is the same everywhere`。
3. 如果直接发 0.10.0，就把 `docs/release-notes/v0.9.1.md` 的修复并进 `v0.10.0.md`。成功标志：用户能从一页看到全部变化。
4. 请 Lee 合并到 main。成功标志：main 的 Windows build 全绿。
5. Lee 推标签 `v<版本>`。成功标志：Release 页有四个文件：安装程序、压缩包和两份 `.sha256`。
6. 下载安装程序，在真机上覆盖安装。成功标志：菜单里是新版本号，设置还在。

## 检查过什么，没检查什么

2026-12-29 实测：

- GitHub 的 Windows 机器跑了整个分支（运行 52402743827，提交 `b968b54`）：编译、144 项逻辑检查、74 项 Windows 检查、打包、安装、升级、卸载、发布版 EXE 的两种采样，全部通过。它没有发布任何东西。
- `b8aa8ed`、`344013c`、`085a70f` 三个中间点单独编译通过，逻辑检查通过。
- 读数测试先在旧代码上失败，改完后通过。样本是模拟的传感器。

没有检查：

- 真机清单里的每一条。原因：云端的 Windows 没有真实传感器，也没有人点鼠标。
- 每个提交单独的 Windows 检查。原因：只跑了整个分支。
- 带核显的 AMD 处理器会不会重复算功耗。原因：没有真机的传感器清单。请用「复制诊断信息」带回一份。
- 中文措辞在真机上的观感。原因：自动检查只看有没有截断。

## 没有写成代码的

- **签名、winget**：要花钱或提交到外部，等 Lee 定。
- **降低磁盘读取和后台采样的频率**（C9）：先看 24 小时的 `Own cost`，再决定改多少。
- **README 的真实截图**（U18）：Windows build 每次都导出 `widget-dashboard-*.png`，在运行页的 Actions artifact 里。请 Lee 挑。
- **.NET 安全更新后的重发**：README 写了规则，没有自动做。

## 贴给 Windows 会话的话

```text
仓库 pwepcmonitor 有一个分支 claude/fixes-2026-12-29-x9ypk7，等着在这台 Windows 电脑上试。
先读那个分支里的 HANDOFF.md，照“在 Windows 电脑上编译和测试”做第 1 到 6 步，把每一步的输出给我看。
然后陪我走“真机清单”：要点鼠标的我来，你告诉我点哪里、该看到什么，把结果记下来。
不符的地方先不要改，列给我看。
不要合并，不要改版本号，不要推标签，等我说。
```

## Earlier notes

- **Support links in the Settings menu.** 0.9.0 (2026-12-25) shipped "Source code on GitHub" and "Support PWE…". Not verified: no record that someone clicked them on Windows. 真机清单第 12 条 covers this.
- **Inno Setup needs no paid licence.** Its licence allows any purpose, including commercial applications (jrsoftware.org/files/is/license.txt, read 2026-12-25; Lee decided the same day).
