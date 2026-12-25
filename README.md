# Yukailark's Desk Watch

ユカイラークがPCのドライブの空き容量を見守る、Windows向け監視アプリです。

MIT ライセンスで公開しています。利用・改変・再配布については [LICENSE](LICENSE) を参照してください。

開発の経緯・検証結果・残っている課題は [開発日誌](docs/DEVELOPMENT_DIARY.md)、バージョンごとの変更点は [CHANGELOG](CHANGELOG.md) に記録しています。

## 開発方針

- 言語: C# / .NET 10
- ドライブの総容量・使用量・空き容量を定期記録する
- 最新の状態と24時間・7日・30日の推移を表示する
- タスクトレイへの常駐と容量低下の通知
- ファイルの削除・移動・自動清掃機能は持たない
- フォルダー別の詳細調査は明示操作で行う
- 履歴はローカルに保存し、NASへの接続を必須にしない

## 現在の状態

v0.4.0 開発版では、［フォルダー調査］に bin・obj・artifacts の容量順一覧、［その他］の全件表示、大きなファイル上位20件、種類別合計を追加しました。同じ1回の低負荷調査から結果を切り替えられ、経過時間・所要時間の表示とキャンセルも引き続き使えます。詳しくは [フォルダー調査の使い方](docs/FOLDER-INVESTIGATION.md) を参照してください。

画面は StationeryUI の抽出部品と MonoGame DesktopGL。通常のドライブ容量確認は起動時と5分ごとで、この監視では全ファイル走査を行いません。履歴記録と推移グラフは今後の実装です。

監視・設定・ログの Core と、StationeryUI を使う画面は `net10.0` の共通プロジェクトです。Windows のトレイ・自動起動・フォント描画は Windows ホストへ分離しました。現在の実行アプリは Windows 用で、Linux/macOS のホストは未実装です。構成と抽出範囲は [アーキテクチャ](docs/ARCHITECTURE.md) を参照してください。

## 起動と使い方

配布版は [GitHub Releases](https://github.com/muzudho/YukailarkDeskWatch/releases) の `YukailarkDeskWatch-v0.1.0-win-x64.zip` をダウンロードし、フォルダー全体を展開して `YukailarkDeskWatch.exe` をダブルクリックしてください。Windows x64 用で、.NET ランタイムは同梱しています。署名のないアプリのため Windows が警告を表示する場合があります。

Release ビルド後、`src/YukailarkDeskWatch.App/bin/Release/net10.0-windows/YukailarkDeskWatch.exe` をダブルクリックしてください。.NET 10 Desktop Runtime が必要です。exe と同じフォルダーの DLL・設定ファイルも必要なので、移動するときはフォルダーごと移動します。

- 手動起動では容量一覧と設定画面が開きます。
- Tab / Shift+Tab で項目を選び、Enter / Space で実行できます。Esc と［トレイに収納］でも画面を収納できます。
- 画面の × を押すとトレイに収納し、監視を続けます。
- トレイアイコンをダブルクリック、または右クリック →「画面を開く」で復帰します。アイコンが見えない場合は通知領域の隠れているアイコンも確認してください。
- もう一度 exe を起動しても二重起動せず、既存の画面が開きます（同じ Windows セッション内）。
- 完全終了はトレイを右クリック →「終了」です。
- 「サインイン時に自動起動する」をオンにすると、現在のユーザーの次回サインイン時から画面を出さずに常駐します。オフにすると登録を解除します。管理者権限やタスクスケジューラの設定は不要です。
- 自動起動登録は `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run` の `YukailarkDeskWatch` です。exe を移動する前にチェックを外し、移動先から起動して登録し直してください。Windows のスタートアップ設定で無効化されている場合は、そちらも確認してください。
- 空き容量が10%未満のドライブは通知します。通知は設定でオフにできます。同じドライブの警告は起動中に繰り返さず、10%以上に回復すると再通知できる状態に戻ります。通知の表示は Windows の通知設定にも依存します。

設定は `%LOCALAPPDATA%\YukailarkDeskWatch\settings.json` に保存します。通常の確認でファイル全走査は行いません。ネットワークドライブ、リムーバブルドライブは今回の定期監視の対象外です。exe・ウィンドウ・タスクトレイには、既存のユカイラークの鳥とカップを基にした専用アイコンを使用します。[アイコンの素材と制作記録](src/YukailarkDeskWatch.App/Assets/README.md) も公開しています。

## 操作ログとエラーログ（v0.1.1 から）

保存先は `%LOCALAPPDATA%\YukailarkDeskWatch\logs` です。画面またはトレイの［ログフォルダーを開く］から開けます。

- `operations-0.jsonl`: 最新の操作ログ。起動・終了・画面表示・トレイ収納・設定変更・容量確認の開始と完了を記録します。
- `errors-0.jsonl`: 最新のエラーログ。発生日時・バージョン・プロセスID・例外の詳細・スタックトレースを記録します。
- 各ファイルの上限は1 MiB。日付変更または容量上限でローテーションし、`-1` ～ `-4` が古いログです。操作用5本・エラー用5本、合計最大10 MiBです。極端に長いエラー文は省略表示を付けて切り詰めます。
- 保存期間はUTCの当日を含めて最大7日間です。起動時と稼働中のログ書き込み時に期限超過分を削除します。容量上限に達すると7日未満でも古いログから消えます。アプリを停止している間の削除は、次回起動時まで行いません。
- 削除・移動するのはアプリが管理する10個のログファイルだけです。設定や利用者のファイルは対象にしません。
- ログ保存先の権限不足や容量不足があっても、ログ保存の失敗でアプリを終了させません。次の記録時に再試行し、画面の最終確認欄に保存失敗を表示します。

ログはローカルだけに保存し、自動送信しません。起動元のパスや、エラー内容に含まれるファイルパスが記録される場合があります。ファイル内容やファイル一覧は記録しません。強制終了・電源断などでは最後の記録が残らない場合があります。クラッシュ調査時は古いログが消える前にフォルダーの内容を別の場所へコピーしてください。v0.1.0 で過去に発生したエラーは復元できません。

## ビルド

```powershell
dotnet build YukailarkDeskWatch.slnx -c Release
```

キャラクター資料は、隣接するYukaiLarkStateTransitionDiagramリポジトリーにあります。
StationeryUI の必要なソースとライセンスは `third_party/StationeryUI` に同梱しています。隣接する StationeryUI やゲームオアシスのリポジトリーを配置する必要はありません。JSON レイアウトの作りかけの部分は使用していません。

Windows x64 のランタイム同梱 ZIP は `./scripts/Publish-Windows.ps1` で作成できます。ネイティブ DLL を含むため、exe と同じフォルダーを丸ごと配布・移動してください。

## 動作検証

```powershell
dotnet run --project tests/YukailarkDeskWatch.Core.Tests -c Release
dotnet run --project tests/YukailarkDeskWatch.SmokeTests -c Release
```

Core.Tests は画面を開かずに実行します。SmokeTests は Windows の対話セッションで実行し、テスト用ドライブ情報で実際の描画、ページ切り替え、収納・復帰、Windows トレイを確認します。利用者の通知設定や自動起動登録は変更しません。実際のサインイン時の起動は、アプリのチェックをオンにしてサインインし直して確認してください。

ログフォルダー表示の実機テストは `dotnet run --project tests/YukailarkDeskWatch.SmokeTests -c Release -- --verify-folder-opening` です。日本語と空白を含むテストフォルダーを Explorer で開き、実際の表示先を Windows Shell API で確認します。テスト後も Explorer のウィンドウは残ります。
