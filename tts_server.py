"""
文字朗读 · 配音工具 —— 本地服务
- 页面:      http://127.0.0.1:8765/
- AI 接口:   http://127.0.0.1:8765/api/tts  （GET 直接返回 MP3 字节，POST JSON 返回 base64）
- 接口文档:  http://127.0.0.1:8765/api/docs  （也见同目录 AI接口说明.md）
- 输出目录:  本目录的「生成音频」文件夹
- 运行依赖:  优先使用 runtime\\ 下的便携 Python / ffmpeg，也支持系统 PATH
"""
import asyncio
import base64
import json
import math
import os
import re
import shutil
import socket
import subprocess
import sys
import tempfile
import threading
import time
import traceback
import urllib.error
import urllib.request
import webbrowser
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, quote, urlparse
try:
    import numpy as np
    from numpy.lib.stride_tricks import sliding_window_view
except Exception:
    np = None
    sliding_window_view = None
APP_DIR = os.path.dirname(os.path.abspath(__file__))
OUT_DIR = os.path.join(APP_DIR, '生成音频')
CUSTOM_FILE = os.path.join(APP_DIR, 'custom_voices.json')
DOC_FILE = os.path.join(APP_DIR, 'AI接口说明.md')
ICON_FILE = os.path.join(APP_DIR, 'icon.ico')
LOG_FILE = os.path.join(APP_DIR, 'server.log')
HOST = '127.0.0.1'
BASE_PORT = 8765
APP_ID = 'voice-dubbing-tool'
TARGET_LUFS = -15.5
TRUE_PEAK = -1.5

def log(msg):
    try:
        with open(LOG_FILE, 'a', encoding='utf-8') as f:
            f.write(time.strftime('%Y-%m-%d %H:%M:%S ') + str(msg) + '\n')
    except Exception:
        pass

def find_tool(name):
    local = os.path.join(APP_DIR, 'runtime', name + '.exe')
    if os.path.isfile(local):
        return local
    p = shutil.which(name)
    if p:
        return p
    la = os.environ.get('LOCALAPPDATA', '')
    if la:
        c = os.path.join(la, 'Microsoft', 'WinGet', 'Links', name + '.exe')
        if os.path.isfile(c):
            return c
    return None
FFMPEG = find_tool('ffmpeg')
FFPROBE = find_tool('ffprobe')
if os.name == 'nt':

    def _hidden_kw():
        si = subprocess.STARTUPINFO()
        si.dwFlags |= subprocess.STARTF_USESHOWWINDOW
        si.wShowWindow = subprocess.SW_HIDE
        return {'creationflags': 134217728, 'startupinfo': si}
else:

    def _hidden_kw():
        return {}

def run_hidden(cmd, **kwargs):
    kw = _hidden_kw()
    kw.update(kwargs)
    return subprocess.run(cmd, **kw)
ZH_NAMES = {'zh-CN-YunjianNeural': ('云健', '男声 · 激情解说'), 'zh-CN-YunyangNeural': ('云扬', '男声 · 新闻播音'), 'zh-CN-YunxiNeural': ('云希', '男声 · 阳光少年'), 'zh-CN-YunxiaNeural': ('云夏', '男声 · 可爱少年'), 'zh-CN-XiaoxiaoNeural': ('晓晓', '女声 · 温暖自然'), 'zh-CN-XiaoyiNeural': ('晓伊', '女声 · 活泼'), 'zh-CN-liaoning-XiaobeiNeural': ('晓北', '女声 · 东北话'), 'zh-CN-shaanxi-XiaoniNeural': ('晓妮', '女声 · 陕西话'), 'zh-HK-HiuGaaiNeural': ('曉佳', '粤语 · 女声'), 'zh-HK-HiuMaanNeural': ('曉曼', '粤语 · 女声'), 'zh-HK-WanLungNeural': ('雲龍', '粤语 · 男声'), 'zh-TW-HsiaoChenNeural': ('曉臻', '台湾国语 · 女声'), 'zh-TW-HsiaoYuNeural': ('曉雨', '台湾国语 · 女声'), 'zh-TW-YunJheNeural': ('雲哲', '台湾国语 · 男声')}
ZH_ORDER = ['zh-CN-YunjianNeural', 'zh-CN-YunyangNeural', 'zh-CN-YunxiNeural', 'zh-CN-YunxiaNeural', 'zh-CN-XiaoxiaoNeural', 'zh-CN-XiaoyiNeural', 'zh-CN-liaoning-XiaobeiNeural', 'zh-CN-shaanxi-XiaoniNeural', 'zh-HK-HiuGaaiNeural', 'zh-HK-HiuMaanNeural', 'zh-HK-WanLungNeural', 'zh-TW-HsiaoChenNeural', 'zh-TW-HsiaoYuNeural', 'zh-TW-YunJheNeural']
FALLBACK_RAW = [{'ShortName': k, 'Locale': 'zh-CN' if k.startswith('zh-CN') else 'zh-HK' if '-HK-' in k else 'zh-TW', 'Gender': 'Female' if any((x in k for x in ('Xiao', 'Hiu'))) else 'Male'} for k in ZH_ORDER]
VOICE_RE = re.compile('^[A-Za-z0-9\\-]+Neural$')
CUSTOM_SHORT_RE = re.compile('^[A-Za-z0-9_\\-]{1,40}$')
_voices_cache = None
_voices_lock = threading.Lock()
_custom_lock = threading.Lock()
_save_lock = threading.Lock()

async def _fetch_voices_async():
    import edge_tts
    return await asyncio.wait_for(edge_tts.list_voices(), timeout=12)

def _build_voice_payload(raw):
    zh, other = ([], [])
    for v in raw:
        short = v.get('ShortName') or ''
        if not short:
            continue
        loc = v.get('Locale') or ''
        gender = '女声' if v.get('Gender') == 'Female' else '男声'
        if loc.startswith('zh'):
            cn, desc = ZH_NAMES.get(short, (short.replace('Neural', ''), ''))
            zh.append({'short': short, 'label': cn + ' · ' + desc if desc else cn, 'note': '常用默认音色' if short == 'zh-CN-YunjianNeural' else '', 'custom': False})
        else:
            other.append({'short': short, 'label': short + ' · ' + gender, 'custom': False})
    zh.sort(key=lambda x: ZH_ORDER.index(x['short']) if x['short'] in ZH_ORDER else 999)
    other.sort(key=lambda x: x['short'])
    return (zh, other)

def get_voices_builtin():
    global _voices_cache
    with _voices_lock:
        if _voices_cache is not None:
            return _voices_cache
        cache_file = os.path.join(APP_DIR, 'voices_cache.json')
        raw = None
        try:
            raw = asyncio.run(_fetch_voices_async())
            if raw:
                try:
                    with open(cache_file, 'w', encoding='utf-8') as f:
                        json.dump(raw, f, ensure_ascii=False)
                except Exception:
                    pass
        except Exception as e:
            log('在线获取音色失败: ' + repr(e))
            try:
                if os.path.exists(cache_file):
                    with open(cache_file, 'r', encoding='utf-8') as f:
                        raw = json.load(f)
            except Exception:
                raw = None
        if not raw:
            raw = FALLBACK_RAW
        zh, other = _build_voice_payload(raw)
        _voices_cache = {'zh': zh, 'other': other}
        return _voices_cache

def _clean_text(s, limit):
    s = re.sub('[\\r\\n\\t]+', ' ', str(s or '')).strip()
    return s[:limit]

