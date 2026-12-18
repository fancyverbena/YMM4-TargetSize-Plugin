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
| プラグインの骨格（`IVideoFileWriterPlugin` / `IVideoFileWriter`） | ✅ 公式サンプル通りに実装。2026-12-18 に公式 YMM4 v4.58.0.0 の実 DLL（net11.0）に対してビルド成功（0 警告・0 エラー）。同日、Windows 実機（YMM4 v4.58.0.0）で読み込み・プラグイン一覧表示・出力ダイアログでの選択・設定画面（目標 125MB）まで確認済み |
| 設定画面（WPF をコードで構築） | ✅ 実装済み（表示・推定計算まで、実機確認済み） |
| 実際のエンコード（ffmpeg へフレームを流す処理） | ✅ 実装済み（2026-12-18）。映像（H.264）と音声（AAC）を別々の ffmpeg プロセスで受け、最後に `-c copy` で多重化。映像エンコーダは ffmpeg の `-encoders` を調べて libx264 > libopenh264 > h264_amf > h264_nvenc > h264_qsv の順で自動選択する（YMM4 同梱 ffmpeg には libx264 が無く libopenh264 が使われる。2026-12-18 実機で判明）。実容量が目標を 2% 超えて超過したら映像ビットレートを下げて 1 回だけ再エンコード。Linux 上のシミュレーション（640x360/30fps/10秒、目標 2MB、libx264 経路）で実容量 1.93MB（目標の 96.5%）の mp4 生成を確認済み。libopenh264 経路は Linux 側 ffmpeg に無いため未実行で、実機確認待ち。**YMM4 実機での完走は未確認** |

### 入力形式の根拠

- 映像: 標準 Writer へ渡されるのは BGRA8（プリマルチプライ済み）で BT.709 SDR として処理するのが標準経路
  （sola5866/YMM4ColorManagementPlugin のドキュメントより）。ストライドの有無は未確認のため、
  初回フレーム長で判定し（`Width*Height*4` / ストライド付き / `Width*Height*3`）、ログに記録します。
- 音声: 左右交互（L/R インターリーブ）の float、サンプルレートは `VideoInfo.Hz`
  （同ドキュメント、および Megria-Scarlet/WaveOutput の実装より）。

### ffmpeg.exe について

候補を次の順で集めます: 設定で指定したパス（あればそれだけ）→ プラグインフォルダ → YMM4 インストールフォルダ以下 → PATH。
各候補の使えるエンコーダを調べ、最も優先度の高い H.264 エンコーダを持つ ffmpeg を使います
（YMM4 同梱 ffmpeg は `--disable-libx264` ビルドのため、通常は libopenh264 が選ばれます。
libx264 入りの ffmpeg.exe をプラグインフォルダか PATH に置けばそちらが優先されます）。
選ばれたエンコーダは `.targetsize.log` の `VideoEncoder=` 行に記録されます。
ffmpeg 自体が見つからない場合や、使えるエンコーダが無い場合は、置き場所を案内するエラーを出します。

### その他の未確認事項（TODO）

- YMM4 実機でエンコードが最後まで完走し、色・上下・音声が正しいか（次回テストで確認）
- 実ファイル容量が目標以下に収まるか（超過時リトライの挙動含む）

## ビルド手順（Visual Studio / Windows）

前提: YMM4 v4.58.0.0 以降（.NET 11 世代。2026-12-18 に公式配布 DLL でビルド確認）。公式サンプル集 `manju-summoner/YukkuriMovieMaker4PluginSamples` と同じ手順です。

1. このリポジトリを clone する
2. `Directory.Build.props.sample` をコピーして `Directory.Build.props` に改名し、`YMM4DirPath` を自分の YMM4 インストールフォルダ（末尾 `\` 付き）に書き換える
3. `src/YMM4TargetSizePlugin/YMM4TargetSizePlugin.csproj` を Visual Studio で開いてビルドする
   - `VideoInfo.FPS` 等は実 DLL で確認済み（すべて int）。ここでエラーが出る場合は SDK バージョンか `YMM4DirPath` を疑う
4. ビルドが通ると、PostBuild で DLL が `YMM4フォルダ\user\plugin\YMM4TargetSizePlugin\` に自動コピーされます

手動で入れる場合: ビルド済み `YMM4TargetSizePlugin.dll` を `YMM4フォルダ\user\plugin\YMM4TargetSizePlugin\` に置いて YMM4 を再起動してください。読み込まれていれば `設定 → プラグイン → プラグイン一覧` に表示され、動画出力ダイアログで「目標容量出力プラグイン (Target Size)」が選べるはずです。

## 計算コアの単体テスト

YMM4 が無くても計算だけは確認できます（.NET 11 SDK）:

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
6. [x] 出力を開始するとプラグインが実際に呼ばれること（2026-12-18 実機確認済み。当時はスタブ例外で確認）
7. [ ] エンコードが完走して mp4 が出来るか。色・上下・音声（左右・音程）が正しいか
8. [ ] 実ファイル容量が目標以下か。出力先の `<出力ファイル>.mp4.targetsize.log` に
       `ActualSizeMB` / `RatioPercent` / `FirstFrameBytes` が記録されているか

## ライセンス

MIT License
