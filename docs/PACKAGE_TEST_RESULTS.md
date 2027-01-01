# パッケージの導入テスト(2027-01-01)

新規の Unity 2022.3.22f1 プロジェクト、VRChat SDK 3.10.7、バッチモード。Hair Fitter は配布 zip、Studio はタグから作り直した zip。
各段でコンパイル成功、GUID の重複 0、アセンブリの競合 0 を確認した。

| 手順 | 結果 |
|---|---|
| A: Studio のみ | OK(MCP 61ツール) |
| B: Hair Fitter のみ | OK |
| C: Studio の後に Hair Fitter | OK(66ツール、重複なし) |
| D: Hair Fitter の後に Studio | OK |
| E: Studio 0.5.1 の環境を 0.5.2 に更新し Hair Fitter 0.1.0 を追加 | OK |
| F: Studio を削除 | OK。Hair Fitter は動作 |
| G: Hair Fitter を削除 | OK。Studio は動作。Hair Fitter のコンポーネントを付けた Prefab は Missing Script になる(想定どおり) |
| H: Hair Fitter 0.1.0 → 0.2.0 | OK |
| NDMF を追加 | OK(NDMF 連携がコンパイルされる) |

- 全段で `Assets/YmiGenerated/HairFitter/` のファイルは残った。
- F と G では、削除直後の最初の読み込みで「ソースファイルが無い」(CS2001)が一度出て、再コンパイルで消える。
- Hair Fitter のテスト 24/24(うち1件は `hair_*` を一通り呼ぶ確認で、リポジトリには含めていない)。
- VPM 一覧の公開後: Studio 0.5.0〜0.5.2 の URL とハッシュは不変、追加は Hair Fitter 0.2.0 のみ。4つの zip のハッシュが一覧と一致。
- **VCC / ALCOM の画面からの導入は未確認**(一覧の内容と zip の展開で確認した)。
- 実アバターを使った、削除・更新後の見た目の確認はしていない。

## 導入手順
- VCC: `vcc://vpm/addRepo?url=https%3A%2F%2Fyumiiiiiiiiii.github.io%2FYmiStudio%2Findex.json`、または Settings → Packages → Add Repository に `https://yumiiiiiiiiii.github.io/YmiStudio/index.json`。
- ALCOM: Resources(Packages)→ Repositories → Add Repository に同じ URL を貼り、プロジェクトのパッケージ一覧で追加する。
- すでに Studio のリポジトリを登録している場合は追加不要(ID と URL は同じ。表示名が変わる場合がある)。