def _clean_api(api):
    """外部音色（OpenAI 兼容 /v1/audio/speech 接口）的配置。"""
    if not isinstance(api, dict):
        return None
    url = str(api.get('url') or '').strip()
    if not re.match('^https?://', url):
        return None
    return {'url': url[:400], 'key': str(api.get('key') or '').strip()[:400], 'model': str(api.get('model') or 'tts-1').strip()[:60] or 'tts-1', 'voice': str(api.get('voice') or 'alloy').strip()[:60] or 'alloy'}

def load_custom_voices():
    with _custom_lock:
        try:
            if os.path.exists(CUSTOM_FILE):
                with open(CUSTOM_FILE, 'r', encoding='utf-8') as f:
                    data = json.load(f)
                arr = data.get('voices', []) if isinstance(data, dict) else []
                out = []
                for v in arr:
                    short = str(v.get('short', '')).strip()
                    api = _clean_api(v.get('api'))
                    if api:
                        if not CUSTOM_SHORT_RE.match(short):
                            continue
                    elif not VOICE_RE.match(short):
                        continue
                    entry = {'short': short, 'label': _clean_text(v.get('label') or short, 30), 'desc': _clean_text(v.get('desc') or '', 40)}
                    if api:
                        entry['api'] = api
                    out.append(entry)
                return out
        except Exception as e:
            log('读 custom_voices.json 失败: ' + repr(e))
        return []

def save_custom_voices(voices):
    with _custom_lock:
        with open(CUSTOM_FILE, 'w', encoding='utf-8') as f:
            json.dump({'voices': voices}, f, ensure_ascii=False, indent=2)

def add_custom_voice(payload):
    short = str(payload.get('short') or payload.get('voice') or '').strip()
    api = _clean_api(payload.get('api'))
    if api:
        if not CUSTOM_SHORT_RE.match(short):
            return {'ok': False, 'error': '外部音色的 short 只能用字母、数字、-、_，1~40 位'}
    elif not VOICE_RE.match(short):
        return {'ok': False, 'error': '音色 ID 不合法（Edge 音色形如 zh-CN-YunjianNeural；外部音色请带上 api 配置）'}
    label = _clean_text(payload.get('label') or payload.get('name') or short.replace('Neural', ''), 30) or short
    desc = _clean_text(payload.get('desc') or '', 40)
    voices = load_custom_voices()
    voices = [v for v in voices if v['short'] != short]
    entry = {'short': short, 'label': label, 'desc': desc}
    if api:
        entry['api'] = api
    voices.append(entry)
    save_custom_voices(voices)
    log('自定义音色 + %s (%s)%s' % (short, label, ' [外部接口]' if api else ''))
    return {'ok': True, 'voices': voices}

def get_custom_voice(short):
    for v in load_custom_voices():
        if v['short'] == short:
            return v
    return None

def delete_custom_voice(short):
    short = str(short or '').strip()
    voices = load_custom_voices()
    new = [v for v in voices if v['short'] != short]
    if len(new) == len(voices):
        return {'ok': False, 'error': '没有这个自定义音色'}
    save_custom_voices(new)
    log('自定义音色 - %s' % short)
    return {'ok': True, 'voices': new}

def voices_payload():
    base = get_voices_builtin()
    custom = load_custom_voices()
    cs = {v['short'] for v in custom}
    if not cs:
        return {'ok': True, 'zh': base['zh'], 'other': base['other'], 'custom': []}
    zh = [v for v in base['zh'] if v['short'] not in cs]
    other = [v for v in base['other'] if v['short'] not in cs]
    custom_out = [{'short': v['short'], 'label': v['label'], 'desc': v['desc'], 'note': v['desc'], 'custom': True, 'kind': 'api' if v.get('api') else 'edge'} for v in custom]
    return {'ok': True, 'zh': zh, 'other': other, 'custom': custom_out}
_KW_H_CACHE = {}

def _kweight_H(n, sr=48000):
    H = _KW_H_CACHE.get(n)
    if H is not None:
        return H
    b1 = [1.53512485958697, -2.69169618940638, 1.19839281085285]
    a1 = [1.0, -1.69065929318241, 0.73248077421585]
    b2 = [1.0, -2.0, 1.0]
    a2 = [1.0, -1.99004745483398, 0.99007225036621]
    f = np.fft.rfftfreq(n, 1.0 / sr)
    z = np.exp(-2j * np.pi * f / sr)
    H1 = (b1[0] + b1[1] * z + b1[2] * z * z) / (a1[0] + a1[1] * z + a1[2] * z * z)
    H2 = (b2[0] + b2[1] * z + b2[2] * z * z) / (a2[0] + a2[1] * z + a2[2] * z * z)
    H = H1 * H2
    if len(_KW_H_CACHE) > 12:
        _KW_H_CACHE.clear()
    _KW_H_CACHE[n] = H
    return H

def _lufs(x, sr=48000):
    n = len(x)
    if n == 0:
        return -99.0
    yk = np.fft.irfft(np.fft.rfft(x) * _kweight_H(n, sr), n=n)
    blk = int(0.4 * sr)
    hop = int(0.1 * sr)
    if n < blk:
        ms = float(np.mean(yk * yk))
        return -0.691 + 10 * math.log10(ms) if ms > 0 else -99.0
    cs = np.concatenate(([0.0], np.cumsum(yk * yk)))
    starts = np.arange(0, n - blk + 1, hop)
    ms = (cs[starts + blk] - cs[starts]) / blk
    lv = -0.691 + 10 * np.log10(np.maximum(ms, 1e-12))
    mask = lv > -70
    if not mask.any():
        return -99.0
    rel = -0.691 + 10 * math.log10(float(np.mean(ms[mask]))) - 10
    m2 = mask & (lv > rel)
    if not m2.any():
        m2 = mask
    return float(-0.691 + 10 * math.log10(float(np.mean(ms[m2]))))

def _limit(y, limit, sr=48000, attack_ms=4.0, release_ms=60.0):
    """4ms 前视 + 60ms 释放的限幅器，保证采样峰值不超过 limit。"""
    env = np.abs(y)
    la = max(1, int(sr * attack_ms / 1000.0))
    req = np.ones_like(env)
    np.divide(limit, env, out=req, where=env > limit)
    pad = np.concatenate([req, np.ones(la)])
    g = sliding_window_view(pad, la + 1).min(axis=1)
    r = np.maximum(1.0 - g, 1e-12)
    tau = sr * release_ms / 1000.0
    idx = np.arange(len(r), dtype=np.float64)
    m = np.maximum.accumulate(np.log(r) + idx / tau)
    gs = 1.0 - np.exp(m - idx / tau)
    out = y * gs
    return np.clip(out, -limit, limit)

