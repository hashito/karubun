<#
  Microsoft Store に出す MSIX を作る（かるぶん）
  使い方: powershell -ExecutionPolicy Bypass -File scripts\build-msix.ps1             （Store 提出用。store/msix.json の Partner Center の値を使う）
          powershell -ExecutionPolicy Bypass -File scripts\build-msix.ps1 -LocalTest  （この PC で試す用。ID をテスト用の値にする）
  - 先に dotnet build src\Karubun -c Release（src\Karubun\bin\Release\net48\ に Karubun.exe と en\Karubun.resources.dll ができる）
  - 出力: src\Karubun\bin\msix\ に .msix と、展開したままのフォルダ（layout）
  - Store 提出用の .msix は署名しない（Store が Microsoft の証明書で署名し直す）。-LocalTest で試すときは
    テスト用の証明書で署名してから入れる
  - .NET Framework 4.8 は OS のものを使う（パッケージに入れられない）。4.8 は Windows 10 1903 以降に標準で入っている
#>
param(
  [switch] $LocalTest,
  [string] $Version = ''
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2
[Console]::OutputEncoding = [Text.Encoding]::UTF8

$Root = Split-Path -Parent $PSScriptRoot
$Bin = Join-Path $Root 'src\Karubun\bin\Release\net48'
$Exe = Join-Path $Bin 'Karubun.exe'
$Ico = Join-Path $Root 'src\Karubun\karubun.ico'
$Template = Join-Path $Root 'store\msix\AppxManifest.template.xml'
$Out = Join-Path $Root 'src\Karubun\bin\msix'
$Layout = Join-Path $Out $(if ($LocalTest) { 'layout-localtest' } else { 'layout' })

if (-not (Test-Path $Exe)) { throw "見つかりません: $Exe （先に dotnet build src\Karubun -c Release を打ってください）" }
$MakeAppx = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin\*\x64\makeappx.exe' -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $MakeAppx) { throw 'makeappx.exe がありません。Windows SDK を入れてください' }

$cfg = Get-Content (Join-Path $Root 'store\msix.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if (-not $Version) {
  $props = [xml](Get-Content (Join-Path $Root 'Directory.Build.props') -Raw -Encoding UTF8)
  $Version = [string]$props.Project.PropertyGroup.Version
}
# MSIX の版は 4 つの数字。Store では 4 つ目は 0 にする決まり
$parts = @($Version.Split('.') | ForEach-Object { [int]$_ })
while ($parts.Count -lt 4) { $parts += 0 }
if ($parts[3] -ne 0) { throw "4 つ目の数字は 0 にしてください（$Version）" }
$MsixVersion = ($parts[0..3] -join '.')

# exe の版と合っているか（古い exe を包まないため）
$exeVer = (Get-Item $Exe).VersionInfo.FileVersion
if ($exeVer -ne $MsixVersion) { throw "exe の版（$exeVer）と MSIX の版（$MsixVersion）が違います。Release を作り直してください" }

if ($LocalTest) {
  $id = @{ IdentityName = 'HashitoSystem.Karubun.LocalTest'; Publisher = 'CN=KarubunLocalTest'; PublisherDisplayName = 'ローカルテスト' }
} else {
  if ($cfg.identityName -like 'TODO*' -or $cfg.publisher -like '*TODO*' -or $cfg.publisherDisplayName -like 'TODO*') {
    throw 'store/msix.json に Partner Center の「製品 ID」の値を入れてください（試すだけなら -LocalTest）'
  }
  $id = @{ IdentityName = $cfg.identityName; Publisher = $cfg.publisher; PublisherDisplayName = $cfg.publisherDisplayName }
}

# ---------- 並べる ----------
if (Test-Path $Layout) { Remove-Item -Recurse -Force $Layout }
New-Item -ItemType Directory -Force (Join-Path $Layout 'Assets') | Out-Null
# Release の中身をそのまま（exe・config・en\Karubun.resources.dll）。デバッグ用のファイルは入れない
Get-ChildItem $Bin -Recurse -File | Where-Object { $_.Extension -notin '.pdb', '.xml', '.vshost' } | ForEach-Object {
  $rel = $_.FullName.Substring($Bin.Length).TrimStart('\')
  $dst = Join-Path $Layout $rel
  New-Item -ItemType Directory -Force (Split-Path -Parent $dst) | Out-Null
  Copy-Item $_.FullName $dst
}

# アイコン: karubun.ico の 256px（藍の角丸に白の「ぶ」）から、タイルの大きさに合わせて作る
Add-Type -AssemblyName System.Drawing
$icoBytes = [IO.File]::ReadAllBytes($Ico)
$n = [BitConverter]::ToUInt16($icoBytes, 4); $best = $null
for ($i = 0; $i -lt $n; $i++) {
  $o = 6 + 16 * $i; $w = $icoBytes[$o]; if ($w -eq 0) { $w = 256 }
  if (-not $best -or $w -gt $best.W) { $best = @{ W = $w; Size = [BitConverter]::ToUInt32($icoBytes, $o + 8); Off = [BitConverter]::ToUInt32($icoBytes, $o + 12) } }
}
if ($best.W -lt 256) { throw "karubun.ico に 256px の絵がありません（最大 $($best.W)px）" }
$ms = New-Object IO.MemoryStream (, $icoBytes[$best.Off..($best.Off + $best.Size - 1)])
$src = [Drawing.Image]::FromStream($ms)
function Save-Asset([string] $name, [int] $w, [int] $h, [double] $scale = 1.0) {
  $bmp = New-Object Drawing.Bitmap $w, $h
  $g = [Drawing.Graphics]::FromImage($bmp)
  $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::HighQuality
  $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
  $g.Clear([Drawing.Color]::Transparent)
  $s = [int][Math]::Round([Math]::Min($w, $h) * $scale)
  $g.DrawImage($src, [int](($w - $s) / 2), [int](($h - $s) / 2), $s, $s)
  $g.Dispose()
  $bmp.Save((Join-Path $Layout "Assets\$name"), [Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
}
try {
  Save-Asset 'StoreLogo.png' 50 50
  Save-Asset 'Square44x44Logo.png' 44 44
  Save-Asset 'Square71x71Logo.png' 71 71 0.8
  Save-Asset 'Square150x150Logo.png' 150 150 0.66
  Save-Asset 'Wide310x150Logo.png' 310 150 0.66
  Save-Asset 'Square310x310Logo.png' 310 310 0.66
  # タスクバー・スタートメニュー・Alt+Tab 用。targetsize が無いと Windows は 44px をアクセントカラーの
  # 「プレート」に載せて描き、角丸の透けた四隅にその色が出る。unplated と lightunplated を両方置く
  foreach ($t in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
    Save-Asset "Square44x44Logo.targetsize-$t.png" $t $t
    Save-Asset "Square44x44Logo.targetsize-${t}_altform-unplated.png" $t $t
    Save-Asset "Square44x44Logo.targetsize-${t}_altform-lightunplated.png" $t $t
  }
  # 関連付けたファイル（.docx / .docm）のアイコン
  Save-Asset 'FileIcon.png' 44 44
  foreach ($t in 16, 32, 48, 256) { Save-Asset "FileIcon.targetsize-$t.png" $t $t }
} finally { $src.Dispose(); $ms.Dispose() }

# ---------- 表示名（日本語・英語） ----------
$esc = { param($s) [Security.SecurityElement]::Escape([string]$s) }
$en = [string]$cfg.displayNameEn
if ($en) {
  # 言語ごとの表示名は resources.pri から引く（ms-resource:）。英語の名前は Partner Center で予約しておくこと
  $res = @{
    'ja-JP' = @{ AppDisplayName = $cfg.displayName; AppDescription = $cfg.description; FileTypeName = $cfg.fileTypeDisplayName }
    'en-US' = @{ AppDisplayName = $en; AppDescription = $cfg.descriptionEn; FileTypeName = $cfg.fileTypeDisplayNameEn }
  }
  foreach ($lang in $res.Keys) {
    $dir = Join-Path $Layout "Strings\$lang"; New-Item -ItemType Directory -Force $dir | Out-Null
    $sb = New-Object Text.StringBuilder
    [void]$sb.AppendLine('<?xml version="1.0" encoding="utf-8"?>')
    [void]$sb.AppendLine('<root>')
    [void]$sb.AppendLine('  <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>')
    [void]$sb.AppendLine('  <resheader name="version"><value>2.0</value></resheader>')
    [void]$sb.AppendLine('  <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>')
    [void]$sb.AppendLine('  <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>')
    foreach ($k in $res[$lang].Keys) { [void]$sb.AppendLine("  <data name=""$k"" xml:space=""preserve""><value>$(& $esc $res[$lang][$k])</value></data>") }
    [void]$sb.AppendLine('</root>')
    [IO.File]::WriteAllText((Join-Path $dir 'resources.resw'), $sb.ToString(), (New-Object Text.UTF8Encoding $false))
  }
  $dn = 'ms-resource:AppDisplayName'; $desc = 'ms-resource:AppDescription'; $ftn = 'ms-resource:FileTypeName'
} else {
  $dn = & $esc $cfg.displayName; $desc = & $esc $cfg.description; $ftn = & $esc $cfg.fileTypeDisplayName
}

$xml = [IO.File]::ReadAllText($Template)
$xml = $xml.Replace('{{IdentityName}}', (& $esc $id.IdentityName)).Replace('{{Publisher}}', (& $esc $id.Publisher)).Replace('{{PublisherDisplayName}}', (& $esc $id.PublisherDisplayName))
$xml = $xml.Replace('{{Version}}', $MsixVersion).Replace('{{DisplayName}}', $dn).Replace('{{Description}}', $desc).Replace('{{FileTypeDisplayName}}', $ftn)
$xml = $xml.Replace('{{MinVersion}}', (& $esc $cfg.minVersion)).Replace('{{MaxVersionTested}}', (& $esc $cfg.maxVersionTested))
if ($xml -match '\{\{[A-Za-z]+\}\}') { throw 'マニフェストに埋めていない {{…}} が残っています' }
[IO.File]::WriteAllText((Join-Path $Layout 'AppxManifest.xml'), $xml, (New-Object Text.UTF8Encoding $false))

# 修飾子付きのアセット（targetsize-NN）と言語ごとの表示名は resources.pri が無いと使われない
$MakePri = Join-Path $MakeAppx.DirectoryName 'makepri.exe'
if (-not (Test-Path $MakePri)) { throw 'makepri.exe がありません。Windows SDK を入れてください' }
$PriConfig = Join-Path $Out 'priconfig.xml'
& $MakePri createconfig /cf $PriConfig /dq ja-JP_en-US /pv 10.0.0 /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw "makepri createconfig が失敗しました（$LASTEXITCODE）" }
& $MakePri new /pr $Layout /cf $PriConfig /mn (Join-Path $Layout 'AppxManifest.xml') /of (Join-Path $Layout 'resources.pri') /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw "makepri new が失敗しました（$LASTEXITCODE）" }
# 文字列は resources.pri に入ったので、元の .resw はパッケージに入れない
if (Test-Path (Join-Path $Layout 'Strings')) { Remove-Item -Recurse -Force (Join-Path $Layout 'Strings') }

# ---------- 包む ----------
$name = '{0}_{1}_x64{2}.msix' -f 'Karubun', $MsixVersion, $(if ($LocalTest) { '_localtest' } else { '' })
$msix = Join-Path $Out $name
if (Test-Path $msix) { Remove-Item -Force $msix }
$log = & $MakeAppx.FullName pack /d $Layout /p $msix /o 2>&1
if ($LASTEXITCODE -ne 0) { throw "makeappx が失敗しました`n$($log -join "`n")" }
Write-Host "MSIX を作りました: $msix（版 $MsixVersion、$([Math]::Round((Get-Item $msix).Length / 1MB, 2)) MB）" -ForegroundColor Green
Write-Host "展開したフォルダ: $Layout"
