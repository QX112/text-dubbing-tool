' Silent launcher: starts the local TTS server with no console window.
Set fso = CreateObject("Scripting.FileSystemObject")
Set sh = CreateObject("WScript.Shell")
base = fso.GetParentFolderName(WScript.ScriptFullName)
pyw = base & "\runtime\python\pythonw.exe"
If Not fso.FileExists(pyw) Then pyw = "pythonw.exe"
script = base & "\start_dubbing.py"
If Not fso.FileExists(script) Then script = base & "\tts_server.py"
sh.Run """" & pyw & """ """ & script & """", 0, False
