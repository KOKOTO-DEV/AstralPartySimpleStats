param([string]$Plugin = "$PSScriptRoot/../src/bin/Release/net6.0/AstralPartySimpleStats.dll", [string]$Output = "$PSScriptRoot/../dist")
$ErrorActionPreference = 'Stop'
$Plugin = (Resolve-Path -LiteralPath $Plugin).Path
New-Item -ItemType Directory -Force $Output | Out-Null
$Output = (Resolve-Path -LiteralPath $Output).Path
$hash = (Get-FileHash -LiteralPath $Plugin -Algorithm SHA256).Hash
$generated = Join-Path $Output 'PayloadInfo.cs'
Set-Content -LiteralPath $generated -Encoding UTF8 -Value ('internal static class PayloadInfo { internal const string Hash = "' + $hash + '"; }')
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
& $compiler /nologo /target:winexe /optimize+ /codepage:65001 "/out:$Output\AstralPartySimpleStats-1.1.0-Setup.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "/resource:$Plugin,AstralPartySimpleStats.dll" "$PSScriptRoot\Setup.cs" "$PSScriptRoot\..\src\Localization.cs" $generated
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
& $compiler /nologo /target:exe /optimize+ /codepage:65001 /main:InstallerTests "/out:$Output\InstallerTests.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "/resource:$Plugin,AstralPartySimpleStats.dll" "$PSScriptRoot\Setup.cs" "$PSScriptRoot\..\src\Localization.cs" "$PSScriptRoot\Tests.cs" $generated
if ($LASTEXITCODE -ne 0) { throw 'Installer test build failed.' }
& "$Output\InstallerTests.exe"
if ($LASTEXITCODE -ne 0) { throw 'Installer tests failed.' }

