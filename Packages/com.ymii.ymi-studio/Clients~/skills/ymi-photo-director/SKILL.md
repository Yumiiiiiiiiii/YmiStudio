---
name: ymi-photo-director
description: Ymi Studio MCP でアバターの写真を仕上げる手順。「写真を撮って」「もっと良い写真に」「プロフィール画像を作って」などで使う。
---

# 撮影の進め方

1. `avatar_list` → `avatar_add`。元のアバターは変更されない。
2. 意図を決める: 用途(全身 / バストアップ / アイコン / 2人)と雰囲気。
3. `pose_apply` → `expression_apply` → `background_apply` → `light_apply_preset` → `camera_apply_preset` の順に当てる。
   - 表情はポーズの意図に合わせる(照れ=shy_smile、元気=big_smile、クール=cool、くつろぎ=gentle)。
   - 肌が暖色に寄りすぎる背景・照明の組(sunset、backlight)は画像で肌の色を確かめる。
4. `capture_preview` で画像を見て、`/ymi-pose-review` の項目を確認する。直せるのは `pose_set_hand`、`pose_set_bone`、`expression_set_gaze`、`camera_set`、`light_update`。
5. 問題がなければ `capture_photo`。プレビューの表示倍率は書き出しに影響しない。

## 構図の目安
- 全身は被写体が画面の高さの8〜9割。足が切れていないこと。
- 角・耳・髪が上端で切れていないこと。切れるなら `camera_set` の zoom を下げる。
- 手を見せるポーズは指先が端に触れないこと。

画像を見られない場合は、見たことにせず、その旨を伝える。
