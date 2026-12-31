# 拾帧 Shizhen

**简单，纯粹。**

Windows 免费开源截图软件与录屏工具。无广告、无捆绑、无需注册。截图和录屏在本地处理。

**[下载 Windows x64 便携版](https://github.com/zxw219/Shizhen/releases/download/v0.6.2/Shizhen-0.6.2-windows-x64.zip)**　·　[在线演示](https://zxw219.github.io/Shizhen/)　·　[发布说明](https://github.com/zxw219/Shizhen/releases/tag/v0.6.2)　·　[English](#english)

![拾帧截图标注界面，选区下方有画笔、箭头、文字和回车复制按钮](docs/editor.png)

按 **F1** 框选，画个箭头，按 **Enter** 复制。也可以在选区按 **G** 转为录屏，边讲边画。

[快捷键](#主要用法) · [有声录屏](#录制带讲解的演示) · [运行环境](#运行环境) · [隐私与保存](#隐私与保存) · [源码构建](#从源码构建) · [MIT 许可](LICENSE)

## 启动

解压 Windows 便携包，打开 `Shizhen.exe`。同一次登录只运行一个拾帧，重复打开会唤回已有实例。升级前先保存要保留的图片，0.6.0 用主窗口的「×」退出，0.6.1 及以后在左上角菜单选「退出拾帧」。新版可把鼠标停在左上角状态按钮上查看运行版本。

**登录后直接按 F1**。要随 Windows 登录静默启动，可在当前用户的启动文件夹中放入指向 `"完整路径\Shizhen.exe" --tray` 的快捷方式，运行方式选「常规窗口」。这个参数会让拾帧只启动后台功能，重复执行也不会弹出主窗口。便携包本身不会改动开机项。

**「−」保留任务栏按钮，「×」收起到托盘**。两种状态下都可以直接按全局快捷键。单击托盘图标或再次打开程序，就能回到主窗口。要结束进程，在左上角「后台运行」菜单或托盘右键菜单选择「退出拾帧」。

打开 [离线手册](Guide.html) 可以先看成片、拖动分隔线、练习对比，无需打开主程序。便携版没有数字签名。旧版 0.1.0 在本机双击时曾被 Microsoft Defender SmartScreen 拦截。0.6.2 尚未验证资源管理器双击启动。请保留系统保护。[Microsoft 应用信誉说明](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)

## F1 框选，回车复制

1. 在任意应用里按 **F1**，拖出矩形或点选高亮窗口。松开后，工具栏优先贴着选区的右下边缘。下方放不下时会换到上方或侧面。全屏选区内可拖动左端的六个点移开工具栏。
2. 按 **P** 画笔、**A** 箭头、**T** 文字、**M** 实色遮挡。按 **Enter** 或点工具栏最右边的「复制」，再去聊天框或文档按 **Ctrl + V**。全局快捷键截图复制后，主窗口留在托盘。想松手即复制，用 **Ctrl + Shift + F2**。
3. 截图时正在输入文字也能按 **Enter** 连同文字一起复制。**Shift + Enter** 换行，**Ctrl + Enter** 适配文字后继续编辑。想先看成图，按 **F**。

![选择标注工具后出现颜色、线宽和操作提示](docs/overlay.png)

### 改键或解决占用

在主窗口点右上角「快捷键」或按 **Ctrl + ,**。点按键框直接按新键，也能从右侧下拉菜单选择。上方的 **F1 / F2 / F8 / Print Screen** 只改「截取屏幕」。两项重复时按 Enter 可交换。点「保存并应用」后下次启动沿用。

若主窗口显示「F1 已占用」，在占用它的程序里释放 F1。拾帧会在后台自动重试，也可点「重试按键」。暂时无法释放时，点「截取屏幕」仍可框选，其他快捷键可以单独调整。

![拾帧快捷键设置，支持单键预设、直接录入和逐项停用](docs/settings.png)

单键在其他程序中也有效，请避开日常使用的按键。如果 Print Screen 调出了系统截图，可改用 F 键，也可自行检查 Windows「设置 → 辅助功能 → 键盘」里的 Print Screen 开关。拾帧不会修改 Windows 设置。[微软的键盘设置说明](https://support.microsoft.com/en-us/accessibility/windows/make-your-mouse-keyboard-and-other-input-devices-easier-to-use)

### 快速整理本次截图

点缩略图右上角的 **×**，或将鼠标停在图片上按 **Delete**。多张图点「多选」后点「删除」，也可用 **Ctrl + A** 全选后按 **Delete**。最近一次删除后 10 秒内，点「撤销删除」或按 **Ctrl + Z** 可按批次恢复。新增记录、清空、关闭历史或退出都会结束撤销。已保存的文件、打开的贴图和系统剪贴板不受影响。

![每张缩略图右上角可直接移除，列表标题旁可撤销](docs/gallery-undo.png)

## 响应速度

首页的控件模板和插图随程序一起构建。启动时同时准备绘图引擎和首页。按快捷键后，抓取画面和查找可吸附的窗口边界同时进行。框选不必等待窗口吸附。选区工具栏在首帧显示后准备。拖动时保留底图，只更新遮罩、边线和尺寸，松手以最终位置为准。新增一张截图时会复用已有的历史卡片。

查看[离屏计时和实测范围](docs/Testing.md)。实际体验还取决于显示器分辨率、系统抓屏与电脑负载。

## 保存、遮挡和恢复

- 发图和留档一次完成。在编辑器或成图预览按 **Ctrl + Shift + S**，也可按住 Shift 点「保存」。先保存 PNG，再复制同一份图。取消保存会回到编辑，不会改动剪贴板。
- 实色遮挡覆盖的像素不再参与相邻马赛克取样。重要内容仍建议直接画实色遮挡，用 F 放大核对。
- 长截图可以拖动缩略图检查任意位置。关闭未导出的长截图、拼图和裁剪结果时，可先保存或继续编辑。
- 录制前可选具体设备并试音，录制后能回放和裁剪。意外中断时可尝试从保存目录恢复已写入的 MP4 片段。

## 录制带讲解的演示

1. 点「录屏 / GIF」框选，或用截图快捷键框选后按 G。先画好的箭头、文字等可以带入开场。**框选后先按 M 遮住固定位置的隐私，再按 G**。遮挡和马赛克会变成全程固定的黑块，不随窗口移动。
2. 选择 MP4，勾选要录的系统声音、麦克风，分别选择设备和调节音量。只有默认播放设备可用时，系统声音才会预先勾选，麦克风始终要主动勾选。点「试音 3 秒」后可点击「回放」，再次试音或调整音源会清掉旧样本。GIF 没有音轨。
3. 点「开始录制」，程序先以暂停状态检查所选音源，不采集声音。再用空白帧检查选定的编码器和保存位置，通过后倒计时 2 秒。录制中看电平条，点音源切换静音，点滑杆按钮调音量，点百分比恢复 100%。暂停会同时停下画面和声音。
4. 用「画笔」圈画，按 T 手动输入说明再点击画面。V 选择移动或双击改字，E 擦除，J 聚光强调一处或多处重点。点「操作」或右击画布回到下方程序。可在开始前勾选本次使用 Ctrl + Shift + F6 全局切换画笔。先前录下的帧保持原样。文字太长时会保留草稿，可点「适配文字」自动换行并缩小字号。
5. 点「停止」或按任一启用的全局截图热键。文件默认存到视频文件夹，可以提前更改。遇到同名文件不会覆盖。开启历史时可在主窗口点「定位录屏」。
6. 点主窗口「回放裁剪」打开刚录制的 MP4。按住 Shift 点击可另选文件。拖动两端，或按 I、O 设起止点。空格播放或暂停，左右键微调 0.1 秒，按住 Shift 每次调 1 秒。Ctrl + S 另存新片，原片保留。

![展开的录制工具栏和示例笔迹](docs/recording.png)

[录制设置](docs/record-setup.png) · [聚光效果](docs/spotlight.png) · [6.5 秒标注演示，声音轨为测试静音](docs/recorder-demo.mp4)

[小屏控制条](docs/record-narrow.png) · [高负载设置](docs/record-fast.png) · [回放与裁剪](docs/record-review.png)

### 中断后找回录屏

在原保存文件夹找 `Shizhen-*.partial.mp4`，从主窗口或托盘选择「恢复录屏」，再指定新文件名。只读取选中的文件，不自动搜索。成功后请检查画面、结尾和声音，再决定是否删除片段。最后一个分段可能没写完，过短或损坏严重的片段可能无法恢复。主动点取消并确认丢弃的录制会清理临时文件。GIF 没有这项恢复功能。

## 先试 30 秒

1. 在手册的「试试前后对比」里切换日落、标注和差异三组预览，用鼠标拖动分隔线。
2. 在桌面程序的主窗口点右下角「试用示例图」，按 A 画箭头，按 V 回去拖端点，按 Ctrl + S 存 PNG。
3. 按住 Shift 再点「试用示例图」，拖动分隔线。按 D 切换滑动对比和红色差异图。

[离线操作手册](Guide.html) · [设计与验收](DESIGN.md) · [与 PixPin 的功能对照](docs/PixPin.md) · [测试方法和限制](docs/Testing.md)

## 主要用法

| 默认按键 | 用途 |
| --- | --- |
| F1 | 进入选区编辑。拖动框选或点高亮窗口，Ctrl + A 选全部，D 输入尺寸，Alt + R 复用区域。 |
| Ctrl + Shift + F2 | 快取。松开鼠标即复制图片。 |
| Ctrl + Shift + F3 | 同区对比。已有屏幕截图时，直接重截其位置。未设基准时先框选一次。 |
| Ctrl + Shift + F4 | 框选后直接进入录制设置。MP4 适合讲解，GIF 适合无声短演示。 |
| Ctrl + Shift + F5 | 长截图。手动向下滚动，或先切换为向右，支持接缝预览和撤回最后一段。 |
| 主窗口 Ctrl + O / V / T | 打开文件、粘贴编辑、将剪贴板图片贴到屏幕。可以打开、粘贴或拖入多张图片做拼接。两张同尺寸图可直接对比。 |
| 编辑时 F | 检查最终裁剪结果。左右键逐处核对遮挡，马赛克可一键改实色。Esc 返回编辑。 |
| 编辑时 Ctrl + T / Ctrl + S | 贴图、保存 PNG。Enter 复制，Esc 逐级取消，问号键查看键位。 |
| 截图时 Alt + T | 在原位置以半透明方式叠放，让鼠标操作穿透贴图。用主窗口或托盘菜单恢复。 |
| 主窗口 Ctrl + C / S | 未进入多选时，复制或另存最近一张图。 |
| 截图时 L / G | 在选区开始长截图或配置录屏。长截图需先保存或撤销标注。 |

五项都支持 F1 至 F11、F13 至 F24、Print Screen、Insert、Pause、Scroll Lock 单键。组合键可以用 Ctrl、Alt、Shift 中的任意一个或多个，搭配功能键、字母、数字、小键盘、常用标点或导航键等。为保留日常输入，单独的字母数字、Ctrl + C / V / X / Z 和 Alt + F4 不可选。F12 和 Win 组合留给系统。[Windows 热键注册说明](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-registerhotkey)

Esc 取消录入，Delete 停用，点「默认按键」恢复五组。升级时，旧版已启用的「截取屏幕」改用 F1，已停用的仍停用，其他按键和隐私开关保留。早期三项偏好中的录屏和长截图默认停用。新版保存后支持再次自定义主键。旧版无法识别新版保存的偏好，回退版本时需要重新设置。

主窗口按 Esc 先退出多选，普通状态下与「×」和 Alt + F4 一样收起到托盘。托盘暂不可用时保留任务栏入口，后台会继续重试。

![按 F1 框选后，工具栏优先在选区右下方显示](docs/selection.png)

- 支持矩形、椭圆、箭头、直线、画笔、荧光笔、聚光、文字、步骤编号、马赛克与实色遮挡。E 拖过标注可一次擦除多笔，跳过实色遮挡和马赛克。点圆点选线宽，用中括号或 Ctrl 加滚轮微调。V 可跨工具选择标注，Ctrl + D 复制，Delete 删除，Ctrl + Z / Y 撤销和重做。
- 支持放大取色、方向键按像素微调、1/3/5/10 秒延时。点按空格显隐工具栏，拖左端六个点移动，双击归位。文件编辑器可以缩放、按住空格拖动平移和重新裁剪。
- 在历史中用「多选」或 Ctrl 加单击，按点击顺序挑图拼接。Ctrl + A 从早到晚全选，选两张同尺寸的图可直接对比。拼图左栏支持 Ctrl 加上下方向键排序。
- 有「可改标注」标签的记录能跨次修改箭头、文字等对象。点开调整后再次确认即可保留一份新版本。点缩略图上的「×」可移除单张，右键菜单仍可使用。贴图支持置顶、缩放、透明度、穿透和找回刚关闭的一张。
- 贴图用 F 看全图，双击恢复原始像素，滚轮围绕指针缩放，Ctrl 加滚轮调透明度。Shift 加滚轮、中键或方向键可以平移。按 X 穿透鼠标，主窗口和托盘可恢复操作。
- 同区对比默认使用最近一次确认的屏幕选区。D 查看变化像素，F 聚焦变化位置，多处变化可按左右方向键逐处核对，滚轮缩放。导出完整尺寸的图像。
- 长截图时每次手动慢滚少于半屏，尽量保留编号等可区分内容。展开「预览」，拖动左侧缩略图检查细节，双击返回最近接缝。接错可撤回上一段并暂停。末段不确定时先暂停确认，继续滚动可重试，再按完成只保留已确认部分。[拼接预览](docs/scroll-preview.png) · [检查局部](docs/scroll-inspect.png) · [重复订单表样例](docs/order-join.png) · [长图结果](docs/scroll-example.png)

在编辑时按 F 或点击尺寸旁的「预览」，复制和保存时使用同一份完整裁剪结果。放大只改变查看范围。棋盘格表示透明。左右键按绘制顺序定位遮挡，不会检查漏掉的内容。预览时点「改实色」可以将本次选区内的马赛克一起改为实色遮挡，回到编辑器后可撤销。

![分享前核对虚构订单的两处实色遮挡](docs/check-ready.png)

![用自带样图练习前后对比](docs/compare.png)

## 运行环境

- 目标为 Windows 10/11 x64，建议 Windows 11，需 .NET Framework 4.8 或更高兼容版本。测试覆盖本机环境，不代表所有设备兼容。
- 普通截图不依赖 FFmpeg。录制、恢复和选段导出调用本机 PATH 绝对目录中的 `ffmpeg.exe`。包内不含 FFmpeg，请使用可信的完整版本。录制需要 AVI 输入，MP4 建议有 libx264，有声音轨还需要 AAC，GIF 需要 palettegen 和 paletteuse。回放依赖 Windows 媒体组件。选段导出使用 libx264 重新编码，以选定帧率输出 MP4，保留首条音轨的声音。播放静音只影响预览。
- 录屏画笔依赖 Windows 10 2004 及以上的窗口捕获排除支持。若系统无法隐藏控制条，需在选区外留出空间，实时画笔也会停用。MP4 目标 24、30 或 60 帧/秒。默认 30，选区达到 600 万像素时默认 24。GIF 目标 12 帧/秒。
- 高负载下会延长上一幅已遮挡画面的显示时间，记录实际采样帧数和未更新画面的时间占比。过载可能提前结束。选区达到 600 万像素且本机 FFmpeg 列出了 NVIDIA NVENC 时，默认优先试显卡。实际试编码失败会尝试软件编码。4K 录制两张采集缓冲区约 63 MiB，高负载路径另有一张约 12 MiB 的 I420 缓冲区，不含编码器和图层。
- 读取 PNG、JPEG、BMP、GIF、TIFF 等系统支持的图片。JPEG 与 TIFF 文件按方向标记校正旋转和镜像，处理后不保留原始元数据。多帧图片仅读取第一帧。静态图输出为 PNG。单边最多 32,767 像素，总量最多 6,400 万像素，拼图单次最多 24 张。大图须留足内存。

## 隐私与保存

选区编辑时会临时冻结桌面画面，确定后只保留选区内的内容。截图和历史不会自动保存为项目文件。录制在所选目录使用临时文件，正常完成后改为目标名。意外退出可能留下临时文件。

- 系统声音来自选中的播放设备，可能包含其他程序和通知。麦克风需要系统允许桌面应用访问。建议戴耳机并确认参与者同意录音。切换 Windows 默认设备不会更改已经选中的设备，设备断开会提示。试音仅在点击后启动，试音样本保存在内存，关闭设置时清除。
- 两路声音会混合为单条 48 kHz 双声道 AAC 音轨。未选择的设备不启动。音视频从内存送入编码器，不写单独的原始录音文件。关闭历史时不保留录屏路径，已导出文件仍在用户选择的目录。历史开启时仅在内存中保留最近一次录制的定位入口，清空记录后移除。
- 最近图片只存内存，最多 12 张，合计超过 3,200 万像素时从最旧开始淘汰，至少保留最新一张。对比基准、刚关闭的贴图和正在显示的贴图独立存在。退出清空本次记录。
- 对于不超过 1,600 万像素且标注都在框内的普通记录，会保留裁剪后的底图和标注以便再改，底图也计入上述像素限额。含马赛克或实色遮挡的记录只留合成结果，无法从这条记录撤掉遮挡。早先未打码的记录、贴图、剪贴板和原文件仍需分别处理。从磁盘打开的 PNG 不包含可编辑图层。
- 可以关闭历史。主动发起同区对比时仍需保留一张基准。清空记录不会移除系统剪贴板、已保存文件或当前显示的贴图。
- 只有点「保存并应用」时，才会写入按键与两个开关，默认位置为 `%LOCALAPPDATA%\Shizhen\settings-v1.txt`。若没有用户配置，但程序目录下已有 `Shizhen\settings-v1.txt`，则沿用这份本地设置。「仅本次应用」不写文件。已有偏好时可点「不再记住…」并确认移除。
- 马赛克可能保留可辨特征，隐私内容请选 M 实色遮挡并在导出前复核。同区对比沿用旧遮挡位置，内容移动后可能暴露新位置。录屏的黑块覆盖固定位置，清空笔迹不会移除它。长截图会重抓屏幕，需在拼接后遮挡。
- 粘贴时优先使用剪贴板中的图片数据。没有图片数据时可接受资源管理器复制的图片文件列表。仅接受带盘符的完整图片路径，不会把普通文字当作路径打开。
- 程序不发起网络请求，不安装键鼠钩子，不轮询剪贴板，不设置开机启动。快捷键由 Windows 注册。剪贴板只在操作触发时访问。录屏的「指针」选项默认开启，仅在录制时查询当前光标并在选区内绘制。系统剪贴板、系统最近文件及用户选定的同步目录由 Windows 或其他软件管理。

## 从源码构建

项目使用系统的 .NET Framework 编译器和 WPF 程序集，无需下载 NuGet 包。在包含本文件的目录打开 Windows 命令提示符，执行下列命令即可构建并测试，无需执行 PowerShell 脚本。

```bat
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" Shizhen.proj /nologo /t:Test
```

如果已有允许本地脚本的 64 位 PowerShell 7，也可用以下入口调用同一个 MSBuild 项目。

```powershell
.\build.ps1 -Test
```

`Shizhen.proj` 使用 .NET Framework 自带的 WPF 构建任务预编译控件模板，生成图标、首页插画及 EXE。可用 `build.ps1 -Response` 测试启动和框选，用 `build.ps1 -Video` 验证合成音视频，用 `build.ps1 -Benchmark` 查看其他基准。`package.ps1` 会先构建并测试，更新使用合成图生成的界面预览，再写入 `release`。可选的系统测试见 [验证说明](docs/Testing.md)。

```powershell
.\package.ps1
.\tools\Verify.ps1
```

如果旧版正在运行，给上面两条命令都加上 `-Versioned`，改用独立目录 `release\Shizhen-0.6.2\`，保留原来正在使用的 `release\Shizhen.exe`。

## 源码入口

| 目录或文件 | 职责 |
|---|---|
| `src/Program.cs`、`Home*.cs`、`TrayIcon.cs`、`Options*.cs`、`Hotkeys.cs` | 单实例、后台启动、主窗口、托盘、全局按键、偏好和会话历史 |
| `src/Editor.cs`、`Board.cs`、`SelectionLayer.cs`、`Annotations.cs`、`Layout.cs` | 选区、交互、标注模型、手柄、撤销和工具栏位置 |
| `src/Local.cs`、`Photos.cs`、`Pin.cs`、`Reference.cs`、`Montage.cs` | 屏幕像素、合成、导出、贴图、对比和拼图 |
| `src/LongShot.cs`、`CaptureStrip.cs` | 滚动拼接、采集与暂停 |
| `src/RecordDialog.cs`、`RecordTools.cs`、`InkLayer.cs` | 录制设置、实时工具和笔迹合成 |
| `src/AudioInput.cs`、`SoundMix.cs`、`SoundTrial.cs` | WASAPI、设备选择、混音和录前试音 |
| `src/FrameTimer.cs`、`AviFeed.cs`、`EncoderInfo.cs`、`Movie.cs`、`Playback.cs` | 采样节奏、音视频传输、编码检查、恢复、回放和裁剪 |
| `src/UI.cs`、`Controls.xaml`、`Scenery.cs`、`tools/Icon.cs` | 自绘图标、控件外观、内置山景与 EXE 图标 |
| `tests` | 合成图、交互、渲染、文件及系统集成测试 |

## English

**Simple. Focused.**

Shizhen is a free, open-source screenshot tool and screen recorder for Windows 10/11 x64. The interface is in Simplified Chinese. No ads, bundled software or sign-in. Processing stays on your PC.

[Download v0.6.2](https://github.com/zxw219/Shizhen/releases/download/v0.6.2/Shizhen-0.6.2-windows-x64.zip) · [Demo](https://zxw219.github.io/Shizhen/en.html) · [Checksums](https://github.com/zxw219/Shizhen/releases/tag/v0.6.2) · [MIT license](LICENSE)

Extract the ZIP and run `Shizhen.exe`. The portable build is unsigned and requires .NET Framework 4.8.

- **Capture.** Press **F1**, select an area and press **A** to draw an arrow. Press **Enter** to copy, then **Ctrl + V** to paste.
- **Compare.** Press **Ctrl + Shift + F3** to recapture the same area. Drag the divider or press **D** to highlight changed pixels.
- **Pin or scroll.** Press **Ctrl + T** in the editor to pin a screenshot on top. Use **Ctrl + Shift + F5** to capture a scrolling page or a wide table.
- **Record.** Press **G** in a selection to record with live annotations. MP4 can mix system audio and a microphone. GIF is silent. Recording and trimming require [FFmpeg](https://ffmpeg.org/download.html) on your PATH.

## 许可

拾帧的原创代码、图标和内置样图按 [MIT 许可](LICENSE) 提供。再分发时请保留版权和许可声明。系统组件与用户自行安装的 FFmpeg 由各自权利人许可。项目独立实现，未使用 PixPin 的源代码、二进制、图标、图片或账号服务，亦无官方关联。