def normalize_audio(raw_mp3, out_mp3, target=TARGET_LUFS, tp=TRUE_PEAK, sr=48000):
    """测原始响度 → 加增益 → 限幅 → 再测再微调，直到贴住目标响度。"""
    r = run_hidden([FFMPEG, '-hide_banner', '-loglevel', 'error', '-i', raw_mp3, '-f', 'f32le', '-ac', '1', '-ar', str(sr), '-'], capture_output=True, timeout=60)
    x = np.frombuffer(r.stdout, dtype=np.float32).astype(np.float64)
    if x.size == 0:
        shutil.copyfile(raw_mp3, out_mp3)
        return False
    limit = 10 ** (tp / 20.0)
    gain_db = target - _lufs(x, sr)
    y = None
    k = 0.45
    prev_err = None
    step = 0.0
    for _ in range(6):
        y = _limit(x * 10 ** (gain_db / 20.0), limit, sr)
        err = target - _lufs(y, sr)
        if abs(err) <= 0.12:
            break
        if prev_err is not None and step != 0.0:
            k_meas = (prev_err - err) / step
            if 0.15 <= k_meas <= 1.5:
                k = k_meas
        step = max(-6.0, min(6.0, err / k))
        gain_db += step
        prev_err = err
    p = run_hidden([FFMPEG, '-y', '-hide_banner', '-loglevel', 'error', '-f', 'f32le', '-ar', str(sr), '-ac', '1', '-i', 'pipe:0', '-ar', '44100', '-ac', '1', '-b:a', '192k', out_mp3], input=y.astype(np.float32).tobytes(), capture_output=True, timeout=60)
    if p.returncode != 0 or not os.path.exists(out_mp3):
        log('numpy 编码失败: ' + p.stderr.decode('utf-8', 'ignore')[-200:])
        shutil.copyfile(raw_mp3, out_mp3)
        return False
    log('norm done type=numpy target=%.1f gain=%.2fdB' % (target, gain_db))
    return True

def normalize_to_target(src, dst, target=TARGET_LUFS, tp=TRUE_PEAK):
    """纯 ffmpeg 兜底方案（没有 numpy 时用）。"""
    if not FFMPEG:
        shutil.copyfile(src, dst)
        return False
    gain = None
    try:
        r = run_hidden([FFMPEG, '-hide_banner', '-nostats', '-i', src, '-af', 'loudnorm=I=%s:TP=%s:LRA=11:print_format=json' % (target, tp), '-f', 'null', '-'], capture_output=True, text=True, timeout=60, encoding='utf-8', errors='ignore')
        m = re.search('"input_i"\\s*:\\s*"(-?[\\d.]+)"', r.stderr or '')
        if m:
            ii = float(m.group(1))
            if ii > -70:
                gain = target - ii
    except Exception as e:
        log('测响度失败: ' + repr(e))
    af = []
    if gain is not None:
        gain = max(-20.0, min(20.0, gain))
        af.append('volume=%.2fdB' % gain)
    af.append('alimiter=limit=%.4f:attack=4:release=60:level=disabled' % 10 ** (tp / 20.0))
    cmd = [FFMPEG, '-y', '-hide_banner', '-loglevel', 'error', '-i', src, '-af', ','.join(af), '-ar', '44100', '-ac', '1', '-b:a', '192k', dst]
    r = run_hidden(cmd, capture_output=True, text=True, timeout=120, errors='ignore')
    if r.returncode != 0 or not os.path.exists(dst):
        log('限幅处理失败: ' + (r.stderr or '')[-300:])
        shutil.copyfile(src, dst)
        return False
    return gain is not None

async def _synth_async(text, voice, rate, pitch, volume, out_path):
    import edge_tts
    comm = edge_tts.Communicate(text, voice, rate='%+d%%' % rate, pitch='%+dHz' % pitch, volume='%+d%%' % volume)
    await comm.save(out_path)
TRAIL_PUNCT = ' .。，、；：！？!?;:'

def sanitize_name(name):
    name = re.sub('[\\\\/:*?"<>|\\r\\n\\t\\x00-\\x1f]+', '', str(name or ''))
    name = re.sub('\\s+', ' ', name).strip()
    if name.lower().endswith('.mp3'):
        name = name[:-4]
    name = name.strip(TRAIL_PUNCT)
    return name[:40].strip(TRAIL_PUNCT)

def name_from_text(text):
    """文件名默认 = 文字本身（去掉非法字符，截前 24 个字）。"""
    s = sanitize_name(text)
    if len(s) > 24:
        s = s[:24].strip(TRAIL_PUNCT)
    return s or '配音_' + time.strftime('%H%M%S')

def unique_path(name):
    base = os.path.join(OUT_DIR, name + '.mp3')
    if not os.path.exists(base):
        return (name, base)
    for i in range(2, 1000):
        cand = os.path.join(OUT_DIR, '%s_%d.mp3' % (name, i))
        if not os.path.exists(cand):
            return ('%s_%d' % (name, i), cand)
    stamp = time.strftime('%H%M%S')
    return ('%s_%s' % (name, stamp), os.path.join(OUT_DIR, '%s_%s.mp3' % (name, stamp)))

def voice_label(voice, custom=None):
    """朗读人的显示名：中文内置音色用中文名，自定义音色用 label，其余用音色 ID。"""
    if custom is None:
        custom = get_custom_voice(voice)
    if custom:
        lab = str(custom.get('label') or voice).split(' · ')[0].strip()
        return lab or voice
    if voice in ZH_NAMES:
        return ZH_NAMES[voice][0]
    return voice.replace('Neural', '')

def default_stem(voice, text, custom=None, prefix=''):
    """默认存盘名 = [前缀_]朗读人_文字本身，光看文件名就知道是谁读的、读的是什么。"""
    who = sanitize_name(voice_label(voice, custom)) or '配音'
    stem = '%s_%s' % (who, name_from_text(text))
    p = re.sub('\\s+', '_', sanitize_name(prefix)).strip('_')[:20].strip('_')
    if p:
        stem = p + '_' + stem
    return stem

def _syncsafe(n):
    return bytes([n >> 21 & 127, n >> 14 & 127, n >> 7 & 127, n & 127])

def _id3_frame(fid, text, desc=''):
    """ID3v2.3 文本帧（UTF-16 带 BOM）。desc 非空时生成带说明的 TXXX / COMM 帧。"""
    enc = lambda s: b'\xff\xfe' + str(s).encode('utf-16-le')
    dsc = lambda s: (enc(s) if s else b'') + b'\x00\x00'
    if fid == 'TXXX':
        body = b'\x01' + dsc(desc) + enc(text)
    elif fid == 'COMM':
        body = b'\x01' + b'chi' + dsc(desc) + enc(text)
    else:
        body = b'\x01' + enc(text)
    return fid.encode('ascii') + len(body).to_bytes(4, 'big') + b'\x00\x00' + body

def write_id3(path, title, artist, comment, voice_id='', rate=None, album='文字朗读'):
    """把朗读人、标题等写进 MP3 的 ID3v2.3 标签（播放器、资源管理器里都能看到）。"""
    try:
        with open(path, 'rb') as f:
            data = f.read()
        if data[:3] == b'ID3' and len(data) >= 10:
            sz = (data[6] & 127) << 21 | (data[7] & 127) << 14 | (data[8] & 127) << 7 | data[9] & 127
            data = data[10 + sz:]
        frames = _id3_frame('TIT2', title[:120]) + _id3_frame('TPE1', artist) + _id3_frame('TALB', album) + _id3_frame('TSSE', '文字朗读配音工具') + _id3_frame('TXXX', voice_id, desc='VoiceId')
        if rate is not None:
            frames += _id3_frame('TXXX', '%+d%%' % rate, desc='Rate')
        frames += _id3_frame('COMM', comment, desc='')
        tag = b'ID3\x03\x00\x00' + _syncsafe(len(frames)) + frames
        with open(path, 'wb') as f:
            f.write(tag + data)
        return True
    except Exception as e:
        log('写 ID3 标签失败: ' + repr(e))
        return False

def probe_duration(path):
    if not FFPROBE:
        return None
    try:
        r = run_hidden([FFPROBE, '-v', 'error', '-show_entries', 'format=duration', '-of', 'default=nw=1:nk=1', path], capture_output=True, text=True, timeout=20)
        return round(float(r.stdout.strip()), 2)
    except Exception:
        return None

