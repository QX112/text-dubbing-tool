# 文字朗读 · 配音工具 / Text Dubbing Tool

**一个跑在本机的 Windows 文字转语音 / 配音工作台，专为剪映桌面版配音工作流设计。**

浏览器页面 + 桌面「配音 · 音效」拖拽窗 + 在线音效库，生成的 mp3 和音效可以直接拖进剪映时间线；所有音频、配置和缓存都只保存在自己电脑上。

A local Windows text-to-speech (TTS) and dubbing workspace built for the Jianying (剪映专业版) desktop editing workflow. Generate voice-over MP3s in a browser UI, preview and manage a CC0 sound-effects library in a floating desktop panel, then drag real MP3 files straight into your Jianying timeline. Everything stays on your own computer.

## 功能 / Features

- **文字转语音 / Text-to-speech**：基于 `edge-tts`，内置 300+ 微软音色（含 14 个中文音色），支持语速、音调、音量调节。
- **响度拉齐 / Loudness normalization**：默认用 ffmpeg + numpy 把成品拉到 −15.5 LUFS，放进剪辑软件不用再手动拉音量；也可以关掉保留原声。
- **按行批量 / Batch by line**：一行一条台词，三路并发；文件命名 `[前缀_]朗读人_文字.mp3`，写进 MP3 标签（标题 / 朗读人 / 音色 / 语速），重名自动加 `_2`、`_3`。
- **试听与结果卡片 / Preview cards**：生成结果带圆形播放键、可拖动进度条和时间；支持另存为、定位文件、复制原文字。
- **剪映桌面拖拽工作流 / Jianying desktop drag-and-drop**：置顶拖拽窗分「配音」「音效」两页；支持单选、Ctrl 多选、框选、拖进度条试听；按住卡片把真实 mp3 直接拖进剪映（只有点右下角「切到剪映」或开始拖拽时才把剪映切到前台，避免误跳）。拖出的是真实 mp3 文件，可直接放进剪映时间线。
- **在线音效库 / Online SFX library**：接入开源 CC0 音效库 `wyzowl/sfx-kit`（320 条），可按中文分类 / 关键词搜索、在线试听，一键下载转 mp3 存进本地「音效库」。
- **自定义音色 / Custom voices**：后台 JSON 或接口管理音色别名；也可接任何 OpenAI 兼容的 `/v1/audio/speech` 接口（OpenAI、兼容网关、本地 GPT-SoVITS / IndexTTS / CosyVoice 等）。
- **AI / 程序接口 / HTTP API**：`GET /api/tts` 直接返回 mp3 字节流，`POST /api/tts` 返回 JSON；所有接口带 CORS，详见 [AI接口说明.md](AI接口说明.md) 或运行后的 `/api/docs`。

## 适用场景 / Who is it for

- 用剪映桌面版做短视频、口播、解说、课程或产品视频，需要快速批量生成配音并拖进时间线的创作者；
- 想把 TTS 接进自己的脚本、工作流或第三方程序的开发者（自带本地 HTTP API）；
- 需要本地音效库、不想在多个网站之间来回下载素材的剪辑用户。

## 环境要求

- Windows 10 / 11
- Python 3.10+（需要 `pythonw.exe` 在 PATH 中，或者把便携版放到 `runtime\python\`）
- ffmpeg（在 PATH 中，或者把 `ffmpeg.exe` 放到 `runtime\`）
- 联网（微软 Edge 在线音色、在线音效库需要联网；断网时音色列表会用本地缓存兜底）
- 可选：.NET Framework 4 的 `csc.exe`（Windows 自带），用于从源码重新编译 `drag_panel.exe` 和 `启动配音工具.exe`

> 仓库只包含源码与文档，不包含 `runtime/`（便携 Python + ffmpeg，体积较大），也不包含任何个人生成音频、参考音频、日志或缓存。

## 快速开始

```powershell
# 1. 安装 Python 依赖
pip install -r requirements.txt

# 2. 安装 ffmpeg（任选其一）
winget install Gyan.FFmpeg
# 或下载 ffmpeg 后把 ffmpeg.exe 放到本目录 runtime\ 文件夹

