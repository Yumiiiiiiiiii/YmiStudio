# Changelog

## 0.5.2
- 修正: 見えない面(色のアルファ0、影だけのメッシュ)が被写界深度に影響する問題
- 修正: カメラVMDを無効にしたMMD動画でも全身の構図にする
- 修正: 本文を送り切らない接続がMCPの同時接続枠を占有し続ける問題

## 0.5.1
- 修正: テスト機能(com.unity.test-framework)の無いプロジェクトでコンパイルエラーになる問題。配布物にテストを含めないようにした。0.5.0 は使わないでください。

## 0.5.0
Ymi Photo Studio 0.4.0 を「Ymi Studio」として公開する最初の版。

### 追加
- MMD: VMD / VPD の読み込み、Humanoidへのリターゲット、モーフ→BlendShape対応表、カメラ・ライトVMD、足の接地と腕の調整、PMX / PMD の情報表示
- MCPサーバー(Streamable HTTP、127.0.0.1 のみ、初期状態は停止)と AI クライアント向けの Skill
- 確認用マネキンとサンプルモーションの生成
- VPM 配布(VCC / ALCOM)

### 修正
- lilToon などのアバターが被写界深度で全体にぼけることがある問題

### 変更
- パッケージ名を `com.ymii.ymi-studio`、メニューを `Tools > Ymi Studio` に変更。撮影データのフォルダと保存形式は変わりません

### 移行
旧 `Packages/com.ymi.photo-studio` や `Assets/YmiPhotoStudio` がある場合は、削除してから導入してください(同じ名前のアセンブリが重複します)。`YmiPhotoStudioData/` と `YmiPhotos/` はそのまま使えます。
