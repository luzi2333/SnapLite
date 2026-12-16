# SnapLite 截图

一个常驻托盘的 Windows 截图小工具：**区域截图 → 复制/贴图 → 固定在桌面上**。
界面尽量少：没有主窗口，所有操作从快捷键和托盘走；贴图窗口无边框、只能靠拖拽和右键菜单操作。

当前版本 **0.6.0**：在「截图 + 贴图 + 固定」核心链路之外，工具箱里已经有九个工具——区域/全屏截图、剪贴板贴图、文本提取、取色器、滚动长截图、录制 GIF、**音频转文字**、打开 WezTerm 终端；每个工具都能单独改快捷键、单独关掉，改完立即生效。多显示器混合缩放、标注编辑等放到后续迭代。

---

## 现在能做什么

| 能力 | 说明 |
| --- | --- |
| 区域截图 | `Ctrl+Alt+A` 冻结整屏 → 拖选区域 → `Enter` 或 `空格` 确认。拖动时实时显示尺寸，光标旁有 3.6× 像素放大镜 + `#RRGGBB` / RGB 取色 |
| 选区微调 | 在选区**内部**拖动可整体平移；双击选区内直接确认；`Ctrl+A` 全选整屏 |
| 全屏截图 | `Ctrl+Alt+S`，直接复制到剪贴板（按设置决定是否落盘） |
| 贴图 | 截图后自动贴出（可关），或用 `Ctrl+Alt+V` 把剪贴板里的图片贴到光标处 |
| 贴图操作 | 拖动移动 · 滚轮以光标为锚缩放（0.2×–5×）· 双击关闭 · `Esc` 关闭 · `Ctrl+C` 复制 · `Ctrl+S` 另存 |
| 固定图片 | 右键菜单「锁定位置」勾选后不再响应拖动，但仍然置顶显示；「总在最前」可单独开关 |
| **翻译图中文字** | 贴图右键「翻译图中文字…」：本地 Windows OCR 识别 → 译成另一种语言（中文↔英文自动判断），原文/译文并排、可切目标语言、可一键复制译文 |
| **工具箱** | 托盘右键「打开工具箱」：一行三块，图标 + 名字 + 当前快捷键；最后一块是「设置」。工具会随行数自动长高，超出后滚动 |
| **文本提取** | `Ctrl+Alt+T` 或工具箱卡片：框选 → 本地 OCR → 文本窗口，识别完自动复制，可重新识别、直接转翻译 |
| **取色器** | `Ctrl+Alt+C`：全屏冻结，跟随光标的 9×9 像素放大镜 + `#RRGGBB` / `R G B` / `H S L`；左键取值并退出，`C` 只复制 HEX，`Shift+C` 复制 `R, G, B` |
| **滚动长截图** | `Ctrl+Alt+L`：框选一块区域 → 自动逐格滚动、按重叠行拼接成一张长图（上限 30000 行），完成后落盘并复制 |
| **录制 GIF** | `Ctrl+Alt+G`：框选录制区域 → 10 fps 抓帧（最长 30 秒，受内存预算约束）→ 停止后编码成循环 GIF 并复制路径 |
| **音频转文字** | `Ctrl+Alt+Shift+V` 或工具箱卡片：录**系统正在播放的声音**（WASAPI 回环，不碰麦克风）→ 流式识别成中文文字，边说边出字；可复制全文、存成 txt。第一次用要下 71 MB 模型 |
| **高精度校对** | 音频窗口勾「高精度」：每句定稿后再用 243 MB 的 paraformer 大模型重认一遍并替换那一行。唱歌、噪声、口音明显更准，每句多 0.5 秒左右；模型另下 223 MB，装一次 |
| **打开 WezTerm** | `Ctrl+Alt+Shift+W` 或工具箱卡片：拉起一个 WezTerm 终端窗口，工作目录落在用户主目录；已装版本在 `%ProgramFiles%\WezTerm` 或 PATH 里都能找到 |
| **按工具设置** | 设置里每个工具一组：启用/禁用开关 + 快捷键录制框（点一下再按组合键，`Backspace` 清除）；改完立即生效并落盘 |
| 托盘 | 常驻托盘、深色菜单、单击菜单项即执行；菜单里的快捷键跟着设置走，关掉的工具不显示快捷键 |
| 单实例 | `Local\SnapLite.SingleInstance` 互斥，重复启动不会再起一个抢热键的进程 |
| 设置持久化 | `%APPDATA%\SnapLite\settings.json`（保存目录、自动保存、截图后复制、截图后贴图） |

## 音频转文字实测

同一段 30 秒人声（AI 分离出来的**纯人声干声**，没有伴奏），两种模型对同一句歌词：

