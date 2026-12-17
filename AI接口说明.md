# 文字朗读 · 配音工具 —— AI / 程序接口说明

本地服务地址：`http://127.0.0.1:8765`（只在 127.0.0.1 本机监听；先按 README 把本地服务跑起来）
所有接口都带 CORS 头，浏览器页面、Python/Node 脚本、别的 AI 工具都能直接调。
在线版文档：`GET http://127.0.0.1:8765/api/docs`；接口索引：`GET /api`。

---

## 1. 直接出 MP3（最常用）

```
GET /api/tts?text=要读的文字&voice=音色ID&rate=语速&pitch=音调&volume=音量&normalize=1&save=0&raw=1
```

| 参数 | 必填 | 默认 | 说明 |
| --- | --- | --- | --- |
| text | 是 | - | 要朗读的文字（≤5000 字） |
| voice | 否 | `zh-CN-YunjianNeural` | 音色 ID（云健） |
| rate | 否 | `0` | 语速 −50 ~ 100（百分数，常用参数可取 −6） |
| pitch | 否 | `0` | 音调 −50 ~ 50 Hz |
| volume | 否 | `0` | 音量 −50 ~ 100 % |
| normalize | 否 | `1` | 1 = 加增益+限幅拉齐到 −15.5 LUFS（实测 −15.8 LUFS / 峰值 −1.7 dB），0 = 原声（约 −23 LUFS） |
| save | 否 | `0` | 1 = 同时存进本工具的「生成音频」文件夹 |
| filename | 否 | 朗读人_文字 | 存盘文件名（不含 .mp3）；不填 = 默认「[前缀_]朗读人_文字」命名（如 `云健_欢迎使用文字朗读工具.mp3`，带前缀时 `demo_云健_欢迎使用文字朗读工具.mp3`），重名自动加 `_2`；同时写入 MP3 标签 |
| prefix | 否 | 空 | 文件名前缀（可选，如 `demo`）；最终名 `前缀_朗读人_文字.mp3`，留空则不带前缀 |
| raw | 否 | `1` | 1 = 直接返回 `audio/mpeg` 字节流；0 = 返回 JSON（含 base64） |

响应头（raw=1 时）：`X-Filename`（URL 编码后的文件名）、`X-Voice-Name`（URL 编码后的朗读人名）、`X-Saved`、`X-Duration`、`X-Normalized`。

例（Windows PowerShell）：
```powershell
$t = [uri]::EscapeDataString('欢迎使用文字朗读工具，这是一段示例文本。')
Invoke-WebRequest "http://127.0.0.1:8765/api/tts?text=$t&voice=zh-CN-YunjianNeural&rate=-6" -OutFile "out_01.mp3"
```
例（curl）：
```bash
curl -G "http://127.0.0.1:8765/api/tts" --data-urlencode "text=欢迎使用文字朗读工具。" --data-urlencode "voice=zh-CN-YunjianNeural" --data-urlencode "rate=-6" -o out_01.mp3
```
例（Python requests）：
```python
import requests
r = requests.get("http://127.0.0.1:8765/api/tts",
                 params={"text": "欢迎使用文字朗读工具。", "voice": "zh-CN-YunjianNeural", "rate": -6})
r.raise_for_status()
open("out_01.mp3", "wb").write(r.content)
```

## 2. POST 调用（JSON）

`POST /api/tts`，`Content-Type: application/json`

