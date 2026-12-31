# リリース前の確認
- [ ] version / CHANGELOG を更新した
- [ ] `build_package.py --check-only` と `unittest` が通る
- [ ] Unity の EditMode テストが通る(実行環境と件数を TEST_RESULTS.md に記録)
- [ ] MCP を実際に開始し、接続と撮影を確認した
- [ ] 差分と zip の中身に、第三者の素材・個人情報・ローカルパス・認証情報が無い
- [ ] タグを push し、Release ワークフローが成功した
- [ ] 公開された index.json と zip の SHA-256 が一致する
- [ ] 新しいプロジェクトで導入・更新・削除を確認した
