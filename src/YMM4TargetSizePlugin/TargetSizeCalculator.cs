// TargetSizeCalculator.cs
// 目標容量から映像ビットレートを逆算する計算コア。
// YMM4 の DLL には一切依存しないので、単体でテストできる。
namespace YMM4TargetSizePlugin
{
    /// <summary>出力モード。目標容量指定 (既定) か、容量指定なしのビットレート指定か。</summary>
    public enum OutputMode
    {
        TargetSize = 0, // 目標容量 (MB) から映像ビットレートを逆算する
        Bitrate = 1     // 映像ビットレートを直接指定し、推定容量だけ表示する
    }

    public enum QualityWarning
    {
        None = 0,      // 十分なビットレート
        Low = 1,       // やや不足
        High = 2,      // 不足（ぼやけが目立つ可能性）
        Severe = 3,    // 深刻に不足（解像度を下げるべき）
        Impossible = 4 // 音声だけで目標容量を超える等、計算不能
    }

    public sealed class TargetSizeResult
    {
        public OutputMode Mode { get; init; } = OutputMode.TargetSize;
        /// <summary>目標容量 (MB)。ビットレート指定モードでは 0 (目標なし)。</summary>
        public double TargetSizeMB { get; init; }
        public double DurationSeconds { get; init; }
        public int AudioBitrateKbps { get; init; }
        public double MarginPercent { get; init; }
        /// <summary>マージンを差し引いた後の合計ビットレート (kbps)</summary>
        public double TotalBitrateKbps { get; init; }
        /// <summary>逆算した映像ビットレート (kbps)。計算不能時は 0 以下。</summary>
        public double VideoBitrateKbps { get; init; }
        /// <summary>マージンを含まない想定での推定容量 (MB)。目標以下になるはず。</summary>
        public double EstimatedSizeMB { get; init; }
        public QualityWarning Warning { get; init; }
        /// <summary>ダウンスケール推奨先の高さ (px)。不要なら 0。</summary>
        public int SuggestedHeight { get; init; }
        public string Message { get; init; } = "";
    }

    public static class TargetSizeCalculator
    {
        /// <summary>このプラグインでは 1 MB = 1,048,576 bytes (MiB) として扱う。Windows のエクスプローラー表示と一致する。</summary>
        public const double BytesPerMB = 1024.0 * 1024.0;

        /// <summary>
        /// 目標容量に収まる映像ビットレートを計算する。
        /// 計算式: 映像kbps = (目標bytes * 8 * (1 - margin/100) / 秒数 / 1000) - 音声kbps
        /// </summary>
        public static TargetSizeResult Calculate(
            double targetSizeMB,
            double durationSeconds,
            int audioBitrateKbps,
            double marginPercent,
            int width,
            int height)
        {
            // NaN / Infinity は比較演算をすり抜ける (NaN <= 0 は false) ため、
            // 有限値チェックを明示的に行い、無効値をビットレート計算へ進ませない。
            if (!double.IsFinite(targetSizeMB) || targetSizeMB <= 0)
                return Impossible(targetSizeMB, durationSeconds, audioBitrateKbps, marginPercent, "目標容量には有限の正の数値を入力してください。");
            if (!double.IsFinite(durationSeconds) || durationSeconds <= 0)
                return Impossible(targetSizeMB, durationSeconds, audioBitrateKbps, marginPercent, "動画の長さが取得できませんでした。");
            if (!double.IsFinite(marginPercent))
                return Impossible(targetSizeMB, durationSeconds, audioBitrateKbps, marginPercent, "安全マージンには有限の数値を入力してください。");
            if (audioBitrateKbps < 0)
                return Impossible(targetSizeMB, durationSeconds, audioBitrateKbps, marginPercent, "音声ビットレートが負の値です。");
            if (marginPercent < 0) marginPercent = 0;
            if (marginPercent >= 90) marginPercent = 90;

            double usableBits = targetSizeMB * BytesPerMB * 8.0 * (1.0 - marginPercent / 100.0);
            double totalKbps = usableBits / durationSeconds / 1000.0;
            double videoKbps = totalKbps - audioBitrateKbps;
            // 有限でも桁が大きすぎると計算途中で Infinity になるため、結果も検証する。
            if (!double.IsFinite(totalKbps) || !double.IsFinite(videoKbps))
                return Impossible(targetSizeMB, durationSeconds, audioBitrateKbps, marginPercent, "目標容量が大きすぎてビットレートを計算できません。");

            if (videoKbps <= 0)
            {
                return new TargetSizeResult
                {
                    TargetSizeMB = targetSizeMB,
                    DurationSeconds = durationSeconds,
                    AudioBitrateKbps = audioBitrateKbps,
                    MarginPercent = marginPercent,
                    TotalBitrateKbps = totalKbps,
                    VideoBitrateKbps = videoKbps,
                    EstimatedSizeMB = EstimateSizeMB(totalKbps, durationSeconds),
                    Warning = QualityWarning.Impossible,
                    SuggestedHeight = 480,
                    Message = "音声ビットレートだけで目標容量を使い切ります。目標容量を上げるか、音声ビットレートを下げてください。"
                };
            }

            double estimated = EstimateSizeMB(videoKbps + audioBitrateKbps, durationSeconds);
            if (!double.IsFinite(estimated))
                return Impossible(targetSizeMB, durationSeconds, audioBitrateKbps, marginPercent, "推定容量を計算できませんでした。");
            var (warning, suggestedHeight) = EvaluateQuality(videoKbps, width, height);

            string message = warning switch
            {
                QualityWarning.None => "十分なビットレートです。",
                QualityWarning.Low => "ややビットレート不足です。動きの多い場面で画質が落ちる可能性があります。",
                QualityWarning.High => "ビットレート不足です。ぼやけが目立つ可能性があります。",
                QualityWarning.Severe => $"ビットレートが深刻に不足しています。{suggestedHeight}p へのダウンスケールを推奨します。",
                _ => ""
            };

            return new TargetSizeResult
            {
                TargetSizeMB = targetSizeMB,
                DurationSeconds = durationSeconds,
                AudioBitrateKbps = audioBitrateKbps,
                MarginPercent = marginPercent,
                TotalBitrateKbps = totalKbps,
                VideoBitrateKbps = videoKbps,
                EstimatedSizeMB = estimated,
                Warning = warning,
                SuggestedHeight = suggestedHeight,
                Message = message
            };
        }

