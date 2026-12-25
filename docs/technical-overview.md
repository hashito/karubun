# Karubun 技術資料

Karubun 1.4.0 の作りをまとめた資料です。どの言語で書かれ、何を使っているか、ソースがどこにあるかを説明します。

## 1. 概要

| 項目 | 内容 |
|---|---|
| アプリ | Karubun（かるぶん）。Windows 用の軽いワープロで、Word 形式（docx）を読み書きする |
| 言語 | C#（`LangVersion` は latest。record・パターン マッチング・`init` などを使用） |
| 画面の仕組み | WPF（Windows Presentation Foundation） |
| 実行環境 | .NET Framework 4.8（Windows 10/11 に標準で入っている。別途インストールは不要） |
| ビルド | .NET SDK（SDK 形式の csproj、`dotnet build`）。この機械では SDK 10.0.300 で確認 |
| CPU | x64 |
| 出来上がり | `Karubun.exe` 1 本、約 1.26 MB（設定ファイル `Karubun.exe.config` を含めて配布） |
| 版 | 1.4.0（`Directory.Build.props` の `<Version>`） |
| 規模 | アプリ本体 約 7,600 行（C# 33 ファイル）、テスト 約 400 行 |
| ソース管理 | Git（ブランチ main。リモートは無く、手元だけ） |

## 2. 使っているパッケージ

**NuGet パッケージ（外部ライブラリ）は 1 つも使っていません。** 使っているのは、.NET Framework に最初から入っている部品と Windows の機能だけです。こうしている理由は 3 つあります。

- 起動を速くし、配布物を小さくするため
- 外部ライブラリの脆弱性の影響を受けないため
- インストール不要で、EXE をコピーするだけで動かせるようにするため

### 2.1 .NET Framework の部品（csproj で参照しているもの）

| 部品 | 何に使うか |
|---|---|
| WPF（PresentationCore / PresentationFramework / WindowsBase） | 画面、文字や図の描画、印刷用の描画 |
| System.IO.Compression | docx（中身は zip）の読み書き |
| System.Xml.Linq | docx の中の XML の読み書き |
| System.Security.Cryptography | パスワード付き docx の暗号化と復号（AES-256 / SHA-512） |
| System.Printing・ReachFramework | 印刷 |
| System.Speech | 読み上げ |
| Microsoft.VisualBasic | 全角と半角の変換（`Strings.StrConv`） |

### 2.2 呼び出している Windows の機能（P/Invoke）

| DLL | 何に使うか |
|---|---|
| imm32.dll・msctf.dll | 日本語入力（IME）。変換中の文字を本文の中に表示する、候補窓の位置を合わせる |
| gdi32.dll・user32.dll | 画面の一部を画像として取り込む（スクリーンショットの挿入）、画面の大きさの取得 |
| ole32.dll | パスワード付き docx の入れ物（複合ファイル形式）の読み書き（`StgOpenStorage` / `StgCreateDocfile`） |
| kernel32.dll | 中国語の簡体字と繁体字の変換（`LCMapStringEx`） |

書体の文字幅や縦書き用の字形は、WPF の機能で書体ファイルを直接読んで求めています。

スペル チェックは Windows 標準のスペル チェッカーを使い、辞書は同梱していません。

### 2.3 開発に使う道具（配布物には入らない）

| 道具 | 用途 |
|---|---|
| .NET SDK（`dotnet build` / `dotnet format`） | ビルドと書式の整形 |
| PowerShell スクリプト（`tools/`） | 実際の Word で開いて PDF にして比べる・速さを測る |
| Microsoft Word（任意） | 互換性の確認だけに使う。アプリの動作には不要 |

## 3. しくみ（4 つの層）

ソースは 4 つのフォルダーに分かれ、下の層ほど画面に依存しません。

```
UI（画面・操作）
 └ Layout（行やページへの割り付け・描画）
    └ Core（文書のデータと編集）
IO（ファイルの読み書き）── Core を読み書きする
```

