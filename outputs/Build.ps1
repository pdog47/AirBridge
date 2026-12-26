Set-Location $PSScriptRoot
$framework="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$metadata="$env:windir\System32\WinMetadata"
$refs=@("System.Runtime","System.Runtime.WindowsRuntime","System.Runtime.InteropServices.WindowsRuntime","System.Collections","System.Threading.Tasks") | ForEach-Object {"/r:$framework\$_.dll"}
$refs+=@("Devices","Foundation","Storage","Media") | ForEach-Object {"/r:$metadata\Windows.$_.winmd"}
& "$framework\csc.exe" /nologo /target:winexe /platform:x64 /out:AirBridge.exe @refs Audio.cs Battery.cs Popup.cs Home.cs Meter.cs Macros.cs HoldGate.cs Tracker.cs AirBridge.cs Updates.cs
exit $LASTEXITCODE
