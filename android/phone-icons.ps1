# Hides the phone's own top bar icons that Topline shows itself, or brings them back. The phone must be connected with USB debugging on.
#   .\phone-icons.ps1 hide      .\phone-icons.ps1 show
# notification_icon and net_speed_on_off are Infinix (XOS) settings; other phones ignore them.
param([Parameter(Mandatory)][ValidateSet('hide', 'show')][string]$Do, [string]$Tools = "$env:USERPROFILE\AndroidTools")
$adb = (Get-ChildItem $Tools -Filter adb.exe -Recurse | Select-Object -First 1).FullName
if (-not $adb) { throw "adb.exe not found under $Tools" }
if ($Do -eq 'hide') {
    & $adb shell settings put secure icon_blacklist 'clock,wifi,mobile,battery,phone_signal,call_strength,no_calling,vpn,volume,mute,zen,alarm_clock,bluetooth,data_saver,nfc,headset,hotspot,rotate'
    & $adb shell settings put global notification_icon 0
    & $adb shell settings put global net_speed_on_off 0
    # Also hides the VoLTE signs. Android forgets this one when the phone restarts: run 'hide' again then.
    & $adb shell cmd statusbar send-disable-flag system-icons clock notification-icons
} else {
    & $adb shell settings delete secure icon_blacklist
    & $adb shell settings put global notification_icon 1
    & $adb shell settings put global net_speed_on_off 1
    & $adb shell settings put global heads_up_notifications_enabled 1
    & $adb shell cmd statusbar send-disable-flag none
}
if ($LASTEXITCODE) { throw 'The phone did not accept it. Is it connected?' }
"Done: $Do"