| 層 | 役割 | 特徴 |
|---|---|---|
| Core | 文書のデータと編集の操作 | データは作ったあと変更しない（不変）。編集は新しいデータへの差し替えで、元に戻す（Undo）は前のデータを指し直すだけ |
| Layout | 行の組み立て・ページ割り・描画 | 画面・印刷・PDF で同じ描画コードを使う。数式と縦書きも自前で組む |
| IO | docx・RTF・HTML・Markdown・テキスト・PDF の読み書き | docx の未対応の要素は元の XML のまま保持し、保存時に書き戻す |
| UI | ウィンドウ・ツール棚・ダイアログ・マウスとキー | 286 個あまりのコマンドを 1 か所に登録し、棚・メニュー・検索・マクロはすべてそこを通る |

### 対応しているファイル形式

| 操作 | 形式 |
|---|---|
| 開く | .docx .docm .dotx .dotm .rtf .html .htm .md .txt .csv .log |
| 保存 | .docx .dotx .pdf .rtf .html .md .txt |

## 4. フォルダー構成


```
karubun\
├─ README.md               使い方の説明
├─ CHANGELOG.md            変更履歴（版ごと）
├─ MANUAL_TEST.md          手動テスト手順書
├─ Directory.Build.props   全プロジェクト共通の設定（.NET 4.8・x64・版番号）
├─ .editorconfig           書式の決まり（dotnet format が使う）
├─ .gitattributes / .gitignore
├─ docs\
│   ├─ technical-overview.md   この資料
│   └─ screenshot.png          画面の例
├─ src\Karubun\            アプリ本体
│   ├─ Karubun.csproj      プロジェクト ファイル
│   ├─ app.manifest        高 DPI（モニターごと）対応の宣言
│   ├─ karubun.ico         アプリのアイコン
│   ├─ Core\               文書のデータと編集
│   ├─ Layout\             組版と描画
│   ├─ IO\                 ファイルの読み書き
│   └─ UI\                 画面と操作
├─ tests\Karubun.Tests\    テスト（自作の小さな仕組み。外部のテスト ライブラリは使わない）
├─ tools\                  開発用の PowerShell スクリプト
└─ dist\                   配布用（Git の管理外）
    ├─ Karubun-1.4.0\      Karubun.exe・Karubun.exe.config・はじめに.txt
    └─ Karubun-1.4.0.zip   上のフォルダーの zip（1.2.0・1.3.0 も残している）
```

### 4.1 ソース ファイルの一覧

**Core（文書のデータと編集）**

| ファイル | 行数 | 内容 |
|---|---|---|
| Model.cs | 628 | 文書のデータ（段落・文字・表・図・グラフ・数式など）。不変のオブジェクト |
| Story.cs | 253 | 本文・脚注・ヘッダーなど 1 続きの文章と、その中の位置 |
| Styles.cs | 305 | スタイルの継承の解決、組み込みスタイルの日本語名 |
| Editor.cs | 565 | 編集エンジン。入力・削除・書式・元に戻す。1 回の操作が Undo 1 段になる |
| Editor.Table.cs | 328 | 表の操作（行と列・結合・分割・罫線・並べ替え・計算） |
| Editor.Refs.cs | 360 | 目次・索引・引用文献・脚注・相互参照 |
| Editor.Review.cs | 262 | 検索と置換（あいまい検索を含む）・変更履歴・文書の比較 |
| Polyfill.cs | 5 | .NET Framework で新しい C# の書き方を使うための補い |

**Layout（組版と描画）**

| ファイル | 行数 | 内容 |
|---|---|---|
| Fonts.cs | 131 | 書体の文字幅と字形、縦書き用の字形 |
| ParaLayout.cs | 329 | 段落を行に分ける（禁則・字間・タブ・ルビなど） |
| Paginator.cs | 336 | ページ割り（表のページまたぎ・脚注・段組み・ヘッダーとフッター） |
| MathBox.cs | 254 | 数式の組版と、行形式の入力を数式にする変換 |
| Renderer.cs | 281 | ページを描く（文字・表・図形・グラフ）。画面・印刷・PDF で共通 |

**IO（ファイルの読み書き）**

| ファイル | 行数 | 内容 |
|---|---|---|
| DocxReader.cs | 349 | docx を読む。マクロは読まず、展開量に上限がある |
| DocxWriter.cs | 276 | docx を書く（グラフ・図形・未対応要素の書き戻しを含む） |
| Formats.cs | 266 | 形式ごとの入口。RTF・HTML・Markdown・テキスト（文字コードの判定を含む） |
| Locked.cs | 105 | パスワード付き docx の暗号化と復号 |
| Pdf.cs | 96 | PDF の書き出し。文字は選択や検索ができる形で埋め込む |

