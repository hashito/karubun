# 起動時間とメモリを Karubun と Word で同じ方法で測る。窓が出て入力を受け付けるまでの時間。
# 使い方: powershell -File tools\measure.ps1 [-Times 3] [-Word] [-File 文書.docx]
param([int]$Times = 3, [switch]$Word, [string]$File)
$exe = Join-Path $PSScriptRoot '..\src\Karubun\bin\Release\net48\Karubun.exe'
$env:KARUBUN_HOME = Join-Path $env:TEMP 'karubun-measure'
function Measure-App($name, $path, $argv) {
    for ($i = 1; $i -le $Times; $i++) {
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $p = Start-Process $path -ArgumentList $argv -PassThru
        do { Start-Sleep -Milliseconds 10; $p.Refresh() } until ($p.MainWindowHandle -ne 0 -or $sw.Elapsed.TotalSeconds -gt 90)
        [void]$p.WaitForInputIdle(60000); $ms = $sw.ElapsedMilliseconds
        Start-Sleep 4; $p.Refresh()
        $cpu = $p.TotalProcessorTime.TotalMilliseconds
        '{0} {1} 回目: 起動 {2} ms / CPU {3:0} ms / 専用メモリ {4} MB / 使用中 {5} MB' -f $name, $i, $ms, $cpu, [int]($p.PrivateMemorySize64 / 1MB), [int]($p.WorkingSet64 / 1MB)
        [void]$p.CloseMainWindow(); if (-not $p.WaitForExit(20000)) { "$name が閉じませんでした (PID $($p.Id))"; return }
    }
}
$f = if ($File) { '"' + (Resolve-Path $File).Path + '"' } else { '' }
Measure-App 'Karubun' $exe "--new-process $f"
if ($Word) {
    if (Get-Process WINWORD -ErrorAction SilentlyContinue) { 'Word が使われているので測りません'; return }
    $w = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Winword.exe').'(default)'
    Measure-App 'Word' $w $(if ($f) { "/q /n $f" } else { '/q /w' })
}
