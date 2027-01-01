# 状況(0.5.2)

**2027-01-02: Studio 0.6.0 / Hair Fitter 0.2.1 を公開済み。**

## MMD Native の表示(2027-01-01、未公開・未コミット)

PMX 2.0/2.1・PMD をアバターを介さずに表示して再生できる。`Tools > Ymi Studio > MMD Native (PMX表示)` と MCP `mmd_native_capture`。剛体・Joint の物理は独自実装(`MMD_PHYSICS_DESIGN.md`)。MMD 本体との比較は未実施。実在の第三者 PMX は未確認で、MMD 本体との比較もしていない。

## 2027-01-01 の状況
- 完了: Hair Fitter の独立パッケージ化と公開、VPM 一覧の複数パッケージ対応、MMD の一部改善(ローカル、テスト 79 成功 / 0 失敗 / 21 スキップ)。
- 次: 利用条件を確認した PMX で、表示と独自物理を確認する。続いて動画出力。


## 写真品質とレスポンシブUI(2027-01-01、未コミット・未公開)
- 画面の配置は作り直し済み。写真は一部改善で、残りは `PHOTO_QUALITY_REVIEW.md`
- 公開ページはギャラリーと新しいデモ動画を公開済み(c1d5a50)

## モーション品質の改善(2027-01-01、未コミット・未公開)

- 状態: 手振り8種・待機10種・しぐさ3種を作り直し。テストは失敗0、MCP通し試験 71/71。再生しての確認は利用者待ち。
- 記録: `MOTION_AUDIT.md` `MOTION_RESEARCH.md` `MOTION_IMPROVEMENTS.md` `MOTION_TEST_RESULTS.md` `MOTION_REVIEW.md`
- 成果物(リポジトリ外): `..\..\YmiPhotoStudio_Deliverables\motion\` の `demo_new.mp4` と `compare_*.mp4`(左が改善前)
- GitHub Pages の差し替えは未実施。許可後に `demo_new.mp4` を `docs/media/demo.mp4` に置き、`sheet.jpg` を作り直してコミット・push する。
- 利用者のプロジェクトは `Packages/com.ymii.ymi-studio`(埋め込みの 0.5.2)を読んでいる。今回の変更を使うには差し替えかリリースが必要。
- 未対応: 体型の違う2体目での画像確認、背面・足元の確認、軌道や曲線を直接編集する MCP ツール。

撮影・動画(0.4.0 までの機能)に、MMD、MCP サーバー、VPM 配布を追加した版。
確認した範囲は `TEST_RESULTS.md`、未確認と制限は `KNOWN_ISSUES.md`。