| 模型 | 识别结果 |
| --- | --- |
| 流式 14M（默认） | 多爱的青铜飞上了眼睛 / 记得你的**小肉** / 幸福的**从冷场**灵魂都逃过想收一分钟的感动 |
| 高精度 paraformer（勾选后） | 我爱的**尽头**闭上了眼睛 / 记得你的**笑容** / 幸福的**从容将**灵魂都**掏空享受**一分钟的感动 |

真实歌词是「是否爱上一 个人不问明天过后 / 山明和水秀不比你有看头 / 牵着你的手一直走到最后」。

- 纯人声都错，说明**主因是唱腔、不是伴奏**；再叠加伴奏会更差。
- 高精度模式在同一段上从「基本读不通」变成「能认出七成、句子通顺」；带 196 Hz 假伴奏再测，高精度依然显著更好。
- 双模型是接力：流式模型负责「边说边出字」的即时感，paraformer 负责把定稿那一句改准，屏幕上就地替换，不闪不重排。

## 快捷键

| 快捷键 | 作用 |
| --- | --- |
| `Ctrl+Alt+A` | 区域截图 |
| `Ctrl+Alt+S` | 全屏截图（复制到剪贴板） |
| `Ctrl+Alt+V` | 把剪贴板图片贴到光标位置 |
| `Ctrl+Alt+T` | 文本提取（框选后识别画面里的文字） |
| `Ctrl+Alt+C` | 取色器（左键取值退出，`C` 复制 HEX，`Shift+C` 复制 RGB） |
| `Ctrl+Alt+L` | 滚动长截图（自动滚动拼接） |
| `Ctrl+Alt+G` | 录制 GIF（停止后编码保存） |
| `Ctrl+Alt+Shift+V` | 音频转文字（录系统声音并实时转写） |
| `Ctrl+Alt+Shift+W` | 打开一个 WezTerm 终端窗口 |
| `Enter` / `空格` / 双击 | 确认选区 |
| `Esc` / 右键 | 取消选区；贴图窗口上 `Esc` = 关闭该贴图 |
| `Ctrl+A` | 选区状态下全选整屏 |

上面九个 `Ctrl+Alt+…` 都能在「打开工具箱 → 设置」里改键或关掉，改完立即生效。

> WezTerm 这一条默认用 `Ctrl+Alt+Shift+W` 而不是 `Ctrl+Alt+W`：实测 `Ctrl+Alt+W` 在本机已被其它常驻软件占走（`RegisterHotKey` 报 1409），键位可以在设置里改。

热键注册失败（被其它软件占用）时不会静默失败：启动汇总提示哪些键没抢到，托盘菜单仍可用。

## 效果

| 取色器 | 滚动长截图拼接 | GIF 帧 |
| --- | --- | --- |
| ![取色器](docs/screenshots/color-picker.png) | ![滚动长截图](docs/screenshots/scroll-stitch.png) | ![GIF 帧](docs/screenshots/gif-frame.png) |

音频转文字（放一段会议录音，三句各自成行）：

![音频转文字](docs/screenshots/audio-to-text.png)

## 音频转文字

抓的是**声卡正在播放的声音**，不是麦克风。用 WASAPI 的 loopback 模式从默认播放设备直接取混音后的样本，
所以网易云、腾讯会议、B 站、浏览器里放出来的声音都能转；对着麦克风说话不会被录进来（这是这个工具的定
位，也是它和普通语音输入的区别）。

链路：

```
默认播放设备（48 kHz / 立体声 / float32）
  → WASAPI 回环采集（IAudioClient + AUDCLNT_STREAMFLAGS_LOOPBACK）
  → 降混单声道 + 线性插值重采样到 16 kHz
  → stdin 喂给 python 子进程（float32 裸流，每 0.1 秒一批）
  → sherpa-onnx 流式 zipformer 中文模型（14M，int8）
  → stdout 一行一个 JSON：partial / final
  → 窗口里：青色是正在说的那句，灰色是已经定稿的
```

为什么不用「虚拟声卡 + 内录」那套：要装驱动、要改系统默认设备、还会影响别的软件。loopback 是系统自带能
力，零安装，代价是只能录**默认播放设备**（想录某个特定程序的声音，得把它设成默认输出）。

第一次用：

1. 装 Python 3.9+ 和识别库：`python -m pip install sherpa-onnx`
2. 打开窗口点「下载模型」，71 MB，走 `gh-proxy.com` 中转 GitHub（直连经常卡在 0 字节）
3. 模型解到 `%APPDATA%\SnapLite\asr\model`，`asr_stream.py` 也释放到同一目录，方便你自己改

实测（`System.Speech` 念三句中文）：

