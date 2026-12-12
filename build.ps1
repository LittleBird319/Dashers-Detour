# Builds Dasher's Detour on Windows into build\, with its libraries and sounds beside it.
# Needs Mono (winget install Mono.Mono).
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1
param([string]$Repo = $PSScriptRoot, [switch]$SkipTests)   # -SkipTests: for GitHub, whose machines have no sound device
$ErrorActionPreference = 'Stop'
Set-Location $Repo
$mono = 'C:\Program Files\Mono'
$R = "$mono\lib\mono\4.8-api"
$mcs = "$mono\bin\mcs.bat"
# System.Speech isn't among Mono's reference libraries, so the one Windows itself has is used.
$speech = Get-ChildItem 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL\System.Speech' -Recurse -Filter System.Speech.dll | Select-Object -First 1 -ExpandProperty FullName
New-Item -ItemType Directory -Force build | Out-Null
$refs = @('-nostdlib', "-r:$R\mscorlib.dll", "-r:$R\System.dll", "-r:$R\System.Core.dll", "-r:$R\System.Windows.Forms.dll",
  "-r:$R\System.Drawing.dll", "-r:$R\Accessibility.dll", "-r:$R\Facades\netstandard.dll", "-r:$R\Facades\System.Runtime.dll",
  "-r:$R\System.Net.Http.dll", "-r:$R\System.Runtime.Serialization.dll", "-r:$R\System.Xml.dll", "-r:$speech", '-r:lib\NAudio.Core.dll', '-r:lib\NAudio.WinMM.dll', '-r:lib\NVorbis.dll')
$app = Get-ChildItem src\*.cs | ForEach-Object { 'src\' + $_.Name }
Copy-Item lib\*.dll build\
if (Test-Path help\Help.html) { Copy-Item help\Help.html build\ }
New-Item -ItemType Directory -Force build\sounds | Out-Null
Copy-Item sounds\* build\sounds\ -Recurse -Force

# Tests: silent games played with scripted keys.
if (-not $SkipTests) {
& $mcs -langversion:7 @refs -main:DashersDetour.SimTest -out:build\tests.exe @app tests\SimTest.cs
if ($LASTEXITCODE) { throw "tests did not compile" }
Copy-Item src\App.config build\tests.exe.config
Push-Location build; & .\tests.exe; $t = $LASTEXITCODE; Pop-Location
Remove-Item build\tests.exe, build\tests.exe.config
if ($t) { throw "tests failed" }
}

& $mcs -target:winexe -langversion:7 -optimize+ @refs "-out:build\Dashers Detour.exe" @app
if ($LASTEXITCODE) { throw "app did not compile" }
Copy-Item src\App.config "build\Dashers Detour.exe.config"
"Built build\Dashers Detour.exe"

# The installer (needs NSIS: winget install NSIS.NSIS), and the two files for a GitHub release.
# To release: raise Version in src\Updater.cs, build, then
#   gh release create vX.Y dist/DashersDetour-Setup-X.Y.exe dist/update.json --title "Dasher's Detour X.Y" --notes "..." --latest
# The game's updater reads update.json from the latest release.
$version = ([regex]::Match((Get-Content src\Updater.cs -Raw), 'Version = "([0-9.]+)"')).Groups[1].Value
New-Item -ItemType Directory -Force dist | Out-Null
& 'C:\Program Files (x86)\NSIS\makensis.exe' -V2 "-DVERSION=$version" "-DBUILD=$Repo\build" "-DOUTDIR=$Repo\dist" installer\DashersDetour.nsi
if ($LASTEXITCODE) { throw "installer failed" }
$asset = "DashersDetour-Setup-$version.exe"   # GitHub dislikes spaces in names
Copy-Item "dist\Dashers Detour Setup $version.exe" "dist\$asset" -Force
$sha = (Get-FileHash "dist\$asset" -Algorithm SHA256).Hash.ToLowerInvariant()
$json = '{ "Version": "' + $version + '", "InstallerUrl": "https://github.com/LittleBird319/Dashers-Detour/releases/download/v' + $version + '/' + $asset + '", "Sha256": "' + $sha + '" }'
[IO.File]::WriteAllText("$Repo\dist\update.json", $json + "`n")
"Built dist\$asset ($version)"
