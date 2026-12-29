// TargetSizeSettings.cs
// 出力設定と、その受け渡し (設定画面 → ライター生成) の分離。
//
// 背景 (v1.2.1 で修正):
//   以前は設定も動画の長さも単一の静的オブジェクト (TargetSizeSettings.Current) で
//   共有されていたため、複数の出力操作が重なると設定が混線し得た:
//     - 設定画面を開いたまま別出力の設定画面を開いて編集すると、先の出力が
//       後者の設定・長さでライターを生成してしまう
//     - ライター生成後もエンコーダが共有オブジェクトを読み続けるため、
//       出力中に次の出力の設定を変えると進行中の出力へ影響し得た
//
// 現在の方式:
//   - 設定画面ごとに、最後に使った設定 (last-used) から複製した専用インスタンスを渡す。
//     編集はそのインスタンスにだけ反映され、last-used は「次回の初期値」として
//     複製で更新されるだけ (進行中の出力は last-used を読まない)。
//   - ライター生成時に、対応する設定画面のインスタンスから不変スナップショット
//     (複製) を取り、ライター/エンコーダはそのスナップショットだけを読む。
//   - 動画の長さ (フレーム数) とプロジェクト名は設定オブジェクトには持たせず、
//     設定画面ごとの保留エントリ (PendingExport) に保持する。
//
// API 上の制約 (残る理論上の窓):
//   CreateVideoFileWriter(path, videoInfo) には、どの設定画面に対応するかを
//   示す情報が無い (プロジェクト名も長さも渡されない)。そのため保留エントリは
//   VideoInfo (幅・高さ・FPS・Hz) の一致で対応付け、同条件が複数あれば
//   最も新しく開かれた設定画面のものを採用する。同一 VideoInfo の出力ダイアログを
//   2つ同時に開き、開いた順と逆順に出力した場合だけ、対応付けが入れ替わる
//   可能性がある。これは API が対応付け情報を提供しない以上、完全には防げない。
//   設定画面を経由しない出力 (コマンドライン等) では last-used の
//   スナップショットを使い、長さは不明 (0) として扱う。
namespace YMM4TargetSizePlugin
{
    public sealed class TargetSizeSettings
    {
        /// <summary>
        /// このインスタンスの読み書きを直列化するロック。
        /// 設定画面 (UIスレッド) の編集と、ライター生成時の複製が
        /// 同時に走っても値が混ざらないようにする。
        /// </summary>
        internal object SyncRoot { get; } = new object();

        /// <summary>出力モード。既定は目標容量指定。</summary>
        public OutputMode Mode { get; set; } = OutputMode.TargetSize;

        /// <summary>目標容量 (MB)。プリセット例: 10 (Discord無料) / 50 (Nitro Basic) / 512 (X)</summary>
        public double TargetSizeMB { get; set; } = 100;

        /// <summary>
        /// ビットレート指定モードの映像ビットレート (kbps)。
        /// 0 = 未設定。設定画面が解像度に応じた初期値
        /// (TargetSizeCalculator.DefaultVideoBitrateKbps) で埋める。
        /// </summary>
        public int VideoBitrateKbps { get; set; } = 0;

        /// <summary>音声ビットレート (kbps)</summary>
        public int AudioBitrateKbps { get; set; } = 128;

        /// <summary>コンテナ多重化などの誤差を吸収するマージン (%)</summary>
        public double MarginPercent { get; set; } = 3;

        /// <summary>
        /// 映像エンコーダの選択モード。既定は自動 (画質優先)。
        /// GPU優先にすると NVENC / AMF / QSV を先に試し、使えなければ
        /// ソフトウェアエンコーダへ自動でフォールバックする。
        /// </summary>
        public EncoderPreference EncoderPreference { get; set; } = EncoderPreference.Auto;

        /// <summary>ffmpeg.exe のパス。空なら候補を自動探索する。</summary>
        public string FfmpegPath { get; set; } = "";

        /// <summary>
        /// 現在の値を複製した独立インスタンスを返す。
        /// 非有限値 (NaN / Infinity) や負のビットレートが紛れ込んでいた場合は
        /// 既定値へ戻し、無効値を先へ進ませない。
        /// </summary>
        public TargetSizeSettings Clone()
        {
            lock (SyncRoot)
            {
                return new TargetSizeSettings
                {
                    Mode = Mode,
                    TargetSizeMB = double.IsFinite(TargetSizeMB) && TargetSizeMB > 0 ? TargetSizeMB : 100,
                    VideoBitrateKbps = VideoBitrateKbps > 0 ? VideoBitrateKbps : 0,
                    AudioBitrateKbps = AudioBitrateKbps >= 0 ? AudioBitrateKbps : 128,
                    MarginPercent = double.IsFinite(MarginPercent) ? MarginPercent : 3,
                    EncoderPreference = EncoderPreference,
                    FfmpegPath = FfmpegPath ?? "",
                };
            }
        }
    }

