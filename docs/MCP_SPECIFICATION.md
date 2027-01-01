# MCP 仕様

## 接続
- Streamable HTTP、`http://127.0.0.1:<port>/mcp`(標準 27680)。POST のみ。応答は application/json。
- プロトコル: 2026-07-28(`server/discover`、リクエストごとの `_meta`、`MCP-Protocol-Version` / `Mcp-Method` / `Mcp-Name`)と、`initialize` を使う 2025-11-25 / 2025-06-18。セッションIDは発行しない。
- 認証: `Authorization: Bearer <token>`(標準で必須)。Host と Origin を検証する。本文は 1 MB まで、同時接続は 4。

## 権限と安全
- read: 状態の読み取り / capture(標準): 撮影画面の操作と撮影・出力 / edit: シーンへのアバター追加、セットの保存・読込、対応表の保存。
- `studio_save_project` `studio_load_project` は `confirm: true` が必要(利用者の同意の代わりではない)。
- `studio_lock` で他のクライアントからの変更を一時的に止められる。出力中は撮影状態を変更できない。
- 読み込めるのは `YmiPhotoStudioData/`、`YmiPhotos/`、`Assets/` と、設定画面で許可したフォルダだけ。書き込みは `YmiPhotoStudioData/` と `YmiPhotos/mcp/`。
- ログ(`YmiPhotoStudioData/mcp/mcp.log`)に引数と認証情報は残さない。

## エラー
失敗は `isError: true` と `structuredContent.code`: invalid_argument, out_of_range, forbidden, confirmation_required, locked, busy_rendering, editor_busy, timeout, interrupted, avatar_not_found, avatar_unavailable, not_found, no_motion, file_not_found, invalid_file, unsupported_format, path_not_allowed, too_large, load_failed, exmenu_unavailable, ffmpeg_missing, job_not_found, internal_error。未知のツールは JSON-RPC -32602。

## ツール(63)
太字は必須の引数。変更系は `lock` も受け付ける。