# 3. 编译桌面拖拽窗和静默启动器（可选，只需一次）
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 4. 启动（启动后自动打开 http://127.0.0.1:8765/）
.\启动配音工具.bat
# 或者
python start_dubbing.py
```

没有编译 `.exe` 时，`python start_dubbing.py`（或 `python tts_server.py`）仍可正常使用网页与 AI 接口；需要桌面拖拽窗时运行一次 `build.ps1`（生成 `drag_panel.exe` 和 `启动配音工具.exe`；想换图标可把 `icon.ico` 放到根目录再编译）。服务端也保留了 `drag_panel.ps1` 作为旧版备用拖拽窗。

启动后：

1. 在页面输入文字，右侧选择音色、语速、音调、音量。
2. 点「生成语音」，结果卡片可直接试听、另存为；文件同时保存到本目录 `生成音频\`。
3. 点页面上的「拖拽窗」，或生成成功后自动弹出的桌面小窗，把 mp3 拖进剪映。
4. 想要更多音效：在「音效库」切到「在线音效库」，试听并下载到本地；或直接把 mp3 / wav 文件放进 `音效库\`。

更详细的操作说明见 [使用说明.txt](使用说明.txt)。

## 拖拽窗要点

- 顶部「配音 / 音效」两个页签；音效页默认显示在线 320 条，可在子切换条切到「本地」。
- 卡片最左侧是 ▶ 试听按钮；正在播放的卡片显示进度条和时长，可拖动进度条跳转。短音效显示 `0.3s` 这类时长。
- 只有点右下角「切到剪映」按钮，或按住卡片开始拖拽时，才会把剪映切到前台；普通点击卡片只做选中，不会误跳。
- 拖出的是真实 mp3 文件（CF_HDROP）。拖在线音效时会先下载并转成 mp3 存进 `音效库\`，再拖出。
- 空白处按住拖框可多选，`Ctrl + 点击` 可加选 / 减选；选中后拖任意一张就是整批一起拖。

## 接口速览

```bash
# 直接返回 MP3
curl -G "http://127.0.0.1:8765/api/tts" \
  --data-urlencode "text=欢迎使用文字朗读工具。" \
  --data-urlencode "voice=zh-CN-YunjianNeural" \
  --data-urlencode "rate=-6" \
  -o out.mp3

# 列出音色 / 本地音效 / 在线音效
curl "http://127.0.0.1:8765/api/voices"
curl "http://127.0.0.1:8765/api/sfx/local"
curl "http://127.0.0.1:8765/api/sfx/online?limit=20"
```

完整参数、响应格式、自定义音色和音效库接口见 [AI接口说明.md](AI接口说明.md)。

## 目录结构

```
├─ index.html            主页面（深色界面 + 配音 + 音效库）
├─ tts_server.py         本地服务：页面 + TTS + AI 接口 + 在线音效代理
├─ start_dubbing.py      推荐启动入口（带端口占用保护）
├─ drag_panel.cs         桌面「配音 · 音效」拖拽窗源码（WinForms 自绘）
├─ drag_panel.ps1        旧版备用拖拽窗（PowerShell）
├─ 启动配音工具.cs         静默启动器源码
├─ 启动配音工具.bat/.vbs  备用启动脚本
├─ build.ps1             编译脚本（编译两个 exe；可选使用本地 icon.ico）
├─ AI接口说明.md         AI / 程序接口文档（运行后也可访问 /api/docs）
├─ 使用说明.txt           使用说明
├─ custom_voices.json    自定义音色配置
├─ 生成音频/              生成的 MP3（已 .gitignore，仅保留 .gitkeep）
└─ 音效库/                本地音效（已 .gitignore，仅保留 .gitkeep）
```

## 隐私说明

本仓库是脱敏后的公开源码版本，**不包含**：

- 任何由使用者生成的配音音频（`生成音频/` 已忽略）；
- 任何个人参考音频或相关素材（已列入 `.gitignore`，不随仓库分发）；
- 运行日志 `server.log`、在线音效缓存 `_sfx_cache/`、缓存文件 `voices_cache.json`；
- 个人音色配置（`custom_voices.json` 默认为空）。

生成的文件只保存在本机 `生成音频/` 目录。仓库内不包含 API Key、账号、路径或任何个人职业 / 项目信息。

## 第三方与致谢

- [edge-tts](https://github.com/rany2/edge-tts) — 微软 Edge 在线语音合成
- [wyzowl/sfx-kit](https://github.com/wyzowl/sfx-kit) — 在线音效库（CC0 1.0）
- [FFmpeg](https://ffmpeg.org/) — 音频转码、响度分析 / 限幅
- [NumPy](https://numpy.org/) — 响度计算

## License

[MIT](LICENSE)
