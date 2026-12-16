# SnapLite 验收记录

验证时间：2026-11-25
验证环境：Windows 10.0.26100 / .NET SDK 10.0.400 / 单显示器 1920×1080 @ 96 DPI（工作区 1920×1032）/ 系统区域简体中文

结论：**区域截图 →（Enter/空格）确认 → 贴图 → 固定 → 翻译图中文字** 全链路已跑通。多显示器混合 DPI、标注能力未做，见文末。

---

## 1. 构建与自检（自动化）

| 项目 | 命令 / 方式 | 结果 |
| --- | --- | --- |
| Release 构建 | `dotnet build -c Release` | 0 error / 0 warning |
| 抓屏管线自检 | `SnapLite.exe --selftest <outDir>` | 退出码 0 |
| 虚拟桌面尺寸 | `selftest.log` | `{X=0,Y=0,Width=1920,Height=1080}` |
| 系统缩放 | `selftest.log` | `systemScale=1`，显示器 `dpi=96`，工作区 `1920×1032` |
| 抓图格式 | `selftest.log` | `captured=1920x1080 Bgra32`，`stride=2560` |
| 非黑像素比 | `selftest.log` | `96.05%`（>1% 判 OK，说明抓到了真实桌面而非黑屏） |
| 输出 PNG | 人工查看 | 内容为当时屏幕上的文档，非黑块 |

自检把中央 640×360 裁出来存 PNG，就是给「GDI 抓屏在某些显卡上返回全黑」这类问题留的保险。

## 2. 交互验收（手工 + 截图取证）

| # | 场景 | 操作 | 预期 | 实测 |
| --- | --- | --- | --- | --- |
| 1 | 启动 | 双击 exe | 托盘出现图标，右下角气泡提示快捷键 | ✅ 托盘项名 `SnapLite 截图` |
| 2 | 唤起选区 | `Ctrl+Alt+A` | 全屏暗幕 + 放大镜 + 底部提示 | ✅ |
| 3 | 拖选 | 拖动 500×320 | 亮区跟随，徽标显示 `500 × 320` | ✅ |
| 4 | 确认 | `Enter` | 生成贴图窗口 | ✅ 位置与选区一致 |
| 5 | 移动贴图 | 左键拖动 | 跟随鼠标，不漂移 | ✅ |
| 6 | 滚轮缩放 | 滚轮上滚 3 格 | 以光标为锚放大 1.1³ | ✅ 文字随之变大且位置不跳 |
| 7 | 右键菜单 | 右键 | 深色菜单，8 项 + 2 条分隔线 | ✅ 文字完整（见 §3） |
| 8 | 锁定位置 | 菜单→锁定位置，再拖动 | 贴图不动 | ✅ 前后两张 1:1 截图逐像素对比一致 |
| 9 | 另存为 | 菜单→另存为 PNG… | 弹系统保存框，默认名 `SnapLite_yyyyMMdd_HHmmss.png` | ✅ 存出 400×260，与选区一致 |
| 10 | 双击关闭 | 双击贴图 | 窗口关闭，桌面复原 | ✅ |
| 11 | Esc 关闭 | 先点一下贴图再按 Esc | 窗口关闭 | ✅ 点击后贴图获得焦点才响应键盘 |
| 12 | 全选 | `Ctrl+Alt+A` 后 `Ctrl+A` | 徽标 `1920 × 1080`，整屏无暗幕 | ✅ |
| 13 | 取消 | `Esc` | 退出选区，不产生贴图/文件 | ✅ |
| 14 | 全屏截图 | `Ctrl+Alt+S` | 剪贴板得到整屏位图 | ✅ `Clipboard::GetImage()` 读到 `1920x1080` |
| 15 | 贴剪贴板 | `Ctrl+Alt+V` | 大图按 90% 缩放居中贴出 + 气泡 | ✅ 1920×1080 缩到工作区 90% |
| 16 | 托盘菜单 | 右键托盘图标 | 深色菜单，带快捷键标注 | ✅ 区域截图/全屏截图/剪贴板贴图/打开保存目录/快捷键与说明/退出 |
| 17 | 单实例 | 二次启动 | 第二个进程直接退出 | ✅ 互斥量 `Local\SnapLite.SingleInstance` |

