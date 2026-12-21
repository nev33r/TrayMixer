# Builds TrayMixer.exe with the C# compiler built into Windows (.NET Framework 4.x)
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /target:winexe /codepage:65001 /optimize /out:TrayMixer.exe `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll TrayMixer.cs
if ($LASTEXITCODE -eq 0) { Write-Host 'Done: TrayMixer.exe' }