    /// <summary>
    /// 設定の受け渡しを管理するストア。
    /// last-used (次回初期値) と、開かれている設定画面ごとの保留エントリを持つ。
    /// ライター生成時は保留エントリからスナップショットを取り、以後その出力は
    /// 共有状態を一切読まない。
    /// </summary>
    public static class TargetSizeSettingsStore
    {
        // キャンセルされたダイアログの保留エントリが溜まり続けないよう上限を設ける。
        private const int MaxPendingExports = 8;

        private static readonly object StoreLock = new();
        private static TargetSizeSettings _lastUsed = new();
        private static readonly List<PendingExport> _pending = new();

        /// <summary>設定画面1つ分の保留情報。設定はその画面専用のインスタンス。</summary>
        public sealed class PendingExport
        {
            internal PendingExport(TargetSizeSettings settings, string projectName,
                                   int width, int height, int fps, int hz, int lengthFrames)
            {
                Settings = settings;
                ProjectName = projectName;
                Width = width;
                Height = height;
                Fps = fps;
                Hz = hz;
                LengthFrames = lengthFrames;
            }

            /// <summary>この設定画面専用の設定インスタンス (他画面とは共有しない)。</summary>
            public TargetSizeSettings Settings { get; }
            public string ProjectName { get; }
            public int Width { get; }
            public int Height { get; }
            public int Fps { get; }
            public int Hz { get; }
            public int LengthFrames { get; }

            internal bool Matches(int width, int height, int fps, int hz)
                => Width == width && Height == height && Fps == fps && Hz == hz;
        }

        /// <summary>
        /// 設定画面用の専用設定インスタンスを作る。
        /// last-used から複製して初期値とし、保留エントリとして登録する。
        /// 返したインスタンスへの編集は他の設定画面・進行中の出力へ影響しない。
        /// </summary>
        public static PendingExport CreateConfigSettings(
            string projectName, int width, int height, int fps, int hz, int lengthFrames)
        {
            TargetSizeSettings seed;
            lock (StoreLock)
            {
                seed = _lastUsed.Clone();
            }
            var pending = new PendingExport(seed, projectName ?? "", width, height, fps, hz, lengthFrames);
            lock (StoreLock)
            {
                _pending.Add(pending);
                while (_pending.Count > MaxPendingExports)
                    _pending.RemoveAt(0);
            }
            return pending;
        }

        /// <summary>
        /// 設定画面の編集内容を「次回の初期値」として覚える。
        /// 複製して保持するので、覚えた後に設定画面側を変更しても影響しない。
        /// </summary>
        public static void RememberLastUsed(TargetSizeSettings settings)
        {
            var copy = settings.Clone();
            lock (StoreLock)
            {
                _lastUsed = copy;
            }
        }

        /// <summary>
        /// ライター生成用のスナップショットを取る。
        /// VideoInfo が一致する保留エントリのうち最も新しいものを消費し、
        /// その設定の複製と長さ (フレーム数) を返す。
        /// 一致する保留エントリが無ければ last-used の複製と長さ 0 を返す。
        /// 返したスナップショットは以後どの共有状態とも連動しない。
        /// </summary>
        public static TargetSizeSettings TakeSnapshotForWriter(
            int width, int height, int fps, int hz,
            out int lengthFrames, out string projectName)
        {
            PendingExport? matched = null;
            TargetSizeSettings? fallback = null;
            lock (StoreLock)
            {
                for (int i = _pending.Count - 1; i >= 0; i--)
                {
                    if (_pending[i].Matches(width, height, fps, hz))
                    {
                        matched = _pending[i];
                        _pending.RemoveAt(i);
                        break;
                    }
                }
                if (matched == null)
                    fallback = _lastUsed.Clone();
            }

            if (matched != null)
            {
                lengthFrames = matched.LengthFrames;
                projectName = matched.ProjectName;
                // 複製は保留リストのロック外で行う (設定画面の編集ロックと競合しないため)。
                // Clone 自体は設定インスタンスのロックで直列化される。
                return matched.Settings.Clone();
            }

            lengthFrames = 0;
            projectName = "";
            return fallback!;
        }
    }
}
