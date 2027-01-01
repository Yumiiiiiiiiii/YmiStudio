# Ymi Hair Fitter の状況(2027-01-01)

## 2027-01-02(0.2.1 作業版、未公開)
- `hair_auto_fit` の `warning` 上書きを修正。`warning` / `warningVertexCount` は頂点数、文章は `warningMessage` / `warnings`。
- Studio 0.6.0 では `McpExtensions.Register` で登録(利用者の Unity で owner `com.ymi.hair-fitter`、5 ツール、重複なしを確認)。0.5 系では従来の方法。Studio への必須依存は無い。
- `hair_auto_fit` の返り値を実際に呼んで確認する試験は未実施。


- 公開: 0.2.0 / `com.ymi.hair-fitter` / MIT
- リポジトリ: https://github.com/Yumiiiiiiiiii/YmiHairFitter(独立。作業場所は `Yueno/YmiHairFitter`)
- Release: https://github.com/Yumiiiiiiiiii/YmiHairFitter/releases/tag/v0.2.0
- 以前の 0.1.0 を引き継いだ。利用者のプロジェクトの `Packages/com.ymi.hair-fitter` も 0.2.0(差し替え前は `YmiPhotoStudio_Deliverables/backup/`)。
- 構成は方式B(別リポジトリ)。理由: Studio に未公開の変更があっても混ざらず、版とタグと CI が独立する。

## 機能の状態
| 項目 | 状態 |
|---|---|
| 元対応アバターあり/なしの変換 | あり: 変形まで。なし: 位置と倍率の推定のみ |
| Head 検出・頭部解析・形状推定・幅高さ奥行き補正・局所変形 | 実装済み |
| 部位別調整(前髪・横・後ろ・毛先ほか)、アクセサリー(ピアス) | 実装済み(ピアスは耳の BlendShape がある場合) |
| 貫通の検出と修正 | 実装済み。残る場合がある |
| BoneWeight・Bindpose・BlendShape・PhysBone・Collider | 維持する実装あり |
| NDMF 非破壊適用 / Modular Avatar 併用 | あり(NDMF は任意) |
| Undo・非破壊・プレビュー | あり |
| MCP | `hair_list` `hair_auto_fit` `hair_check_clipping` `hair_apply` `hair_reset`(Studio がある場合) |
| 補正 BlendShape の自動生成、過度な変形の警告、解析が古い警告、衣装や帽子 | 未実装 |
| `hair_analyze_*` `hair_adjust` `hair_fix_clipping` `hair_preview` `hair_validate` | 独立したツールはない。調整は `hair_auto_fit` の引数 |

今回は精度の改善はしていない。実アバターの精度の記録は 0.1.0 のもの(1組の双方向と、モードBは髪型1種)。
AI が撮影して画像を見て再調整する一連の流れ(適用→Studio で撮影)は、通しで実行していない。