**UI（画面と操作）**

| ファイル | 行数 | 内容 |
|---|---|---|
| Program.cs | 60 | 起動・二重起動の受け渡し（同じユーザーだけが接続できるパイプ）・設定 |
| MainWindow.cs | 149 | ウィンドウの骨組みとファイル操作 |
| MainWindow.Commands.cs | 214 | コマンドの一覧とショートカット キー |
| MainWindow.Ribbon.cs | 227 | 上のバー・左の棚・ステータス バー・右クリック メニュー |
| MainWindow.Slash.cs | 63 | 空の行で「/」を打つと開く挿入メニュー |
| MainWindow.Dialogs.cs | 196 | 文字・段落・ページ・表のダイアログ |
| MainWindow.Insert.cs | 235 | 挿入・参考資料・差し込み印刷・クリップボード |
| MainWindow.Panes.cs | 196 | 左右のペイン・検索バー・ファイル画面・印刷・表示の切り替え |
| EditorView.cs | 263 | 文書の表示（ページの並べ方・ズーム・横にめくる表示） |
| EditorView.Mouse.cs | 223 | マウス操作（選択・図形の移動と回転・列幅・描画ツール） |
| EditorView.TablePen.cs | 79 | 表の罫線を引くペンと消しゴム |
| EditorView.Ime.cs | 83 | 日本語入力（IME） |
| Ruler.cs | 53 | ルーラー（余白・インデント・タブ） |
| Spell.cs | 66 | Windows 標準のスペル チェック |
| Template.cs | 60 | 新規文書のひな形（原稿用紙など） |
| Ui.cs | 292 | 色と共通部品（白・墨色・朱色の平らな見た目） |

**tests\Karubun.Tests（テスト）**

| ファイル | 内容 |
|---|---|
| Program.cs | テストの実行役と、`Eq` / `True` などの確認用の関数 |
| CoreTests.cs | 単体テスト 57 件（編集・docx の往復・安全対策・検索・グラフ・表） |
| Sample.cs | テスト用の見本文書（見出し・表・図・グラフ・数式などを含む） |
| UiRun.cs | 画面を実際に開いて操作する試験。全コマンドを順に実行する巡回と、画面の撮影 |

**tools（開発用スクリプト）**

| ファイル | 内容 |
|---|---|
| word-check.ps1 | docx を実際の Word で開き、PDF に書き出して見た目を比べる |
| measure.ps1 | 起動時間と使用メモリを測る |

## 5. ビルドとテストの方法

PowerShell で、リポジトリのフォルダーから実行します。

```powershell
dotnet build src\Karubun -c Release
```

出来上がりは `src\Karubun\bin\Release\net48\Karubun.exe` です。

```powershell
dotnet build tests\Karubun.Tests -c Release; .\tests\Karubun.Tests\bin\Release\net48\Karubun.Tests.exe
```

引数なしで実行すると単体テストが走ります。`ui <出力先> rich all:` を付けると、全コマンドの巡回になります（数分かかります）。

```powershell
dotnet format src\Karubun\Karubun.csproj
```

書式を `.editorconfig` の決まりにそろえます。

## 6. データの置き場所

| もの | 場所 |
|---|---|
| 設定（key=value の平文 1 ファイル） | `%APPDATA%\Karubun` |
| 自動保存の控えなど | `%LOCALAPPDATA%\Karubun` |
| 持ち運び・試験用 | 環境変数 `KARUBUN_HOME` を指定すると、設定と控えをそのフォルダーに置く |

アプリはネットワークに接続しません（ネットに接続するコードがありません）。

## 7. 安全のための工夫

- 文書の中のマクロやフィールドのコードは実行しない
- docx の XML は外部実体（DTD）を読まない
- docx の展開量は、実際に展開したバイト数で上限を見る（部品ごと 512 MB、全体 1 GB）
- 文書の中のリンクから、実行ファイルやネットワーク上のファイル（`\\server\share` など）を開かない
- 二重起動用のパイプは、同じ Windows ユーザーだけが接続できる
