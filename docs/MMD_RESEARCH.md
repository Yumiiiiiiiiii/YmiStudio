# MMD 互換の調査

調査日 2027-01-01。MikuMikuDance 本体はこの PC に無く、**本体との比較はしていない**。下の内容は公開ソースを読んだ結果で、本体の挙動の確認ではない。

## 読んだもの
| 実装 | ライセンス | 読んだ範囲 |
|---|---|---|
| [saba](https://github.com/benikabocha/saba) | MIT(各ファイルの表記) | カメラ、ノード、IK、PMX、物理 |
| [babylon-mmd](https://github.com/noname0310/babylon-mmd) | MIT | カメラ、IK、ランタイムボーン、物理 |
| three.js r171 の MMDLoader / CCDIKSolver / MMDPhysics | MIT(推定) | IK、物理。カメラ部分は要約のみ。r172 で削除予定 |
| [Bullet](https://github.com/bulletphysics/bullet3) | Apache-2.0(Bullet 3 系は zlib と推定) | README |
| [BulletSharpPInvoke](https://github.com/AndresTraks/BulletSharpPInvoke) | **未確認** | README |

nanoem、MikuMikuMoving、MMD4Mecanim、libmmd、Blender MMD Tools、中国語の資料は今回調べていない。

コードはコピーしていない。以前の版(8338a06)の PMX 評価は saba の手順に合わせていた。2027-01-02 に PMX の項目の意味と一般的な幾何学から書き直した(作者は上の MIT 実装を読んだことがあるので、クリーンルームではない)。カメラの符号などの形式上の事実は下の表の出典による。

## 実装間の違い
| 項目 | saba | babylon-mmd | three.js | Ymi Studio |
|---|---|---|---|---|
| カメラの回転 | Ry·Rz(-z)·Rx、距離は絶対値 | yaw(-y)・pitch(-x)・roll(-z)、距離は符号つき | 3軸とも反転 | Unity の Euler(-x,-y,-z)(babylon と同じ符号) |
| カメラ回転の補間 | オイラー角を直線 | — | — | オイラー角を曲線で補間 |
| IK の1回の上限 | 全リンク同じ | リンク番号+1 倍 | 全リンク同じ | 全リンク同じ |
| IK の最良解の保持 | あり | なし | なし | なし(書き直し後) |
| 片軸関節の折り返し | 最初の反復のみ | 反復の前半 | なし | なし(ひざは余弦定理で直接解く) |
| 物理の固定刻み | 1/120、最大10 | エンジン任せ | 1/65、最大3 | 1/60+副ステップ(独自実装) |
| 重力 | -98 | README の例は -98 | -98 | -98(設定で変更) |

**カメラの回転順**と**IK の上限の扱い**は実装ごとに違う。どれが本体と同じかは、本体で比較するまで決められない。

## VMD
- ヘッダー30バイト(版によりモデル名10または20バイト)、ボーン111、モーフ23、カメラ61、照明28、セルフ影9、表示・IK の順。
- ボーンの補間は64バイト、カメラは24バイト(x1,x2,y1,y2 の順、X・Y・Z・回転・距離・画角)。区間の曲線は後ろのキーが持つ。
- ボーン名とモーフ名は Shift-JIS で15バイトに切られる。IK の ON/OFF の名前は20バイト。
- 同じフレームのキーは「後にある方を使う」と仮定した(本体では未確認)。
- 物理の ON/OFF(補間データの3・4バイト目)は読んでいない。