```
你好这是一段测试录音
今天下午三点开会记得带上笔记本电脑
会议在十二楼的会议室举行
```

三句全对，边说边出字，一句说完到定稿的延迟在半秒内。整段语音 2.94 秒，识别耗时 0.13 秒。

**系统静音也能识别**：loopback 取的是混音后的样本，位置在系统音量控制**之前**，所以把任务栏音量拉到 0 或点「静音」，识别照常工作（实测：静音状态下识别出「系统静音状态测试是否还能识别」「第二句会议改到明天上午十点」）。有用的副作用是不打扰别人也能转写。

但两种「静音」会让它变哑：
- 把**某个程序自己的音量**（音量合成器里那根单独的滑块）拖到 0 —— 数据在混音前就被衰减掉了；
- 播放器暂停 / 没有音频流 —— 回环里本来就没有数据。

**限制**：这个 14M 模型**不输出标点**（词典里就没有标点符号），所以转出来是一串没有句读的字；纯音乐、
强背景噪声下会明显变差；模型要 45 MB 内存，常驻不影响使用。

命令行也能用（批量转写 / 回归测试）：

```bash
SnapLite.exe --asr 录音.wav            # 转完把文本打到控制台，同时写 asr.log
SnapLite.exe --asr-ui                  # 只开音频转文字窗口
SnapLite.exe --asr-auto                # 开窗口并立刻开始收听
```

## 工具箱与按工具设置

托盘右键 →「打开工具箱」，得到一个小面板：一行三个，每块只有图标、名字和当前快捷键，最后一块是「设置」。

- 点卡片 = 直接执行该工具；工具被关掉时卡片变灰、显示「已禁用」，点了会提示去设置里开。
- 「设置」里按工具分组：每组一个**启用开关** + 一个**快捷键录制框**（点一下框，再按组合键；`Backspace` 清除）。
- 改动**立即生效**：热键当场重新注册，同时写入 `%APPDATA%\SnapLite\settings.json`；最后还有「通用」组管复制/自动保存/截图后贴图。
- 两个工具抢同一个快捷键时不会静默失败：保存时会提示「快捷键被占用」，托盘菜单里的提示文字同步更新。

新增一个工具只需要三步：在 `Tools/ToolCatalog.cs` 里加一条 `ToolDefinition`（id、名字、说明、24×24 图标路径、默认快捷键、执行动作），`ToolHost` 会自动注册热键、生成工具箱卡片和设置分组，不用改任何界面代码。

```jsonc
// %APPDATA%\SnapLite\settings.json
"Tools": {
  "capture.region": { "Enabled": true,  "Hotkey": "Ctrl+Alt+A" },
  "text.extract":   { "Enabled": false, "Hotkey": "Ctrl+Alt+T" }
}
```

## 运行与构建

```bash
# 已经发布好的单文件（双击即用，需要 .NET 10 桌面运行时）
SnapLite\dist\SnapLite.exe

# 直接运行（构建产物）
SnapLite\bin\Release\net10.0-windows10.0.19041.0\SnapLite.exe

# 构建
dotnet build SnapLite\SnapLite.csproj -c Release

# 发布单文件（框架依赖，约 25 MB —— 体积主要来自 WinRT OCR 的投影程序集；机器上要有 .NET 10 Desktop Runtime）
dotnet publish SnapLite\SnapLite.csproj -c Release -r win-x64 --self-contained false \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist
```

## 自检

不想手动点也能确认截图管线是否正常：

```bash
SnapLite.exe --selftest <输出目录>
```

它会抓一次整屏 → 裁中间 640×360 → 存 PNG → 统计非黑像素比例，写 `selftest.log`，
退出码 `0` 正常 / `2` 截图失败 / `3` 全黑。日志包含虚拟屏边界、系统缩放、显示器 DPI/工作区、
图像格式与 stride，排障时比截图本身更有用。

OCR 和翻译也能单独验证（走的是界面里同一套服务）：

```bash
# 识别一张图片，日志默认写到 <当前目录>\ocr.log，也可显式给一个日志文件路径
SnapLite.exe --ocr <图片.png> [ocr.log]
# 退出码 0 成功 / 3 没识别到字 / 4 出错

# 翻译一句话，结果写 %TEMP%\snaplite-translate.log
SnapLite.exe --translate en "请把这段文字翻译成英文。"
# 退出码 0 成功 / 3 网络或服务出错
```

## 目录结构