```json
{
  "text": "欢迎使用文字朗读工具，这是一段示例文本。",
  "voice": "zh-CN-YunjianNeural",
  "rate": -6,
  "pitch": 0,
  "volume": 0,
  "normalize": true,
  "save": true,
  "filename": "",
  "prefix": "",
  "raw": false
}
```
返回 JSON：
```json
{
  "ok": true,
  "audio": "<base64 mp3>",
  "size": 137342,
  "duration": 5.66,
  "filename": "云健_欢迎使用文字朗读工具.mp3",
  "name": "云健_欢迎使用文字朗读工具.mp3",
  "saved": true,
  "normalized": true,
  "voice": "zh-CN-YunjianNeural",
  "voice_label": "云健",
  "rate": -6,
  "pitch": 0,
  "volume": 0,
  "elapsed": 3.4
}
```
说明：
- `save` 默认 `true`。不填 `filename` 时，存盘文件名 = `[前缀_]朗读人_文字`（朗读人=音色名，如 `云健_…mp3`；传了 `prefix` 就是 `demo_云健_…mp3`；文字去非法字符、取前 24 字；重名自动加 `_2`、`_3`，并发安全）。
- 每个 MP3 都会写入 ID3 标签，光看文件、听歌软件里都知道是谁读的：标题=文字，艺术家/朗读人=音色名（`voice_label`），专辑=文字朗读，备注=`朗读人：云健｜音色：zh-CN-YunjianNeural｜语速：-6%`，另有 VoiceId / Rate 自定义标签。
- 传了 `filename`（如 `demo_01`）= 按指定名字存，同名覆盖（ID3 标签照样写）；不传 `filename` 只传 `prefix` 时不会覆盖，重名自动加序号。
- 未保存（`save:false`）时 `filename` 为 null，`name` 是建议文件名。
- 想要二进制不想要 base64：body 里加 `"raw": true`，就直接返回 `audio/mpeg` 字节。
- 失败时：`{"ok": false, "error": "原因"}`（HTTP 仍是 200，判断 `ok` 字段即可）。

## 3. 音色接口

| 方法 | 地址 | 作用 |
| --- | --- | --- |
| GET | `/api/voices` | 全部音色：`zh`（14 个中文）、`other`（296 个其他语言）、`custom`（自定义/导入的） |
| GET | `/api/custom-voices` | 只看自定义音色 |
| POST | `/api/custom-voices` | 新增 / 更新一个自定义音色（导入音色） |
| DELETE | `/api/custom-voices?short=音色ID` | 删除自定义音色 |

自定义音色存在本目录 `custom_voices.json`，不用重启，改完即生效；网页切回来自动刷新进下拉框最上面的「自定义音色」。

### 3.1 Edge 音色：改名 / 别名 / 新音色 ID

微软 Edge 免费接口只开放 `/api/voices` 里那 310 个音色，内置列表外的 Azure 音色 ID 可能连接失败。
`short` 必须是 `xxx-Neural` 格式的 Edge 音色 ID：
- 填**内置**音色 ID = 给它改个好记的名字，从内置列表挪到「自定义音色」（比如把 `zh-CN-YunjianNeural` 标成「示例男声」）。
- 填**以后 Edge 新增**的音色 ID = 抢先加进来用。

```bash
curl -X POST http://127.0.0.1:8765/api/custom-voices -H "Content-Type: application/json" ^
  -d "{\"short\":\"zh-CN-YunjianNeural\",\"label\":\"示例男声\",\"desc\":\"常用配音\"}"
```

### 3.2 外部音色：接任何 OpenAI 兼容的 TTS 接口（真正"增加新音色"的办法）

给自定义音色带上 `api` 字段（`short` 用字母数字 `-` `_` 自己起个名），本工具就会把文字 POST 到那个 `/v1/audio/speech` 接口拿音频，之后照样走本地响度处理、保存、试听：

```json
{
  "short": "my_voice",
  "label": "我的新音色",
  "desc": "外部接口",
  "api": {
    "url": "https://api.openai.com/v1/audio/speech",
    "key": "sk-xxxx",
    "model": "tts-1",
    "voice": "alloy"
  }
}
```
```bash
curl -X POST http://127.0.0.1:8765/api/custom-voices -H "Content-Type: application/json" -d @my_voice.json
```
说明：
- 请求体按 OpenAI 规范发：`{"model","input","voice","response_format":"mp3"}`，有 `rate` 时附带 `speed = 1 + rate/100`；有 `key` 时带 `Authorization: Bearer <key>`。
- 任何 OpenAI 兼容的 TTS 服务都行：OpenAI 官方、各种兼容网关、中转站、本地 GPT-SoVITS / IndexTTS / CosyVoice 等只要套了 `/v1/audio/speech` 都能接。
- 接进来的音色出现在网页「自定义音色」里，也能被 `/api/tts` 的 `voice` 直接指定（`voice: "my_voice"`）。
- 返回不是音频或连不上时，`/api/tts` 会 `{"ok":false,"error":"..."}` 把原因带回来。

