## 🐶 线条小狗 · 双角色版 — Windows 版 v1.0.0

Windows 桌面宠物：**马尔济斯**（纯白举黄花）与**小金毛**（奶油色举双心）常驻桌面，
13 态 Canvas 动画，可接入任意 OpenAI 兼容大模型流式对话。

原项目是 Android 版（[16364/line-puppy-duo](https://github.com/16364/line-puppy-duo)），
本仓库是它的 Windows 移植：C# / .NET 8 / WPF + SkiaSharp。

---

### 下载

**`LinePuppyDuo-v1.0.0-win-x64.zip`**（72.9 MB）

解压后双击 `LinePuppyDuo.exe` 即可运行，**不需要安装 .NET**（自包含发布）。

> Windows 可能会提示"未知发布者" —— 这是因为没有购买代码签名证书。
> 点「更多信息」→「仍要运行」即可。

---

### 玩法

| 操作 | 效果 |
|---|---|
| 单击桌宠 | 它会做出反应并说一句话 |
| 双击桌宠 | 打开聊天窗口，和它对话 |
| 右键 / 长按 | 打开环形菜单（聊天 / 换伙伴 / 喂食 / 摸摸头 / 睡觉 / 收起） |
| 拖动桌宠 | 挪到任意位置，松手会吸附最近的屏幕边缘 |

托盘图标常驻：关闭控制面板程序也不会退出，可以从托盘重新打开面板、启停桌宠、
设置开机自启或退出程序。

### 配置 API

打开「API 配置」页，填 Base URL、API Key 和模型名即可。内置了几个常用模型的
一键填入：OpenAI、DeepSeek、Moonshot、通义千问、Ollama。

**API Key 只存在你自己的电脑上**，用 Windows DPAPI 加密，只对当前用户可解，不会
上传到任何地方。不配也能玩 —— 只是不能聊天。

模型回复开头带的 `[HAPPY]` `[SIGNATURE]` `[JUMP]` 等标签会直接驱动桌宠的动作。

---

### 与 Android 版的差异

- **不需要任何权限**。Windows 没有 Android 的"悬浮窗授权"，也不需要前台服务通知。
- **真正的点击穿透**。桌宠周围完全透明的像素不会挡住下层应用 —— 这依赖
  `UpdateLayeredWindow` 分层窗的特性，WPF 的透明窗口做不到。
- **取消是真的取消**。关闭聊天窗口会立刻断开 HTTP 连接，服务端停止生成，不会继续计费。
- **更省电**。渲染循环按 60 FPS 跑，桌宠不动时也会跳过无变化的帧。

---

### 自己编译

需要 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)：

```powershell
git clone https://github.com/16364/line-puppy-duo-windows.git
cd line-puppy-duo-windows
dotnet build LinePuppyDuo.sln
dotnet test LinePuppyDuo.sln
dotnet run --project src/LinePuppyDuo.App -- --pet
```

`--pet` 会直接启动桌宠；不加则打开控制面板。

---

### 许可

MIT。角色形象源自 moonlab_studio 的「线条小狗」，本项目为个人学习 / 同人作品，
商标与角色版权归原作者所有。
