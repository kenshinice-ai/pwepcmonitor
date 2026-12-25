# PWE PC MONITOR — handoff

This file holds what waits on Lee; PWE Desk reads its `## 等 Lee` section every morning.

## 等 Lee

- **[决定] 从悬浮窗做内存整理不弹确认框，是不是有意的** — 悬浮窗按钮（src/Pwe.PcMonitor/FloatingWindow.xaml.cs:222-226）和 Ctrl+Shift+M（同文件 :257）直接调 `OptimizeMemoryAsync()`，dashboard 路径（MainWindow.xaml.cs:182-189）先确认 · 推荐：有意就在代码里写一句注释说明原因；无意就让两条路径都确认 · 不定则同一个动作两处行为不同 · 自 2026-10-07
- **[操作] 提交 SignPath 免费签名申请** — 要填的内容在 docs/signpath-application.md；要你本人勾选条款、过人机验证，并用公司邮箱 · 不挡发布 · 自 2026-12-25

## Next release

- **Support links in the Settings menu.** 0.9.0 (2026-12-25) shipped "Source code on GitHub" and "Support PWE…". Not verified: no record that someone clicked them on Windows. Check that both open the right page.
- **Release notes** are in `.github/workflows/build.yml` and still describe 0.9.0. Rewrite them before the next tag.
- **Inno Setup needs no paid licence.** Its licence allows any purpose, including commercial applications (jrsoftware.org/files/is/license.txt, read 2026-12-25; Lee decided the same day).
