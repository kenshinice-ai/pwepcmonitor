# PWE PC MONITOR — handoff

This file holds what waits on Lee; PWE Desk reads its `## 等 Lee` section every morning.

## 等 Lee

- **[决定] 从悬浮窗做内存整理不弹确认框，是不是有意的** — 悬浮窗按钮（src/Pwe.PcMonitor/FloatingWindow.xaml.cs:222-226）和 Ctrl+Shift+M（同文件 :257）直接调 `OptimizeMemoryAsync()`，dashboard 路径（MainWindow.xaml.cs:182-189）先确认 · 推荐：有意就在代码里写一句注释说明原因；无意就让两条路径都确认 · 不定则同一个动作两处行为不同 · 自 2026-10-07
- **[操作] 提交 SignPath 免费签名申请** — 要填的内容在 docs/signpath-application.md；要你本人勾选条款、过人机验证，并用公司邮箱 · 不挡发布 · 自 2026-12-25
- **[决定] Inno Setup 要不要买商用许可** — 编译器标明 “Non-commercial use only”，发布者是 PWE Group Pty Ltd · 推荐：公开发布 0.9.0 前按 jrsoftware.org 的说明确认 · 自 2026-12-25

## Next release

- **The support entry ships with the next tag** (`865bd40`, 2026-10-14). The Settings menu (gear) gains "Source code on GitHub" and "Support PWE…" at the bottom, both opening a browser page. It compiled on CI (run 38560046515). Not verified: nobody has clicked the two items on Windows yet. Check both open the right page before tagging.
- **0.9.0 also ships the installer.** The release notes are written in `.github/workflows/build.yml`. Check them before tagging.
- Release notes should say it in one line, as the Mac app did: the menu links to the one support page for every free PWE tool; nothing is locked, and the app never asks.

