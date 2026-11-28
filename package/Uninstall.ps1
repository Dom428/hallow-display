# Hallow Display uninstaller (run from Windows Settings > Apps, or directly).
# The running app is asked to quit first, so any display change it made (a game profile's mode / HDR / brightness, the night tint,
# a monitor in standby) is put back before it goes.
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Hallow Display'
Add-Type -AssemblyName System.Windows.Forms
$keep = [System.Windows.Forms.MessageBox]::Show("Uninstall Hallow Display?`n`nKeep your settings (game profiles, window layouts, hotkeys) in case you reinstall?", 'Uninstall Hallow Display', 'YesNoCancel', 'Question')
if ($keep -eq 'Cancel') { return }
$exe = Join-Path $dest 'HallowDisplay.exe'
if ((Get-Process HallowDisplay -ErrorAction SilentlyContinue) -and (Test-Path $exe)) { & $exe --cmd quit | Out-Null; Start-Sleep -Seconds 2 }
Get-Process HallowDisplay -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 600
$data = Join-Path $env:APPDATA 'HallowDisplay'
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'HallowDisplay' -ErrorAction SilentlyContinue
foreach ($dir in [Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop')) { Remove-Item (Join-Path $dir 'Hallow Display.lnk') -ErrorAction SilentlyContinue }
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\HallowDisplay' -Recurse -ErrorAction SilentlyContinue
# restore.json stays if it's still there (a change wasn't put back): a reinstall puts it back. Otherwise the data folder goes if you said so.
if ($keep -eq 'No' -and -not (Test-Path (Join-Path $data 'restore.json'))) { Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue }
# the folder holds this script, so remove it a moment after we exit
Start-Process cmd.exe -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$dest`"" -WindowStyle Hidden
[System.Windows.Forms.MessageBox]::Show('Hallow Display is uninstalled. Your monitors are as they were before it changed anything.', 'Hallow Display') | Out-Null
