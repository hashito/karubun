# Operating Karu Bun from AI (Karu AI protocol 1)

Everything in Karu Bun can be done from AI tools (such as Claude Code) through the same command list that people use in the command search. There is no separate back door for AI. The rules are shared with Karu Sheet and Karu Slide.

## Entry points

| Entry | Usage |
|---|---|
| Running window | `karubun.exe ai <method> [JSON]`. Add `--launch` to start Karu Bun if it is not running. With several windows, the last active window is the target |
| Headless | `karubun.exe ai --headless --file doc.docx <method> [JSON]` (`--save` saves at the end), or `karubun.exe ai --script steps.json` (can be combined with `--file`) |
| Named pipe | `\\.\pipe\karu.karubun.<pid>`, one JSON request per line (UTF-8) |

- Only the current Windows user can connect to the pipe (the DACL lists only that user, and network access is denied). Communication stays on this PC.
- On by default. Turn off "Accept operations from AI" in Options to stop creating the pipe. `--headless` opens the document itself and does not depend on this setting.
- With several instances, pick one with `--pid <number>` (default: the most recently started).
- `--lang ja|en` selects the language for headless runs and replies (default: the setting). Error `code` values never change; only `message` is localized.
- Exit codes: 0 success, 1 the reply was a failure (`ok: false`), 2 usage or connection error.
- `karubun.exe ai help` prints this document (the Japanese version when the UI is Japanese).

### Notes for PowerShell
- Pipe the output or assign it (`karubun.exe ai hello | Out-String`, `$r = karubun.exe ai state`). Karu Bun is a GUI app, so PowerShell does not wait for it otherwise.
- Non-ASCII text in replies is written as `\uXXXX`, so it reads correctly regardless of the console code page (`ConvertFrom-Json` restores it).
- PowerShell 5.1 may drop `"` in arguments. Write `\"`, or use `@params.json` (file contents) or `-` (standard input).

## Shape

Request: `{"id": 1, "method": "run", "params": {...}}`
Reply: `{"id": 1, "ok": true, "result": {...}}` / `{"id": 1, "ok": false, "error": {"code": "missing_args", "message": "...", "need": [...]}}`

Main error codes: `missing_args` (see `need`), `invalid_args`, `unknown_command`, `unknown_method`, `disabled` (not available for the current selection), `not_supported` (not run from AI), `dirty` (unsaved changes), `exists` (overwriting needs `overwrite: true`), `not_found`, `modal_blocked`, `read_only`, `save_failed`, `open_failed`.

## Methods

| method | params | result |
|---|---|---|
| `hello` | — | `{app, name, version, protocol: 1, lang, pid, headless, methods}` |
| `help` | — | `{text}` (this document) |
| `commands` | `{query?, id?, args?: true, lang?: "ja"/"en"}` | All commands `[{id, name, group, reading, tip, keys, enabled, kind, checked?, args, ai?, aiNote?}]` |
| `run` | `{id, args?}` | Runs a command. `{id, done, messages?, dialogs?, state}` |
| `state` | — | `{file, title, dirty, readOnly, paragraphs, selection, view?, zoom?, canUndo, canRedo, headless}` |
| `select` | target (below) | `{selection}` |
| `read` | `{para?, count?, selection?, runs?, find?}` | `{paragraphs: [{para, text, style, styleId, outline?, inTable?, objects?, format?, runs?}], total}`; with `find`, `{matches, count}` |
| `write` | target + `{text?, style?, char?, paragraph?}` | `{selection, dirty, canUndo}`. One write is undone by one undo |
| `open` | `{path}` | `state` |
| `save` | `{path?, overwrite?}` | `state` (an untitled document needs `path`) |
| `saveAs` | `{path, overwrite?}` | `state` |
| `export` | `{path, format?, overwrite?}` | `{exported, bytes}` (docx / dotx / rtf / html / md / txt / pdf; the document keeps its name) |
| `undo` / `redo` | — | `state` |
| `screenshot` | `{path?}` | `{path, width, height}` (PNG of the window; headless uses an off-screen window) |
| `close` | `{discard?, save?}` | `{closed}`. Unsaved changes need `discard: true` or `save: true` |