        /// <summary>合計ビットレートと秒数から推定容量 (MB) を返す。</summary>
        public static double EstimateSizeMB(double totalBitrateKbps, double durationSeconds)
        {
            if (!double.IsFinite(totalBitrateKbps) || !double.IsFinite(durationSeconds) ||
                totalBitrateKbps <= 0 || durationSeconds <= 0) return 0;
            double estimated = totalBitrateKbps * 1000.0 * durationSeconds / 8.0 / BytesPerMB;
            return double.IsFinite(estimated) ? estimated : 0;
        }

        /// <summary>
        /// ビットレート指定モード (容量指定なし) の計算。
        /// 指定された映像ビットレートをそのまま使い、推定容量
        /// (映像+音声)kbps × 秒数 ÷ 8 を返す。目標容量は無いので
        /// 超過リトライの対象にはならない。
        /// 動画の長さが不明 (durationSeconds &lt;= 0) でもエンコード自体は可能なので
        /// Impossible にはせず、推定容量 0 として返す。
        /// </summary>
        public static TargetSizeResult CalculateFromBitrate(
            double videoBitrateKbps,
            double durationSeconds,
            int audioBitrateKbps,
            int width,
            int height)
        {
            if (!double.IsFinite(videoBitrateKbps) || videoBitrateKbps <= 0)
            {
                return new TargetSizeResult
                {
                    Mode = OutputMode.Bitrate,
                    DurationSeconds = double.IsFinite(durationSeconds) ? durationSeconds : 0,
                    AudioBitrateKbps = audioBitrateKbps,
                    VideoBitrateKbps = 0,
                    Warning = QualityWarning.Impossible,
                    Message = "映像ビットレートには有限の正の数値を入力してください。"
                };
            }
            if (audioBitrateKbps < 0)
            {
                return new TargetSizeResult
                {
                    Mode = OutputMode.Bitrate,
                    DurationSeconds = double.IsFinite(durationSeconds) ? durationSeconds : 0,
                    AudioBitrateKbps = audioBitrateKbps,
                    VideoBitrateKbps = 0,
                    Warning = QualityWarning.Impossible,
                    Message = "音声ビットレートが負の値です。"
                };
            }
            // 長さが非有限なら「不明」として扱う (エンコード自体は可能、推定だけ出ない)。
            if (!double.IsFinite(durationSeconds)) durationSeconds = 0;
            // 合計や推定容量が桁あふれする大きさも計算不能として弾く。
            if (!double.IsFinite(videoBitrateKbps + audioBitrateKbps) ||
                (durationSeconds > 0 &&
                 EstimateSizeMB(videoBitrateKbps + audioBitrateKbps, durationSeconds) <= 0))
            {
                return new TargetSizeResult
                {
                    Mode = OutputMode.Bitrate,
                    DurationSeconds = durationSeconds,
                    AudioBitrateKbps = audioBitrateKbps,
                    VideoBitrateKbps = 0,
                    Warning = QualityWarning.Impossible,
                    Message = "映像ビットレートが大きすぎて計算できません。"
                };
            }

            var (warning, suggestedHeight) = EvaluateQuality(videoBitrateKbps, width, height);
            string message = warning switch
            {
                QualityWarning.None => "十分なビットレートです。",
                QualityWarning.Low => "ややビットレート不足です。動きの多い場面で画質が落ちる可能性があります。",
                QualityWarning.High => "ビットレート不足です。ぼやけが目立つ可能性があります。",
                QualityWarning.Severe => $"ビットレートが深刻に不足しています。{suggestedHeight}p へのダウンスケールを推奨します。",
                _ => ""
            };
            if (durationSeconds <= 0)
                message = "動画の長さが取得できなかったため、推定容量を表示できません。" +
                          (message.Length > 0 ? " " + message : "");

            return new TargetSizeResult
            {
                Mode = OutputMode.Bitrate,
                TargetSizeMB = 0,
                DurationSeconds = durationSeconds,
                AudioBitrateKbps = audioBitrateKbps,
                MarginPercent = 0,
                TotalBitrateKbps = videoBitrateKbps + audioBitrateKbps,
                VideoBitrateKbps = videoBitrateKbps,
                EstimatedSizeMB = EstimateSizeMB(videoBitrateKbps + audioBitrateKbps, durationSeconds),
                Warning = warning,
                SuggestedHeight = suggestedHeight,
                Message = message
            };
        }

