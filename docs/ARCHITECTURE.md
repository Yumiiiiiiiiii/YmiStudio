# 設計

## 全体
```
Packages/com.ymii.ymi-studio/Editor
  Core, Avatar, Pose, Expression, Camera, Lighting, Background, Props, Effects   撮影の状態と適用
  Shadow, Physics                                                              影・顔ライト・揺れ物の近似
  Video                                                                        タイムラインと書き出し
  Runtime                                                                      Play Mode の EXメニュー
  MMD                                                                          VMD/VPD/PMX/PMD の読み取りと変換
  Mcp                                                                          MCPサーバー
  UI                                                                           ウィンドウ
```
- 撮影は元のアバターの複製に適用する。状態は `ShotState` で、画面と MCP は同じ状態と Undo を使う。
- VRChat SDK / Modular Avatar / NDMF / Av3Emulator はコンパイル時に参照しない(リフレクション)。どれも無くても読み込める。
- 利用者のデータは `YmiPhotoStudioData/` と `YmiPhotos/` に書き、`Packages/` には書かない。

## MMD
- VMD は Shift-JIS。拡張子ではなく中身でモーション/表情/カメラ/ライトを判定する。
- 仮想の基準骨格で MMD の姿勢(付与、足IK、つま先IK、補間曲線)を評価し、ワールド回転の差分を Humanoid の T ポーズへ移す。腰は股関節の中点から決める。
- 移した後にアバター側で足IK、接地の固定(接地区間は動き全体から先に計算するので、途中フレームからでも同じ結果)、腕のめり込み回避を行う。
- 時刻を指定して評価するため、フレームの複製ではなく任意のfpsで補間する。

## MCP
- Unity エディター内の `HttpListener`(127.0.0.1)。別プロセスや追加のランタイムは不要。
- 受信はバックグラウンドスレッド、操作は `EditorApplication.update` で1件ずつ実行する。始まらないまま時間切れになった操作は取り消す。
- 長い書き出しはジョブIDで扱う。再コンパイル時は `interrupted` として記録し、サーバーは自動で再開する。
- 任意コード・シェル実行のツールは持たない。詳細は `MCP_SPECIFICATION.md`。
