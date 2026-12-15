param([string]$Output = "$PSScriptRoot/dist/release")
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force $Output | Out-Null
$Output = (Resolve-Path $Output).Path
$version = (Get-Content "$PSScriptRoot/VERSION" -Raw).Trim()
if ($version -ne '1.0.1') { throw 'Update installer version constants before packaging another version.' }
$dll = Join-Path $PSScriptRoot 'src/bin/Release/net6.0/AstralPartySimpleStats.dll'
$exe = Join-Path $PSScriptRoot "dist/AstralPartySimpleStats-$version-Setup.exe"
if ([Reflection.AssemblyName]::GetAssemblyName($dll).Version.ToString() -ne '1.0.1.0') { throw 'Plugin version mismatch.' }
if ([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion -ne '1.0.1.0') { throw 'Installer version mismatch.' }
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Write-Zip([string]$Destination, [hashtable]$Files) {
    if (Test-Path -LiteralPath $Destination) { Remove-Item -LiteralPath $Destination }
    $archive = [IO.Compression.ZipFile]::Open($Destination, [IO.Compression.ZipArchiveMode]::Create)
    try { foreach ($name in ($Files.Keys | Sort-Object)) { [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $Files[$name], $name, [IO.Compression.CompressionLevel]::Optimal) | Out-Null } }
    finally { $archive.Dispose() }
}
Copy-Item -LiteralPath $exe -Destination $Output -Force
$manual = @{ 'BepInEx/plugins/AstralPartySimpleStats/AstralPartySimpleStats.dll' = $dll; 'README.md' = "$PSScriptRoot/README.md"; 'LICENSE' = "$PSScriptRoot/LICENSE" }
Write-Zip "$Output/AstralPartySimpleStats-$version.zip" $manual
$source = @{}
Get-ChildItem -LiteralPath $PSScriptRoot -Recurse -File | ForEach-Object {
    $relative = $_.FullName.Substring($PSScriptRoot.Length + 1).Replace('\', '/')
    if ($relative -notmatch '(^|/)(bin|obj|dist|\.git|\.work)(/|$)' -and $relative -notmatch '\.log$') {
        $source["AstralPartySimpleStats-$version/$relative"] = $_.FullName
    }
}
Write-Zip "$Output/AstralPartySimpleStats-$version-source.zip" $source
$lines = Get-ChildItem -LiteralPath $Output -File | Where-Object { $_.Name -match "^AstralPartySimpleStats-1\.0\.1.*\.(exe|zip)$" } | Sort-Object Name | ForEach-Object { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $_.Name }
[IO.File]::WriteAllLines((Join-Path $Output 'SHA256SUMS.txt'), $lines)

