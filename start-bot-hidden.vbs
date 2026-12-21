' Starts Ada Bong without any window. Output goes to logs\bot.log. Stop with stop-bot.bat
Set fso = CreateObject("Scripting.FileSystemObject")
dir = fso.GetParentFolderName(WScript.ScriptFullName)
CreateObject("WScript.Shell").Run """" & dir & "\start-bot.bat"" log", 0, False
