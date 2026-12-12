# 线条小狗 · 双角色版 — Windows 移植

原项目：[16364/line-puppy-duo](https://github.com/16364/line-puppy-duo)（Android / Kotlin，MIT）
本项目：用 **C# / .NET 8 / WPF + SkiaSharp** 复刻的 Windows 桌面宠物。

![桌宠在桌面上](docs/pet-on-desktop.png)

<p align="center">
  <img src="docs/shots/bubble_zoom.png" width="320" alt="说话气泡" />
  <img src="docs/shots/radial-menu_topleft_zoom.png" width="320" alt="环形菜单" />
</p>

---

## 功能

| | |
|---|---|
| **桌宠** | 马尔济斯与小白金毛常驻桌面，13 态 Canvas 动画，双击聊天，右键环形菜单，可拖拽并吸附屏幕边缘 |
| **流式对话** | 接入任意 OpenAI 兼容大模型；模型的 `[HAPPY]` `[SIGNATURE]` 等情绪标签直接驱动动画 |
| **控制面板** | 3 个 Tab：角色与动作预览、API 配置、人设编辑；尺寸与透明度实时生效 |
| **托盘常驻** | 关闭面板程序仍在托盘；单实例、开机自启、定时提醒、低电量与久坐提醒 |

### 与原版的差异

- **不需要任何权限**：Windows 没有 Android 的"悬浮窗授权"，也不需要前台服务通知。
- **真正的点击穿透**：桌宠周围完全透明的像素不会挡住下层应用（`UpdateLayeredWindow` 的分层窗特性，WPF 透明窗做不到）。
- **API Key 用 DPAPI 加密**，只保存在本机、只对当前 Windows 用户可解。
- **取消是真正的取消**：关闭聊天窗会立刻断开 HTTP 连接，服务端停止生成（不会继续计费）。

---

## 现在的进度

| 阶段 | 内容 | 状态 |
|---|---|---|
| **P0** | Win32 分层窗（`UpdateLayeredWindow`）、逐像素透明、点击穿透、置顶不抢焦点 | ✅ 实机验证 |
| **P1** | 纯逻辑层移植 + 单测契约 | ✅ **454 项测试全绿** |
| **P2** | 桌宠窗：13 态动画引擎 + Skia 渲染 + 点击反应 | ✅ 实机验证 |
| **P3** | 气泡窗：打字机、上下翻转、随宠移动、5 秒淡出 | ✅ 实机验证 |
| **P4** | 环形菜单：6 项扇形布局 + 四角自适应避让 | ✅ 实机验证 |
| **P5** | 聊天链路：输入窗 + SSE 流式 + 标签驱动动画 + 真取消 | ✅ 实机验证 |
| **P6** | 控制面板：3 个 Tab、双角色卡片、13 格动作预览、API 配置 | ✅ 实机验证 |
| **P7** | 托盘常驻 + 单实例 + 开机自启 + 自主行为 + 定时提醒 | ✅ 实机验证 |
| **P8** | 单文件发布 + GitHub Actions CI | ✅ 已配置 |
| **P9** | 拖拽（10px 阈值 + 边缘吸附）+ 三路代码审查修复 | ✅ 实机验证 |

当前规模：**78 个 C# 文件，约 16,300 行**（原 Kotlin 工程约 7,500 行，多出的部分是测试、Win32 集成与 UI）。

---

## 快速开始

### 直接下载

在 [Releases](https://github.com/16364/line-puppy-duo-windows/releases) 下载 `LinePuppyDuo-vX.Y.Z-win-x64.zip`，
解压后双击 `LinePuppyDuo.exe` 即可（自包含，不需要装 .NET）。

### 自己编译

```powershell
# 需要 .NET 8 SDK
dotnet build LinePuppyDuo.sln
dotnet run --project src/LinePuppyDuo.App -- --pet
```

`--pet` 会在启动时直接把桌宠放到桌面上；不加则打开控制面板，点「启动桌宠」。

发布单文件版本：

```powershell
dotnet publish src/LinePuppyDuo.App -c Release -r win-x64 --self-contained `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

### 分层窗冒烟测试

不依赖 WPF，单独验证叠层窗这条路：

```powershell
dotnet run --project tools/OverlaySmoke -- 10
```

它会打印贴图解码结果、首帧耗时、透明/不透明像素统计和帧率。

### 打开诊断日志

```powershell
$env:LINEPUPPY_DEBUG = "1"
dotnet run --project src/LinePuppyDuo.App -- --pet
# 日志写到 %TEMP%\line-puppy-duo\overlay.log
```

---

## 3D 小狗（可选）

除了原版的扁平剪贴画，工程里还带了一套**在 Unreal 里渲染的 3D 小狗**：
两只狗各自绑好骨骼，13 个状态（待机 / 漫步 / 开心 / 进食 / 睡觉 / 被拎起 / 说话 / 晕乎乎 /
招牌动作 / 蹦跳 / 转身 / 打招呼 / 大笑）都是真正的 3D 动作，烘成了透明序列帧。

- 控制面板「桌宠」页有一个 **「使用 3D 小狗」** 开关，随时在 2D 原画与 3D 小狗之间切换；
- 3D 模式下动作来自序列帧本身，呼吸、跳跃、转身都由渲染好的帧承担，
  原来的 2D 整体缩放与朝向翻转会自动让位，避免动效叠加；
- 粒子（爱心、星星、音符、Zzz）和地上的影子仍然由原来的引擎绘制；
- 素材由 `Unreal/Tools/rig` 这条流水线生成，详见 `Unreal/README.md`。

## 工程结构

```
src/
├─ LinePuppyDuo.Core/        # 纯逻辑，零平台依赖，可单测
│  ├─ Model/                 # PuppyState / PuppyCharacter / ApiConfig / ChatMessage
│  ├─ Animation/             # 13 态状态机、tick 数学、粒子池、Transform2D、PetFrame
│  ├─ Interaction/           # 点击仲裁、吸附几何、环形菜单布局、气泡布局
│  ├─ Net/                   # OpenAI 兼容 SSE 客户端、标签缓冲、URL 规则
│  ├─ Chat/                  # 会话编排、System Prompt、短语库、错误文案
│  └─ Settings/              # 设置持久化、聊天记录编解码、密钥载荷
├─ LinePuppyDuo.Rendering/   # SkiaSharp 光栅化（消费 PetFrame）
├─ LinePuppyDuo.Platform/    # Win32 集成：分层窗、DPI、诊断日志
└─ LinePuppyDuo.App/         # WPF 外壳：控制面板、渲染线程编排
tests/                       # xUnit，逐条对应 Kotlin 原测试
│  ├─ LinePuppyDuo.Tests.Animation/   # 状态机、tick 数学、粒子
│  ├─ LinePuppyDuo.Tests.Interaction/ # 布局与仲裁
│  ├─ LinePuppyDuo.Tests.Net/         # SSE、URL 规则、错误文案
│  ├─ LinePuppyDuo.Tests.Chat/        # 会话编排
│  ├─ LinePuppyDuo.Tests.Settings/    # 设置持久化、密钥载荷
│  ├─ LinePuppyDuo.Tests.Rendering/   # 像素拷贝的边界钳制
│  └─ LinePuppyDuo.Tests.Platform/    # 分层窗的缓冲生命周期（需要 Windows 桌面）
tools/OverlaySmoke/          # 分层窗冒烟测试
tools/HangProbe/             # 「未响应」探针：模拟 Windows 的挂起检测
```

### 诊断「未响应」

Windows 判断一个程序「未响应」的方式是给它发一条 `WM_NULL` 并等一段时间。
`HangProbe` 用的就是同一套机制，可以直接量出窗口到底卡了多久：

```powershell
dotnet run --project tools/HangProbe -- LinePuppyDuo 300
```

它会每隔一秒探测一次该进程的所有顶层窗口，输出最坏往返时间，并把超过
3 秒没有应答的窗口报成 HUNG。

### 分层原则

- **`Core` 不引用任何 Windows / WPF / Skia 类型** —— 它只做仿真和纯逻辑，因此可以脱离 UI 单测。
- **`Platform` 不引用 `Core`** —— 分层窗可以独立冒烟测试。
- **`Rendering` 只把 `PetFrame` 变成像素**，不持有任何会与仿真漂移的状态。

---

## 关键技术决策

### 1. 为什么用 `UpdateLayeredWindow` 而不是 WPF 的透明窗口

桌面宠物有两个硬要求：

1. **逐像素透明** —— WPF 的 `AllowsTransparency="True"` 能做，但它后面的整块矩形仍然接收鼠标，
   会挡住下层应用。
2. **透明区域点击穿透** —— `UpdateLayeredWindow` 建的分层窗，**alpha 为 0 的像素会自动把鼠标消息
   透传下去**（MSDN 明确记载的命中测试规则）。这是 WPF 透明窗做不到的。

配套约束：
- 离屏画布必须是 **BGRA + 预乘 Alpha**（`SKColorType.Bgra8888` + `SKAlphaType.Premul`），
  正好是 `UpdateLayeredWindow` 期望的格式，无需转换。
- `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST` —— 置顶、不进任务栏、不抢焦点。
- 窗口跑在**独立渲染线程**上（自带消息循环 + 高精度 waitable timer），
  WPF 主线程卡顿不会让桌宠掉帧。

### 2. 为什么不用 Compose Multiplatform

那 1,300 行 Compose 控制面板确实能近乎 1:1 复用，但**平台层（4 个悬浮窗、托盘、自启、DPAPI）
一行都复用不了**，而那恰恰是最难的部分；同时还要多背一个 90 MB 的 JVM 运行时。详见
[复刻方案](D:\gem\line-puppy-duo-windows-port-plan.md)。

### 3. 测试即契约

原 Android 仓库的单元测试全部是纯 JVM（无 Robolectric），所以它们可以直接翻译成 xUnit。
**Windows 版和 Android 版跑同一批用例名、同一批断言**，行为一旦漂移立刻暴露。

---

## 已修复的移植坑

移植过程中真实踩到并修掉的：

| 坑 | 现象 | 原因 |
|---|---|---|
| `UpdateLayeredWindow` 的 `pptDst` | 桌宠每帧被拽回屏幕左上角 | `pptDst` 是**窗口的屏幕坐标**，不是绘制偏移；传 `(0,0)` 等于每帧把窗口搬到原点 |
| `ResourceLoader` 提前释放流 | 桌宠完全不显示 | `using var stream` 在 `return stream` 前就把流关了，贴图解码失败后静默降级成 1×1 透明占位图 |
| `Application.MainWindow` 过早访问 | `--pet` 不生效 | `StartupUri` 的窗口在 `OnStartup` 返回之后才创建，此时 `MainWindow` 还是 null |
| 命名空间 `Platform.System` | 编译失败 | 与 `System.Diagnostics` 撞名，已改到 `Platform.Windows` |
| 渲染线程异常被吞 | 桌宠静默不出现 | 渲染循环捕获异常但不外抛，启动阶段已改为回传给调用方 |
| `BindingMode.ReadOnly` | 启动即崩 | WPF 的 `BindingMode` 只有 `OneWay/TwoWay/OneTime/OneWayToSource/Default`，没有 `ReadOnly` |
| MDIX 5.1 的 `MaterialDesignOutlined*` | 启动即崩 | 5.x 改成隐式样式，这些 key 已不存在，`BasedOn` 会抛异常 |
| 崩溃处理器递归 | 栈溢出，看不到真实错误 | 崩溃时弹 MessageBox，弹窗自身又崩，反复重入；已改为「只写日志 + 最多弹一次」 |
| Skia 位图尺寸 vs 分层窗尺寸 | `0xc0000005` 访问违例 | `Resize` 生效前窗口仍是 1×1，却按位图大小拷贝了十几 MB；已一律以 `PixelWidth/Height` 为界 |
| SkiaSharp 无字体回退 | 中文全是豆腐块 | "Segoe UI" 没有汉字字形，需显式构建 CJK 字体回退链 |
| 环形菜单贴边被裁 | 角落打开时按钮和标签出屏 | `RadialLayout` 只保证菜单中心在安全区内，按钮包围盒仍可能越界；已在渲染层加整扇面自适应平移 + 缩放 |
| 托盘图标不显示 | `Shell_NotifyIcon` 返回成功但托盘里什么都没有 | 消息窗口被建成了 `HWND_MESSAGE`（桌面消息队列的**子窗口**），而 shell 只接受**顶层窗口**；改为不设 `ParentWindow` 即可 |
| WPF `_wpftmp` 丢 implicit usings | 清缓存后冒出 173 个 CS0246 | WPF 会先用临时工程编一遍，该工程不继承项目自身的隐式 `using`；已在 `Directory.Build.props` 里显式声明 |
| 托盘图标不显示 | `Shell_NotifyIcon` 返回成功但托盘里什么都没有 | 消息窗口被建成了 `HWND_MESSAGE`（桌面消息队列的**子窗口**），而 shell 只接受**顶层窗口**；改为不设 `ParentWindow` 即可 |
| 单实例失效 | 启动第二个实例，它不退出 | `Application.Shutdown()` 拦不住启动序列，`StartupUri` 的窗口之后照样被创建；改为通知首个实例后 `Environment.Exit(0)` |
| 桌宠 DIB 越界写 | 拖动尺寸滑块时随机崩溃 | 窗口尺寸变更走异步 `Post`，而帧拷贝按新位图尺寸写入**旧尺寸**的 DIB；改为渲染线程内同步 `ResizeNow` + 拷贝长度钳制 |
| 拖拽阈值永远达不到 | 按住拖动，桌宠纹丝不动 | 桌宠只有 140px 宽，鼠标一动就移出窗口，没有 `SetCapture` 就收不到后续移动消息；改为按下即捕获 |
| `Math.Clamp(min > max)` 抛异常 | 极端多屏布局下拖拽直接崩进程 | 异常从原生窗口过程逃出**不走 WPF 异常处理，直接终止进程**；已钳制边界并给整个 WndProc 加 try/catch |
| 渲染线程退出时丢命令 | 每次启停桌宠泄漏约 32 MB | 渲染循环退出前不再排干命令队列，气泡/菜单的 Skia 位图永远不释放；改为退出前再排干一次 |
| `Join` 超时后释放事件 | 退出时偶发整个进程消失 | 渲染线程随后 `Set()` 一个已释放的事件，异常在后台线程上**终结进程**；改为超时就不释放 |
| 跨线程读 `PetAnimator` | 状态栏偶尔显示过期状态 | 动画器只在渲染线程被触碰，其它线程改读渲染线程发布的 `volatile` 镜像 |
| `async void` 里 `Dispatcher.Invoke` | 关窗瞬间弹崩溃框 | 阻塞式 `Invoke` 在 dispatcher 关闭时抛 `TaskCanceledException`；改为 `BeginInvoke` + 关闭标志 + 异常兜底 |
| 帧率 1000 FPS | 单核跑满、持续耗电 | 1ms 定时器每 tick 都重绘并合成；改为 60 FPS |
| `settings.json` 是 UTF-16 | 应用完全启动不了 | `JsonDocument.Parse` 对非法代理项抛 `ArgumentException` 而不是 `JsonException`，catch 漏了 |
| API Key 含换行 | HTTP 头注入 | `TryAddWithoutValidation` 原样保留 CR/LF；现在直接拒绝这样的 Key |
| 帧回调里重建 DIB | `0xc0000005` + CLR 内部错误（0x80131506），进程直接消失 | 拖动尺寸滑块时重建位图发生在**帧回调内部**，回调手里的像素指针随即变成悬垂指针，拷贝直接写进已释放的 GDI 堆；现在重建被推迟到帧结束，拷贝也按行钳制 |
| DIB 分配失败后留下空指针 | 下一帧把画面拷到地址 0 | 重建位图失败时旧缓冲被释放而尺寸已更新；现在先建新缓冲再切换，失败就保留旧的 |
| 拖动尺寸滑块时每个像素 4 次写盘 | 面板整个卡死，Windows 报「应用程序挂起」 | 滑块的值立即推给桌宠，但落盘合并成一次；设置刷新也从「同步全量」改成后台优先级合并刷新 |
| 取消聊天请求时回调抛异常 | 输入框和发送按钮永久禁用，聊天再也打不开 | `CancellationTokenSource.Cancel()` 会同步跑回调并把失败包成 `AggregateException`；现在取消路径一律不抛异常 |
| 连接测试的空引用在 try 之外 | 点「测试连接」毫无反应，按钮永久禁用 | 编辑器里的地址/模型名可能为 null；现在先做空值合并，忙状态也放进 finally |
| 按 key 取色全部退化成透明 | 运行状态点、测试结果配色、角色卡强调色全都看不见 | 调色板定义在窗口资源字典里，转换器却只查应用资源；现在两个地方都查 |
| 贴图缓存只增不减 | 拖过尺寸滑块后内存一路涨，最后 OOM | 缓存键里带着像素高度，每个尺寸都是新条目；现在按 LRU 淘汰，最多留 16 张 |
| 环形菜单标签 `Math.Clamp` 参数反转 | 小窗口下菜单渲染抛异常 | 窗口比标签还窄时上限会小于下限，`Math.Clamp` 直接抛 `ArgumentException`；现在按窗口宽度兜底 |
| 主字体解析失败为空引用 | 整个渲染循环崩掉 | `SKTypeface.FromFamilyName` 失败时返回 null，现在回退到默认字体 |
| 读取 DPI 传了空句柄 | 高分屏上桌宠只有应有大小的一半 | `GetDpiForWindow(IntPtr.Zero)` 永远返回 0，改用 `GetDpiForSystem()` |
| 隐藏的窗口仍在合成 | 桌面卡顿、面板「未响应」 | `UpdateLayeredWindow` 会把整块像素上传给桌面合成器；环形菜单的缓冲是**整屏**大小，隐藏时仍以 60 帧/秒上传，等于每秒 880 MB，把合成器和 UI 线程一起拖垮；现在隐藏的窗口不再上传 |
| 定时器每毫秒唤醒一次 | 三个叠加窗线程每秒各醒 1000 次，还占用高于普通优先级 | 改成 16 ms 一次（正好 60 帧），线程优先级降回普通 |
| 停止桌宠时长时间阻塞 UI 线程 | 关掉桌宠时窗口「未响应」数秒 | 三个叠加窗各自 `Join` 最多 2 秒，合计 6 秒；现在每个最多 1 秒 |

---

## 许可

MIT，与原项目一致。角色形象源自 moonlab_studio 的「线条小狗」，本项目为个人学习 / 同人作品，
商标与角色版权归原作者所有。