## 3. 已修复的关键缺陷：分层窗口裁掉中文字形

现象：贴图右键菜单里所有中文的**上半截**被切掉，拉丁字母和数字正常；对话气泡、托盘菜单不受影响（那是 WinForms 画的）。

排查过程（`_probe/UiProbe` 一次性诊断工程，已删）：

1. `--measure` 量布局：12px「复制到剪贴板」= 72×15.24，baseline 12.19 —— 布局尺寸正常，排除字体缺失/度量错误。
2. `--render` 用 `RenderTargetBitmap` 离屏出图：文字完整 —— 说明问题只在**上屏**路径。
3. 把同一批 TextBlock 放进测试窗口：`AllowsTransparency=True` → 中文全被裁；改成 `False` → 立即完整，还带 ClearType 彩边。
4. 强制 `RenderMode.SoftwareOnly` → 分层窗口里**仍然**被裁 —— 排除显卡驱动。
5. 换 Microsoft YaHei / YaHei UI / SimSun 全部一样被裁，只有拉丁字母幸免。

根因：WPF `AllowsTransparency=True` 的窗口（分层窗口）在合成中文轮廓时把字形顶部的像素丢了，和字体、GPU、DPI 都无关。这类窗口在 `PerspectiveTransform`/`RenderTargetBitmap` 之外的路径上走的是另一套合成逻辑。

修复：`PinWindow` 改为 `AllowsTransparency=False` + `Background="#FF0B0F14"`。该窗口本来就没有圆角，视觉无损失。`OverlayWindow` 保留分层（它一个 TextBlock 都没有，提示文字用 `FormattedText` 直接画，不受影响）。

回归验证：改完后菜单 8 项文字全部完整，贴图/拖动/缩放/锁定均正常。

## 4. 本轮同时修掉的小问题

- `SaveFileDialog.InitialDirectory` 指向不存在的 `图片\SnapLite` 时会退回「文档」→ 打开对话框前先 `Directory.CreateDirectory`，建目录失败则退回系统默认。
- 托盘「快捷键与说明」原来用气泡提示，长文本会被系统截断 → 改 `MessageBox`。
- 托盘菜单残留一条冗余的勾选边距 → `ShowCheckMargin=false`。
- `WFO0003` 警告（WinForms 建议把 DPI 设置搬到 `ApplicationHighDpiMode`）在 WPF 混用场景是误报，DPI 必须留在 manifest，已 `NoWarn` 并写明原因。

## 5. 未覆盖 / 已知限制

| 项 | 说明 |
| --- | --- |
| 多显示器混合缩放 | 只有一台 96 DPI 显示器，跨不同缩放比例的坐标换算未实测。代码按「截图矩形所在显示器」取 `scale`，理论上成立。 |
| 负坐标显示器 | 副屏在主屏左侧/上侧时虚拟屏原点为负，`BitBlt` 路径已支持，未实测。 |
| 贴图窗口不抢焦点时的键盘 | `ShowActivated=false`，所以 Esc/Ctrl+C/Ctrl+S 需要先点一下贴图。 |
| 标注（箭头/文字/马赛克） | 未做，v0.3 计划。 |
| 全屏截图无预览 | 直接进剪贴板 + 可选存盘，符合「快」的定位。 |
| 受 DRM 保护的内容 | 抓屏得到黑块，任何 BitBlt 方案都一样。 |

## 6. v0.2 新增能力验收（空格确认 / 翻译图中文字）

