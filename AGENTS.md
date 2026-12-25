# 開発時の指示

- 正式名は Yukailark's Desk Watch、リポジトリー名は YukailarkDeskWatch。
- C#で実装する。ドライブ容量の監視・記録・表示が役割。
- ファイル削除・移動や自動清掃機能を実装しない。
- 通常計測では全ファイル走査を避け、DriveInfo等で容量を取得する。
- NASを必須にしない。利用者の実データやローカル容量履歴をGitへ登録しない。
- ユカイラークの画像は既存資料を確認して使い、勝手にデザインを変更しない。
- バージョンを更新したら、docs/DEVELOPMENT_DIARY.md に開発内容・検証結果・残っている課題を追記し、ソースコードとともにコミットして GitHub へ push する。
- 画面には StationeryUI の抽出部品を使用する。Core と UI は net10.0 の共通コードとし、Windows 固有機能は App ホストへ分離する。
- StationeryUI の抽出元コミット・変更点・ライセンスを third_party/StationeryUI に記録する。JSON レイアウトの未完成部分を必須にしない。
