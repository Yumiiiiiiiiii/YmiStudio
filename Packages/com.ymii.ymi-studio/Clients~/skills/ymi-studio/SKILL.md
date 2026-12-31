---
name: ymi-studio
description: Ymi Studio MCP で Unity の撮影スタジオを操作する基本手順(接続確認、アバター選択、ポーズ、表情、衣装、カメラ、照明、EXメニュー、揺れ物、エラー対応)。Ymi Studio、アバターの撮影操作、「スタジオで〜して」と頼まれたときに使う。
---

# Ymi Studio の操作

Ymi Studio MCP(サーバー名 `ymi-studio`)のツールを使う。Unity 側で `Tools > Ymi Studio > MCP Settings` の「開始」が押されている必要がある。接続できないときは利用者に開始を頼む。汎用の Unity MCP があっても、スタジオの操作にはこちらを使う。

## 流れ
1. `studio_get_status` でアバター、Play Mode、権限、出力中かを確認する。
2. アバターが未選択なら `avatar_list` → `avatar_add name=…`(2人目は actor=1)。権限が足りなければ(forbidden)、利用者に画面で選んでもらうか権限変更を頼む。試すだけなら `avatar_add mannequin=true`。
3. 一覧系(`pose_list` `expression_list` `camera_list` `background_list` `light_list` `prop_list`)で id を調べてから適用する。id を推測しない。
4. 変更のたびに `capture_preview`(顔は `region=face`)で画像を見て、直してから次へ進む。
5. 失敗は `structuredContent.code` を見る。`studio_get_errors` で直近の失敗と警告を確認する。

## よく使うもの
- 衣装: `avatar_inspect what=outfit` → `avatar_set_outfit`。終わったら元に戻す。
- ボーン微調整: `pose_set_bone`(例 Head, LeftUpperArm)。手: `pose_set_hand`。
- 表情: `expression_apply`、細かくは `avatar_inspect what=blendshapes` → `expression_set_blendshape`。
- 揺れ物と風: `physbone_update` `wind_set`。撮影用の近似で、VRChat 内の挙動とは同じではない。
- EXメニュー: Play Mode が必要。`exmenu_connect` → `exmenu_get_parameters` → `exmenu_set_parameter`。
- 取り消し: `studio_undo` / `studio_redo`。

## エラーへの対応
| code | 対応 |
|---|---|
| avatar_not_found | `avatar_list` で確認して `avatar_add` |
| forbidden | 権限が必要な理由を伝え、利用者に変更を頼む。回避しない |
| busy_rendering | `render_get_status` で待つか、利用者に確認して `render_cancel` |
| editor_busy | コンパイル中。少し待って `studio_get_status` から |
| locked | 他のクライアントが操作中。待つ |
| path_not_allowed | `YmiPhotoStudioData/` に置いてもらうか、許可フォルダの追加を頼む |
| interrupted | 再コンパイルで中断。状態を読み直してからやり直す |

保存の上書きや読み込み(`confirm=true` が必要)は、利用者の依頼に沿うときだけ行う。triad-dev などの開発手順と併用するときも、スタジオの操作はメインの会話が1つずつ行い、複数のエージェントから同時に変更しない。
