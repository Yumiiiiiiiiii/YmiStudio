---
name: ymi-video
description: Ymi Studio MCP でアバターの動画(カメラワーク、キーフレーム、mp4/GIF 出力)を作る手順。「動画を作って」「カメラを回して」などで使う。
---

# 動画制作

体の動きは関節を1つずつ打たず、まず内蔵モーションを使う(`motion_list` の performed=true は作り込んだ演技)。
「手を振ってから髪を触る」などは `motion_sequence items=["idle:3","tilt","wave_hand","hair_touch","peace","idle:3"] confirm=true`。
詳しくは `ymi-animation-director` スキル。

1. `video_new seconds=… width=… height=… confirm=true`(今の写真の状態が出発点。今の動画は置き換わる)
2. キーを打つ: `timeline_add_keyframe target=camera0 channel=…`。位置など3値の項目は `vector`、1値は `value`、表情などは `text`。
3. `timeline_get` で長さとトラックを確認する。
4. `video_frame sheet=12` で全体を画像で確認し、`video_frame seconds=…` で気になる時刻を見る。
5. `render_start name=… format=mp4` → 返った `jobId` を `render_get_status` で追う。done になるまで完了と言わない。失敗は `log=true` で理由を見る。
6. mp4 などには FFmpeg が必要。無ければ `format=png` で連番出力できることを伝える。

出力中はスタジオを変更できない(busy_rendering)。中断は利用者に確認してから `render_cancel`。

取り消しは `studio_undo video=true`。
