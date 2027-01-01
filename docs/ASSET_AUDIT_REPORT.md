# アセット監査(2027-01-02)

対象: YmiStudio(8338a06)、YmiHairFitter(2d3779e)の全ブランチ・全タグ、Release の添付 8、GitHub Actions の成果物 9、Pages。

| 調べたこと | 結果 |
|---|---|
| 公開した内容 564 種類(アーカイブの中も含む)と、手元の Assets・他社パッケージの SHA-256 一致 | 0 |
| 公開した .meta などの GUID と手元の素材の GUID の一致 | 0 |
| .anim / .controller / .fbx / .prefab / .asset / .vmd / .pmx / .dll / .unitypackage | 履歴に一度も無い |
| Git LFS | 使っていない |
| 手元の .anim 338 個の連続する4値と、公開ソースの数値の並びの一致 | 0 |
| この作業の記録で、購入素材のアニメーションを読んで値を書き写した操作 | 見つからない(記録に残る範囲) |
| BulletXNA / Bullet の組み込み | なし |

照合はすべて手元で行い、素材は外部に送っていない。

## 見つかったこと
- `site/media` にアバターの撮影画像・動画がある(データではない)。条件は `ASSET_PROVENANCE.md`。
- `MmdModelEvaluator.cs` は公開互換実装 saba(MIT)の手順に合わせて書かれ、main に push 済み(Release には未収録)。現在の作業内容では書き直した。過去のコミットの扱いは `GIT_HISTORY_AUDIT.md`(所有者の判断待ち)。
- リポジトリのフォルダ内の `_verify/`(Git では無視)に、検証用にコピーした購入素材がある。一度も追跡・公開されていない。