def _to_bool(v, default):
    if v is None or v == '':
        return default
    if isinstance(v, bool):
        return v
    s = str(v).strip().lower()
    if s in ('1', 'true', 'yes', 'on'):
        return True
    if s in ('0', 'false', 'no', 'off'):
        return False
    return default

def call_external_tts(api, text, rate):
    """调用 OpenAI 兼容的 /v1/audio/speech 接口，返回 mp3 字节。"""
    body = {'model': api.get('model') or 'tts-1', 'input': text, 'voice': api.get('voice') or 'alloy', 'response_format': 'mp3'}
    if rate:
        body['speed'] = max(0.25, min(4.0, 1.0 + rate / 100.0))
    req = urllib.request.Request(api['url'], data=json.dumps(body).encode('utf-8'), method='POST')
    req.add_header('Content-Type', 'application/json')
    if api.get('key'):
        req.add_header('Authorization', 'Bearer ' + api['key'])
    try:
        with urllib.request.urlopen(req, timeout=120) as r:
            data = r.read()
            ctype = r.headers.get('Content-Type', '')
    except urllib.error.HTTPError as e:
        detail = ''
        try:
            detail = e.read().decode('utf-8', 'ignore')[:200]
        except Exception:
            pass
        raise RuntimeError('外部音色接口返回 %s：%s' % (e.code, detail))
    except Exception as e:
        raise RuntimeError('外部音色接口连不上：' + str(e)[:100])
    if not data or len(data) < 500:
        raise RuntimeError('外部音色接口返回的不是音频（Content-Type=%s）' % ctype)
    return data

def do_tts(payload):
    """返回 (结果字典, mp3 字节|None)。"""
    text = (payload.get('text') or '').strip()
    if not text:
        return ({'ok': False, 'error': '文字不能为空'}, None)
    if len(text) > 5000:
        return ({'ok': False, 'error': '单条文字太长了（上限 5000 字），拆成几条或批量吧'}, None)
    voice = payload.get('voice') or 'zh-CN-YunjianNeural'
    custom = get_custom_voice(voice)
    if not VOICE_RE.match(voice) and (not custom):
        return ({'ok': False, 'error': '音色名不合法'}, None)
    try:
        rate = int(float(payload.get('rate', 0)))
        pitch = int(float(payload.get('pitch', 0)))
        volume = int(float(payload.get('volume', 0)))
    except Exception:
        return ({'ok': False, 'error': 'rate/pitch/volume 要是数字'}, None)
    rate = max(-50, min(100, rate))
    pitch = max(-50, min(50, pitch))
    volume = max(-50, min(100, volume))
    normalize = _to_bool(payload.get('normalize'), True)
    save = _to_bool(payload.get('save'), True)
    filename = (payload.get('filename') or '').strip()
    prefix = (payload.get('prefix') or '').strip()
    tmpdir = tempfile.mkdtemp(prefix='voicedub_')
    try:
        raw_path = os.path.join(tmpdir, 'raw.mp3')
        t0 = time.time()
        ext_api = (custom or {}).get('api')
        if ext_api:
            try:
                with open(raw_path, 'wb') as f:
                    f.write(call_external_tts(ext_api, text, rate))
            except Exception as e:
                log('外部音色合成失败: ' + repr(e))
                return ({'ok': False, 'error': str(e)[:160]}, None)
        else:
            try:
                asyncio.run(_synth_async(text, voice, rate, pitch, volume, raw_path))
            except Exception as e:
                log('合成失败: ' + repr(e))
                return ({'ok': False, 'error': '合成失败：' + str(e)[:120] + '（检查一下网络，或确认音色是否可用）'}, None)
        if not os.path.exists(raw_path) or os.path.getsize(raw_path) < 500:
            return ({'ok': False, 'error': '服务没有返回音频，稍后再试'}, None)
        t_synth = time.time() - t0
        out_path = os.path.join(tmpdir, 'out.mp3')
        normalized = False
        if normalize and FFMPEG:
            if np is not None:
                try:
                    normalized = normalize_audio(raw_path, out_path)
                except Exception as e:
                    log('numpy 响度处理失败，改用 ffmpeg: ' + repr(e))
                    try:
                        normalized = normalize_to_target(raw_path, out_path)
                    except Exception as e2:
                        log('ffmpeg 响度处理失败: ' + repr(e2))
                        shutil.copyfile(raw_path, out_path)
                        normalized = False
            else:
                normalized = normalize_to_target(raw_path, out_path)
        else:
            shutil.copyfile(raw_path, out_path)
        t_norm = time.time() - t0 - t_synth
        vlabel = voice_label(voice, custom)
        comment = '朗读人：%s｜音色：%s｜语速：%+d%%' % (vlabel, voice, rate)
        write_id3(out_path, re.sub('\\s+', ' ', text).strip(), vlabel, comment, voice_id=voice, rate=rate)
        with open(out_path, 'rb') as f:
            data = f.read()
        dur = probe_duration(out_path)
        saved_name, saved_path = (None, None)
        suggested_name = (sanitize_name(filename) or default_stem(voice, text, custom, prefix)) + '.mp3'
        if save:
            os.makedirs(OUT_DIR, exist_ok=True)
            with _save_lock:
                if filename:
                    saved_name = (sanitize_name(filename) or '配音_' + time.strftime('%H%M%S')) + '.mp3'
                    saved_path = os.path.join(OUT_DIR, saved_name)
                else:
                    stem, saved_path = unique_path(default_stem(voice, text, custom, prefix))
                    saved_name = stem + '.mp3'
                try:
                    tmp_dst = saved_path + '.%d.tmp' % threading.get_ident()
                    with open(tmp_dst, 'wb') as f:
                        f.write(data)
                    os.replace(tmp_dst, saved_path)
                except Exception as e:
                    log('保存失败: ' + repr(e))
                    saved_path = None
        log('ok voice=%s rate=%d pitch=%d vol=%d len=%d dur=%s norm=%s file=%s synth=%.1fs norm=%.1fs' % (voice, rate, pitch, volume, len(text), dur, normalized, saved_name, t_synth, t_norm))
        result = {'ok': True, 'size': len(data), 'duration': dur, 'filename': saved_name, 'name': saved_name or suggested_name, 'saved': bool(saved_path), 'normalized': normalized, 'voice': voice, 'voice_label': vlabel, 'rate': rate, 'pitch': pitch, 'volume': volume, 'elapsed': round(time.time() - t0, 2)}
        return (result, data)
    finally:
        shutil.rmtree(tmpdir, ignore_errors=True)
