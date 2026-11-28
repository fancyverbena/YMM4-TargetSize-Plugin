# YMM4 Target Size Plugin（目標容量出力プラグイン）

ゆっくりMovieMaker4（YMM4）で、**出力前に推定容量を表示**し、**目標容量を指定すると収まるように映像ビットレートを自動計算する**動画出力プラグインの試作です。

GitHub トピック: `ymm4-plugin`, `ymm4-video-writer`

## できること（設計）

- 出力設定画面で目標容量（MB）を入力すると、動画の長さから推定容量と映像ビットレートをその場で表示
- 計算式: `映像kbps = (目標MB × 8 × (1 - マージン%) ÷ 秒数) − 音声kbps`
  - 1 MB = 1,048,576 bytes（Windows エクスプローラー表示）として計算
  - 既定値: 音声 128 kbps / 安全マージン 3%
- ビットレートが解像度に対して不足している場合は警告し、ダウンスケール（1080p→720p 等）を提案
- プリセット目安: 10MB=動作テスト / 25MB=Discord無料枠 / 100MB / 512MB=X

## 現在のステータス（正直なところ）

| 部分 | 状態 |
|---|---|
| 計算コア `TargetSizeCalculator` | ✅ 実装済み・単体テスト実行済み（下記参照） |
| プラグインの骨格（`IVideoFileWriterPlugin` / `IVideoFileWriter`） | ✅ 公式サンプル通りに実装。サンプルから写したスタブ API に対してコンパイル成功（0 エラー）を確認済み |
| 設定画面（WPF をコードで構築） | ✅ 実装済み（表示・推定計算まで） |
| 実際のエンコード（ffmpeg へフレームを流す処理） | ❌ **未実装（意図的なスタブ）**。`FfmpegEncoder.Start()` は計画中の ffmpeg 引数を `.targetsize.log` に書いた上で `NotImplementedException` を投げます |

### なぜエンコードが未実装なのか

公式サンプル `SampleVideoFileWriter` は `WriteVideo(byte[] frame)` / `WriteAudio(float[] samples)` の中身が空で、次が確認できませんでした：

- `frame` のピクセル形式（BGRA32 想定だが未確認）、ストライド、上下方向
- `samples` のチャンネル数（ステレオ・インターリーブ想定だが未確認）

推測で実装すると「色が壊れた／音が出ない mp4」が静かに出来上がるため、推測実装はしていません。実機でフレーム長（`Width*Height*4` と一致するか）と先頭フレームの見た目を確認してから実装します。詳細は `src/YMM4TargetSizePlugin/FfmpegEncoder.cs` の TODO コメント参照。

### その他の未確認事項（TODO）

- `VideoInfo` の C# プロパティ名・型（`FPS` / `Hz` / `Width` / `Height`）。プロジェクトファイル (.ymmp) の JSON キーとしては同名を確認済みですが、DLL 参照時の IntelliSense で要確認
- YMM4 が `GetVideoConfigView` と `CreateVideoFileWriter` を同じインスタンスで・設定画面→生成の順に呼ぶか（設定の受け渡し方式がこれに依存しています）
- 出力後の実容量チェックと、超過時の自動リトライ（`Dispose` 内に実装予定地あり）

## ビルド手順（Visual Studio / Windows）

前提: YMM4 v4.47.0.0 以降（.NET 10 世代）。公式サンプル集 `manju-summoner/YukkuriMovieMaker4PluginSamples` と同じ手順です。

1. このリポジトリを clone する
2. `Directory.Build.props.sample` をコピーして `Directory.Build.props` に改名し、`YMM4DirPath` を自分の YMM4 インストールフォルダ（末尾 `\` 付き）に書き換える
3. `src/YMM4TargetSizePlugin/YMM4TargetSizePlugin.csproj` を Visual Studio で開いてビルドする
   - この時点で `VideoInfo.FPS` 等のプロパティ名が実 DLL と違う場合は、ここでエラーとして出ます（それが確認作業です）
4. ビルドが通ると、PostBuild で DLL が `YMM4フォルダ\user\plugin\YMM4TargetSizePlugin\` に自動コピーされます

手動で入れる場合: ビルド済み `YMM4TargetSizePlugin.dll` を `YMM4フォルダ\user\plugin\YMM4TargetSizePlugin\` に置いて YMM4 を再起動してください。読み込まれていれば `設定 → プラグイン → プラグイン一覧` に表示され、動画出力ダイアログで「目標容量出力プラグイン (Target Size)」が選べるはずです。

## 計算コアの単体テスト

YMM4 が無くても計算だけは確認できます（.NET 8 SDK で可）:

```powershell
dotnet run --project tests\TargetSizeCalculatorTest
```

実行例（実測）:

```
--- 600s / 100MB / 128kbps (10分, Discord等)
  total : 1356.2 kbps
  video : 1228.2 kbps
  estim : 97.00 MB (target 100 MB, fits=True)
  warn  : Severe suggestedHeight=720
--- 1800s / 512MB / 192kbps (30分, X等)
  video : 2122.5 kbps
  estim : 496.64 MB (target 512 MB, fits=True)
```

## ユーザーテストチェックリスト

1. [ ] Visual Studio でビルドが通るか（`VideoInfo` のプロパティ名エラーの有無）
2. [ ] YMM4 のプラグイン一覧に表示されるか
3. [ ] 動画出力ダイアログでこのプラグインを選べるか
4. [ ] 短いプロジェクト（1分程度）で設定画面が開き、目標容量 10MB を入力すると推定容量が表示されるか
5. [ ] 推定表示の映像ビットレートが手計算（上記の計算式）と合っているか
6. [ ] 出力を開始すると、現時点では「エンコーダ未実装」の例外が出ること（＝プラグインが実際に呼ばれている証拠）を確認
7. [ ] 出力先に `<出力ファイル>.mp4.targetsize.log` が出来て、計算結果と ffmpeg 引数案が書かれているか
8. [ ] （エンコード実装後）実ファイル容量が目標以下か、超過時の挙動はどうか

## ライセンス

MIT License
