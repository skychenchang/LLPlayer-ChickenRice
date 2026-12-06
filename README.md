# LLPlayer-ChickenRice 0.3.10

<p align="center"><img height="96" src="./LLPlayer.png"></p>

<p align="center">  
  <img src="https://img.shields.io/badge/platform-Windows%2010%2F11-0078D6?logo=windows\&logoColor=white" alt="Windows">  
  <img src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet\&logoColor=white" alt=".NET">  
  <img src="https://img.shields.io/badge/license-GPL--3.0-blue" alt="License">  
</p>

**打开日语视频，直接看中文字幕。** 在 [LLPlayer](https://github.com/umlx5h/LLPlayer) 基础上集成 [TransWithAI ChickenRice](https://github.com/TransWithAI/Faster-Whisper-TransWithAI-ChickenRice) 日译中引擎，界面完整中文化。

[发布页](https://github.com/skychenchang/LLPlayer-ChickenRice/releases) · [English README](./README.en.md) · [ChickenRice 指南](#chickenrice-日译中)

![主界面](./LLPlayer-screenshot.jpg)

---

## 为什么选它

**日语语音直接出中文**  
ChickenRice 模型做的是「日语语音 → 中文文本」，一步到位，不走「先日文 ASR、再机翻」的两段式流程。

**完全离线**  
识别、翻译都在本机完成，不上传视频、不调用在线翻译接口、不产生费用。

**边看边出字幕**  
不必等整部片子跑完。播放时已生成的字幕立即显示，其余随进度陆续出现，画面上有识别进度提示。

**没有字幕时的兜底**  
内嵌、外挂、本地字幕都没有命中时，会自动去 SubtitleCat 搜索简体中文字幕；失败静默回退，不打断播放。

---

## 核心功能

| 功能                    | 说明                                                                     |
| --------------------- | ---------------------------------------------------------------------- |
| **ChickenRice 日译中**   | 整文件离线处理，日语语音输出简体中文字幕；可导出 SRT                                           |
| **引擎一键安装**            | 自动检测显卡/显存/驱动/CUDA，推荐匹配的 `-translate` 包并完成分卷下载、校验、解压、落盘                 |
| **在线字幕（SubtitleCat）** | 按片名自动搜索中文字幕，命中即挂载，支持多候选、繁转简、去水印、失败重试                                   |
| **实时语音识别**            | `whisper.cpp` / `faster-whisper` 两套引擎，流式出字幕，支持直播与在线视频                  |
| **字幕翻译**              | Google / DeepL / OpenAI / Claude / Ollama / LM Studio 等后端，可把任意语言字幕译为中文 |
| **双字幕对照**             | 主字幕 + 副字幕同时显示，可一份原文一份译文                                                |
| **点词查义**              | 点击字幕单词弹出释义，可对接 Yomitan、10ten、PDIC 等外部词典                                |
| **位图字幕 OCR**          | 内嵌 PGS / VobSub 图形字幕实时转文本                                              |
| **在线视频**              | 内置 yt-dlp 插件，可粘贴 URL 播放                                                |
| **录制**                | 视频菜单 → 录制（开始/停止），仅封装不重编码                                               |

---

## 系统要求

| 项    | 要求                                                                     |
| ---- | ---------------------------------------------------------------------- |
| 操作系统 | Windows 10 x64 1903+ / Windows 11                                      |
| 运行时  | .NET 10 Desktop Runtime（发布包内已附带所需程序集）                                  |
| 运行库  | Microsoft Visual C++ Redistributable 2022+                             |
| 显卡   | NVIDIA（CUDA 11.8 / 12.2 / 12.8）；AMD 独显（ROCm，gfx101x–gfx120x）；无独显可用 CPU |
| 显存   | GPU 模式建议 ≥ 6 GB；4–5.9 GB 走低显存档；低于 4 GB 建议 CPU                          |
| 磁盘   | 播放器约 500 MB；ChickenRice 引擎安装后约 8 GB                                    |



---

## 下载与安装

1. 到 [发布页](https://github.com/skychenchang/LLPlayer-ChickenRice/releases) 下载 `LLPlayer-ChickenRice-v0.3.10.zip`。
2. 解压到任意目录（路径不要含特殊字符），双击 `LLPlayer.exe`。
3. 首次运行会在程序目录生成配置文件。
4. ChickenRice 引擎首次使用时在播放器内一键下载，不需要手动解压放置。

### 从源码构建

环境：Windows + .NET SDK 10。

```bash
git clone https://github.com/skychenchang/LLPlayer-ChickenRice.git
cd LLPlayer-ChickenRice

dotnet publish LLPlayer/LLPlayer.csproj -c Release -o ./publish \
  -p:SourceRevisionId=local-build

# FFmpeg 运行库需随包拷贝
cp -r FFmpeg ./publish/FFmpeg
```

运行测试：

```bash
dotnet test FlyleafLibTests/FlyleafLibTests.csproj -c Release
```

> `-p:SourceRevisionId=...` 会写入 `ProductVersion`（形如 `0.3.9+local-build`）。不带也能启动，只是关于页的提交哈希为空。

---

## 快速上手

1. **打开视频**：拖入窗口，或 `Ctrl+O`；也可粘贴 URL 播放在线视频。
2. **要中文字幕**：设置 → 字幕 → 语音识别，引擎选 `ChickenRice (JA -> ZH, whole file)`，按提示下载引擎后开始播放。
3. **开字幕轨**：点底栏 CC 按钮 → 勾选「语音识别」，或右键 → 字幕 → 语音识别。
4. **导出**：右键 → 字幕 → 字幕导出，保存为 SRT。

使用示例：

- 日语剧集：打开本地 `mp4` → ChickenRice 出中文字幕 → 边看边出 → 看完导出 SRT 存档。
- 没有字幕的旧片：不配置 ChickenRice，先靠 SubtitleCat 自动搜索；未命中再回退到 ASR。
- 只想看一段：播放中随时右键 → 字幕 → 从当前位置重新识别，避免整片重跑。

---

## ChickenRice 日译中

### 首次准备：一键安装引擎

打开设置 → 字幕 → 语音识别 → 选中 `ChickenRice (JA -> ZH, whole file)` → 点「下载引擎」。

播放器会先检测本机：操作系统与架构、内存、目标磁盘空间、显卡型号、显存、驱动版本、CUDA 能力，然后给出一个推荐安装包并说明理由。规则与官方发布页一致：

| 硬件                           | 推荐包                                                             |
| ---------------------------- | --------------------------------------------------------------- |
| GTX 10 / 16 系                | `cu118`                                                         |
| RTX 20 / 30 系                | `cu122`（驱动较旧时回退 `cu118`）                                        |
| RTX 40 系                     | `cu128`（驱动 ≥ 570）或 `cu122`                                      |
| RTX 50 系                     | 仅 `cu128`，且驱动必须 ≥ 570                                           |
| RX 5000 / 6000 / 7000 / 9000 | `gfx101x_dgpu` / `gfx103x_dgpu` / `gfx110x_all` / `gfx120x_all` |
| 核显 gfx115x、无独显、显存 < 4 GB     | CPU 模式（`cu118` 包 + `device=cpu`）                                |

安装过程：读取官方 `.manifest` → 分卷下载（支持断点续传）→ SHA-256 整包校验 → 后台解压 → 原子替换到 `Whisper\ChickenRice` → 写入设备与精度配置。下载包约 4.9–6.0 GB（按运行时不同），装完约 8 GB。

异常都有明确提示，不会卡住：无法连接 GitHub、磁盘空间不足、找不到对应包、分片不完整、校验失败、包损坏、引擎目录被占用。也可以手动改选其他运行时，或直接打开发布页下载。

> 也可以完全手动安装：下载对应 `-translate` 包，解压到 `Whisper\ChickenRice`，确保 `infer.exe`、`models\`、`generation_config.json5` 就位，再点「检查引擎」。

### 设置项

| 设置项      | 默认          | 说明                                                                    |
| -------- | ----------- | --------------------------------------------------------------------- |
| 设备       | `cuda`      | 无独显改 `cpu`；AMD 也填 `cuda`（CTranslate2 HIP 约定）                          |
| 计算精度     | `auto`      | ≥6 GB 显存保持 `auto`，由引擎按设备选最优（Ampere 上为 bf16）；4–5.9 GB 用 `int8_float16` |
| 任务       | `translate` | 日译中必须是 `translate`；`transcribe` 需换转录模型                                |
| 模型目录     | `models`    | 相对引擎目录，也可填绝对路径                                                        |
| 渐进式字幕    | 开           | 关＝等整份 SRT 完成后一次性显示                                                    |
| 进度提前量（秒） | `30`        | 字幕最多超前播放位置多少秒释放                                                       |
| 超时（分钟）   | `60`        | 长片建议调大                                                                |
| 附加参数     | 空           | 原样追加给引擎；媒体路径始终排在最后                                                    |

### 工作原理

```
播放开始（后台启动一次引擎进程，不阻塞播放）
   │
   ├─ 引擎逐段输出 DEBUG 行 ──► 解析 ──► 按「播放进度 + 提前量」释放 ──► 挂到字幕轨
   │
   └─ 进程结束 ──► 读取最终 SRT（合并 / 去重 / 校正时间轴）
                 ──► 整体替换预览字幕，并重新对齐当前播放位置
```

- **整文件处理**：ChickenRice 自带 VAD 与字幕合并，一次加载模型处理整个文件，不反复加载 3 GB 模型。
- **渐进式释放**：按时间戳排序缓存，只有播放进入释放窗口才显示，拖动进度条不会乱序。
- **最终结果覆盖**：预览只用于「先看着」，引擎退出后用权威 SRT 替换。

### 注意事项

1. **必须关闭自动翻译**：ChickenRice 输出的已经是中文，开着自动翻译会被再翻一次。
2. **只支持本地文件**：直播、`http(s)`、`m3u8` 会被拒绝，实时场景请用 `faster-whisper`。
3. **首次较慢**：首次推理要加载约 3 GB 模型，视磁盘与显存需十几秒到一分钟；播放不受影响。
4. **网络盘会拖慢**：从 SMB/网络共享直接识别时，读取带宽常是瓶颈，拷到本地盘明显更快。
5. **显存不足**：降到 `int8_float16` 或改 `device=cpu`；显存低于 4 GB 建议直接用 CPU。
6. **单文件串行**：同一时刻只处理一个文件，换片会自动取消上一个任务。
7. **授权**：引擎与模型遵循其上游许可，商用前请自行确认。

### 排查

| 现象          | 处理                                                                |
| ----------- | ----------------------------------------------------------------- |
| 检查引擎报缺文件    | 对照目录结构确认 `infer.exe`、`models\`、VAD 与 `generation_config.json5` 齐全 |
| 提示无法处理在线流   | 改用本地文件，或切换 `faster-whisper`                                       |
| 字幕仍是英文/日文   | 关闭自动翻译，确认任务是 `translate`                                          |
| 有进度但没字幕     | 清空附加参数；确认引擎版本会输出 DEBUG 段日志                                        |
| CUDA / 显存报错 | 换匹配的 CUDA 包；精度改 `int8_float16`；或 `device=cpu`                     |
| 安装最后一步失败    | 引擎目录被占用，停止识别后重试                                                   |

---

## 在线字幕（SubtitleCat）

播放本地文件时，内嵌/外挂/本地字幕未命中后，会到 [SubtitleCat](https://www.subtitlecat.com/) 按片名搜索简体中文字幕；命中即下载挂载，未找到、超时或被限流时**静默回退**。

- **入口**：设置 → 字幕 → 在线字幕（SubtitleCat），可开关、设超时与候选数；右键 → 字幕 → `SubtitleCat 搜索`。
- **策略**：请求串行、最小间隔 2 秒、单次预算 10 秒；连续失败全局冷却 10 分钟；命中缓存 6 小时，未命中 10 分钟。
- **后处理**：繁转简、时间轴规范化、去水印广告行、编码统一 UTF-8。
- **备选**：最多 4 条中文候选挂到「字幕 → 外部」，最优在首位。
- **状态**：字幕菜单顶部显示搜索中/已加载/未找到/站点超时/冷却中，并提供「重试在线字幕」。
- **手动**：设置 → 字幕 → 字幕下载，可切换 `OpenSubtitles` / `SubtitleCat` 来源。

> 站点无官方 API 且有 Cloudflare 限流，自动搜索属「尽力而为」。



---

## 其他功能

| 操作             | 入口                  |
| -------------- | ------------------- |
| 主 / 副字幕切换      | 底栏两个 CC 按钮          |
| 音轨 / 视频轨切换     | 底栏音频流、视频流按钮         |
| 字幕位置、大小、双字幕分隔线 | 设置 → 字幕             |
| 字幕侧栏（原文/译文对照）  | 底栏侧栏按钮              |
| 点词查义           | 点击字幕单词；取词方式见设置 → 字幕 |
| 字幕导出 / 下载      | 右键 → 字幕             |
| 录制             | 视频菜单 → 录制（开始/停止）    |
| 显示调试信息         | 右键 → 显示调试信息         |
| 检查更新           | 设置 → 关于 → 检查更新      |
| 快捷键一览          | 右键 → 快捷键说明          |

**界面语言**：默认中文，设置 → 播放器 → 界面 → 界面语言 可切 `English` / `中文`，选中即生效并写入 `LLPlayer.Config.json`。

**常用快捷键**：

| 操作   | 按键       |
| ---- | -------- |
| 打开文件 | `Ctrl+O` |
| 打开设置 | `Ctrl+,` |

其余按键见 右键 → 快捷键说明。

**字幕活动状态**：识别期间画面左下显示「字幕识别中… N%」，完成后「字幕已就绪」，失败显示「字幕生成失败（点击重试）」。

---

## 主要配置

`ChickenRiceConfig` 常用键：

| 键                                      | 默认          | 说明                                           |
| -------------------------------------- | ----------- | -------------------------------------------- |
| `Device`                               | `cuda`      | `cuda` / `cpu`                               |
| `ComputeType`                          | `auto`      | `auto` / `int8_float16` / `float16` / `int8` |
| `Task`                                 | `translate` | `translate` / `transcribe`                   |
| `ModelDirectory`                       | `models`    | 相对引擎目录或绝对路径                                  |
| `ProgressiveEnabled`                   | `true`      | 渐进式字幕开关                                      |
| `ProgressiveLeadSeconds`               | `30`        | 释放提前量                                        |
| `TimeoutMinutes`                       | `60`        | 单文件超时                                        |
| `ExtraArguments`                       | 空           | 追加给引擎的参数                                     |
| `UseManualEngine` / `ManualEnginePath` | 关 / 空       | 手动指定引擎路径                                     |
| `InstalledPackageId`                   | —           | 上次自动安装的包标识（如 `cu122`）                        |

---

## 常见问题

**Q：需要联网吗？**  
ChickenRice 识别不需要。下载引擎、在线字幕、在线视频与在线翻译需要网络。

**Q：能做直播实时字幕吗？**  
不能，ChickenRice 是整文件离线处理。实时场景用 `faster-whisper`。

**Q：任务管理器里 `infer.exe` 显示 0% GPU？**  
CUDA 计算常不归入任务管理器的 3D/Video 引擎统计，且读文件时 GPU 会空转。用 `nvidia-smi` 看进程表即可确认。

**Q：显存只有 4 GB 能用吗？**  
能，安装器会按低显存档写入 `int8_float16`；更稳妥是 CPU 模式。

**Q：能日中对照吗？**  
可以。主字幕用 ChickenRice 出中文，副字幕另挂日文字幕。

**Q：处理到一半关了播放器？**  
任务随进程结束，临时文件清理；下次播放重新处理。

**Q：为什么关于页仓库地址是 skychenchang/LLPlayer-ChickenRice？**  
本项目是 LLPlayer 的衍生版，代码与反馈都在本仓库。

---

## 版本变化

**0.3.10**

- 修复：字幕导出对话框标题、标签、下拉项、警告与按钮未中文化
- 修复：检查更新在 GitHub API 限流时误报为「网络失败」；主路径改为网页跳转，不再消耗 API 配额
- 新增：更新检查区分「接口限流（含重试分钟数）」「网络不可用」两种状态

**0.3.9**（相对 0.3.5）

- 新增：ChickenRice 引擎一键安装（硬件检测 → 推荐 → 分卷断点续传 → SHA-256 → 解压 → 原子替换）
- 新增：字幕活动状态 OSD（识别进度、失败提示与重试）
- 新增：字幕菜单「从当前位置重新识别」「重试」
- 新增：文件名推断源语言；设置页「模型状态」（Whisper 模型 / ChickenRice 引擎 / 翻译目标）
- 新增：视频菜单「录制（开始/停止）」
- 在线字幕：多候选挂载、繁转简、时间轴规范化、去水印、状态行、重试、手动下载器双来源
- 修复：对话框窗口样式导致的 XAML 崩溃、ViewModel 未注入、进度条只读绑定、分卷流回跳读取、跨卷暂存
- 调整：GPU 计算精度默认交给引擎自选（≥6 GB），仅低显存档显式 `int8_float16`

**0.3.5**：检查更新、ChickenRice 下载引擎入口、稳定性优化。

---

## 目录结构

```
LLPlayer-ChickenRice/
├─ LLPlayer/                       # 播放器主程序（WPF）
│  ├─ Controls/Settings/           # 设置页
│  ├─ Services/                    # 配置、动作、在线字幕、引擎安装、界面本地化
│  └─ ViewModels/ Views/           # MVVM 层（含 ChickenRice 安装对话框）
├─ FlyleafLib/
│  ├─ MediaPlayer/                 # ASR 服务、渐进缓冲、字幕
│  ├─ Online/                      # SubtitleCat 客户端、解析、缓存
│  └─ ChickenRice/                 # 安装包规则、清单解析
├─ FlyleafLibTests/                # 单元与集成测试
├─ Plugins/YoutubeDL/              # 在线视频插件
├─ FFmpeg/                         # FFmpeg 运行库
├─ Whisper/ChickenRice/            # 【自动安装】引擎与模型
└─ LLPlayer.slnx
```

---

## 致谢与许可

界面、播放与字幕框架来自 [umlx5h/LLPlayer](https://github.com/umlx5h/LLPlayer)；日译中能力来自  
[TransWithAI/Faster-Whisper-TransWithAI-ChickenRice](https://github.com/TransWithAI/Faster-Whisper-TransWithAI-ChickenRice)；  
播放内核为 [SuRGeoNix/Flyleaf](https://github.com/SuRGeoNix/Flyleaf)。

其他依赖与致谢见 [README.en.md](./README.en.md)。

许可证：[GPL-3.0](./LICENSE)。使用 ChickenRice 引擎与模型时，请一并遵守其上游许可。