API_INFO = {'app': APP_ID, 'name': '文字朗读 · 配音工具（AI 接口）', 'base': 'http://127.0.0.1:8765', 'docs': 'GET /api/docs 可读完整说明（Markdown）；请求/响应全部 JSON 带 CORS，浏览器和别的程序都能直接调', 'endpoints': {'GET /api/tts': {'desc': '一句话直接出 MP3 字节流（最常用，curl / 程序 fetch 都行）', 'query': {'text': '必填，要读的文字', 'voice': '音色 ID，默认 zh-CN-YunjianNeural（云健）', 'rate': '语速 -50~100，默认 0（常用参数可取 -6）', 'pitch': '音调 -50~50 Hz，默认 0', 'volume': '音量 -50~100，默认 0', 'normalize': '1/0，是否拉齐到 -15.5 LUFS，默认 1', 'save': '1/0，是否存进「生成音频」，默认 0', 'filename': '可选，存盘文件名（不含 .mp3）；不填则默认『[前缀_]朗读人_文字』命名（重名加 _2），同时写入 MP3 标签（艺术家=朗读人）', 'prefix': '可选，文件名前缀（如 demo），最终名『前缀_朗读人_文字.mp3』', 'raw': '1/0，1 直接返回 audio/mpeg 字节；0 返回 JSON（含 base64 与文件名）'}}, 'POST /api/tts': {'desc': 'JSON 调用，返回 JSON（含 base64）；body 里加 raw:true 则返回 audio/mpeg 字节', 'body': {'text': '必填', 'voice': '可选', 'rate': 0, 'pitch': 0, 'volume': 0, 'normalize': True, 'save': True, 'filename': '', 'prefix': '', 'raw': False}}, 'GET /api/voices': '内置音色列表（zh / other）+ 自定义音色列表（custom）', 'GET /api/custom-voices': '查看已导入的自定义音色', 'POST /api/custom-voices': '新增/更新自定义音色（导入别的音色）。Edge 音色：{"short":"zh-CN-YunjianNeural","label":"示例男声","desc":"改名/别名"}；外部音色：{"short":"my_voice","label":"我的音色","api":{"url":"https://.../v1/audio/speech","key":"sk-...","model":"tts-1","voice":"alloy"}}', 'DELETE /api/custom-voices?short=音色ID': '删除自定义音色', 'POST /api/reveal': '打开「生成音频」文件夹并选中指定文件（页面「在文件夹中显示」按钮用），body: {"filename":"…mp3"}', 'POST /api/panel': '打开桌面「拖拽窗」：列出生成音频里的真实 mp3，按住可直接拖进剪映', 'GET /api/sfx/local': '本地音效库（音效库 文件夹）列表；音频流在 /api/sfx/local/audio?file=文件名', 'GET /api/sfx/online': '在线音效库（GitHub wyzowl/sfx-kit，CC0 320 条）：?q=关键词&cat=分类&limit=80&offset=0，返回条目、分类、预览地址 /api/sfx/online/audio?id=…', 'POST /api/sfx/online/download': '把一条在线音效下载并转成 mp3 存进「音效库」，body: {"id":"whoosh-fast-hard"}', 'GET /api/docs': '完整接口说明（Markdown 文本）', 'GET /api/health': '健康检查'}, 'examples': {'curl_mp3': 'curl -G "http://127.0.0.1:8765/api/tts" --data-urlencode "text=欢迎使用文字朗读工具。" --data-urlencode "rate=-6" -o out.mp3', 'curl_add_voice': 'curl -X POST http://127.0.0.1:8765/api/custom-voices -H "Content-Type: application/json" -d "{\\"short\\":\\"zh-CN-YunjianNeural\\",\\"label\\":\\"示例男声\\"}"', 'python': "import requests; r=requests.get('http://127.0.0.1:8765/api/tts', params={'text':'欢迎使用文字朗读工具。','voice':'zh-CN-YunjianNeural','rate':-6}); open('a.mp3','wb').write(r.content)"}}
SFX_DIR = os.path.join(APP_DIR, '音效库')
SFX_CACHE_DIR = os.path.join(APP_DIR, '_sfx_cache')
SFX_CATALOG_FILE = os.path.join(SFX_CACHE_DIR, 'catalog.json')
SFX_WAV_DIR = os.path.join(SFX_CACHE_DIR, 'wav')
SFX_KIT_REPO = 'https://github.com/wyzowl/sfx-kit'
SFX_KIT_RAW = 'https://raw.githubusercontent.com/wyzowl/sfx-kit/main/'
SFX_AUDIO_EXTS = ('mp3', 'wav', 'm4a', 'flac', 'ogg')
SFX_CAT_CN = {'whooshes': '转场呼啸', 'reverse-whooshes': '反向呼啸', 'swishes-and-zips': '划过拉链', 'swipes': '滑动', 'pops': '弹出', 'impacts': '冲击', 'booms-and-bass': '低频重击', 'cinematic-hits': '电影重击', 'risers-and-fallers': '上升下降', 'notifications': '通知提示', 'interface': '界面音', 'digital': '数字科技', 'data': '数据', 'keyboard': '键盘', 'writing-and-drawing': '书写绘画', 'mechanical': '机械', 'foley': '拟音', 'everyday-props': '日常物件', 'shimmers': '闪光', 'tones': '音调', 'shape-changes': '形变', 'appear-and-vanish': '出现消失', 'bounce-spin-zoom': '弹跳旋转', 'phone': '手机', 'money': '金钱', 'time': '时间', 'logo-stings': '标志音', 'celebration': '庆祝'}
SFX_CN_ALIASES = {'转场': ['whoosh', 'transition', 'swish', 'whip', 'swipe'], '呼啸': ['whoosh'], '嗖': ['whoosh', 'swish', 'zip'], '扫': ['whoosh', 'swipe'], '提示': ['notification', 'notify', 'alert', 'chime', 'tone'], '叮': ['ding', 'chime', 'bell', 'notify'], '咚': ['boom', 'impact', 'bass', 'hit'], '冲击': ['impact', 'hit', 'boom', 'thump'], '重击': ['impact', 'boom', 'hit'], '上升': ['riser', 'rise', 'up'], '下降': ['faller', 'fall', 'down'], '弹出': ['pop'], '闪光': ['shimmer', 'sparkle', 'shine'], '星': ['shimmer', 'sparkle'], '打字': ['keyboard', 'typing', 'type'], '键盘': ['keyboard', 'key'], '点击': ['click', 'tap', 'interface'], '按钮': ['click', 'button', 'interface'], '失败': ['error', 'fail', 'wrong'], '错误': ['error', 'wrong'], '成功': ['success', 'correct', 'complete', 'confirm'], '完成': ['complete', 'success'], '金钱': ['money', 'coin', 'cash', 'register'], '收银': ['money', 'register', 'coin'], '庆祝': ['celebration', 'cheer', 'party'], '机械': ['mechanical', 'machine', 'gear'], '数据': ['data', 'digital'], '数字': ['digital', 'data'], '手机': ['phone', 'vibrate'], '反向': ['reverse'], '弹跳': ['bounce'], '旋转': ['spin'], '缩放': ['zoom'], '标志': ['logo', 'sting'], '倒计时': ['count', 'time', 'tick'], '时间': ['time', 'tick']}
_SFX_LOCK = threading.Lock()
_SFX_CATALOG = {'data': None, 'fetched': 0.0}

def _http_get(url, timeout=25):
    req = urllib.request.Request(url, headers={'User-Agent': 'voice-dubbing-tool-sfx/1.0'})
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return r.read()
SFX_KIT_MIRRORS = ['https://fastly.jsdelivr.net/gh/wyzowl/sfx-kit@main/', 'https://cdn.jsdelivr.net/gh/wyzowl/sfx-kit@main/', 'https://gcore.jsdelivr.net/gh/wyzowl/sfx-kit@main/', 'https://raw.githubusercontent.com/wyzowl/sfx-kit/main/']

def _sfx_fetch(rel, timeout=10):
    """按镜像顺序拉取 sfx-kit 仓库里的文件，单条线路超时就换下一条；总耗时封顶约 20s。"""
    last_err = None
    t0 = time.time()
    for base in SFX_KIT_MIRRORS:
        left = 20.0 - (time.time() - t0)
        if left < 2.0:
            break
        try:
            return _http_get(base + quote(rel), timeout=min(timeout, left))
        except Exception as e:
            last_err = e
            continue
    raise last_err if last_err is not None else RuntimeError('镜像全部不可用')

