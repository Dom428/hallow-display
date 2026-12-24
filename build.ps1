# Builds HallowDisplay.exe with the C# compiler that ships with Windows (.NET Framework 4.8) - nothing to install.
#   .\build.ps1          the app
#   .\build.ps1 -Tests   also tests\DisplayTests.exe (profile apply / restore order and the crash-restore file, mode checks, DDC
#                        throttling, layout keys and restore rules, night-mode ramps, pipe / status contents; 1.1: fades, presets, sun
#                        maths and schedule, VCP capability parsing, per-app rules, clone monitors; 1.2: colour temperature
#                        ramps with night mode on top, the OSD, the new hotkeys and pipe commands; 1.5: per-monitor sun
#                        curves, a fake light sensor, colour that follows the sun, ramp fades - all on FAKE monitors
#                        and windows; 1.6: input switching from the flyout / hotkeys (asked on a screen that stays on), evening colour
#                        per monitor; 1.7: rules for programs that are not running, per-monitor DPI placement, sharpness / picture mode;
#                        1.8: picture mode and sharpness in game profiles;
#                        the tests never touch a real display setting, gamma ramp, DDC/CI write or window)
#   src\app.manifest (1.7) is embedded in both: per-monitor v2 DPI, asInvoker
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'HallowDisplay.exe'
$refs = "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$wpf\UIAutomationProvider.dll", "$wpf\UIAutomationTypes.dll", "$fw\System.Xaml.dll",
    "$fw\System.Windows.Forms.dll", "$fw\System.Drawing.dll", "$fw\System.Runtime.Serialization.dll", "$fw\System.Core.dll", "$fw\System.IO.Compression.dll", "$fw\System.IO.Compression.FileSystem.dll",
    "$fw\System.Web.Extensions.dll", "$fw\System.Management.dll"
$common = @('/nologo', '/optimize+', "/win32icon:$src\hallow.ico", "/win32manifest:$src\app.manifest", "/resource:$src\Theme.xaml,HallowDisplay.Theme.xaml", "/resource:$src\hallow.ico,HallowDisplay.hallow.ico") + ($refs | ForEach-Object { "/reference:$_" })
$files = Get-ChildItem $src -Filter *.cs | ForEach-Object FullName
& "$fw\csc.exe" @($common + @('/target:winexe', "/out:$out", '/main:HallowDisplay.Program') + $files)
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
"Built $out ($([math]::Round((Get-Item $out).Length / 1KB)) KB)"
if ($Tests) {
    $t = Join-Path $PSScriptRoot 'tests\DisplayTests.exe'
    & "$fw\csc.exe" @($common + @('/target:exe', "/out:$t", '/main:HallowDisplay.Tests.Run') + $files + (Get-ChildItem (Join-Path $PSScriptRoot 'tests') -Filter *.cs | ForEach-Object FullName))
    if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
    "Built $t"
}
