# Karubun が書いた docx を本物の Word で開けるか確かめ、ページ数などを出す。PDF も作る。
# 使い方: powershell -File tools\word-check.ps1 <docx のパス> [PDF の出力先] [保存し直す docx]
param([Parameter(Mandatory)][string]$Path, [string]$Pdf, [string]$Resave)
$ErrorActionPreference = 'Stop'
$Path = (Resolve-Path $Path).Path
$sw = [Diagnostics.Stopwatch]::StartNew()
$word = New-Object -ComObject Word.Application
"Word の起動: $($sw.ElapsedMilliseconds) ms (版 $($word.Version).$($word.Build))"
try {
    $word.Visible = $false
    $word.DisplayAlerts = 0
    $sw.Restart()
    # 読み取り専用・最近使った文書に残さない・修復なしで開く
    $doc = $word.Documents.Open($Path, $false, $true, $false, '', '', $false, '', '', 0, 0, $false, $false)
    "開くまで: $($sw.ElapsedMilliseconds) ms"
    $doc.Repaginate()
    [pscustomobject]@{
        Pages = $doc.ComputeStatistics(2); Chars = $doc.ComputeStatistics(3); Paras = $doc.Paragraphs.Count
        Sections = $doc.Sections.Count; Tables = $doc.Tables.Count; Inline = $doc.InlineShapes.Count; Shapes = $doc.Shapes.Count
        Fields = $doc.Fields.Count; Footnotes = $doc.Footnotes.Count; Endnotes = $doc.Endnotes.Count; Comments = $doc.Comments.Count
        Revisions = $doc.Revisions.Count; Links = $doc.Hyperlinks.Count; Bookmarks = $doc.Bookmarks.Count; Maths = $doc.OMaths.Count
        Controls = $doc.ContentControls.Count; Toc = $doc.TablesOfContents.Count
    } | Format-List | Out-String
    if ($Pdf) { $doc.ExportAsFixedFormat($Pdf, 17) ; "PDF: $Pdf" }
    if ($Resave) { $doc.SaveAs2($Resave, 16); "Word で保存し直した docx: $Resave" }
    $p = Get-Process -Id ((Get-CimInstance Win32_Process -Filter "Name='WINWORD.EXE'" | Where-Object CommandLine -Match 'Automation|Embedding' | Select-Object -First 1).ProcessId) -ErrorAction SilentlyContinue
    if ($p) { "Word のメモリ: $([int]($p.PrivateMemorySize64 / 1MB)) MB (専用) / $([int]($p.WorkingSet64 / 1MB)) MB (使用中)" }
    $doc.Close([ref]0)
}
finally {
    # 自分で起こした Word だけを終える
    if ($doc -and $word.Documents.Count -gt 0) { $doc.Close([ref]0) }; if ($word.Documents.Count -eq 0) { $word.Quit([ref]0) }
    [void][Runtime.InteropServices.Marshal]::ReleaseComObject($word)
}