| 名前 | 権限 | 引数 | 内容 |
|---|---|---|---|
| `studio_lock` | capture | seconds | 一連の操作の間、他のAIからの変更を止める。返る lock を以後の変更系ツールの引数に付ける。時間が過ぎると自動で解除。 |
| `studio_unlock` | capture | lock | studio_lock を解除する。 |
| `studio_get_status` | read | - | スタジオの状態(アバター、ポーズ、表情、カメラ、出力中かどうか、権限)を返す。最初に呼ぶ。 |
| `studio_get_errors` | read | - | 直近のツールの失敗と、Studioの警告を返す。 |
| `studio_undo` | capture | video, lock | 直前の操作を取り消す。video=true は動画プロジェクトの操作(video_*, timeline_*)を取り消す。 |
| `studio_redo` | capture | video, lock | 取り消した操作をやり直す。video=true は動画の操作。 |
| `studio_save_project` | edit | **name**, video, lock, **confirm** | 撮影セット(video=true なら動画プロジェクト)を YmiPhotoStudioData に保存する。同名は上書き。 |
| `studio_load_project` | edit | **name**, video, lock, **confirm** | 保存した撮影セット/動画プロジェクトを読み込み、今の状態を置き換える(Undo可)。 |
| `avatar_list` | read | - | シーンにあるHumanoidアバターと、選択中のアバターの一覧。 |
| `avatar_add` | edit | name, mannequin, actor, lock | シーンのアバターを撮影対象にする。元のアバターは変更しない。mannequin=true は確認用の人型をシーンに作って選ぶ。 |
| `avatar_remove` | capture | actor, lock | 撮影対象から外す(シーンのオブジェクトは消さない)。 |
| `avatar_inspect` | read | actor, what, query, offset, limit | アバターの情報。what=bones / blendshapes / materials / outfit / summary。一覧はページ分割。 |
| `avatar_set_transform` | capture | actor, position, yaw, scale, lock | 撮影上の位置・向き・大きさを変える。 |
| `avatar_set_outfit` | capture | actor, **renderer**, visible, lock | 衣装(Renderer)の表示を切り替える。 |
| `pose_list` | read | kind, query, offset, limit | ポーズ一覧。kind=single(1人) / duo(2人) / hand(手の形)。 |
| `pose_apply` | capture | actor, **id**, mirror, duo, lock | ポーズを適用する。id は pose_list の値。duo=true は2人ポーズ(2人必要)。 |
| `pose_set_bone` | capture | actor, **bone**, euler, lock | Humanoidボーンにワールド回転の追加量(度)を指定する。[0,0,0] で解除。 |
| `pose_set_hand` | capture | actor, **side**, **id**, lock | 手の形を変える。 |
| `pose_reset` | capture | actor, lock | ポーズ・手・ボーンの調整を初期状態に戻す。 |
| `expression_list` | read | query, offset, limit | 内蔵の表情一覧。 |
| `expression_apply` | capture | actor, **id**, weight, lock | 表情を適用する。 |
| `expression_set_blendshape` | capture | actor, renderer, **shape**, **value**, lock | BlendShapeを直接指定する。 |
| `expression_set_gaze` | capture | actor, headToCamera, eyesToCamera, headYaw, headPitch, lock | 視線と顔の向き。 |
| `expression_reset` | capture | actor, lock | 表情とBlendShapeの指定を戻す。 |
| `exmenu_get_parameters` | read | actor, query, offset, limit | EXメニュー接続中のパラメーターと値。先に exmenu_connect が必要(Play Modeのみ)。 |
| `exmenu_connect` | capture | actor, lock | アバターのEXメニューに接続する。Play Mode と Av3Emulator が必要。 |
| `exmenu_set_parameter` | capture | actor, **name**, **value**, lock | EXメニューのパラメーターを変える(Toggle/Radial)。Play Modeのみ。 |
| `physbone_list` | read | actor, query, offset, limit | アバターのPhysBoneの一覧。 |
| `physbone_update` | capture | actor, enabled, gravityScale, damping, lock | 撮影用の揺れ物シミュレーションの設定(VRChat本体とは同じにならない)。 |
| `wind_set` | capture | **preset**, lock | 風を設定する。preset は 0 から。 |
| `camera_list` | read | query, offset, limit | 構図プリセットの一覧。 |
| `camera_apply_preset` | capture | **id**, lock | 構図プリセット(全身・バストアップ等)でアバターに合わせる。 |
| `camera_set` | capture | position, euler, focalLength, yaw, pitch, roll, zoom, panX, panY, lock | カメラを調整する。position/euler を指定すると自由カメラになる。 |
| `background_list` | read | query, offset, limit | 背景の一覧。 |
| `background_apply` | capture | **id**, lock | 背景を切り替える。 |
| `background_update` | capture | brightness, yaw, floor, shadow, lock | 背景の明るさ・回転・床・影。 |
| `prop_list` | read | query, offset, limit | 小物の一覧。 |
| `prop_set` | capture | actor, id, position, scale, clear, lock | 小物を追加する。clear=true で全部外す。 |
| `light_list` | read | query, offset, limit | 照明プリセットの一覧。 |
| `light_apply_preset` | capture | **id**, lock | 照明プリセットを適用する。 |
| `light_update` | capture | **light**, enabled, yaw, pitch, intensity, temperature, shadows, lock | 個別のライトを調整する。 |
| `shadow_update` | capture | strength, soft, ambient, lock | 影の濃さと柔らかさ。 |
| `filter_apply` | capture | **id**, lock | 色味のフィルターを適用する。 |
| `capture_preview` | capture | width, height, transparent, region, quality, actor, lock | 今の状態を軽い画像で返す。変更のたびに呼んで見た目を確認する。region=face で顔を拡大。 |
| `capture_photo` | capture | name, width, height, transparent, lock | 撮影して YmiPhotos/mcp にPNG保存する(上書きしない)。 |
| `video_new` | capture | seconds, width, height, lock, **confirm** | 今の写真の状態から動画プロジェクトを作り直す(studio_undo video=true で戻せる)。 |
| `timeline_get` | read | - | 動画プロジェクトの要約(長さ、クリップ、トラック、出力設定)。 |
| `timeline_set_time` | capture | **seconds**, lock | 現在のフレーム(seconds)へ移動する。 |
| `timeline_add_keyframe` | capture | **target**, **channel**, **seconds**, value, vector, text, lock | 指定時刻にキーを打つ。target は camera0 / actor0 / actor1 / scene。channel 例: position, yaw, focal, expression。 |
| `timeline_remove_keyframe` | capture | **target**, **channel**, **seconds**, lock | 指定時刻のキーを消す。 |
| `timeline_play` | capture | play, lock | エディター上で再生/停止する。 |
| `video_frame` | capture | seconds, width, sheet, lock | 動画の指定時刻を画像で返す。sheet で複数時刻を1枚に並べる(開始・終了の比較にも使う)。 |
| `render_start` | capture | name, format, start, end, fps, lock | 動画の出力を始め、すぐに jobId を返す。進捗は render_get_status。FFmpegが必要な形式がある。 |
| `render_get_status` | read | jobId, log | 出力ジョブの状態と進捗。jobId を省くと一覧。log=true でログも返す。 |
| `render_cancel` | capture | **jobId**, lock | 出力を取り消す(完了した区間は残る)。 |
| `mmd_inspect` | read | **path** | VMD/VPD/PMX/PMDの中身を調べる(種類、長さ、ボーン・モーフ数)。適用はしない。 |
| `avatar_bake` | edit | lock | MA などの非破壊部品を反映した複製を作って撮影対象にする(NDMF が必要)。元のアバターは変更しない。 |
| `mmd_import` | capture | **path**, slot, actor, lock | VMD/VPD/PMX/PMD/音声を読み込み、中身に応じて割り当てる。slot=face/lip で表情・リップとして扱う。 |
| `mmd_native_capture` | capture | **model**, motion, face, cameraMotion, frame, width, height, yaw, pitch, zoom, physics, physicsMode | PMX/PMD を直接表示した画像を返す。物理は独自実装。 |
| `mmd_seek` | capture | **seconds**, lock | 写真モードでMMDの時刻を指定する(カメラVMDも追従)。 |
| `mmd_update_settings` | capture | actor, ik, rootMotion, footLock, ground, armAvoid, mirror, armSpread, motionScale, height, morphStrength, lock | MMDのリターゲット設定を変える。 |
| `mmd_camera_settings` | capture | enabled, height, distance, fov, smoothing, offsetSeconds, offset, targetOffset, seconds, lock | VMDカメラの補正(元データは変えない)。 |
| `mmd_get_mapping` | read | actor, query, offset, limit | モーションのモーフがどのBlendShapeに対応するか。未対応は targets が空。 |
| `mmd_set_mapping` | edit | actor, **morph**, shapes, add, priority, lock | モーフ1つの対応先を指定して保存する(アバターごと)。shapes は「名前:重み」をカンマ区切り。空で対応なし。 |
| `mmd_build_video` | capture | lock, **confirm** | 読み込んだモーション・カメラ・表情・音声から動画プロジェクトを作る。 |

## リソース
`ymi://studio/status`, `ymi://studio/capabilities`, `ymi://avatars`, `ymi://avatars/{0|1}/bones|expressions|physbones|exmenu`, `ymi://presets/poses`, `ymi://presets/backgrounds`, `ymi://timeline/current`, `ymi://render/jobs`, `ymi://diagnostics`(一覧は `?offset=&limit=&query=`)。

## プロンプト
portrait_photo, pair_photo, avatar_showcase, mmd_video, cinematic_video, outfit_showcase, lighting_adjustment, physbone_adjustment

## 未対応
Tasks 拡張、リソースの購読、進捗通知(SSE)、stdio。
