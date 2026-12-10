Option Explicit

Dim shell, fso, wmi, procs, exePath
Set shell = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")

' Prevent duplicate instances
Set wmi = GetObject("winmgmts:\\.\root\cimv2")
Set procs = wmi.ExecQuery("SELECT ProcessId FROM Win32_Process WHERE Name = 'cleverswitch.exe'")
If procs.Count > 0 Then
    WScript.Quit 0
End If

exePath = shell.ExpandEnvironmentStrings("%LOCALAPPDATA%\Programs\CleverSwitch\cleverswitch.exe")
If Not fso.FileExists(exePath) Then
    WScript.Quit 1
End If

shell.CurrentDirectory = shell.ExpandEnvironmentStrings("%USERPROFILE%")
shell.Run Chr(34) & exePath & Chr(34), 0, False