def sfx_catalog(force=False):
    """wyzowl/sfx-kit 的 sounds.json：内存 → 磁盘(7天) → GitHub 拉取；网络挂了用旧缓存兜底。"""
    with _SFX_LOCK:
        now = time.time()
        if not force and _SFX_CATALOG['data'] is not None and (now - _SFX_CATALOG['fetched'] < 6 * 3600):
            return _SFX_CATALOG['data']
        disk = None
        try:
            if os.path.isfile(SFX_CATALOG_FILE):
                with open(SFX_CATALOG_FILE, 'r', encoding='utf-8') as f:
                    d = json.load(f)
                if isinstance(d, dict) and d.get('sounds'):
                    disk = d
                    if not force and now - os.path.getmtime(SFX_CATALOG_FILE) < 7 * 86400:
                        _SFX_CATALOG['data'] = d
                        _SFX_CATALOG['fetched'] = now
                        return d
        except Exception:
            disk = None
        try:
            raw = _sfx_fetch('sounds.json', timeout=12)
            d = json.loads(raw.decode('utf-8'))
            if not isinstance(d, dict) or not d.get('sounds'):
                raise ValueError('catalog 格式异常')
            os.makedirs(SFX_CACHE_DIR, exist_ok=True)
            tmp = SFX_CATALOG_FILE + '.tmp'
            with open(tmp, 'wb') as f:
                f.write(raw)
            os.replace(tmp, SFX_CATALOG_FILE)
            _SFX_CATALOG['data'] = d
            _SFX_CATALOG['fetched'] = now
            return d
        except Exception as e:
            log('获取在线音效目录失败: ' + repr(e))
            if disk is not None:
                _SFX_CATALOG['data'] = disk
                _SFX_CATALOG['fetched'] = now
            return disk

def sfx_local_items():
    items = []
    try:
        if os.path.isdir(SFX_DIR):
            for fn in sorted(os.listdir(SFX_DIR), key=lambda x: x.lower()):
                p = os.path.join(SFX_DIR, fn)
                if not os.path.isfile(p) or fn.startswith('~') or fn.startswith('.'):
                    continue
                ext = fn.rsplit('.', 1)[-1].lower() if '.' in fn else ''
                if ext not in SFX_AUDIO_EXTS:
                    continue
                try:
                    st = os.stat(p)
                except Exception:
                    continue
                items.append({'file': fn, 'name': os.path.splitext(fn)[0], 'ext': ext, 'size': st.st_size, 'mtime': int(st.st_mtime)})
    except Exception:
        pass
    return items

def sfx_online_target_name(s):
    nm = str(s.get('name') or s.get('id') or 'sfx')
    cat = SFX_CAT_CN.get(str(s.get('category') or ''), str(s.get('category') or '音效'))
    base = '在线·%s·%s' % (cat, nm)
    base = re.sub('[\\\\/:*?"<>|\\r\\n\\t]+', ' ', base).strip(' .')
    if len(base) > 90:
        base = base[:90]
    return base + '.mp3'

def sfx_online_wav_path(s):
    os.makedirs(SFX_WAV_DIR, exist_ok=True)
    sid = re.sub('[^a-zA-Z0-9_.-]+', '_', str(s.get('id') or 'sfx'))
    return os.path.join(SFX_WAV_DIR, sid + '.wav')

def sfx_online_fetch_wav(s):
    p = sfx_online_wav_path(s)
    if os.path.isfile(p) and os.path.getsize(p) > 1000:
        return p
    rel = str(s.get('file') or '').lstrip('/')
    if not rel:
        raise ValueError('缺少文件路径')
    data = _sfx_fetch(rel, timeout=10)
    if not data or len(data) < 1000:
        raise ValueError('下载内容为空')
    tmp = p + '.tmp'
    with open(tmp, 'wb') as f:
        f.write(data)
    os.replace(tmp, p)
    return p

def sfx_online_download(s):
    os.makedirs(SFX_DIR, exist_ok=True)
    target = os.path.join(SFX_DIR, sfx_online_target_name(s))
    if os.path.isfile(target) and os.path.getsize(target) > 1000:
        return {'ok': True, 'file': os.path.basename(target), 'existed': True}
    wav = sfx_online_fetch_wav(s)
    tmp = target + '.tmp.mp3'
    r = run_hidden([FFMPEG, '-y', '-hide_banner', '-loglevel', 'error', '-i', wav, '-ar', '44100', '-b:a', '192k', tmp], capture_output=True, timeout=90)
    if r.returncode != 0 or not os.path.isfile(tmp) or os.path.getsize(tmp) < 1000:
        err = ''
        try:
            err = (r.stderr or b'').decode('utf-8', 'ignore')[-200:]
        except Exception:
            pass
        try:
            if os.path.isfile(tmp):
                os.remove(tmp)
        except Exception:
            pass
        raise RuntimeError('转码失败 ' + err)
    os.replace(tmp, target)
    return {'ok': True, 'file': os.path.basename(target), 'existed': False}

def sfx_online_by_id(sid):
    d = sfx_catalog()
    if d is None:
        return None
    for s in d.get('sounds') or []:
        if s.get('id') == sid:
            return s
    return None

def sfx_search(q, cat, limit=80, offset=0):
    d = sfx_catalog()
    if d is None:
        return (None, '连不上 GitHub 的在线音效库（检查网络后再试）')
    sounds = d.get('sounds') or []
    tokens = []
    for tok in re.split('\\s+', (q or '').strip().lower()):
        if not tok:
            continue
        if re.search('[\\u4e00-\\u9fff]', tok):
            exp = list(SFX_CN_ALIASES.get(tok) or [])
            for k, v in SFX_CAT_CN.items():
                if tok in v and k not in exp:
                    exp.append(k)
            if not exp:
                exp = [tok]
            tokens.append([x.lower() for x in exp])
        else:
            tokens.append([tok])
    picked = []
    for s in sounds:
        if cat and s.get('category') != cat:
            continue
        if tokens:
            hay = ' '.join([str(s.get('name') or ''), str(s.get('category') or ''), SFX_CAT_CN.get(str(s.get('category') or ''), ''), str(s.get('description') or ''), str(s.get('id') or ''), ' '.join(s.get('tags') or []), ' '.join(s.get('use_for') or [])]).lower()
            ok = True
            for grp in tokens:
                if not any((w in hay for w in grp)):
                    ok = False
                    break
            if not ok:
                continue
        picked.append(s)
    total = len(picked)
    page = picked[offset:offset + limit]
    have = set((it['file'] for it in sfx_local_items()))
    items = []
    for s in page:
        tgt = sfx_online_target_name(s)
        items.append({'id': s.get('id'), 'name': s.get('name'), 'category': s.get('category'), 'cat_cn': SFX_CAT_CN.get(str(s.get('category') or ''), str(s.get('category') or '')), 'desc': s.get('description') or '', 'use_for': (s.get('use_for') or [])[:3], 'tags': (s.get('tags') or [])[:6], 'duration': s.get('duration'), 'preview': '/api/sfx/online/audio?id=' + quote(str(s.get('id') or '')), 'target': tgt, 'downloaded': tgt in have})
    counts = {}
    for s in sounds:
        c = str(s.get('category') or '')
        counts[c] = counts.get(c, 0) + 1
    cats = [{'key': c, 'cn': SFX_CAT_CN.get(c, c), 'count': n} for c, n in sorted(counts.items(), key=lambda kv: (-kv[1], kv[0]))]
    return ({'ok': True, 'total_catalog': len(sounds), 'matched': total, 'items': items, 'categories': cats, 'meta': {'repo': SFX_KIT_REPO, 'license': 'CC0-1.0', 'credit': 'SFX Kit by Wyzowl (https://github.com/wyzowl/sfx-kit)', 'name': d.get('name') or 'SFX Kit', 'homepage': d.get('homepage') or SFX_KIT_REPO}}, None)

