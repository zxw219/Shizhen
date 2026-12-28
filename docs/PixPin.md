# PixPin 能做什么，拾帧做到了哪一步

此前整理时核对的 PixPin Windows 版本为 **3.7.4.8**。下表按使用场景整理 [PixPin 官方手册](https://pixpin.com/zh-hans/docs/getting-started/about-pixpin)、[功能页](https://pixpin.com/zh-hans/features/) 与 [版本记录](https://pixpin.com/zh-hans/changelog/summary/)。在线手册会随版本变化，也会提及测试版。文档里出现某项功能，不表示这台电脑已开通该权益。右栏对应独立项目拾帧 0.6.0。

## 截图、贴图和输入

| 场景 | PixPin 的做法和入口 | 拾帧现状 |
|---|---|---|
| 发起截图 | [基础截图](https://pixpin.com/zh-hans/docs/screenshot/basics)支持全局按键、托盘、鼠标组合与悬浮入口。默认 Ctrl+1 可从桌面启动。 | 按 F1 框选，松手标注，回车复制。也能从托盘和主窗口发起。没有常驻悬浮球或全局鼠标钩子。 |
| 选区 | 悬停选择窗口或控件，可在控件与窗口间切换。支持全屏、框选、不规则轮廓、多窗口、延时、刷新画面、像素微调和复用区域。 | 支持可见窗口边框吸附、滚轮切换重叠窗口、矩形、全屏、定长宽、常用比例、边缘微调、延时、复用。没有控件检测和自由轮廓。 |
| 取色 | [取色](https://pixpin.com/zh-hans/docs/screenshot/basics)可配合放大查看像素。 | Alt 放大、显示坐标，C 或取色工具复制 HEX。 |
| 滚动画面 | [长截图](https://pixpin.com/zh-hans/docs/screenshot/long-screenshot)可纵向或横向滚动、自动滚动、查看拼接结果及重截。 | 手动向下或向右滚动，自动找重叠。拖动缩略图检查原始像素，双击返回接缝。可以撤回最后一段。有歧义时保留已确认的部分。 |
| 参考贴图 | [贴图](https://pixpin.com/zh-hans/features/pin/)默认用 Ctrl+2。可贴图片、文字、色值、动图、文件或公式，调整位置、大小、透明度、穿透和文字选择。手册另有窗口内容联动说明，具体取决于平台与版本。 | 静态图片可置顶、缩放、调透明度、穿透、保存和再编辑。屏幕截图可原位半透明叠放。 |
| 整理与找回 | [贴图分组](https://pixpin.com/zh-hans/docs/pin/groups)和历史记录可组织或找回旧内容。 | 当前会话最多 12 张最近图片，用 ×、Delete 或多选删除，10 秒内可撤销，也可清空或停用。最近关闭的一张贴图可恢复。 |
| 拼接图片 | [拼图](https://pixpin.com/zh-hans/docs/more-features/stitching)可接收截图、贴图等来源。 | 按点击顺序多选历史图，也能打开、粘贴或拖入多张图片文件。可调方向、间距和顺序，再进入编辑。选两张同尺寸图还可以滑动对比。 |

## 标注和录制

| 场景 | PixPin 的做法和入口 | 拾帧现状 |
|---|---|---|
| 圈点与说明 | [标注基础](https://pixpin.com/zh-hans/docs/annotation/basics)包括图形、箭头、线、笔刷、高亮、文字、编号与遮挡，还可聚光、放大局部、加水印、调整标注和工具栏。 | 矩形、椭圆、箭头、直线、画笔、荧光笔、文字、编号、马赛克、实色遮挡。用 V 选不同种类的标注，可复制、移动、删除、撤销和重做。E 拖动擦除多笔，J 可同时对多处聚光。长文字可适配选区。按 Ctrl + Shift + S 保存并复制。当前没有水印和局部放大标注。 |
| 保护隐私 | [功能页](https://pixpin.com/zh-hans/features/)介绍了隐私打码和同类信息处理。 | 支持手动实色遮挡和马赛克。二者重叠时先盖住原像素再取样。F 预览可逐处检查遮挡、把全部可编辑的马赛克改成实色。录制前可预设全程固定的黑块。分享前请逐处核对敏感内容。 |
| 复制原文 | [PixPin](https://pixpin.com/zh-hans/docs/getting-started/about-pixpin)可从图片复制文字、在贴图上划选文字及读取二维码。 | 不提供。 |
| 演示录制 | [录屏](https://pixpin.com/zh-hans/docs/screenshot/screen-recording)支持录制选区、声音、回放、调速及视频或动图导出。部分后期和叠加功能需会员。 | 用本机 FFmpeg 录制 MP4，可选系统声音、麦克风或双路混音。MP4 可选 24、30 或 60 帧/秒，可指定设备，试音 3 秒并回放，单独调节两路音量。MP4 和无声 GIF 支持实时画笔、箭头、可修改的文字、编号、聚光、移动、擦除、暂停和撤销。MP4 支持回放、裁剪另存和中断片段恢复。未实现摄像头、按键展示和 WebP 导出。 |
| 重复操作 | [快捷键与动作](https://pixpin.com/zh-hans/docs/settings/shortcuts-actions)及 [脚本](https://pixpin.com/zh-hans/docs/settings/script)串联操作，支持自定义动作与命令行。 | 五个全局动作可录入、交换或停用，支持 F1、Print Screen 等单键，Ctrl、Alt、Shift 可自由搭配。录制时可临时启用切换画笔的热键。应用不执行用户脚本，也没有远程控制端口。 |

## 会员项目

据 [PixPin 会员页](https://pixpin.com/zh-hans/pro/) 和 [会员手册](https://pixpin.com/zh-hans/docs/getting-started/membership)，普通截图、长截图、贴图、常用标注、录制及图片文字复制都有免费入口。会员增加图片翻译及对照、文档还原与导出、电子表格、数学公式转 LaTeX、录制剪辑、长截图自动裁剪和智能擦除等能力。[官方功能页](https://pixpin.com/zh-hans/features/)还列有键鼠操作演示、摄像头画中画、PDF 输出和配置同步等会员项目。实际开放范围以对应版本和账号为准。

拾帧没有付费层，也没有接入上述会员服务。它把重点放在三件事上。松开鼠标就能复制，同一位置可以看前后变化，贴图可以原位穿透。是否更顺手，可以用 [设计验收表](../DESIGN.md) 中的任务在两款程序里各做一次。

PixPin 名称用于标明比较对象。拾帧不依赖 PixPin，无需读取其安装目录、账号或历史记录。
