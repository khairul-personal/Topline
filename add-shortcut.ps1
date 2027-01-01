# Adds "Topline Settings" to the Start menu.
$folder = [Environment]::GetFolderPath('Programs')
$link = (New-Object -ComObject WScript.Shell).CreateShortcut("$folder\Topline Settings.lnk")
$link.TargetPath = "$PSScriptRoot\Topline.exe"
$link.Arguments = '--settings'
$link.WorkingDirectory = $PSScriptRoot
$link.Save()
"Shortcut saved: $(Test-Path "$folder\Topline Settings.lnk")"
