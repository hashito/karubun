# かるぶん を AI から操作する（かる AI 操作・プロトコル 1）

かるぶん の操作は、人が画面で使うのと同じ「コマンドの台帳」（やりたいこと検索の一覧）を通して、AI（Claude Code など）からも行えます。AI 専用の裏口はありません。
かるシート・かるスライドと同じ決まりです。

## 入口

| 入口 | 使い方 |
|---|---|
| 起動中の窓へ | `karubun.exe ai <method> [JSON]`。動いていなければ `--launch` で起動してから送る。窓が複数あれば最後に前面に出た窓が相手 |
| 画面なし | `karubun.exe ai --headless --file 文書.docx <method> [JSON]`（`--save` で最後に上書き保存）、または `karubun.exe ai --script steps.json`（`--file` と一緒に使える） |
| 名前付きパイプ | `\\.\pipe\karu.karubun.<pid>`。1 行 1 リクエストの JSON（UTF-8） |

- パイプに接続できるのは今の Windows ユーザーだけです（DACL に自分だけを入れ、ネットワークからの接続は拒否）。通信は PC の中だけで、外には送りません。
- 既定でオン。［オプション］の「AI からの操作を受け付ける」をオフにするとパイプを作りません。`--headless` は自分で文書を開くので、この設定に関係しません。
- 複数のかるぶんが動いているときは `--pid <番号>` で相手を選べます（既定は最後に起動したもの）。
- 終了コード: 0 成功、1 返事が失敗（`ok: false`）、2 使い方・接続の誤り。
- `karubun.exe ai help` でこの文書を表示します。英語の画面では英語版（ai.en.md）を表示します。
- `--lang ja|en` で、画面なしの実行と返事の言語を選べます（既定は設定どおり）。エラーの `code` は言語に関係なく同じで、`message` だけが変わります。

### PowerShell から使うときの注意
- 返事を受け取るには、パイプでつなぐか変数に入れてください（`karubun.exe ai hello | Out-String`、`$r = karubun.exe ai state`）。かるぶんは窓のアプリなので、そのまま打つと PowerShell が終わりを待ちません。
- 返事の日本語は `\uXXXX` で書くので、文字コードの設定に関係なく読めます（`ConvertFrom-Json` でそのまま戻ります）。
- PowerShell 5.1 は引数の `"` を消すことがあります。`'{\"id\":\"bold\"}'` のように `\"` と書くか、`@params.json`（ファイルの中身）や `-`（標準入力）を使ってください。

## 形

リクエスト: `{"id": 1, "method": "run", "params": {...}}`
返事: `{"id": 1, "ok": true, "result": {...}}` / `{"id": 1, "ok": false, "error": {"code": "missing_args", "message": "...", "need": [...]}}`

主なエラー: `missing_args`（足りない値。`need` に説明）、`invalid_args`、`unknown_command`、`unknown_method`、`disabled`（いまの選択では使えない）、`not_supported`（AI からは実行しない操作）、`dirty`（未保存）、`exists`（上書きに `overwrite: true` が要る）、`not_found`、`modal_blocked`、`read_only`、`save_failed`、`open_failed`。

## メソッド

| method | params | result |
|---|---|---|
| `hello` | — | `{app, name, version, protocol: 1, pid, headless, methods}` |
| `help` | — | `{text}`（この文書） |
| `commands` | `{query?, id?, args?: true, lang?: "ja"/"en"}` | 全コマンド `[{id, name, group, reading, tip, keys, enabled, kind, checked?, args, ai?, aiNote?}]` |
| `run` | `{id, args?}` | コマンドを実行。`{id, done, messages?, dialogs?, state}` |
| `state` | — | `{file, title, dirty, readOnly, paragraphs, selection, view?, zoom?, canUndo, canRedo, headless}` |
| `select` | 対象（下） | `{selection}` |
| `read` | `{para?, count?, selection?, runs?, find?}` | `{paragraphs: [{para, text, style, styleId, outline?, inTable?, objects?, format?, runs?}], total}`。`find` なら `{matches, count}` |
| `write` | 対象 ＋ `{text?, style?, char?, paragraph?}` | `{selection, dirty, canUndo}`。1 回の write は 1 回の「元に戻す」で戻る |
| `open` | `{path}` | `state` |
| `save` | `{path?, overwrite?}` | `state`（名前が無い文書は `path` が要る） |
| `saveAs` | `{path, overwrite?}` | `state` |
| `export` | `{path, format?, overwrite?}` | `{exported, bytes}`（docx / dotx / rtf / html / md / txt / pdf。いまの文書の名前は変えない） |
| `undo` / `redo` | — | `state` |
| `screenshot` | `{path?}` | `{path, width, height}`（窓を PNG に。画面なしでは画面の外に作った窓を写す） |
| `close` | `{discard?, save?}` | `{closed}`。未保存なら `discard: true` か `save: true` が要る |