### 3.3 直接改文件也行

编辑本目录 `custom_voices.json`（UTF-8）保存即生效：
```json
{
  "voices": [
    { "short": "zh-CN-YunjianNeural", "label": "示例男声", "desc": "常用配音" },
    { "short": "my_voice", "label": "我的新音色", "api": { "url": "http://127.0.0.1:9880/v1/audio/speech", "key": "", "model": "tts-1", "voice": "default" } }
  ]
}
```
删除：`DELETE /api/custom-voices?short=音色ID`，或从文件里删掉那一条。

## 4. 音效库接口（本地 + GitHub 在线）

本地音效放在本目录「音效库\」文件夹（mp3/wav/m4a/flac/ogg），拖拽窗和网页「音效库」读取同一份。在线库来自 GitHub `wyzowl/sfx-kit`（CC0 1.0，320 条 WAV），服务端会按 jsDelivr 多镜像拉取并缓存到 `_sfx_cache\`。

| 方法 | 地址 | 作用 |
| --- | --- | --- |
| GET | `/api/sfx/local` | 本地列表：`{ok, dir, items:[{file, name, ext, size, mtime}]}` |
| GET | `/api/sfx/local/audio?file=文件名` | 播放本地音效（支持 Range 拖动进度） |
| GET | `/api/sfx/online?q=关键词&cat=分类key&limit=40&offset=0` | 搜在线音效：`items[{id,name,category,cat_cn,desc,use_for,tags,duration,preview,target,downloaded}]`，另返回 `total_catalog`、`matched`、`categories[{key,cn,count}]`、`meta{repo,license,credit}`；支持中文别名（转场/呼啸/叮/冲击/上升…） |
| GET | `/api/sfx/online/audio?id=音效id` | 在线试听（把 WAV 缓到本地后代理返回） |
| POST | `/api/sfx/online/download` | body `{"id":"whoosh-fast-hard"}` → 下载并转 mp3 存进「音效库\」，返回 `{ok,file,existed,items}`（`items` 是最新的本地列表） |

例：
```powershell
Invoke-RestMethod "http://127.0.0.1:8765/api/sfx/local"
Invoke-RestMethod "http://127.0.0.1:8765/api/sfx/online?q=%E8%BD%AC%E5%9C%BA&limit=20"
Invoke-RestMethod "http://127.0.0.1:8765/api/sfx/online/download" -Method Post -ContentType "application/json" -Body '{"id":"whoosh-fast-hard"}'
```

## 5. 其他

| 方法 | 地址 | 作用 |
| --- | --- | --- |
| GET | `/api/health` | 健康检查（含 ffmpeg 路径、runtime 路径、是否带 numpy） |
| GET | `/api/docs` | 本说明（Markdown） |
| GET | `/api` | 接口索引 JSON |
| OPTIONS | 任意 | CORS 预检 |

## 6. 备注

- 服务是单进程多线程，批量并发 2~3 路没问题（网页批量就是 3 路）。
- Edge 音色来自微软在线语音，**需要联网**；断网时 `/api/voices` 会用本地缓存 `voices_cache.json` 兜底。
- 响度处理用 ffmpeg（优先 `runtime\ffmpeg.exe`，其次系统 PATH）+ numpy，按通用响度标准（−15.5 LUFS 档，实测 −15.8 LUFS / 峰值 −1.7 dB）。
- 测试结果（本机）：GET 直出约 2~6 秒/条（看网络），8 条批量三路并发约 20 秒。
