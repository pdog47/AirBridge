param([string]$OutputDirectory=$PSScriptRoot)
Push-Location $PSScriptRoot
try {
 $framework="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
 $metadata="$env:windir\System32\WinMetadata"
 $refs=@("System.Runtime","System.Runtime.WindowsRuntime","System.Runtime.InteropServices.WindowsRuntime","System.Collections","System.Threading.Tasks") | ForEach-Object {"/r:$framework\$_.dll"}
 $refs+=@("Devices","Foundation","Storage","Media") | ForEach-Object {"/r:$metadata\Windows.$_.winmd"}
 $refs+="/r:$env:windir\Microsoft.NET\assembly\GAC_MSIL\System.Speech\v4.0_4.0.0.0__31bf3856ad364e35\System.Speech.dll"
 & "$framework\csc.exe" /nologo /target:winexe /platform:x64 "/out:$OutputDirectory\AirBridge.exe" @refs MousePodsHold.cs /resource:MousePods/LICENSE,MousePods.LICENSE /resource:MousePods/NOTICE,MousePods.NOTICE /resource:../brand/AirBridge.png,AirBridge.png /resource:../brand/Pup.ico,Pup.ico /win32icon:../brand/Pup.ico Brand.cs /r:System.Numerics.dll /r:System.Numerics.Vectors.dll AirMouse.cs TargetGuide.cs AirMouseGuide.cs StemClicks.cs AudioGuard.cs Audio.cs Battery.cs Popup.cs Home.cs Meter.cs Macros.cs HoldGate.cs Tracker.cs AirBridge.cs Updates.cs UpdateInstaller.cs AppAudioRouting.cs StremioSessionGuard.cs BudModes.cs DirectionalNods.cs HeadDialMotion.cs HeadDialController.cs HeadDialForm.cs HeadMouseMotion.cs HeadMouseTilt.cs HeadMouseController.cs
 if ($LASTEXITCODE) { exit $LASTEXITCODE }
 # Self-test binary: same sources with AIRBRIDGE_TEST; Main runs Probe and exits with the miss count.
 & "$framework\csc.exe" /nologo /target:exe /platform:x64 /define:AIRBRIDGE_TEST "/out:$OutputDirectory\AirBridge.Test.exe" @refs MousePodsHold.cs /resource:MousePods/LICENSE,MousePods.LICENSE /resource:MousePods/NOTICE,MousePods.NOTICE /resource:../brand/AirBridge.png,AirBridge.png /resource:../brand/Pup.ico,Pup.ico /win32icon:../brand/Pup.ico Brand.cs /r:System.Numerics.dll /r:System.Numerics.Vectors.dll AirMouse.cs TargetGuide.cs AirMouseGuide.cs StemClicks.cs AudioGuard.cs Audio.cs Battery.cs Popup.cs Home.cs Meter.cs Macros.cs HoldGate.cs Tracker.cs AirBridge.cs Updates.cs UpdateInstaller.cs AppAudioRouting.cs StremioSessionGuard.cs BudModes.cs DirectionalNods.cs HeadDialMotion.cs HeadDialController.cs HeadDialForm.cs HeadMouseMotion.cs HeadMouseTilt.cs HeadMouseController.cs ..\tests\HeadDialLiveTests.cs ..\tests\DirectionalNodsTests.cs ..\tests\HeadMouseMotionTests.cs ..\tests\HeadMouseTiltTests.cs ..\tests\HeadMouseControllerTests.cs ..\tests\AirMouseTests.cs
 exit $LASTEXITCODE
} finally { Pop-Location }
