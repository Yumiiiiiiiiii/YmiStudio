# 配布物の監査(2027-01-02)

- Release: Studio 0.5.0 / 0.5.1 / 0.5.2、Hair Fitter 0.2.0。`scripts/verify_release_contents.py` で添付と ZIP の中身を検査し、SHA-256 も一致。問題 0。
- VPM 一覧が指すのは上の 4 つ。Pages は site/ と一覧だけ。
- 公開停止や作り直しが必要な配布物は見つからない。
- Actions の成果物 9 個は Pages 用の控えで、中の内容も照合に含めた(一致 0)。

## 再発防止
`audit_assets.py`(許可リスト、アーカイブの中、ステージ内容)、`audit_git_history.py`、`check_asset_provenance.py`(`--local` で手元の素材と照合。CI では使わない)、
`verify_release_contents.py`。CI は全ブランチで前の3つを、Release の手順は公開前に3つと公開後の `verify_release_contents.py` を実行する。ZIP は Git が扱うファイルだけから作り、作った後に再検査する。
テキストに数値を書き写した内容や、作り直した素材は、この検査では分からない。ステージ内容の検査は手動(自動の hook は無い)。
2027-01-02 に Studio 0.6.0 と Hair Fitter 0.2.1 を公開。公開後、一覧の6版の SHA-256 と、Release の添付12個の検査で問題 0。