class Handler(BaseHTTPRequestHandler):
    server_version = 'VoiceDubbing/2.0'

    def log_message(self, fmt, *args):
        log('%s %s' % (self.address_string(), fmt % args))

    def _cors(self):
        self.send_header('Access-Control-Allow-Origin', '*')
        self.send_header('Access-Control-Allow-Methods', 'GET, POST, DELETE, OPTIONS')
        self.send_header('Access-Control-Allow-Headers', 'Content-Type, Authorization')
        self.send_header('Access-Control-Expose-Headers', 'X-Filename, X-Saved, X-Duration, X-Normalized, X-Voice-Name')

    def _send(self, code, body, ctype, extra=None):
        try:
            self.send_response(code)
            self.send_header('Content-Type', ctype)
            self.send_header('Content-Length', str(len(body)))
            self.send_header('Cache-Control', 'no-store')
            self._cors()
            if extra:
                for k, v in extra.items():
                    self.send_header(k, v)
            self.end_headers()
            self.wfile.write(body)
        except Exception as e:
            log('send err: ' + repr(e))

    def _json(self, obj, code=200):
        self._send(code, json.dumps(obj, ensure_ascii=False).encode('utf-8'), 'application/json; charset=utf-8')

    def _read_json(self):
        try:
            n = int(self.headers.get('Content-Length') or 0)
        except Exception:
            n = 0
        if n <= 0 or n > 500 * 1024:
            return {}
        try:
            return json.loads(self.rfile.read(n).decode('utf-8'))
        except Exception:
            return {}

    def _query(self):
        return {k: v[0] for k, v in parse_qs(urlparse(self.path).query, keep_blank_values=True).items()}

    def _send_file(self, path, ctype):
        """带 Range 的音频流式发送（HTML5 audio 可拖动进度）。"""
        try:
            size = os.path.getsize(path)
            rng = self.headers.get('Range') or ''
            start, end, code = (0, size - 1, 200)
            if rng.startswith('bytes='):
                try:
                    part = rng[6:].split(',')[0].strip().split('-')
                    if part[0] == '':
                        start = max(0, size - int(part[1]))
                    else:
                        start = int(part[0])
                        if len(part) > 1 and part[1]:
                            end = int(part[1])
                    if start < 0:
                        start = 0
                    if end >= size:
                        end = size - 1
                    if start > end:
                        start, end = (0, size - 1)
                    code = 206
                except Exception:
                    start, end, code = (0, size - 1, 200)
            length = max(0, end - start + 1)
            self.send_response(code)
            self.send_header('Content-Type', ctype)
            self.send_header('Accept-Ranges', 'bytes')
            self.send_header('Content-Length', str(length))
            if code == 206:
                self.send_header('Content-Range', 'bytes %d-%d/%d' % (start, end, size))
            self.send_header('Cache-Control', 'no-store')
            self._cors()
            self.end_headers()
            with open(path, 'rb') as f:
                f.seek(start)
                remain = length
                while remain > 0:
                    chunk = f.read(min(65536, remain))
                    if not chunk:
                        break
                    self.wfile.write(chunk)
                    remain -= len(chunk)
        except Exception as e:
            log('send_file err: ' + repr(e))

    def _reply_tts(self, res, data, want_raw):
        if want_raw and res.get('ok') and (data is not None):
            hdr = {'Content-Disposition': 'inline; filename="tts.mp3"', 'X-Voice-Name': quote(res.get('voice_label') or ''), 'X-Filename': quote(res.get('filename') or res.get('name') or 'tts.mp3'), 'X-Saved': '1' if res.get('saved') else '0', 'X-Normalized': '1' if res.get('normalized') else '0'}
            if res.get('duration') is not None:
                hdr['X-Duration'] = str(res['duration'])
            self._send(200, data, 'audio/mpeg', hdr)
            return
        out = dict(res)
        if out.get('ok') and data is not None:
            out['audio'] = base64.b64encode(data).decode('ascii')
        self._json(out)

    def do_OPTIONS(self):
        self._send(204, b'', 'text/plain')

    def do_GET(self):
        u = urlparse(self.path)
        path = u.path
        q = self._query()
        if path in ('/', '/index.html'):
            p = os.path.join(APP_DIR, 'index.html')
            if not os.path.exists(p):
                self._send(404, 'index.html 不存在'.encode('utf-8'), 'text/plain; charset=utf-8')
                return
            with open(p, 'rb') as f:
                self._send(200, f.read(), 'text/html; charset=utf-8')
        elif path == '/favicon.ico':
            if os.path.exists(ICON_FILE):
                with open(ICON_FILE, 'rb') as f:
                    self._send(200, f.read(), 'image/x-icon')
            else:
                self._send(404, b'', 'image/x-icon')
        elif path == '/api':
            self._json(dict(API_INFO, ok=True))
        elif path == '/api/health':
            self._json({'ok': True, 'app': APP_ID, 'ffmpeg': bool(FFMPEG), 'ffmpeg_path': FFMPEG or '', 'numpy': np is not None, 'runtime': sys.executable})
        elif path == '/api/docs':
            try:
                if os.path.exists(DOC_FILE):
                    with open(DOC_FILE, 'rb') as f:
                        body = f.read()
                else:
                    body = ('# AI 接口\n\n' + json.dumps(API_INFO, ensure_ascii=False, indent=2)).encode('utf-8')
            except Exception:
                body = b'# AI API\n'
            self._send(200, body, 'text/markdown; charset=utf-8')
        elif path == '/api/voices':
            self._json(voices_payload())
        elif path == '/api/custom-voices':
            self._json({'ok': True, 'voices': load_custom_voices()})
        elif path == '/api/tts':
            payload = {'text': q.get('text', ''), 'voice': q.get('voice') or 'zh-CN-YunjianNeural', 'rate': q.get('rate', 0), 'pitch': q.get('pitch', 0), 'volume': q.get('volume', 0), 'normalize': _to_bool(q.get('normalize'), True), 'save': _to_bool(q.get('save'), False), 'filename': q.get('filename', ''), 'prefix': q.get('prefix', '')}
            want_raw = _to_bool(q.get('raw'), True)
            res, data = do_tts(payload)
            self._reply_tts(res, data, want_raw)
        elif path == '/api/sfx/local':
            self._json({'ok': True, 'dir': SFX_DIR, 'items': sfx_local_items()})
        elif path == '/api/sfx/local/audio':
            fn = q.get('file', '')
            if not fn or '/' in fn or '\\' in fn or ('..' in fn):
                self._send(400, b'bad file', 'text/plain')
                return
            p = os.path.normpath(os.path.join(SFX_DIR, fn))
            if not p.startswith(os.path.normpath(SFX_DIR)) or not os.path.isfile(p):
                self._send(404, b'not found', 'text/plain')
                return
            ext = fn.rsplit('.', 1)[-1].lower() if '.' in fn else ''
            ctype = {'mp3': 'audio/mpeg', 'wav': 'audio/wav', 'm4a': 'audio/mp4', 'flac': 'audio/flac', 'ogg': 'audio/ogg'}.get(ext, 'application/octet-stream')
            self._send_file(p, ctype)
        elif path == '/api/sfx/online':
            try:
                limit = max(1, min(200, int(q.get('limit') or 80)))
                offset = max(0, int(q.get('offset') or 0))
            except Exception:
                limit, offset = (80, 0)
            res, err = sfx_search(q.get('q', ''), q.get('cat', ''), limit, offset)
            if res is None:
                self._json({'ok': False, 'error': err or '获取失败'})
            else:
                self._json(res)
        elif path == '/api/sfx/online/audio':
            try:
                sid = q.get('id', '')
                s = sfx_online_by_id(sid)
                if not s:
                    self._send(404, b'unknown sound id', 'text/plain')
                    return
                wav = sfx_online_fetch_wav(s)
                self._send_file(wav, 'audio/wav')
            except Exception as e:
                log('在线音效音频代理失败: ' + repr(e))
                self._send(502, ('upstream error: ' + str(e)[:100]).encode('utf-8'), 'text/plain; charset=utf-8')
        else:
            self._send(404, b'not found', 'text/plain')

    def do_POST(self):
        path = urlparse(self.path).path
        q = self._query()
        if path == '/api/tts':
            try:
                payload = self._read_json()
                want_raw = _to_bool(payload.get('raw'), False) or _to_bool(q.get('raw'), False)
                res, data = do_tts(payload)
                self._reply_tts(res, data, want_raw)
            except Exception as e:
                log('tts 异常: ' + traceback.format_exc())
                self._json({'ok': False, 'error': '服务内部错误：' + str(e)[:100]})
        elif path == '/api/panel':
            self._json({'ok': open_drag_panel()})
        elif path == '/api/sfx/online/download':
            try:
                body = self._read_json() or {}
                sid = str(body.get('id') or q.get('id') or '')
                s = sfx_online_by_id(sid)
                if not s:
                    self._json({'ok': False, 'error': '找不到这条在线音效'})
                    return
                r = sfx_online_download(s)
                r['items'] = sfx_local_items()
                self._json(r)
            except Exception as e:
                log('下载在线音效失败: ' + traceback.format_exc())
                self._json({'ok': False, 'error': '下载失败：' + str(e)[:140]})
        elif path == '/api/reveal':
            try:
                name = os.path.basename(str((self._read_json() or {}).get('filename') or '').strip())
                out_full = os.path.normpath(OUT_DIR)
                target = os.path.normpath(os.path.join(out_full, name)) if name else out_full
                if not target.startswith(out_full) or not os.path.exists(target):
                    target = out_full
                if not os.path.exists(target):
                    self._json({'ok': False, 'error': '「生成音频」文件夹不存在'})
                    return
                if os.path.isdir(target):
                    os.startfile(target)
                else:
                    subprocess.Popen('explorer.exe /select,"%s"' % target)
                self._json({'ok': True})
            except Exception as e:
                self._json({'ok': False, 'error': str(e)[:100]})
        elif path == '/api/custom-voices':
            try:
                r = add_custom_voice(self._read_json())
                if r.get('ok'):
                    r['voices'] = voices_payload()
                self._json(r)
            except Exception as e:
                self._json({'ok': False, 'error': str(e)[:120]})
        else:
            self._send(404, b'not found', 'text/plain')

    def do_DELETE(self):
        u = urlparse(self.path)
        if u.path == '/api/custom-voices':
            q = self._query()
            short = q.get('short', '')
            if not short:
                short = (self._read_json() or {}).get('short', '')
            r = delete_custom_voice(short)
            if r.get('ok'):
                r['voices'] = voices_payload()
            self._json(r)
        else:
            self._send(404, b'not found', 'text/plain')
