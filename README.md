# Yukailark's Desk Watch

ユカイラークがPCのドライブの空き容量を見守る、Windows向け監視アプリです。

MIT ライセンスで公開しています。利用・改変・再配布については [LICENSE](LICENSE) を参照してください。

## 開発方針

- 言語: C# / .NET 10
- ドライブの総容量・使用量・空き容量を定期記録する
- 最新の状態と24時間・7日・30日の推移を表示する
- タスクトレイへの常駐と容量低下の通知
- ファイルの削除・移動・自動清掃機能は持たない
- フォルダー別の詳細調査は明示操作で行う
- 履歴はローカルに保存し、NASへの接続を必須にしない

## 現在の状態

Windows Forms の常駐アプリを実装済みです。固定ドライブの総容量・使用量・空き容量を起動時と5分ごとに確認します。履歴記録と推移グラフは今後の実装です。

## 起動と使い方

配布版は [GitHub Releases](https://github.com/muzudho/YukailarkDeskWatch/releases) の `YukailarkDeskWatch-v0.1.0-win-x64.zip` をダウンロードし、フォルダー全体を展開して `YukailarkDeskWatch.exe` をダブルクリックしてください。Windows x64 用で、.NET ランタイムは同梱しています。署名のないアプリのため Windows が警告を表示する場合があります。

Release ビルド後、`src/YukailarkDeskWatch.App/bin/Release/net10.0-windows/YukailarkDeskWatch.exe` をダブルクリックしてください。.NET 10 Desktop Runtime が必要です。exe と同じフォルダーの DLL・設定ファイルも必要なので、移動するときはフォルダーごと移動します。

- 手動起動では容量一覧と設定画面が開きます。
- 画面の × を押すとトレイに収納し、監視を続けます。
- トレイアイコンをダブルクリック、または右クリック →「画面を開く」で復帰します。アイコンが見えない場合は通知領域の隠れているアイコンも確認してください。
- もう一度 exe を起動しても二重起動せず、既存の画面が開きます（同じ Windows セッション内）。
- 完全終了はトレイを右クリック →「終了」です。
- 「サインイン時に自動起動する」をオンにすると、現在のユーザーの次回サインイン時から画面を出さずに常駐します。オフにすると登録を解除します。管理者権限やタスクスケジューラの設定は不要です。
- 自動起動登録は `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run` の `YukailarkDeskWatch` です。exe を移動する前にチェックを外し、移動先から起動して登録し直してください。Windows のスタートアップ設定で無効化されている場合は、そちらも確認してください。
- 空き容量が10%未満のドライブは通知します。通知は設定でオフにできます。同じドライブの警告は起動中に繰り返さず、10%以上に回復すると再通知できる状態に戻ります。通知の表示は Windows の通知設定にも依存します。

設定は `%LOCALAPPDATA%\YukailarkDeskWatch\settings.json` に保存します。通常の確認でファイル全走査は行いません。ネットワークドライブ、リムーバブルドライブは今回の定期監視の対象外です。アイコンは Windows 標準の仮アイコンで、キャラクターデザインは追加・変更していません。

## ビルド

```powershell
dotnet build YukailarkDeskWatch.slnx -c Release
```

キャラクター資料は、隣接するYukaiLarkStateTransitionDiagramリポジトリーにあります。

## 動作検証

```powershell
dotnet run --project tests/YukailarkDeskWatch.SmokeTests -c Release
```

Windows の対話セッションで実行してください。手動・バックグラウンド起動、実ドライブ容量の取得、×による収納、再表示要求、トレイメニューによる終了を検証します。自動起動登録や通知設定は変更しません。実際のサインイン時の起動は、アプリのチェックをオンにしてサインインし直して確認してください。
