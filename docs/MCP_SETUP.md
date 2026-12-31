# MCP の設定

1. Unity で `Tools > Ymi Studio > MCP Settings` を開く。
2. 権限を選ぶ(読み取り専用 / 撮影操作(標準) / 編集操作)。
3. 「開始」。初回はトークンが自動で作られる。
4. 画面の「クライアントの設定例」をコピーし、クライアントの設定に**追記**する。
5. 環境変数を使うクライアントは、起動する端末で `YMI_MCP_TOKEN` を設定する(設定画面のボタンでコマンドをコピーできる)。

クライアントごとの置き場所と Skill は [`Clients~/CLIENTS.md`](../Packages/com.ymii.ymi-studio/Clients~/CLIENTS.md)。

## ポート
標準は 27680。使われている場合は画面にエラーが出るので、停止中に番号を変えて開始し、クライアント側の URL も直す。

## 画面なしで使う
```
Unity.exe -batchmode -projectPath <プロジェクト> -executeMethod Ymi.PhotoStudio.Mcp.McpServer.StartHeadless -logFile <ログ>
```
`-quit` は付けない。`YMI_MCP_PORT` `YMI_MCP_TOKEN` `YMI_MCP_ACCESS`(read / capture / edit)で指定する。この指定はそのプロジェクトの設定として保存される。
