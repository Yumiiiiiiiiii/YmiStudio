---
name: ymi-photo
description: Ymi Studio MCP で VRChat アバターの写真(ポートレート、全身、ペアショット、衣装紹介)を撮る手順。「アバターの写真を撮って」「2人で撮って」などで使う。
---

# 写真撮影

`ymi-studio` スキルの基本(状態確認とアバター選択)を済ませてから進める。

1. 背景と照明: `background_apply` `light_apply_preset`
2. ポーズ: `pose_apply`(2人は `pose_list kind=duo` → `pose_apply duo=true`)
3. 表情と視線: `expression_apply` `expression_set_gaze`
4. 構図: `camera_apply_preset` → `camera_set` で微調整
5. 確認: `capture_preview` と `capture_preview region=face`。次を見る。
   - 手や髪が顔を隠していないか、体や衣装が貫通していないか(角度を変えて確認)
   - 足が床から浮く・沈むことがないか
   - 顔が暗すぎないか、影の向き
6. 直してから `capture_photo name=…`(`transparent=true` で背景透過)。返ったパスを利用者に伝える。

見て直せなかった問題は、完成と言わずにそのまま伝える。
