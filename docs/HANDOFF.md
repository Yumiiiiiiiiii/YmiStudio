# 引き継ぎ

## 公開の状況(2027-01-02)
- Studio 0.6.0 と Hair Fitter 0.2.1 を公開済み。下の「未コミット・未公開」の記述は当時のもの。
- 所有者の方針: 完成した変更は、基本的に Release と VPM 一覧の更新まで行う。

## MMD Native の表示(2027-01-01)

- 追加: `Editor/MMD/MmdViewer.cs` `MmdImage.cs`、`Editor/Shaders/MmdModel.shader` `MmdEdge.shader`、`Editor/UI/MmdNativeWindow.cs`、`Tests/Editor/MmdNativeTests.cs`。利用者プロジェクトの埋め込みコピーにも反映済み。
- 次: 利用条件を確認した PMX で、表示と独自物理(`MMD_PHYSICS_DESIGN.md`)を確認する。続いてセルフ影、動画出力。
- コミット・公開はしていない。

## MMD 互換と Hair Fitter 分離(2027-01-01)
- Hair Fitter 0.2.0 は公開済み(`HAIR_FITTER_STATUS.md`)。VPM 一覧は2パッケージ(`PACKAGE_TEST_RESULTS.md`)。origin/main に一覧の改修を push 済み。
- Studio の変更は**未コミット・未公開**(新版の公開は許可待ち)。利用者の埋め込み版には MMD の変更も反映した。
- MMD は `MMD_COMPATIBILITY.md` `MMD_RESEARCH.md` `MMD_PHYSICS_DESIGN.md` `MMD_TEST_RESULTS.md`。PMX の表示と独自の剛体物理は実装済みで、実際の PMX での確認が残っている。本体との比較には MikuMikuDance と利用条件を確認した PMX が必要。


## 写真品質とレスポンシブUI(2027-01-01、未コミット・未公開)
- 記録: `PHOTO_QUALITY_REVIEW.md` `UI_LAYOUT_REVIEW.md` `VISUAL_REGRESSION.md`
- `site/media/works/` はアバターの写真と動画のコマ。公開済み。パッケージの変更は未コミット・未公開
- 動画の立ち姿は `stand_base` に分けた。写真の `natural_stand` を直しても動きは変わらない
- 利用者のプロジェクトは埋め込みの 0.5.2 のまま

## モーション品質の改善(2027-01-01、未コミット・未公開)

- 状態: 手振り8種・待機10種・しぐさ3種を作り直し。テストは失敗0、MCP通し試験 71/71。再生しての確認は利用者待ち。
- 記録: `MOTION_AUDIT.md` `MOTION_RESEARCH.md` `MOTION_IMPROVEMENTS.md` `MOTION_TEST_RESULTS.md` `MOTION_REVIEW.md`
- 成果物(リポジトリ外): `..\..\YmiPhotoStudio_Deliverables\motion\` の `demo_new.mp4` と `compare_*.mp4`(左が改善前)
- デモ動画と写真ギャラリーは 2027-01-01 に公開済み(コミット c1d5a50、サイトのみ。首かしげ・手振り・ピース。髪を触る区間は不自然なので外した)。以前の版は 7aa6bfd にある。
- 利用者のプロジェクトは `Packages/com.ymii.ymi-studio`(埋め込みの 0.5.2)を読んでいる。今回の変更を使うには差し替えかリリースが必要。
- 未対応: 体型の違う2体目での画像確認、背面・足元の確認、軌道や曲線を直接編集する MCP ツール。

- 本体: `Packages/com.ymii.ymi-studio`。内部の名前空間とアセンブリ名は旧来の `Ymi.PhotoStudio` のまま(保存データとテストの互換のため)。
- 公開: `v<版>` タグで `release.yml` が動く。手順は `VPM_SETUP.md`。
- テスト: EditMode テストは空のシーンで実行する。編集中のシーンがあるエディターでは実行しない。
- 次の候補: 実際の VMD・PMX と実アバターでの確認、各AIクライアントからの接続確認。
