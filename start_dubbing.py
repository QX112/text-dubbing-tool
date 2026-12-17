# -*- coding: utf-8 -*-
"""推荐启动入口（带端口占用保护）。

用法:
    python start_dubbing.py
    python start_dubbing.py --port 8766
    python start_dubbing.py --no-browser

Windows 上标准的 ThreadingHTTPServer 默认开启 SO_REUSEADDR，会允许两个进程同时绑定同一个端口；
这里在 Windows 关掉该选项，端口被别的程序占用时会自动顺延到下一个端口，避免请求串到旧服务。
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)

import tts_server as core


class _NoDupBindServer(core.ThreadingHTTPServer):
    allow_reuse_address = os.name != 'nt'
    daemon_threads = True


core.ThreadingHTTPServer = _NoDupBindServer

args = sys.argv[1:]
if '--port' in args:
    i = args.index('--port')
    if i + 1 < len(args):
        try:
            core.BASE_PORT = int(args[i + 1])
        except ValueError:
            pass
        del args[i:i + 2]
        sys.argv[1:] = args

if __name__ == '__main__':
    core.main()
