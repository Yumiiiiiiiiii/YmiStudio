# AIクライアントから使う

先に Unity で `Tools > Ymi Studio > MCP Settings` を開き、「開始」を押してトークンをコピーする。環境変数を使うクライアントは、起動前に `YMI_MCP_TOKEN` を設定する(PowerShell)。

```powershell
$env:YMI_MCP_TOKEN = "<コピーしたトークン>"
```

接続先は `http://127.0.0.1:27680/mcp`(ポートは設定画面で変更可)。設定例は設定画面の「クライアントの設定例」からコピーできる。既存の設定ファイルには項目を追記し、置き換えない。

| クライアント | 設定ファイル | Skill の置き場所 |
|---|---|---|
| Claude Code | `.mcp.json`(プロジェクト) | `.claude/skills/<名前>/SKILL.md` → `/ymi-studio` などで呼ぶ |
| Codex CLI | `~/.codex/config.toml` | `.agents/skills/<名前>/SKILL.md`(AGENTS.md に「撮影操作は ymi-studio スキルに従う」と書く) |
| Antigravity | `~/.gemini/config/mcp_config.json` か `.agents/mcp_config.json` | `.agents/` のルールに `skills/*/SKILL.md` の内容を参照させる |
| Cursor | `.cursor/mcp.json` | ルールに `skills/*/SKILL.md` の内容を参照させる |

MCP Settings の「Skillをこのプロジェクトにコピー」は `.claude/skills` と `.agents/skills` に置く。同名のファイルがあれば上書きしない。

## Antigravity
`mcp_config.json` は環境変数を展開しないため、トークンを直接書く。そのファイルはコミットも共有もしない。

## 確認状況
実クライアント相当の確認は、HTTPで両方式(2026-07-28 と initialize 方式)を呼ぶテストスクリプトで行った。Claude Code / Codex / Antigravity / Cursor の各製品からの接続は未確認。

## 汎用の Unity MCP との併用
サーバー名とポートが別なので併用できる。Ymi Studio MCP は単独でも動き、任意のC#やシェルを実行する機能を持たない。汎用の Unity MCP を併用する場合、そちらの権限はこのサーバーの設定では制限されない。
