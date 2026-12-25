# かるぶん（Karubun）を Release でビルドし、すぐ使えるフォルダーと zip を dist\ に作る。
# 使い方: powershell -ExecutionPolicy Bypass -File build-dist.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = $props.Project.PropertyGroup.Version
$name = "Karubun-$version"
$out = Join-Path $root "dist\$name"
$zip = Join-Path $root "dist\$name.zip"

dotnet build (Join-Path $root 'src\Karubun') -c Release -v q
if ($LASTEXITCODE -ne 0) { throw "build failed" }

# 同じ版の作り直しのときだけ、前に作った出力を置き換える
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }
New-Item -ItemType Directory -Force $out | Out-Null
$bin = Join-Path $root 'src\Karubun\bin\Release\net48'
Copy-Item (Join-Path $bin 'Karubun.exe'), (Join-Path $bin 'Karubun.exe.config') $out
Copy-Item (Join-Path $root 'README.md'), (Join-Path $root 'CHANGELOG.md'), (Join-Path $root 'LICENSE') $out
Copy-Item (Join-Path $root 'docs\ai.md'), (Join-Path $root 'docs\ai.en.md'), (Join-Path $root 'docs\privacy.md') $out
@"
かるぶん（Karubun） $version

Karubun.exe をダブルクリックすると起動します。インストールは要りません。
Windows 10 / 11（.NET Framework 4.8、標準で入っています）で動きます。
設定は %APPDATA%\Karubun、自動回復の控えとエラーログは %LOCALAPPDATA%\Karubun に置かれます。
AI からの操作のしかたは README.md と「Karubun.exe ai help」で確かめられます。

第三者のライブラリは使っていません。
Microsoft、Word は米国 Microsoft Corporation の商標です。かるぶんは Microsoft とは関係がありません。
"@ | Out-File (Join-Path $out 'はじめにお読みください.txt') -Encoding utf8

@"
Karu Bun (かるぶん) $version

Double-click Karubun.exe to start. No installation is needed.
Runs on Windows 10 / 11 (.NET Framework 4.8, included with Windows).
The display language follows Windows (Japanese or English); change it in Options > Display language.
Settings are stored in %APPDATA%\Karubun; recovery copies and the error log in %LOCALAPPDATA%\Karubun.
To operate Karu Bun from AI tools, see ai.en.md or run "Karubun.exe ai help".

No third-party libraries are used.
Microsoft and Word are trademarks of Microsoft Corporation in the United States. Karu Bun is not affiliated with Microsoft.
"@ | Out-File (Join-Path $out 'README-en.txt') -Encoding utf8

Compress-Archive -Path $out -DestinationPath $zip
Get-FileHash -Algorithm SHA256 $zip | ForEach-Object { "$($_.Hash)  $name.zip" } | Out-File (Join-Path $root "dist\$name.zip.sha256") -Encoding ascii
Get-ChildItem $out, $zip | Select-Object FullName, Length