| # | 场景 | 操作 | 实测 |
| --- | --- | --- | --- |
| 18 | 空格确认 | 选区后按 `空格` | ✅ 与 `Enter` 等效，直接生成贴图；提示胶囊同步改为「Enter / 空格 确认」 |
| 19 | 贴图菜单新增项 | 右键贴图 | ✅ 第三项为「翻译图中文字…」，菜单 11 项、宽 168 DIP |
| 20 | 识别 + 翻译 | 菜单→翻译图中文字… | ✅ 660×280 选区：识出 113 字中文，2.2s 后右侧得到 352 字符英文 |
| 21 | 语言自动判断 | 同上传中文选区 | ✅ 默认目标 English（`GuessTarget` 见 CJK 即译英） |
| 22 | 切换目标语言 | 点「中文」 | ✅ 状态变 `中文 · 113 字`，译文标签同步为「译文 · 中文」；源语言=目标语言时原样返回 |
| 23 | 按钮高亮 | 悬停当前目标按钮 | ✅ 青色实心高亮不被 hover 覆盖（hover 只改边框色） |
| 24 | 复制译文 | 点「复制译文」 | ✅ 剪贴板得到 352 字符，与右栏一致；状态显示「译文已复制 · 352 字」 |
| 25 | 关闭 | `Esc` / ✕ / 窗口「关闭」 | ✅ 三种都关闭，贴图仍在 |
| 26 | 置顶层级 | 打开翻译窗口 | ✅ 窗口 `Topmost=True`，不会被置顶贴图压住 |
| 27 | 超时提示 | 服务端 15s 无响应时 | ✅ 状态显示「翻译超时，点「重新识别」再试一次」（原先会被当成取消而永远停在「翻译中…」） |
| 28 | 命令行识别 | `SnapLite.exe --ocr <png> <dir>` | ✅ 760×220 样本得 56 字，英文单词间空格正确 |
| 29 | 命令行翻译 | `SnapLite.exe --translate en "…"` | ✅ 中文→英文 2–4s，退出码 0 |

排障记录（v0.2 开发中踩到的坑）：

- `BitmapImage.UriSource` 传相对路径 → `UriFormatException`，改 `new Uri(Path.GetFullPath(path))`。
- OCR 初版把 `The quick brown fox` 拆成 `The quick b row n fox`：改为按 `OcrLine.Words` 的词框间距拼行，`gap > max(prev.Height, box.Height) * 0.22` 才插空格。
- MyMemory 返回 `INVALID EMAIL PROVIDED`：不是缺 key，而是我多传了 `&de=SnapLite`，被当成邮箱校验参数，删掉即可。
- `TaskCanceledException` 是 `OperationCanceledException` 的子类，`catch (OperationCanceledException)` 会把**超时**当成**用户取消**吞掉，必须用 `when (cts.IsCancellationRequested)` 区分。

### v0.3 验收（工具箱 / 按工具设置 / 文本提取）

