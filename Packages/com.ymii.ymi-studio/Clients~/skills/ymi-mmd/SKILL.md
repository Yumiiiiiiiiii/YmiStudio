---
name: ymi-mmd
description: Ymi Studio MCP で MMD のモーション(VMD/VPD)、カメラ、表情、音声を VRChat アバターに適用して動画にする手順。VMD、MMD、ダンス動画の依頼で使う。
---

# MMD 動画

利用規約を確認できる素材だけを使う。配布元の条件(動画利用、改変、クレジット)は利用者に確認する。素材をダウンロードしたり同梱したりしない。

1. `mmd_inspect path=…` で種類と長さを確認(パスは `YmiPhotoStudioData/` からの相対か、許可フォルダ内)。
2. `mmd_import` をモーション → カメラ → 表情(`slot=face`)→ リップ(`slot=lip`)→ 音声の順に。
3. `mmd_get_mapping` で `targets` が空のモーフを確認し、必要なら `mmd_set_mapping`(編集権限)。
4. `mmd_seek` と `capture_preview` で数か所を確認し、`mmd_update_settings` で直す。
   - 足が滑る/沈む: `footLock` `ground` `height`
   - 腕が体に入る: `armAvoid` `armSpread`
   - 移動が大きい/小さい: `motionScale`
   - 膝が変: `ik=on/off`
5. カメラが合わなければ `mmd_camera_settings`(`height` `distance` `fov`)。元の VMD は変わらない。
6. `mmd_build_video confirm=true`(今の動画は置き換わる)→ `video_frame sheet=12` → `render_start` → `render_get_status`。

PMX/PMD の直接表示は `mmd_native_capture`(物理は独自実装で、MMD と同じ動きではない)。アバターに適用する経路は MMD の物理を使わない。自動調整で直らない貫通は、そのまま報告する。
