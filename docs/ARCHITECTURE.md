# 構成と StationeryUI の利用範囲

## プロジェクトの境界

| プロジェクト | 対象 | 担当 |
|---|---|---|
| YukailarkDeskWatch.Core | net10.0 | DriveInfo による計測、5分間隔の更新、通知条件、設定、ローテーションログ |
| StationeryUI.Subset | net10.0 | StationeryUI から抽出したボタンモデル・描画・配色・座標変換・文字描画 |
| YukailarkDeskWatch.UI | net10.0 | MonoGame DesktopGL の画面、表示・収納、ページ切り替え、入力処理 |
| YukailarkDeskWatch.App | net10.0-windows | Windows の起動点、トレイ、レジストリーによる自動起動、Explorer、Windows フォント描画 |

v0.3.0 のフォルダー調査は Core の FolderScanner / FolderInvestigation と UI の FolderTreeView / DeskWatchGame.Investigation に分離する。
Windows のフォルダー選択ダイアログは IDesktopServices の非同期メソッドからトレイスレッドへ依頼し、ダイアログ表示中は背後の画面入力を抑止する。
仕様と制限は [フォルダー調査](FOLDER-INVESTIGATION.md) を参照。
v0.4.0 は全フォルダーメタデータ、最上位の生成物候補、上位20ファイル、種類別合計を同じ走査で生成する。
ソート中も定期的に休憩とキャンセル確認を行う。UI の InvestigationResults は結果だけを使って一覧と階層を切り替える。
ファイルを選んだときの Explorer 操作は親フォルダーだけを開き、削除・移動・ファイル実行は提供しない。

アイコンは Windows ホストの埋め込みリソースからロードする。ICO は exe とトレイ、PNG は共通UIへ渡して SDL のウィンドウに設定する。
マスターPNGと制作記録は App/Assets、再変換は scripts/Build-AppIcon.ps1。実行時に外部アイコンファイルの配置を必要としない。

画面のための Form・DataGridView・CheckBox は使用しない。Windows ホストでは NotifyIcon、ContextMenuStrip、Windows の致命的エラーダイアログのために Windows Forms を参照する。
Core と UI は Windows Forms・Win32・レジストリー・System.Drawing に依存しない。

現在配布する実行アプリは Windows x64 用。Linux/macOS の起動点、文字ラスタライザー、トレイ・自動起動の実装と各 OS での実機確認は今後の作業。
UI は MonoGame DesktopGL を使い、Linux 向け RID を指定したビルドでも Windows 専用プロジェクトを参照せずにコンパイルできる。
画面コードだけで他 OS の常駐機能まで完成したとは扱わない。

## StationeryUI の抽出

抽出元は `muzudho/StationeryUI` のコミット `2d188e041f8960c2ec04ab6e18a013cca0e04a39`。
詳細と上流のライセンスは [third_party/StationeryUI](../third_party/StationeryUI/README.md) に保存する。
JSON レイアウト、エディター、開発者ウィンドウ、音声・画像・フォントなどの素材は取り込まない。
今回の配置は C# で定義し、モデルにある同じ Bounds を描画とヒット判定に使う。
レイアウトの JSON 化は、上流の機能が整った段階で別途検討する。

ゲームオアシス（KifuwarabeGo2026）からは、GUI と Windows ホストの分離、保持したボタンモデルによる操作、Game.OnExiting のキャンセルを参考にした。
ゲーム本体のコードや素材はコピーしていない。

## 更新とスレッド

MonoGame のメインスレッドが WatchSession と画面状態を所有する。
DriveInfo の計測は Task でバックグラウンド実行し、完了結果をメインスレッドの Tick で適用する。
同時に複数の計測を開始しない。

Windows のトレイは専用 STA スレッドでメッセージループを動かす。
トレイ操作と再起動要求はキュー経由で画面スレッドへ渡し、容量低下通知はトレイスレッドへ Post する。
終了時は通知アイコンとメニューを破棄し、トレイスレッドを終了する。

画面の × は Game.OnExiting をキャンセルして SDL のウィンドウを隠す。
トレイの［終了］と Windows のセッション終了要求では完全に終了する。
収納中は描画を省略し、更新頻度を2回/秒へ落とす。表示中は30回/秒、フォルダー集計中は10回/秒。
ドライブ計測は表示・収納にかかわらず5分間隔。
全探索は利用者が開始した1件だけを別スレッドで実行し、約20 msごとに180 msの待機を挟む。結果は完了後にだけ公開し、キャンセルと終了時は列挙子を解放する。

## 入力

非アクティブ中はボタンの押下・ホバー状態を消し、入力履歴だけ同期する。
復帰直後のフレームも履歴の同期に使い、別ウィンドウで押したボタンやキーを再実行しない。
Tab / Shift+Tab で選択、Enter / Space で実行、Esc で収納できる。
描画と入力は同じ UiViewport の座標変換を使う。

## 検証

- Core.Tests: ログの上限・期限・失敗と復旧、計測の多重開始防止、更新間隔、通知の重複抑止と再通知、設定互換性、非アクティブ時の入力抑止、キーボードと拡大率。
- SmokeTests（Windows 対話セッション）: 実際の OpenGL 描画と日本語、複数ページ、手動・バックグラウンド起動、×相当の収納と復帰、終了、実際の Windows トレイからの再表示・更新・終了とスレッド解放。
- オプション `--verify-folder-opening`: 日本語・空白のあるパスとログ保存先を Explorer に表示し、Windows Shell API で確認。

自動起動の登録自体は変更せずに検証する。実際のサインイン後の自動起動と、通知が Windows に表示されることは手動確認が必要。
