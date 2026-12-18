# テスト手順（詳しい版）

YMM4-TargetSize-Plugin の初回テスト手順です。上から順に進めてください。
つまずいたら、その画面のスクリーンショットかエラーの全文を Muse に貼れば続きを案内します。

想定時間: 準備が揃っていれば 20〜30 分程度。

---

## 0. 前提チェック

### 0-1. YMM4 のバージョン

- YMM4 を起動して、バージョンが **v4.58.0.0 以降**か確認する
  （現行 YMM4 本体は .NET 11 世代で、プラグインも .NET 11 で作る必要があるため）
- 古い場合は先に YMM4 をアップデートする

### 0-2. Visual Studio と .NET 11

必要なもの:

- Visual Studio（最新版推奨）
  - インストール時にワークロード **「.NET デスクトップ開発」** を入れておくこと
- .NET 11 SDK
  - 確認方法: PowerShell で次を実行し、一覧に `11.x` が出れば OK

```powershell
dotnet --list-sdks
```

- 出ない場合は https://dotnet.microsoft.com/download から .NET 11 SDK を入れる
  （Visual Studio を最新版に更新すると一緒に入ることもある）

---

## 1. リポジトリを clone する

置き場所はどこでもよい。例として `C:\Users\<あなた>\Documents\GitHub\` の下に置く場合:

```powershell
cd C:\Users\<あなた>\Documents\GitHub
git clone https://github.com/fancyverbena/YMM4-TargetSize-Plugin.git
```

GitHub Desktop を使っている場合は、`File → Clone repository` で
`fancyverbena/YMM4-TargetSize-Plugin` を選んでも同じ。

clone が終わると次の構成になっているはず:

```
YMM4-TargetSize-Plugin\
├── README.md
├── TEST_GUIDE.md          ← このファイル
├── Directory.Build.props.sample
├── src\YMM4TargetSizePlugin\YMM4TargetSizePlugin.csproj
└── tests\TargetSizeCalculatorTest\
```

---

## 2. YMM4 のインストール先を調べる

プラグインのビルドには、YMM4 本体フォルダにある DLL を参照する必要がある。
まず YMM4 がどこに入っているか確認する。

- YMM4 のショートカットを右クリック →「ファイルの場所を開く」
  （またはタスクバーの YMM4 アイコンを右クリック → プロパティ → リンク先）
- そのフォルダに次の DLL があることを確認する:
  - `YukkuriMovieMaker.Plugin.dll`
  - `YukkuriMovieMaker.Controls.dll`
  - `Vortice.Direct2D1.dll` など

このフォルダのパス（例: `D:\YMM4\`）を控えておく。**末尾の `\` まで含めた形**で次で使う。

---

## 3. Directory.Build.props を作る

`Directory.Build.props.sample` をコピーして改名し、中のパスを書き換える。
PowerShell で clone 先に入って:

```powershell
cd C:\Users\<あなた>\Documents\GitHub\YMM4-TargetSize-Plugin
Copy-Item Directory.Build.props.sample Directory.Build.props
notepad Directory.Build.props
```

メモ帳が開いたら、`D:\YMM4\` の部分を、手順 2 で調べた自分の YMM4 フォルダに書き換えて保存する:

```xml
<YMM4DirPath>D:\YMM4\</YMM4DirPath>
```

注意:

- 末尾の `\` を消さないこと
- このファイルは個人の環境設定なので GitHub には上がらない設定（.gitignore 済み）。
  間違えてコミットしなくて大丈夫

---

## 4. Visual Studio でビルドする

1. `src\YMM4TargetSizePlugin\YMM4TargetSizePlugin.csproj` をダブルクリック
   （または Visual Studio の「プロジェクトまたはソリューションを開く」で選ぶ）
2. 上部の構成が `Debug` になっていることを確認（初回は Debug でよい）
3. メニュー **ビルド → ソリューションのビルド**（`Ctrl+Shift+B`）
4. 下部の「出力」と「エラー一覧」を見る

### 4-1. ビルドが成功した場合

- 「ビルド: 1 正常終了」と出れば OK
- ビルドと同時に、PostBuild 処理で DLL が自動コピーされる:
  `YMM4フォルダ\user\plugin\YMM4TargetSizePlugin\YMM4TargetSizePlugin.dll`
- エクスプローラーでそのファイルが実際に出来ているか確認する

### 4-2. ビルドエラーが出た場合（初回はここが本題）

あり得る代表例:

| エラー例 | 意味 | 対処 |
|---|---|---|
| `VideoInfo` に `FPS` / `Hz` / `Width` / `Height` が無い、というエラー | 実 DLL のプロパティ名が想定と違う | エラー全文を Muse に貼る（IntelliSense で候補が出たらそれも）。こちらで直す |
| 参照が見つからない（DLL が赤い／黄色マーク） | 手順 3 の `YMM4DirPath` が間違っている | パスと末尾 `\` を再確認 |
| `NETSDK1045`（現在の SDK では net11.0 を対象にできない） | .NET 11 SDK が入っていない | 手順 0-2 に戻って SDK を確認 |
| `Directory.Build.props` が効いていない | ファイル名が `.sample` のまま、または置き場所がリポジトリ直下でない | 手順 3 を再確認 |

**エラーが出たら、直そうとせずまず全文をコピーして Muse に貼ってください。**
それが「実 DLL との差異確認」という今回のテストの目的そのものです。

---

## 5. YMM4 で読み込まれたか確認する

1. YMM4 が起動中なら一度終了して、再起動する
2. メニュー **設定 → プラグイン → プラグイン一覧** を開く
3. 一覧にこのプラグイン（目標容量出力プラグイン）が表示されるか確認する
   - 表示されない場合: 手順 4-1 のコピー先フォルダに DLL があるか、
     YMM4 のバージョンが合っているかを再確認し、状況を Muse に伝える

---

## 6. 出力ダイアログで試す

1. テスト用の短いプロジェクトを開く（**1 分程度**のものが理想。
   長いプロジェクトだと確認に時間がかかるだけなので、初回は短いもので）
2. **ファイル → 動画出力**（通常の出力操作）を開く
3. 出力形式／ライターの選択肢に **「目標容量出力プラグイン (Target Size)」** が
   あるか確認し、選ぶ
4. 設定画面が開いたら:
   - **目標容量に 10 MB** を入力する
   - 音声ビットレートは 128 kbps のまま、マージンは 3% のまま
   - **推定容量と映像ビットレートがその場で表示されるか**確認する
5. 推定値を手計算と照合する（1 分 = 60 秒、目標 10MB、音声 128kbps の場合）:
   - 合計ビットレート ≒ 10 × 8 × 1024 ÷ 60 × 0.97 ≒ 1324 kbps
   - 映像ビットレート ≒ 1324 − 128 ≒ **1196 kbps 前後**になっていれば計算は合っている

---

## 7. 出力を開始して mp4 が出来るか確認する

エンコード本処理は実装済みです（映像 H.264 + 音声 AAC を別々の ffmpeg で受け、
最後に多重化）。映像エンコーダは自動選択で、YMM4 同梱 ffmpeg では libopenh264 が
選ばれます（同梱版に libx264 が無いため）。確認してほしいのは次の点です:

1. 出力が最後まで完走して **mp4 が出来る**こと
   - `ffmpeg.exe が見つかりません` というエラーが出たら、案内された場所
     （プラグインフォルダ等）に ffmpeg.exe を置いて再試行
2. 出来た mp4 を再生して、**色・上下方向・音声（左右、音程、映像とのズレ）** が正しいこと
3. **実ファイル容量が目標容量以下**であること
4. 出力先フォルダの **`<出力ファイル名>.mp4.targetsize.log`** の中身

このログファイルの中身を Muse に貼ってください。
特に次の行が重要です:

- `VideoEncoder=` の行（同梱 ffmpeg なら `libopenh264` のはず）
- `FirstFrameBytes` が `ExpectedBgraBytes`（= `Width × Height × 4`）と一致するか
- `ActualSizeMB` と `RatioPercent`（目標に対する実容量の割合）
- `OvershootRetry` の行があるか（目標超過で再エンコードが走った場合）

---

## 8. 報告してほしいもの（まとめ）

テストしたら、次のうちあるものを貼ってください:

- [ ] 出力が完走したか／エラー全文
- [ ] 出来た mp4 の実容量と目標容量（例: 目標 125MB に対して実容量 ○○MB）
- [ ] 再生して色・上下・音声が正しかったか
- [ ] `.targetsize.log` の中身全文

## （任意）計算コアだけ先に試す

YMM4 なしでも計算ロジックだけは確認できます:

```powershell
dotnet run --project tests\TargetSizeCalculatorTest
```

推定容量が全ケースで目標以下に収まる結果が表示されれば OK です。
