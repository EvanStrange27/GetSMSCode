Option Explicit

Dim shell, fso, root, app
Set shell = CreateObject("WScript.Shell")
Set fso = CreateObject("Scripting.FileSystemObject")

root = fso.GetParentFolderName(WScript.ScriptFullName)
app = root & "\bin\Release\net8.0-windows10.0.19041.0\GetSMSCode.exe"

If Not fso.FileExists(app) Then
    MsgBox "GetSMSCode.exe was not found. Build the project first: dotnet build -c Release", vbExclamation, "GetSMSCode"
    WScript.Quit 1
End If

shell.Run """" & app & """ --replace-existing", 0, False
