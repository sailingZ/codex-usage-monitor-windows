# Codex Usage Monitor for Windows

CodexStrip is an unofficial Windows system tray and floating widget for OpenAI Codex. Track 5-hour and weekly quota, context window usage, and reset time. Click the widget to search and open recent local chats.

## Codex 用量监控悬浮球

Windows 托盘和悬浮球工具，中文界面。上半圈显示 5 小时剩余额度，下半圈显示上下文占用估算。水位代表距离重置还有多久，悬停显示倒计时。右键查看周额度、切换样式或锁定会话。

[下载 Windows 版 / Download](https://github.com/sailingZ/codex-usage-monitor-windows/releases/latest) · [安装 .NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)

解压后保留全部文件，运行 `CodexStrip.exe`。左键拖动，滚轮缩放，单击切换聊天。双击托盘图标可隐藏或显示悬浮球。

右键悬浮球或托盘图标，点击「开机自启」即可切换。绿色表示已开启。更换安装目录前请先关闭自启，再从新位置重新启用。

## Run or build

Install the .NET 8 Desktop Runtime on Windows, extract the ZIP to a writable folder and run `CodexStrip.exe`. The UI is in Chinese. To build from source with the .NET 8 SDK, run `dotnet publish -c Release`.

Right-click the widget or tray icon and select **开机自启** to toggle launch at Windows sign-in for the current user. Green means enabled. Disable it before moving the app to another folder.

Reads local Codex session logs and the chat index under `CODEX_HOME` or `~/.codex`. Recent chats open through `codex://threads/` links. No API key required. Display preferences are stored beside the executable in `orb.json`.

## 额度刷新 / Quota refresh

每 3 秒检查一次本地日志。点击「刷新」、额度重置或数据超过 5 分钟未更新时，工具会通过已登录的 Codex 查询账户额度。面板显示数据来源和时间。查询失败时保留可用的本地记录或缓存，过期额度显示为 `--`。上下文仍按最近一次请求估算，自动识别的会话可能与当前打开的聊天不同。

CodexStrip checks local logs every 3 seconds. Manual refresh, quota expiry or 5 minutes without fresh data triggers a network quota check through the signed-in Codex app server (`account/rateLimits/read`). This requires `codex.exe` under `%LOCALAPPDATA%\OpenAI\Codex\bin`. If unavailable, the app uses local or cached data. The quota request does not include chat content.