```
SnapLite/
  App.xaml(.cs)            应用入口：单实例、设置、托盘、热键、--selftest
  Theme/Styles.xaml        深色配色 + 右键菜单/提示样式
  Interop/NativeMethods.cs GDI 截图、RegisterHotKey、DPI 与 SetWindowPos 的 P/Invoke
  Services/
    ScreenService.cs       显示器枚举 / DPI 查询 / 坐标换算
    ScreenCapture.cs       整屏 BitBlt、像素读取
    CaptureController.cs   截图 → 复制/保存/贴图 的编排
    HotkeyService.cs       全局热键消息窗
    PinManager.cs          贴图窗口生命周期
    TrayService.cs         托盘图标与菜单
    AppSettings.cs         设置持久化
    ImageIO.cs             PNG 保存与命名
    ClipboardService.cs    剪贴板图片读写（带重试）
    OcrService.cs          Windows.Media.Ocr 识别（自动放大小图、清理汉字间空格）
    TranslateService.cs    MyMemory 翻译（分段、语言猜测、超时处理）
    FeatureTest.cs         --ocr / --translate 命令行自检
    SelfTest.cs            无界面自检
    AppLauncher.cs         从工具箱拉起外部程序（打开 WezTerm）
  Tools/
    ToolDefinition.cs      工具定义 + 快捷键解析/格式化（HotkeySpec）
    ToolCatalog.cs         内置工具清单（区域/全屏/贴图/文本提取）与图标
    ToolHost.cs            按设置注册热键、运行工具、广播变更
  Views/
    OverlayWindow.xaml(.cs) 全屏选区层（冻结底图 + 交互）
    SelectionLayer.cs       暗幕、选框、尺寸徽标、放大镜取色
    PinWindow.xaml(.cs)     贴图窗口（拖动/缩放/锁定/右键菜单）
    TranslateWindow.xaml(.cs) 翻译窗口（原文/译文双栏）
    ToolboxWindow.xaml(.cs) 工具箱（卡片网格 + 设置入口）
    SettingsWindow.xaml(.cs) 按工具分组的设置（开关 + 热键录制 + 通用项）
    TextExtractWindow.xaml(.cs) 文本提取结果窗口
  scripts/make_icon.py      生成多尺寸 app.ico
  docs/design.md            需求拆解、技术选型与关键设计
  docs/verify.md            验收清单与实测记录
```

## 已知限制

1. **混合 DPI 多屏**：截图范围取的是整个虚拟桌面，选区坐标按“图像像素”处理，单屏和同缩放多屏没问题；
   不同缩放（比如 150% + 100%）的组合尚未实测，是下一轮的主要目标。
2. **没有编辑标注**：不出画笔、箭头、马赛克，截图完成即成品。
3. **全屏截图不弹预览**，直接进剪贴板；需要落盘请在设置里开 `AutoSave`。
4. 贴图窗口是独立顶层窗口，不参与其它程序的窗口管理（不显示在 Alt+Tab 里是有意为之）。
5. 屏幕内容靠 GDI `BitBlt` 抓取，受保护内容（部分播放器/DRM 窗口）会是黑块。
6. **翻译要走网络**：用的是 MyMemory 的免费接口，不需要 key，但长文本或高峰期可能 5–20 秒才回来，
   超时会提示「翻译超时，点重新识别再试一次」；同一 IP 每天有免费额度，超了会返回拒绝信息。
7. **OCR 依赖系统语言包**：识别质量与截图里的字号正相关，小于 12px 的文字容易把形近字认错
   （例如「地址」认成「1 止」）；系统没装对应语言包时只能识别已安装的语言。
8. **音频转文字**只吃默认播放设备；识别结果没有标点；需要本机有 Python 和 `sherpa-onnx`，没装的话窗口会直接告诉你
9. **滚动长截图**靠注入滚轮 + 逐帧找重叠实现，对**平滑滚动/惯性滚动的页面**（部分网页、Electron 应用）
   可能拼不齐；录制期间鼠标会被移到选区中心，页面自己动（视频、动画）也会让重叠判断失效。
   已经滚到底或内容没动时会提示「没滚动起来」。
9. **GIF 录制**是 10 fps、最长 30 秒的偏轻量实现，编码用 median cut 量化到 256 色，
   渐变色会有轻微色带；录制的是屏幕像素，拖影和掉帧取决于机器负载。

## 下一步

- v0.5（当前）：音频转文字（系统声音 → 流式转写）
- v0.4：取色器 + 滚动长截图 + 录制 GIF
- v0.5：混合 DPI 多屏适配（按显示器分别换算、跨屏选区）、贴图吸附与对齐
- v0.6：截图后轻量标注（矩形/箭头/文字/马赛克）、撤销
- v0.7：窗口/控件级智能选区（UIA 命中）、屏幕标尺/取色历史
- 翻译线：本地离线词典兜底、识别前自动增强（放大 + 二值化）、译文回填到贴图
