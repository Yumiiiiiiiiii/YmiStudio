# 調査メモ(2027-01-01)

## 読んで使ったもの

| 資料 | 使い方 | ライセンス |
|---|---|---|
| [codepawl/creator-generalist の animate-characters](https://github.com/codepawl/creator-generalist/blob/main/plugins/3d-generalist/skills/animate-characters/SKILL.md) | 予備動作、頭が先行する、停止をそろえない、付属物の遅れ、弧、緩急、という原則 | MIT |
| 肩甲上腕リズムの文献(physiotutors、OUHSC の解説、PubMed 22720268 など) | 腕を上げるとき鎖骨・肩甲帯も動かす(上腕:肩甲帯はおよそ2:1、最初の約30度はほとんど動かない) | 数値の参照のみ。鎖骨の角度は簡略化した値 |

Skill は `.claude/skills/animate-characters/` に導入しました(危険なコマンドや外部送信の指示が無いことを検索で確認)。
Blender 向けの記述が中心なので、Ymi Studio では原則の部分だけを使っています。

## 調べたが使っていないもの

- 他の Skill(dylantarre/animation-principles(MIT)、omer-metin の animation-systems(Apache-2.0)、SummerEngine の character-animation-wiring): 原則が重複、またはゲーム実装向け。導入していません。
- モーションキャプチャ・データ: CMU(無償との記載を見たが公式ページは未確認)、AMASS(利用制限あり)、HumanML3D(AMASS 由来)、Mixamo(規約を取得できていない)。**どれも同梱も利用もしていません。**
- 姿勢推定(MediaPipe など): 使っていません。
- 挨拶の手振りで、関節間の時間差を実測した研究は見つけられませんでした。時間差の値は原則と画像確認で決めた経験値です。

## 補間方式の選定

| 用途 | 採用 | 理由 |
|---|---|---|
| 演技の曲線 | 単調3次エルミート(`Curve1`) | 通過点で速度が途切れず、行き過ぎず、同じ値の区間は完全に止まる。時刻だけで決まる |
| 姿勢どうしの移行 | 躍度最小(5次)+関節ごとの時間差 | 始点と終点で加速度が0 |
| 呼吸 | 吸う4割・吐く6割の滑らかな周期 | 正弦波より生体に近い形 |

ばね減衰や慣性補間は、前の状態に依存して「任意の時刻をそのまま描ける」性質が失われるため使っていません。
