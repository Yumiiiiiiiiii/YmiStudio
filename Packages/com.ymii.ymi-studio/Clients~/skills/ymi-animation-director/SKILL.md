---
name: ymi-animation-director
description: Ymi Studio MCP でアバターに自然な動き(手を振る、首かしげ、髪を触る、ピース、待機など)を付ける手順。「動かして」「手を振って」「モーションを作って」などで使う。
---

# 演技の組み立て

関節の角度を1つずつ決めない。作り込んだ内蔵モーションを選び、並べる。

1. `motion_list` を呼び、`performed=true` のものから選ぶ。
   - 手を振る: `wave_hand`(標準) / `wave_small`(小さくかわいく) / `wave_big`(元気に) / `wave_shy`(恥ずかしそう) / `wave_face`(顔の横) / `wave_both`(両手) / `wave_turn`(振り返りながら) / `wave_farewell`(別れ際)
   - 待機: `idle`(自然体) / `idle_relax` / `idle_cute` / `idle_nervous` / `idle_shy` / `idle_energetic` / `idle_cool` / `idle_sleepy` / `idle_model` / `idle_camera`
   - しぐさ: `tilt`(首かしげ) / `hair_touch` / `peace`(ピース+ウインク)
2. 演技は「気づく→準備→動き→戻る→余韻」の順で並べる。前後に `idle` を 2〜3 秒入れる。
3. 並べる: `motion_sequence items=["idle:3","tilt","wave_hand","idle:3"] camera="gentle_push" confirm=true`
   1本だけなら `motion_apply id=… confirm=true`(`speed` で速さ、`mirror` で左右反転)。
4. `video_frame sheet=20` で全体を画像で確認する(画像であって再生ではない)。
5. 直すときは、モーションの選び直し・長さ・順番を先に変える。

## 注意

- `wave_big` は腕を高く上げる。`upper` より広い構図(`waist` か `full`)を使う。
- `performed=false` のモーションは静止姿勢の補間。長く映す用途では `performed=true` を優先する。
- 「自撮り」「座る」という名前のモーションは無い(`sit_down` / `stand_up`、写真用ポーズはある)。
- 大きさを `strength` で弱めるより、`wave_small` などの派生を選ぶ。
