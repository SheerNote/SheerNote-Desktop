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

[长什么样](#长什么样) · [功能图解](#功能图解) · [下载哪个版本](#下载哪个版本独立版--精简版) · [快捷键](#快捷键) · [从源码构建](#从源码构建) · [常见问题](#常见问题)

</div>

---

## 这是什么

清笺（SheerNote）是一款 Windows 桌面**计划 / 随手记**小工具。窗口不是普通的方框，而是一块**会透出壁纸的液态玻璃**：背景实时取样桌面，按你设定的通透度与模糊半径重新绘制，深浅两套主题一键切换，也可以换成不透壁纸的彩色亚克力板。

它只做一件事——把「今天要做什么」贴在你眼前，不占地方、不抢焦点、不逼你打开一个网页。

- **单文件、免安装**：解压双击就能用，没有安装向导、不写注册表（除开机自启选项）
- **数据在自己手上**：默认存在程序旁边的 `SheerNoteData` 文件夹，绿色便携，直接拷走就能换电脑
- **全自绘界面**：没有系统标题栏、没有原生滚动条，所有圆角、描边、投影、动效都是画出来的
- **纯本地**：不联网、不上传、无账号

## 长什么样

<p align="center">
  <img src="https://raw.githubusercontent.com/2725246639-cmd/SheerNote-Desktop/main/shot-hero.png" alt="清笺 · 液态玻璃 深色 / 浅色" width="920">
</p>

<p align="center"><sub>同一份数据、同一张壁纸，只换主题：左深右浅。玻璃背后实时取样桌面，透出来的就是你自己那张壁纸；圆角、发丝描边、柔光全是画出来的，没有系统标题栏。</sub></p>

> 下面所有截图都用同一份演示数据、同一张壁纸，只换材质与面板——方便对比。

## 功能图解

### 1 · 日历与今日计划

一屏之内：上面是月历，下面是当天的计划清单。

- **年月可直接点选**：点标题里的「2026年」「12月」就地跳到年 / 月选择，月份无限循环，滚轮或上下拖动都能跟手挑
- **今天按钮**：任何时候一键回到当月今天
- **折叠日历**：标题右侧的箭头一下把月历收起 —— 标题变成「12月31日 周四」，`今天 / ‹ ›` 仍在，整块空间让给计划清单；再点一下按原样展开（收放是连续缩放 + 淡入，不是硬切）
- **计划清单**：底部常驻「添加计划」输入行，回车即成一条，`Shift + Enter` 换行；已完成自动沉到底部
- **勾选即完成**：点行首圆圈打勾，右侧 `1/4` 进度环同步变化
- **拖动排序**：按住一条计划上下拖动，被拎起来的那张会变成一张更透的亚克力卡跟手移动；拖到行尾垃圾桶即删除（进回收站，不是真删）
- **顺延**：昨天没做完的，第二天自动带到今天（设置里可关）

<p align="center">
  <img src="https://raw.githubusercontent.com/2725246639-cmd/SheerNote-Desktop/main/shot-window.png" alt="日历与今日计划" width="330">
</p>

<p align="center"><sub>月历 + 今日计划。未分组与「工作 / 生活 / 学习」三个编组各自带 `已完成/总数` 计数，编组可折叠。</sub></p>

<p align="center">
  <img src="https://raw.githubusercontent.com/2725246639-cmd/SheerNote-Desktop/main/shot-fold.png" alt="收起日历" width="330">
</p>

<p align="center"><sub>收起日历之后：月历整体让位，标题收成「12月31日 周四」，计划清单拿到整窗的高度。</sub></p>

### 2 · 编组、颜色、重点、删除

计划多起来之后，靠这三样东西分层：

- **编组**：默认组 + 工作 / 生活 / 学习，可自定义重命名；组头右侧显示 `0/2` 这样的完成比，点组名折叠整组；组多了向左拖动翻页，不会把后面的组藏起来
- **行尾三枚动作**：颜色标记 · 重点标记 · 垃圾桶，鼠标移到行上才浮出，平时不打扰；三枚图标同一水平线居中，悬停都有统一的浮起反馈
- **颜色标记**：8 色 + 无颜色，色板从色点正下方展开、跟着行一起走材质；标了色的整行会染上一层很淡的同色底（上图「周三例会议程确认」那行）
- **重点标记**：一枚小圆点，标上就变红，并自动滑到行尾最后一位；鼠标回到行上，它再滑回两枚图标中间
- **删除**：进回收站，可在资料库里捞回来

右键任意一条计划，就地弹出「计划管理」小窗：改内容、点颜色、换编组都在这一块里完成，贴着鼠标出现、点外面即收，不占列表。

<p align="center">
  <img src="https://raw.githubusercontent.com/2725246639-cmd/SheerNote-Desktop/main/shot-menu.png" alt="右键计划 · 计划管理面板" width="560">
</p>

<p align="center"><sub>右键「整理季度复盘要点」弹出的计划管理面板：计划内容可直接改，下面一排 8 色标记，再下面是编组胶囊（默认组 / 工作 / 生活），改完点外面收起。</sub></p>

### 3 · 随手记

和计划分开的另一块玻璃，专门接住那些「先记一下」的念头。

- 独立的随手记窗口，`Ctrl + Alt + M` 全局开合（被占用时自动退回 `Ctrl + Shift + F9`）
- 标题后面直接显示 `0/3` 条数，点标题可收起成一条
- `Ctrl + Shift + V` 按行批量粘贴，一次贴进十几条
- 自带查找、锁定、置顶、关闭四枚图标，与主窗同一套交互
- 随手记名称可自定义（设置里改），比如换成「灵感」「摘抄」

<p align="center">
  <img src="https://raw.githubusercontent.com/2725246639-cmd/SheerNote-Desktop/main/shot-memo.png" alt="随手记窗口" width="360">
</p>

<p align="center"><sub>随手记窗口：一条一行、自动折行，底部常驻「＋ 记一条…」输入行。</sub></p>

### 4 · 两套材质：液态玻璃 / 亚克力板

设置里那一排不是「给玻璃叠色」，而是**换材质**，两套逻辑互不串味：

- **液态玻璃**：深 / 浅两套主题，通透度 0–100%、模糊半径 0–48 px 可调；玻璃背后实时取样壁纸，通透度拉到 100% 就几乎只剩壁纸本身
- **亚克力板**：白 / 黑 / 红 / 绿 / 蓝 / 黄 / 紫七色 + 自定义取色，阶梯通透度，**实底磨砂、不透壁纸**

<p align="center">
  <img src="https://raw.githubusercontent.com/2725246639-cmd/SheerNote-Desktop/main/shot-colors.png" alt="亚克力板七色" width="900">
</p>

<p align="center"><sub>亚克力板七色一张看完：白 / 黑 / 红 / 绿 / 蓝 / 黄 / 紫。实底磨砂、不透壁纸，色阶由通透度阶梯控制；液态玻璃的深 / 浅两套见开头首图。</sub></p>

### 5 · 设置面板

设置本身就是一块同材质的小面板，浮在窗口上，改哪一项都是实时生效、不用确定。

- **材质**：一行切换深 / 浅玻璃，一排色点换亚克力，最右那枚是自定义取色
- **通透度**：玻璃读自己的通透度，亚克力读自己的，切来切去不互相覆盖
- **模糊半径**：0 就是完全不糊、壁纸纹理清清楚楚；往上加是毛玻璃
- **拖动卡片**：拖动排序时被拎起来那张卡的通透度，0 最实、100 最透
- **面板透明度**：设置、资料库这些浮层自己的透明度
- **固定在桌面底层**：贴在壁纸上、不进 Alt+Tab
- **昨日未完成计划自动顺延**：一键开合
- **动效**：完整 / 精简 / 关闭三档，低配机器可以关掉
- **随手记名称**：自定义那块玻璃叫什么
- **回收站与数据备份**：直接进资料库

<p align="center">
  <img src="https://raw.githubusercontent.com/2725246639-cmd/SheerNote-Desktop/main/shot-settings.png" alt="设置面板" width="360">
</p>

<p align="center"><sub>设置面板与主窗同材质同圆角：材质、通透度、模糊半径、拖动卡片、面板透明度、置底、顺延、动效、名称，一页全在。</sub></p>

### 6 · 资料库：查找 / 回收站 / 数据与备份 / 撤销

`Ctrl + F` 打开，四个页签：

- **查找**：按正文、编组名、日期搜；也可以只看重点、只看某个颜色；行尾 `×` 移入回收站
- **回收站**：删掉的计划与随手记都在，点一下就回到原来的日期与位置
- **数据与备份**：显示数据实际存放路径、最近写入时间；可「立即保存」「完整备份」「导出 Markdown」「恢复…」；每天首次启动自动备份，保留最近 14 份
- **撤销**：`Ctrl + Z` 的完整历史在这里，可以连着往回退

<p align="center">
  <img src="https://raw.githubusercontent.com/2725246639-cmd/SheerNote-Desktop/main/shot-library.png" alt="资料库 · 数据与备份" width="430">
</p>

<p align="center"><sub>资料库独立成窗、不叠在主窗上：「数据与备份」页显示数据实际存放路径与最近写入时间，下面是立即保存 / 完整备份 / 导出 Markdown / 恢复。</sub></p>

### 7 · 窗口与手感

- **无级缩放**：拉边改尺寸，所有元素等比跟随，字不会糊也不会挤
- **锁定 / 置顶 / 最小化 / 收起**：标题栏四枚图标，锁定后位置不会被拖跑
- **多选**：`Ctrl + 点击` 逐条加减、`Shift + 点击` 连选一片，和资源管理器习惯一致；选中后 `Space` 切完成、`Delete` 移回收站
- **撤销栈**：所有增删改都能 `Ctrl + Z` 撤回，跨会话也在
- **跨天**：程序里有个 30 秒的跨天定时器，过了零点自动翻页、顺延，不用重开
- **单实例**：同一份数据只允许一个进程，重复双击会把已有窗口叫到前面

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
3. 首次运行会在**程序旁边**生成 `SheerNoteData` 目录存数据；如果程序放在 `C:\Program Files` 这类不可写位置，会自动退回 `%APPDATA%\local.shanlan.glass`

> 绿色便携：整个文件夹拷到别的电脑照样能用（连同 `SheerNoteData` 一起拷即带走全部计划与随手记）。

## 快捷键

| 快捷键 | 作用 |
|---|---|
| `Ctrl + Alt + M` | 全局开合随手记（被占用时退回 `Ctrl + Shift + F9`） |
| `Ctrl + F` | 打开资料库（查找 / 回收站 / 备份 / 撤销） |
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
A：先看精简版是否缺 .NET 10 桌面运行时（会弹提示）；若已有运行时仍无窗口，程序可能已有一份实例在跑——它是单实例的，去任务栏托盘找。

**Q：计划/随手记没保存？**
A：写盘是 320 ms 防抖的，关窗口或退出会强制落盘。想看数据在哪，资料库「数据与备份」页会显示真实路径。

**Q：能改成不透壁纸的纯色吗？**
A：能。设置里切到亚克力板，选白/黑/红/绿/蓝/黄/紫任意一色，或用自定义取色。

**Q：支持多显示器 / 高 DPI 吗？**
A：支持。窗口位置会记住，主屏拔掉后会自动归位到可见区域；4K + 200% 缩放实测正常。

**Q：数据格式是什么？**
A：纯 JSON（`SheerNoteData\notes.json`），可直接备份、可手工编辑、可跨版本互读。

## 反馈

有 bug 或想法，欢迎开 [Issue](../../issues)，附上系统版本、清笺版本、以及复现步骤。崩溃日志在 `%TEMP%\sheernote_crash.log`，贴上来最快定位。

## License

[MIT](LICENSE) © 2026 清笺 SheerNote

随便用、随便改、随便商用，保留版权声明即可。
