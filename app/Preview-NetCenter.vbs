Option Explicit
Dim fso, shell, exe
Set fso = CreateObject("Scripting.FileSystemObject")
Set shell = CreateObject("WScript.Shell")
exe = fso.BuildPath(fso.GetParentFolderName(WScript.ScriptFullName), "NetCenter.exe")
shell.Run """" & exe & """ --demo", 1, False