        /// <summary>
        /// ビットレート指定モードの映像ビットレート初期値 (kbps)。
        /// 高さ基準: 1080p超=20000 / 1080p=12000 / 720p=6000 / それ未満=4000。
        /// 解像度不明 (height &lt;= 0) のときは 8000。
        /// </summary>
        public static int DefaultVideoBitrateKbps(int width, int height)
        {
            if (height <= 0) return 8000;
            if (height > 1080) return 20000;
            if (height >= 1080) return 12000;
            if (height >= 720) return 6000;
            return 4000;
        }

        /// <summary>
        /// 解像度に対する映像ビットレートの不足度を判定する。
        /// 閾値は 1080p 基準 (良好 8000 / やや不足 4000 / 不足 2000 kbps) を
        /// 画素数比でスケールする。720p なら閾値は 1080p の (1280*720)/(1920*1080)=0.444 倍。
        /// </summary>
        public static (QualityWarning warning, int suggestedHeight) EvaluateQuality(double videoKbps, int width, int height)
        {
            if (!double.IsFinite(videoKbps) || videoKbps <= 0)
                return (QualityWarning.Severe, height > 720 ? 720 : 480);
            if (width <= 0 || height <= 0)
            {
                // 解像度不明時は 1080p 基準で判定する
                width = 1920; height = 1080;
            }
            double scale = (width * (double)height) / (1920.0 * 1080.0);
            if (scale <= 0) scale = 1;
            double good = 8000 * scale;
            double low = 4000 * scale;
            double high = 2000 * scale;

            if (videoKbps >= good) return (QualityWarning.None, 0);
            if (videoKbps >= low) return (QualityWarning.Low, 0);
            if (videoKbps >= high) return (QualityWarning.High, 0);

            int suggested = height switch
            {
                > 1080 => 1080,
                > 720 => 720,
                > 480 => 480,
                _ => 360
            };
            return (QualityWarning.Severe, suggested);
        }

        private static TargetSizeResult Impossible(double target, double duration, int audio, double margin, string msg)
            => new()
            {
                // 結果オブジェクトにも NaN / Infinity を残さない (ログや表示へ伝播させない)。
                TargetSizeMB = double.IsFinite(target) ? target : 0,
                DurationSeconds = double.IsFinite(duration) ? duration : 0,
                AudioBitrateKbps = audio,
                MarginPercent = double.IsFinite(margin) ? margin : 0,
                Warning = QualityWarning.Impossible,
                Message = msg
            };
    }
}