### Targets (select / write)
- `{"para": 3}`: all text of paragraph 3 (0-based)
- `{"para": 3, "start": 0, "end": 5}`: characters 0–5 of paragraph 3; `endPara` spans several paragraphs
- `{"find": "Heading", "nth": 1, "matchCase": false, "regex": false}`: the n-th match
- `{"all": true}`: the whole body
- `{"at": "end"}` / `{"at": "start"}`: end or start of the document (`write` with `at: "end"` adds new paragraphs)
- Paragraph numbers include paragraphs inside tables (same as `para` in `read`).

### write
- `text`: replaces the selection (or inserts at the position). `\n` splits paragraphs. The written range is selected afterwards
- `style`: paragraph style. ID, name, display name (`Heading 1`), `h1`–`h9`, or `normal`
- `char`: `{bold, italic, underline (true/false/"double"...), strike, size (pt), font, color ("FF0000" / "accent1" / "none"), highlight}`
- `paragraph`: `{align (left/center/right/both/distribute), indL, indR, first, before, after (pt), line (multiple), keepNext, pageBreakBefore}`

### Command args
- `args` in `commands` describes the arguments (`[{name, type, required, choices?, default?}]`). An empty array means no arguments.
- Dialog fields use stable **English identifiers** as argument names (the visible labels change with the language; the identifiers do not). Example: `run {"id":"tabledlg","args":{"columns":3,"rows":2}}`.
- Dialog buttons (such as "Replace all") are pressed with `args.button`. Information dialogs are returned in `dialogs`.
- Menus and lists use `args.choice` (item name in Japanese or English, `parent/child` for submenus, or an index), colors use `args.color`, confirmations `args.confirm` (true/false), files `args.path` (overwrite with `overwrite: true`).
- Missing required values (such as text boxes without a default) return `missing_args` with the fields in `need`.
- Commands that depend on the selection (tables, pictures, shapes...) need a `select` first. `commands` returns `args: null` for commands unavailable in the current selection.
- When run from AI, dialogs, menus and message boxes never appear on screen. A window that tries to open is closed and `modal_blocked` is returned (nothing hangs).

### Commands not run from AI
They have `ai: false` and a reason (`aiNote`) in `commands`.
- `print` (paper output; use `export` for PDF)
- `file` (the file screen; use `open` / `save` / `saveAs` / `export`)
- `shot` (selects a screen area with the mouse; insert pictures with `run image`)
- `fontbox` / `search` (only move focus to a box; use `run font` and `commands {query}`)
- `pen` / `marker` / `eraser` / `lasso` / `tpen` / `terase` (mouse or pen drawing tools; use the shape, table and border commands)

## Examples (from Claude Code)

```powershell
karubun.exe ai --launch hello | Out-String
karubun.exe ai write '{\"at\":\"end\",\"text\":\"Introduction\",\"style\":\"h1\"}' | Out-String
karubun.exe ai read '{\"para\":0,\"count\":5}' | Out-String
karubun.exe ai run '{\"id\":\"bold\"}' | Out-String
karubun.exe ai run '{\"id\":\"tabledlg\",\"args\":{\"columns\":3,\"rows\":2}}' | Out-String
karubun.exe ai save '{\"path\":\"C:\\work\\report.docx\",\"overwrite\":true}' | Out-String

# Headless batch
karubun.exe ai --headless --lang en --file C:\work\report.docx --script steps.json | Out-String
```

steps.json:
```json
[
  {"method": "write", "params": {"at": "end", "text": "Summary", "style": "Heading 1"}},
  {"method": "write", "params": {"at": "end", "text": "Body text."}},
  {"method": "save"}
]
```

In headless mode, `write` and similar methods change the document model directly. An off-screen window is created only for `run` and `screenshot` (undo history starts there). Changes are lost unless you save (`--save` or a `save` step).
