# Ymi Studio

VRChatアバターの写真・動画・MMD動画を、Unityエディタの中で作るツールです(Editor専用)。
撮影には複製を使うので、元のアバターとプロジェクト設定は変更しません。アバターのアップロードには含まれません。

## 動作環境
- Unity 2022.3.22f1 / Built-in Render Pipeline
- Windows 11 で確認。macOS / Linux、URP / HDRP は未確認
- VRChat SDK は必須ではありません(PhysBone や EXメニューの機能は、SDKがある場合に使えます。EXメニューの操作には Av3Emulator も必要です)
- 動画の mp4 / webm 出力には FFmpeg が必要です(連番PNGは不要)

## 導入(VCC / ALCOM)
配布ページ: https://yumiiiiiiiiii.github.io/YmiStudio/
リポジトリURL: `https://yumiiiiiiiiii.github.io/YmiStudio/index.json`

旧版(`com.ymi.photo-studio` / `Assets/YmiPhotoStudio`)がある場合は先に削除してください。`YmiPhotoStudioData/` と `YmiPhotos/` は残したままで構いません。

## 使い方
1. `Tools > Ymi Studio > Studio` を開く
2. シーンのHumanoidアバターをプレビューへドラッグ(アバターが無ければ `Tools > Ymi Studio > 確認用マネキンを作る`)
3. 下の一覧からプリセットを選び、撮影(F12)

写真は `<プロジェクト>/YmiPhotos/` に保存されます。

## MMD
PMX/PMD の直接表示では、剛体・Joint の物理を独自の C# 実装で計算します(Bullet は使っていません。MMD 本体と同じ動きにはなりません)。
「MMD」タブに VMD をドロップします。順番は モーション → カメラ → 表情 → 音声 → 自動調整の確認 → 書き出し。
対応範囲は [MMDの対応表](https://github.com/Yumiiiiiiiiii/YmiStudio/blob/main/docs/MMD_COMPATIBILITY.md) を見てください。モーションや音声は同梱していません。それぞれの利用規約に従ってください。

## AIから操作する(MCP)
`Tools > Ymi Studio > MCP Settings` で開始します。設定例はその画面と `Clients~/CLIENTS.md` にあります。

## マニュアル
- 撮影: `Documentation~/MANUAL.md`
- 動画: `Documentation~/VIDEO_MANUAL.md`
- プリセット一覧: `Documentation~/PRESETS.md`

## アンインストール
VCC / ALCOM から削除します。撮影データ(`YmiPhotos/`、`YmiPhotoStudioData/`、`Library/YmiPhotoStudio/`)は残るので、不要なら手で消してください。

## ライセンス
MIT。背景・小物・ポーズ・表情定義・シェーダー・マネキンはこのツールのコードで生成しており、外部の画像・モデル・モーション・音声は同梱していません。