### 対象（select / write）
- `{"para": 3}` … 段落 3（0 から数える）の文字全体
- `{"para": 3, "start": 0, "end": 5}` … 段落 3 の 0〜5 文字目。`endPara` で複数の段落にまたがる
- `{"find": "見出し", "nth": 1, "matchCase": false, "regex": false}` … 検索で見つけた n 番目
- `{"all": true}` … 本文全体
- `{"at": "end"}` / `{"at": "start"}` … 文書の最後・最初（write の `at: "end"` は新しい段落として足す）
- 段落の番号は表の中の段落も含めた通し番号です（`read` の `para` と同じ）。

### write の中身
- `text`: 選んだ範囲を置き換える（範囲が無ければその位置に入れる）。`\n` で段落を分ける。書いたあと、書いた範囲が選ばれた状態になる
- `style`: 段落スタイル。ID・名前・表示名（`見出し 1`）・`h1`〜`h9`・`normal`（標準）
- `char`: `{bold, italic, underline (true/false/"double" など), strike, size (pt), font, color ("FF0000" / "accent1" / "none"), highlight}`
- `paragraph`: `{align (left/center/right/both/distribute), indL, indR, first, before, after (pt), line (倍率), keepNext, pageBreakBefore}`

### コマンドの args
- `commands` の `args` が引数の説明です（`[{name, type, required, choices?, default?}]`）。空の配列なら引数なしで実行できます。
- ダイアログを使うコマンドの args の名前は、項目ごとの**英語の識別子**です（画面の見出しは言語で変わりますが、識別子は変わりません）。例: `run {"id":"tabledlg","args":{"columns":3,"rows":2}}`。
- ダイアログのボタン（「すべて置換」など）は `args.button` で押します。知らせるだけのダイアログの中身は返事の `dialogs` に入ります。
- メニューや一覧から選ぶコマンドは `args.choice`（項目名。日本語・英語のどちらでもよい。入れ子は `親/子`、または番号）、色は `args.color`、確認は `args.confirm`（true/false）、ファイルは `args.path`（上書きは `overwrite: true`）です。
- 必須の値（初期値の無い入力欄など）が無いと `missing_args` が返り、`need` に足りない項目が入ります。
- 選択によって使えないコマンド（表・図・図形などの操作）は、先に `select` で対象を選んでください。`commands` は、いまの選択で使えないコマンドの `args` を `null` にします。
- AI からの実行では、ダイアログ・メニュー・メッセージ ボックスは画面に出ません。出そうとした窓は閉じて `modal_blocked` を返します（固まりません）。

### AI からは実行しないコマンド
`commands` で `ai: false` と理由（`aiNote`）が付きます。
- `print` 印刷（紙に出すため。PDF は `export`）
- `file` ファイルの画面（`open` / `save` / `saveAs` / `export` を使う）
- `shot` スクリーンショットの挿入（画面の範囲をマウスで選ぶ。画像は `run image`）
- `fontbox` / `search` 画面の入力欄に移るだけ（`run font`・`commands {query}` を使う）
- `pen` / `marker` / `eraser` / `lasso` / `tpen` / `terase` マウスやペンで描く道具（図形・表・罫線のコマンドを使う）

## 例（Claude Code から）

```powershell
karubun.exe ai --launch hello | Out-String
karubun.exe ai write '{\"at\":\"end\",\"text\":\"はじめに\",\"style\":\"h1\"}' | Out-String
karubun.exe ai read '{\"para\":0,\"count\":5}' | Out-String
karubun.exe ai run '{\"id\":\"bold\"}' | Out-String
karubun.exe ai run '{\"id\":\"tabledlg\",\"args\":{\"columns\":3,\"rows\":2}}' | Out-String
karubun.exe ai save '{\"path\":\"C:\\work\\報告.docx\",\"overwrite\":true}' | Out-String

# 画面なしで一括
karubun.exe ai --headless --file C:\work\報告.docx --script steps.json | Out-String
```

steps.json:
```json
[
  {"method": "write", "params": {"at": "end", "text": "まとめ", "style": "見出し 1"}},
  {"method": "write", "params": {"at": "end", "text": "本文です。"}},
  {"method": "save"}
]
```

画面なしでは、`write` などは文書のモデルを直接書き換えます。`run` と `screenshot` のときだけ画面の外に窓を作ります（そのとき「元に戻す」の履歴はそこから始まります）。保存しないで終わると変更は残りません（`--save` か `save` の手順を足してください）。
