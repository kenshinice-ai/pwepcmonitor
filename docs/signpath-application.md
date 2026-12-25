# SignPath Foundation 免费签名：申请内容

表单：<https://signpath.org/apply>（字段 2026-12-25 核对）。条件：<https://signpath.org/terms>。

## 提交前

1. 把 `feature/installer` 合并到 `main`。成功标志：README 能看到 “Code signing policy” 和 “Privacy” 两节。
2. 打开 GitHub 账号的两步验证。成功标志：账号的 Password and authentication 页显示 “Enabled”。SignPath 要求每个成员都开。

## 照抄的内容

| 字段 | 填写 |
|---|---|
| Project Name | PWE PC MONITOR |
| Repository URL | https://github.com/kenshinice-ai/pwepcmonitor |
| Homepage URL | https://github.com/kenshinice-ai/pwepcmonitor |
| Download URL | https://github.com/kenshinice-ai/pwepcmonitor/releases |
| Privacy Policy URL | https://github.com/kenshinice-ai/pwepcmonitor#privacy |
| Wikipedia URL | 留空 |
| Tagline | A calm, read-only hardware monitor for the Windows notification area. |
| Category | 选最接近 System / Utilities 的一项 |
| Maintainer Type | 如实选公司那一项 |
| Build System | GitHub Actions |
| Company Name | PWE Group Pty Ltd |
| First / Last Name、Email | Lee 本人填。公司支持的项目必须用公司邮箱 |

**Description**

> PWE PC MONITOR shows CPU, GPU, memory, storage, network, battery and temperature readings from the Windows notification area, with an optional floating widget. It reads sensors through LibreHardwareMonitor and the installed graphics driver. It does not control fans, sends no telemetry, and says plainly when a sensor cannot be read. It is free and MIT licensed.

**Reputation**（只写真实数据，提交当天更新数字）

> The project is young: first released in 2026, with a small number of downloads and no press coverage yet. Every release is built from source by GitHub Actions, with regression, sensor and installer tests that anyone can inspect. It is the Windows companion to PWE Monitor for macOS (https://github.com/kenshinice-ai/pwemacmonitor).

## 可能被拒的地方

- **知名度。** 条款要求可执行文件的项目有 “certain verifiable reputation”。本仓库 2026-12-25 只有 1 个 star。这是最大的风险；被拒可以等用户多了再申请。
- **许可证识别。** `LICENSE` 在 MIT 后面附了商标说明，所以 GitHub 显示 “Other”（2026-12-25 核对）。把商标说明移到单独的 `TRADEMARKS.md`，GitHub 就能认出 MIT。这是法律文件，由 Lee 决定。

## 通过以后

1. 在 GitHub Actions 里加入 SignPath 的签名步骤。先签 `PwePcMonitor.exe`，再打包，最后签安装包和卸载程序。
2. 把 README 的 “Code signing policy” 改成已签名的说法。
3. 每次发布由 Lee 在 SignPath 点批准。
