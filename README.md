<div align="center">

# 清笺 SheerNote

**一张贴在桌面上的液态玻璃便签 —— 今日计划、随手记、日历，一窗搞定。**

<p>
<img alt="platform" src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4?logo=windows&logoColor=white">
<img alt="dotnet" src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white">
<img alt="ui" src="https://img.shields.io/badge/UI-WPF%20%E5%85%A8%E8%87%AA%E7%BB%98-6E4AFF">
<img alt="version" src="https://img.shields.io/badge/version-4.2.3-2ea44f">
<img alt="license" src="https://img.shields.io/badge/license-MIT-blue">
</p>

[功能](#功能) · [截图](#界面) · [下载哪个版本](#下载哪个版本独立版--精简版) · [快捷键](#快捷键) · [从源码构建](#从源码构建) · [常见问题](#常见问题)

</div>

---

## 这是什么

清笺（SheerNote）是一款 Windows 桌面**计划 / 随手记**小工具。窗口不是普通的方框，而是一块**会透出壁纸的液态玻璃**：背景实时取样桌面，按你设定的通透度与模糊半径重新绘制，深浅两套主题一键切换，也可以换成不透壁纸的彩色亚克力板。

它只做一件事——把「今天要做什么」贴在你眼前，不占地方、不抢焦点、不逼你打开一个网页。

- **单文件、免安装**：解压双击就能用，没有安装向导、不写注册表（除开机自启选项）
- **数据在自己手上**：默认存在程序旁边的 `data` 文件夹，绿色便携，直接拷走就能换电脑
- **全自绘界面**：没有系统标题栏、没有原生滚动条，所有圆角、描边、投影、动效都是画出来的
- **纯本地**：不联网、不上传、无账号

## 功能

### 今日计划
- 日历视图 + 当日计划列表，标题栏年月可直接点选跳转，月份无限循环、支持滚轮与上下拖动跟手选择
- 底部常驻「添加计划」输入行：粘一条、回车即成；`Shift + Enter` 换行
- 点圆圈勾选完成，已完成自动沉到底部；`Ctrl + Z` 随时撤销上一步
- 计划可拖动排序，拖到垃圾桶即删除（进回收站，不是真删）

### 颜色与重点标记
- 每行行尾三枚小图标：**颜色标记 · 重点标记 · 垃圾桶**，鼠标移上去才浮出，平时不打扰
- 颜色标记 8 色（外加「无颜色」），色板从色点正下方展开
- 重点标记是一枚小圆点：标上就变红，并自动滑到行尾最后一位；鼠标回到行上，它再滑回两枚图标中间
- 顺延：昨天没做完的计划，第二天自动带到今天（可在设置里关掉）

### 编组与多选
- 四个固定组：默认组 / 工作 / 生活 / 学习，可自定义重命名，可折叠
- 组多了向左拖动翻页，不会把后面的组藏起来
- `Ctrl + 点击` 逐条加减选中、`Shift + 点击` 连选一片，与资源管理器习惯一致
- 选中后 `Space` 切完成、`Delete` 移入回收站、`Ctrl + A` 全选

### 随手记
- 独立的随手记窗口，`Ctrl + Alt + M` 全局开合（被占用时自动退回 `Ctrl + Shift + F9`）
- `Ctrl + Shift + V` 按行批量粘贴，一次贴进十几条
- 查找窗口里可改日期、可搜索、可恢复回收站

### 资料库
- 四个页签：**查找 / 回收站 / 数据与备份 / 撤销**
- 回收站里的条目点一下就回到原位置
- 数据与备份页可导出、导入整份数据，也能看到当前版本号

### 外观
- **液态玻璃**：深浅两套主题，通透度 0–100%、模糊半径 0–48 px 可调，玻璃背后实时取样壁纸
- **亚克力板**：白 / 黑 / 红 / 绿 / 蓝 / 黄 / 紫七色（可自定义取色），阶梯通透度，**不透壁纸**
- 面板、日期卡、设置页、色板全部同一套材质，换主题时整体跟着变
- 动效三档：完整 / 精简 / 关闭
- 计划管理面板可无级缩放，元素等比跟随
- 窗口可拉边改尺寸、置顶、锁定、收起成一条

## 界面

<p align="center">
  <img src="shot-main.png" alt="清笺主窗 · 液态玻璃深色" width="330">
</p>

<p align="center"><sub>深色液态玻璃：日历 + 今日计划 + 底部随手记入口。计划按「工作 / 生活 / 学习」分组，行尾三枚动作（颜色 · 重点 · 删除），重点项标红点。</sub></p>

**一套窗口，四种材质**（同一份数据，只换材质）

![四种材质对比](shot-materials.png)

从左到右：液态玻璃浅色 / 液态玻璃深色 / 亚克力板蓝 / 亚克力板红。玻璃背后实时取样壁纸，越通透越"透"；亚克力板是实底，七色可选、不透壁纸。

<p align="center">
  <img src="shot-settings.png" alt="设置面板" width="320">
</p>

<p align="center"><sub>设置面板：材质（液态玻璃 / 亚克力板）、通透度、模糊半径、拖动卡片幅度、动效、面板透明度，全部实时生效。</sub></p>

<p align="center">
  <img src="shot-library.png" alt="资料库 · 查找页" width="320">
</p>

<p align="center"><sub>资料库「查找」页：查找 / 回收站 / 数据与备份 / 撤销 四个页签，可按关键字与颜色筛，行尾 × 移入回收站。</sub></p>

> 截图为 4.2.3 演示数据。深浅色切换、通透度、模糊半径、拖动卡片幅度、面板透明度都在设置里实时可调；资料库可按关键字 / 重点 / 颜色筛，并支持搜索、回收站与 JSON 备份。

## 下载哪个版本（独立版 / 精简版）

到 [Releases](../../releases/latest) 下载最新的 `4.2.3`，两个包**功能完全一致**，区别只在是否自带 .NET 运行时：

- **独立版** → [`SheerNote-4.2.3-portable-x64.zip`](../../releases/download/v4.2.3/SheerNote-4.2.3-portable-x64.zip)（≈ 61 MB）
- **精简版** → [`SheerNote-4.2.3-lite-x64.zip`](../../releases/download/v4.2.3/SheerNote-4.2.3-lite-x64.zip)（≈ 0.5 MB）

| | 独立版 | 精简版 |
|---|---|---|
| 压缩包大小 | ≈ 61 MB | ≈ 0.5 MB |
| 压缩包内容 | `SheerNote.exe` + 5 个原生 dll + 使用说明 | `SheerNote.exe` + 使用说明 |
| 需要装 .NET 吗 | **不需要**，解压双击即用 | **需要** [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0) |
| 适合 | 换电脑、发给别人、U 盘带走、没装过开发环境的机器 | 自己的常用机器，占地方小、升级换包快 |

**一句话**：独立版是「自带行李」的完整包，精简版是「借宿主机的 .NET」的轻装包。

### 安装

1. 下载对应的 zip，解压到任意文件夹（不要只把 exe 拖出来，独立版需要旁边的 dll）
2. 双击 `SheerNote.exe`
3. 首次运行会在**程序旁边**生成 `data` 目录存数据；如果程序放在 `C:\Program Files` 这类不可写位置，会自动退回 `%APPDATA%\local.shanlan.glass`

> 绿色便携：整个文件夹拷到别的电脑照样能用（连同 `data` 一起拷即带走全部计划与随手记）。

## 快捷键

| 快捷键 | 作用 |
|---|---|
| `Ctrl + Alt + M` | 全局开合随手记（被占用时退回 `Ctrl + Shift + F9`） |
| `Ctrl + F` | 打开资料库（查找 / 回收站 / 备份） |
| `Ctrl + N` | 有记录时随时聚焦底部输入框 |
| `Ctrl + S` | 手动保存 |
| `Ctrl + Z` | 撤销上一步 |
| `Ctrl + A` | 选中当前日全部可见条目 |
| `Space` | 勾选 / 取消选中的条目 |
| `Delete` | 选中条目移入回收站 |
| `↑` `↓` | 在条目间移动焦点 |
| `Enter` | 提交输入 |
| `Shift + Enter` | 输入框内换行 |
| `Ctrl + Shift + V` | 随手记里按行批量粘贴 |
| `Ctrl + D` | 调整选中记录的日期 |
| `Ctrl + M` | 开合随手记（窗口内） |

## 从源码构建

环境：Windows 10/11 + [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

```powershell
# 独立版（自带运行时，约 66 MB 单文件）
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o publish

# 精简版（依赖已装的 .NET 10 桌面运行时，约 1 MB）
dotnet publish -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true -o publish_lite
```

产物在 `publish\SheerNote.exe` / `publish_lite\SheerNote.exe`。

> 精简版**不要**加 `EnableCompressionInSingleFile`，否则会报 NETSDK1176。

## 项目结构

```
SheerNote.csproj      工程文件（net10.0-windows / WPF）
Program.cs            入口、单实例、托盘、全局热键、30s 跨天定时器
PlannerWindow.cs      主窗：日历 + 今日计划 + 标题栏
NoteList.cs           计划列表：行、编组、多选、行尾图标、色板、拖动
MarkWindow.cs         重点标记 / 编辑浮层
MemoWindow.cs         随手记窗口
LibraryWindow.cs      资料库（查找 / 回收站 / 数据与备份 / 撤销）
SettingsPanel.cs      设置面板（材质、通透度、模糊、动效）
Glass.cs              液态玻璃 / 亚克力绘制与壁纸取样
UI.cs Widgets.cs      自绘控件与小部件
Store.cs Journal.cs   数据持久化与撤销栈
Native.cs              Win32 互操作（无边框、拖拽、热键、壁纸）
```

## 常见问题

**Q：双击没反应？**
A：先看精简版是否缺 .NET 10 桌面运行时（会弹提示）；若已有运行时仍无窗口，程序已有一份实例在跑——它是单实例的，去任务栏托盘找。

**Q：计划/随手记没保存？**
A：写盘是 320 ms 防抖的，关窗口或退出会强制落盘。想看数据在哪，设置旁边的资料库「数据与备份」页会显示路径。

**Q：能改成不透壁纸的纯色吗？**
A：能。设置里切到「亚克力板」，选白/黑/红/绿/蓝/黄/紫任意一色，或用自定义取色。

**Q：支持多显示器 / 高 DPI 吗？**
A：支持。窗口位置会记住，主屏拔掉后会自动归位到可见区域。

**Q：数据格式是什么？**
A：纯 JSON（`data\notes.json` 等），可直接备份、可手工编辑、可跨版本互读。

## 反馈

有 bug 或想法，欢迎开 [Issue](../../issues)，附上系统版本、清笺版本、以及复现步骤。崩溃日志在 `%TEMP%\sheernote_crash.log`，贴上来最快定位。

## License

[MIT](LICENSE) © 2026 清笺 SheerNote

随便用、随便改、随便商用，保留版权声明即可。
