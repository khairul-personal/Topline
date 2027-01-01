# Adds "TopIsland Settings" to the Start menu.
$folder = [Environment]::GetFolderPath('Programs')
$link = (New-Object -ComObject WScript.Shell).CreateShortcut("$folder\TopIsland Settings.lnk")
$link.TargetPath = "$PSScriptRoot\TopIsland.exe"
$link.Arguments = '--settings'
$link.WorkingDirectory = $PSScriptRoot
$link.Save()
"Shortcut saved: $(Test-Path "$folder\TopIsland Settings.lnk")"