PANEL_PS1 = os.path.join(APP_DIR, 'drag_panel.ps1')
PANEL_EXE = os.path.join(APP_DIR, 'drag_panel.exe')

def _signal_drag_panel():
    """若拖拽窗进程已预热常驻，直接发命名事件让它秒开（<50ms，不用重新冷启动 exe）。"""
    try:
        import ctypes
        from ctypes import wintypes
        k32 = ctypes.WinDLL('kernel32', use_last_error=True)
        k32.OpenEventW.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.LPCWSTR]
        k32.OpenEventW.restype = wintypes.HANDLE
        k32.SetEvent.argtypes = [wintypes.HANDLE]
        k32.SetEvent.restype = wintypes.BOOL
        k32.CloseHandle.argtypes = [wintypes.HANDLE]
        h = k32.OpenEventW(2, False, 'Local\\VoiceDubbing_DragPanel_Show')
        if not h:
            return False
        ok = bool(k32.SetEvent(h))
        k32.CloseHandle(h)
        return ok
    except Exception:
        return False

def prewarm_drag_panel():
    """服务启动后后台预热拖拽窗（隐藏常驻），之后点「拖拽窗」几乎瞬间弹出。"""
    if os.name != 'nt' or not os.path.isfile(PANEL_EXE):
        return
    try:
        subprocess.Popen([PANEL_EXE, '--prewarm'], cwd=APP_DIR, creationflags=134217728)
    except Exception as e:
        log('预热拖拽窗失败: ' + repr(e))

def open_drag_panel():
    """打开桌面「拖拽窗」：列表（配音+音效库）里的真实文件可直接拖进剪映（CF_HDROP），点窗口把剪映切前台。"""
    if os.name != 'nt':
        return False
    try:
        if _signal_drag_panel():
            return True
        if os.path.isfile(PANEL_EXE):
            subprocess.Popen([PANEL_EXE], cwd=APP_DIR, creationflags=134217728)
            return True
        if os.path.isfile(PANEL_PS1):
            ps = os.path.join(os.environ.get('WINDIR', 'C:\\Windows'), 'System32', 'WindowsPowerShell', 'v1.0', 'powershell.exe')
            if not os.path.isfile(ps):
                ps = 'powershell.exe'
            subprocess.Popen([ps, '-NoProfile', '-ExecutionPolicy', 'Bypass', '-STA', '-WindowStyle', 'Hidden', '-File', PANEL_PS1], creationflags=134217728)
            return True
        return False
    except Exception as e:
        log('打开拖拽窗失败: ' + repr(e))
        return False

def _is_our_server(port):
    try:
        with urllib.request.urlopen('http://%s:%d/api/health' % (HOST, port), timeout=1.2) as r:
            d = json.loads(r.read().decode('utf-8'))
            return d.get('app') == APP_ID
    except Exception:
        return False

def main():
    no_browser = '--no-browser' in sys.argv
    log('==== server starting, python=%s ffmpeg=%s ====' % (sys.executable, FFMPEG))
    os.makedirs(OUT_DIR, exist_ok=True)
    try:
        os.makedirs(SFX_DIR, exist_ok=True)
    except Exception:
        pass
    if not os.path.exists(CUSTOM_FILE):
        try:
            with open(CUSTOM_FILE, 'w', encoding='utf-8') as f:
                json.dump({'voices': []}, f, ensure_ascii=False, indent=2)
        except Exception:
            pass
    port = None
    for p in range(BASE_PORT, BASE_PORT + 20):
        if _is_our_server(p):
            if not no_browser:
                webbrowser.open('http://%s:%d/' % (HOST, p))
            return
        try:
            httpd = ThreadingHTTPServer((HOST, p), Handler)
            httpd.daemon_threads = True
            port = p
            break
        except OSError:
            continue
    if port is None:
        log('找不到可用端口')
        return
    url = 'http://%s:%d/' % (HOST, port)
    log('listening ' + url)
    threading.Timer(0.9, prewarm_drag_panel).start()
    if not no_browser:
        threading.Timer(0.7, lambda: webbrowser.open(url)).start()
    threading.Thread(target=get_voices_builtin, daemon=True).start()
    try:
        httpd.serve_forever()
    except KeyboardInterrupt:
        pass
if __name__ == '__main__':
    try:
        main()
    except Exception:
        log('fatal: ' + traceback.format_exc())