| # | 项目 | 操作 | 结果 |
| --- | --- | --- | --- |
| 30 | 托盘入口 | 托盘图标右键 | ✅ 顶部出现「打开工具箱」+ 分隔线，其余项顺序不变 |
| 31 | 菜单跟随设置 | 把 区域截图 改成 `Ctrl+Alt+Q` | ✅ 菜单项右侧立刻变 `Ctrl+Alt+Q`；关掉 文本提取 后该行不再显示快捷键 |
| 32 | 工具箱布局 | 点「打开工具箱」 | ✅ 436×300、一行三块、图标 + 名字 + 快捷键；第 4 块「文本提取」、第 5 块「设置」在最末；标题显示「4 个工具，4 个启用中」 |
| 33 | 禁用态 | 设置里关掉 文本提取 | ✅ 工具箱该卡片 `Opacity 0.42`、副标题变「已禁用」、标题计数变「3 个启用中」 |
| 34 | 热键录制 | 点 区域截图 的快捷键框，按 `Ctrl+Alt+Q` | ✅ 框内显示 `Ctrl+Alt+Q`，组标题同步；底部提示「区域截图 → Ctrl+Alt+Q」 |
| 35 | 录制校验 | 只按 `A` | ✅ 拒绝并提示「要带上 Ctrl / Alt / Shift / Win，单独一个键会抢走正常输入」 |
| 36 | 即时生效 | 关掉设置后按 `Ctrl+Alt+Q` | ✅ 直接弹出选区层（无需重启）；按旧键 `Ctrl+Alt+A` 无反应 |
| 37 | 落盘 | 查看 settings.json | ✅ 改动即写入 `"capture.region": { "Enabled": true, "Hotkey": "Ctrl+Alt+Q" }`，重启后保持 |
| 38 | 通用组 | 撑到底部 | ✅ 复制到剪贴板 / 自动保存到目录 / 截图后贴图 三个开关 + 保存目录 + 「打开目录」 |
| 39 | 文本提取链路 | `Ctrl+Alt+T` → 框选 620×400 → `空格` | ✅ 3 秒内出窗口：`474 字 · 357 ms · 已复制`，正文为框内中文，自动进剪贴板 |
| 40 | 文本提取按钮 | 点「翻译…」 | ✅ 打开翻译窗口，原文用的是同一张图，右栏英文译文正常 |
| 41 | 工具卡片执行 | 点卡片「文本提取」 | ✅ 与快捷键等价，先出选区层再出结果窗口 |
| 42 | 取色器进图 | `Ctrl+Alt+C` | ✅ 整屏冻结，光标旁 200×304 面板：9×9 放大 + 十字 + 中央白框 + 色块 + `#BBBEC9` / `R 187 G 190 B 201` / `H 227° S 11% L 76%` |
| 43 | 取色器取值 | 在 `#BBBEC9` 处左键 | ✅ 窗口关闭，`Get-Clipboard` 得到 `#BBBEC9`，与面板一致 |
| 44 | GIF 编码正确性 | `SnapLite.exe --gif _shots\test.gif` | ✅ 1032 字节，PIL 解 3 帧，颜色 (225,29,72)/(34,197,94)/(59,130,246) 全对 |
| 45 | GIF 真实录制 | `Ctrl+Alt+G` 选 240×160 录 10 秒 | ✅ 105 帧 / 100ms / loop=0 / 215 KB，中间帧为橙底白字，中心像素出现 8 种颜色 |
| 46 | 录制工具条 | 录制中截图 | ✅ 368 宽，`00:03  27 帧  录制中，点停止保存` 与停止/取消不重叠；区域外侧 2px 红框可见 |
| 47 | 滚动长截图 | 记事本最大化 design.md，`Ctrl+Alt+L` 选 1600×800 | ✅ 日志 `frame 1..21 shift=60`、`frame 22 shift=43`、到底后 `shift=0` 停；23 帧拼成 1600×2103 |
| 48 | 拼接质量 | 看长图首尾 | ✅ 文字连续、无重复行、无接缝，底部正好是文档 §五 结尾 |
| 49 | 滚动失败提示 | 选区内容不动时 | ✅ 气泡「没滚动起来：这块区域的内容没动，或者已经滚到底了」 |
| 50 | 长截图落盘 | 滚完看保存目录 | ✅ 总是写 `图片\SnapLite\SnapLite_*.png`，提示「长截图完成 · 1600×2103 · 已存 … · 已复制」 |
| 51 | 音频转文字 · 入口 | 托盘/工具箱/`Ctrl+Alt+Shift+V` | ✅ 窗口「音频转文字」，缺模型时横幅提示 + 下载按钮 |
| 52 | 模型下载 | 点「下载模型」 | ✅ `下载模型 5% · 3.5/70.6 MB` 一路到 100%，解压后 `model/` 里 encoder/decoder/joiner/tokens 齐全 |
| 53 | 模型就绪 | 下载完窗口状态 | ✅ 横幅消失，标题旁变「模型就绪，可以开始了」 |
| 54 | 回环采集 | 点「开始收听」 | ✅ 设备行显示「默认播放设备 · 48 kHz · 2 声道」，按钮变「停止」，右下「静音中…」，放声音后电平条跳动 |
| 55 | 端到端识别 | SAPI 念三句中文 | ✅ 出字全对：`你好这是一段测试录音` / `今天下午三点开会记得带上笔记本电脑` / `会议在十二楼的会议室举行`；青色是进行中的 partial，定稿转灰 |
| 56 | 麦克风隔离 | 只播系统声音、不说话 | ✅ 只有播放的声音被转写，麦克风内容不会进来（loopback 取的是混音输出） |
| 57 | 转写产物 | 点「复制全文」「保存文本」 | ✅ 剪贴板拿到全文；保存为 UTF-8 BOM 的 txt |

