---
name: ymi-motion-review
description: Ymi Studio のモーションの品質を確認する手順。数値検査と画像確認の両方を行い、見ていないことは「見た」と言わない。
---

# モーションの確認

1. 数値: `motion_analyze id=…`
   - `footSlideMm` が 3 以上、`floorPenetrationMm` が 2 以上、`boneLengthChangePercent` が 0.1 以上は不具合。
   - `maxSpeed` が手首で 900 度/秒を超えたら、ひっくり返りを疑って該当時刻 `peakSpeedTime` を画像で見る。
   - `synchronizedStops` は全身が同時に固まる回数の目安。意図した静止もあるので、画像と合わせて判断する。
   - `loopRotationGapDegrees` は待機系なら 0.6 以下。
   数値が良くても自然とは限らない。速い振りや踏み込みを、数値を下げるためだけに鈍らせない。
2. 画像: `video_frame sheet=24`。気になる区間は `video_frame seconds=…` を 1/30 秒刻みで。
   正面に加えて、左右斜め・横(`camera_set yaw=-45/45/90`)、手元を確認する。
3. 見る点
   - 指が1本だけ立って見える瞬間がないか(ピースや指差し以外)
   - 手が顔や髪、体にめり込んでいないか、画面の外に出ていないか
   - 肩と上腕が固まって前腕だけ動いていないか
   - 全身が同じコマで動き出し、同じコマで止まっていないか
4. 報告では「画像で確認した」と「再生して確認した」を区別する。再生の確認は利用者に頼む。
