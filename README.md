<img src="CodexStrip.png" alt="CodexStrip" width="80" height="80">

# Codex Usage Monitor for Windows

CodexStrip is an unofficial Windows system tray and floating widget for OpenAI Codex. Track 5-hour and weekly quota, context window usage, and reset time. Click the widget to search recent chats or start a new GPT or Codex chat without specifying a project.

## Codex 用量监控悬浮球

Windows 托盘和悬浮球工具，中文界面。右键悬浮球或托盘图标可切换显示模式、查看额度、切换样式或锁定会话。

[下载 Windows 版 / Download](https://github.com/sailingZ/codex-usage-monitor-windows/releases/latest) · [安装 .NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

解压后保留全部文件，运行 `CodexStrip.exe`。左键拖动，滚轮缩放，单击可切换聊天，或选择「新建 GPT」「新建 Codex」。新建时使用桌面端默认位置，不传入项目或路径。双击托盘图标可隐藏或显示悬浮球。

需要桌面快捷方式时，右键单击解压后的 `CodexStrip.exe`，选择「发送到 → 桌面快捷方式」。Windows 11 可先选「显示更多选项」。

右键悬浮球或托盘图标，点击「开机自启」即可切换。绿色表示已开启。更换安装目录前请先关闭自启，再从新位置重新启用。

## 最近聊天与更新

单击悬浮球，优先显示待处理、进行中、已完成未读的会话。绿点标记桌面端最近打开的本地对话。状态在打开列表时读取，部分审批、输入请求或旧版本记录可能无法识别。锁定监控后，切换聊天不会改变锁定目标。

右键选择「检查更新」查询 GitHub 正式版，有新版时再次点击打开下载页。不会自动安装，也不会向 GitHub 发送聊天内容。

## 额度显示模式

| 模式 | 上半圈和托盘上半部 | 水位和悬停倒计时 |
| --- | --- | --- |
| Pro（默认） | 本周剩余额度 | 水位表示今日预算消耗，悬停显示周额度重置倒计时 |
| Plus | 5 小时剩余额度 | 距离 5 小时额度重置的时间 |

Pro 每日预算按周额度的 1/7 估算，每天本地零点重新计数，超支时水面线变红。当天用掉周额度的 17% 就相当于用掉每日预算的 119%。这是用量参考，实际额度仍按周重置。首次启动、长时间离线或切换账号时估算可能不完整。升级时保留程序目录下的 `daily-usage.json` 以延续统计。

下半圈始终显示当前会话的上下文占用估算。模式只改变显示方式，不会切换账号或订阅。实际可用的额度窗口由 Codex 返回。若只有周额度，请选 Pro。缺失或过期的额度显示为 `--`。

## 滚轮缩放

- 在悬浮球上滚动，调整悬浮球大小。
- 在右键面板上滚动，缩放文字、按钮和整个面板。
- 在「最近聊天」或「选择并锁定监控会话」的标题栏、搜索框上滚动，或在列表上按住 Ctrl 滚动，缩放窗口。列表区域直接滚动可浏览会话。

面板默认 120%，每格调整 10 个百分点，范围 80%–200%，受屏幕可用空间限制。聊天窗口初始跟随面板比例，单独调整后记住自己的比例。
偏好保存在程序目录下的 `orb.json`、`plan.txt`、`panel-zoom.txt` 和 `recent-zoom.txt`。升级时请先退出旧版，再将新版解压到原目录，保留这些文件。

## Run or build

Install the .NET 8 Desktop Runtime on Windows, extract the ZIP to a writable folder and run `CodexStrip.exe`. The UI is in Chinese. To build from source with the .NET 8 SDK, run `dotnet publish -c Release`.

Right-click the widget or tray icon and select **开机自启** to toggle launch at Windows sign-in for the current user. Green means enabled. Disable it before moving the app to another folder.

Reads local Codex session logs and the chat index under `CODEX_HOME` or `~/.codex`. Recent chats open through `codex://threads/` links. No API key required. In the right-click panel, choose Pro (default) for weekly quota or Plus for the 5-hour window. Pro estimates daily spend against one seventh of the weekly quota. The waterline turns red above budget. The green dot follows the last local chat opened in Codex. Use 检查更新 to check GitHub Releases manually. You can switch display modes without changing your subscription. Missing data appears as `--`.

Use the mouse wheel over the widget or settings panel to resize each independently. In recent chats and the session picker, scroll over the header or search box to zoom, or use Ctrl + wheel in the list. The wheel alone scrolls the list. Preferences are saved next to the executable.

## 额度刷新 / Quota refresh

每 3 秒检查一次本地日志。点击「刷新」、额度重置或数据超过 5 分钟未更新时，工具会通过已登录的 Codex 查询账户额度。面板显示数据来源和时间。查询失败时保留可用的本地记录或缓存，过期额度显示为 `--`。自动模式优先读取 Codex 桌面端保存的最近打开页面。无法唯一识别时按最近活动选择用户会话，排除后台审核和子代理。多个会话同时运行时可右键「选择并锁定」固定目标。

上下文按最近一次用量记录的总 token 数除以上下文窗口估算，不累加历史请求。压缩完成后，在新用量记录写入前显示 `--`。

CodexStrip checks local logs every 3 seconds. Manual refresh, quota expiry or 5 minutes without fresh data triggers a network quota check through the signed-in Codex app server (`account/rateLimits/read`). This requires `codex.exe` under `%LOCALAPPDATA%\OpenAI\Codex\bin`. If unavailable, the app uses local or cached data. The quota request does not include chat content.