排障记录（v0.3 开发中踩到的坑）：

- 托盘菜单里工具 id 写成 `clipboard.pin`、Catalog 里是 `pin.clipboard`，菜单项点了没反应——id 必须两边一致。
- 设置窗口的按钮坐标不能靠截图目测：MCP 截图会缩放到 0.89/0.75，直接用 UIAutomation 取 `BoundingRectangle` 才能点准（「翻译…」在 1178,745 而不是 1182,788）。
- 关掉工具只是不注册热键、卡片置灰；工具本身仍可点，点了会提示去设置里开——不做「点了没反应」的静默失败。
- 工具箱原来固定 300 高，接第 5 个工具就会裁掉第三行；改成按行数算高度 + `ScrollViewer` 兜底。
- 手写 GIF 的 LZW 在码长切换处早了半步：`next > (1 << codeSize) - 1` 换成 `next > (1 << codeSize)`。
  症状是块结构完全合法、PIL 却报 `broken data stream`——用参考解码器打出 `BAD code 1004 next_code 513 size 10` 才定位到。
- 滚动长截图用 `mouse_event` 注入滚轮在 Electron 窗口上不生效（一帧都没动）；换 `SendInput` 后才滚得动。
- 逐行签名比重叠在空白行多的区域会误匹配；改成「整带归一化互相关」找位移后，记事本 23 帧稳定给出 `shift=60`。

| 55 | 高精度模式 · CLI | `--asr-refine _shots\song_mix.wav`（16k 单声道 s16） | 退出码 0；`step=start refine=on`；两行 `[final]` 后各跟一行 `[refine]`，且高精度行明显更通顺 |
| 56 | 高精度模式 · 下载 | 音频窗口勾「高精度」→ 点下载 | 进度按 MB 递增，完成后 `%APPDATA%\SnapLite\asr\para\model.int8.onnx` 243,371,218 字节 |
| 57 | 高精度模式 · 就绪判断 | 关窗口重开 | 状态直接是「就绪」，不再提示下载；勾选框保持上次状态（settings.json `AsrHighAccuracy`） |

v0.5 音频转文字踩到的坑：

- `[console]::beep` 走的是主板蜂鸣器，不经过声卡，回环采样一直 `bytes=0`——验证要有真实音频，改用 `SoundPlayer` / SAPI。
- loopback 在没有声音播放时本来就拿不到数据（`GetBuffer` 返回 0 帧），不是采集失败；不要用「首包超时」判断启动失败。
- `Ctrl+Alt+R` 在本机被别的常驻软件占走，热键注册失败、窗口打不开；默认键改成 `Ctrl+Alt+Shift+V`。
- python 子进程的输出要 `-u` + `PYTHONIOENCODING=utf-8`，否则中文在管道里按 GBK 编码，JSON 解析直接失败。
- `sherpa-onnx` 1.11 的 `OnlineRecognizer` 要用 `create_stream()`（不是构造函数），`decode_stream` + `is_endpoint` 才能切句。

### 复现验证

```powershell
cd G:\temp\vision\SnapLite
dotnet build -c Release
.\bin\Release\net10.0-windows10.0.19041.0\SnapLite.exe --selftest .\_out   # 退出码 0 即抓屏链路正常
.\bin\Release\net10.0-windows10.0.19041.0\SnapLite.exe --ocr .\_out\sample.png .\_out
.\bin\Release\net10.0-windows10.0.19041.0\SnapLite.exe --asr .\_out\speech.wav   # 音频转文字，退出码 0 即识别出内容
.\bin\Release\net10.0-windows10.0.19041.0\SnapLite.exe                     # 托盘常驻，按 §2/§6 逐项过
```
