# VPM 配布

- 一覧の表示名: Ymi VPM Repository(ID と URL は以前のまま)
- パッケージID: `com.ymii.ymi-studio`(このリポジトリ)、`com.ymi.hair-fitter`([YmiHairFitter](https://github.com/Yumiiiiiiiiii/YmiHairFitter))
- 一覧: `https://yumiiiiiiiiii.github.io/YmiStudio/index.json`(GitHub Pages)
- 本体: GitHub Release の `com.ymii.ymi-studio-<版>.zip`(ルートに package.json)

## 公開の流れ
1. `package.json` の version と `CHANGELOG.md` を更新する。
2. `python scripts/build_package.py --check-only` と Unity テストを通す。
3. `v<版>` のタグを push する。`release.yml` が検査 → zip と SHA-256 → Release → 一覧とページの公開 → URL確認 を行う。
4. ページや一覧だけ作り直すときは Release ワークフローを手動実行する。

一覧は公開済みの全 Release から作るので、過去の版は残る。`-beta.1` のような版はプレリリースになり、VCC / ALCOM では設定を有効にした場合だけ表示される。

## 複数パッケージ
- 一覧に載せる対象は `scripts/build_listing.py` の `PACKAGES`。版・タグ・Release はリポジトリごとに独立。
- Hair Fitter を公開したら、このリポジトリで `gh workflow run release.yml --ref main` を実行する(毎日の定期実行でも反映される)。
- 公開中の版が消える・書き換わる一覧は公開されない。取り下げる場合だけ手動実行で `allow_removal` を有効にする。
- v0.5.x のタグのワークフローは再実行しない(古い手順には上の保護がない)。
