// SizeEstimatorToolViewModel.cs
// 容量計算ツールの ViewModel。計算は TargetSizeCalculator (YMM4 非依存) を再利用する。
//
// 確認済み API (公式 YMM4 v4.58.0.0 の YukkuriMovieMaker.Plugin.dll メタデータ):
//   interface : IToolViewModel : INotifyPropertyChanged
//   members   : event EventHandler<CreateNewToolViewRequestedEventArgs> CreateNewToolViewRequested
//               bool CanSuspend { get; }   (既定実装あり)
//               string Title { get; }
//               ToolState SaveState()
//               void LoadState(ToolState stateData)
// YMM4 が引数なしコンストラクタで生成し、View の DataContext に設定する想定。
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using YukkuriMovieMaker.Plugin;

namespace YMM4TargetSizePlugin
{
    public class SizeEstimatorToolViewModel : IToolViewModel
    {
        public string Title => "容量計算ツール";

        // 新しいツールビューを開く要求は使わない (単一インスタンスで十分)。
        public event EventHandler<CreateNewToolViewRequestedEventArgs>? CreateNewToolViewRequested
        {
            add { }
            remove { }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        // 状態の保存・復元はしない (入力値は開き直すたび初期値に戻る)。
        public ToolState SaveState() => new();

        public void LoadState(ToolState stateData) { }

        private string _minutesText = "5";
        private string _secondsText = "0";
        private string _videoBitrateText = "12000";
        private string _audioBitrateText = "128";
        private string _targetSizeText = "10";

        public string MinutesText
        {
            get => _minutesText;
            set => SetField(ref _minutesText, value);
        }

        public string SecondsText
        {
            get => _secondsText;
            set => SetField(ref _secondsText, value);
        }

        public string VideoBitrateText
        {
            get => _videoBitrateText;
            set => SetField(ref _videoBitrateText, value);
        }

        public string AudioBitrateText
        {
            get => _audioBitrateText;
            set => SetField(ref _audioBitrateText, value);
        }

        public string TargetSizeText
        {
            get => _targetSizeText;
            set => SetField(ref _targetSizeText, value);
        }

        private double DurationSeconds =>
            Parse(_minutesText) * 60.0 + Parse(_secondsText);

        private int AudioBitrateKbps => (int)Math.Round(Parse(_audioBitrateText));

        /// <summary>ビットレートと長さからの推定容量表示。</summary>
        public string EstimateText
        {
            get
            {
                double duration = DurationSeconds;
                double videoKbps = Parse(_videoBitrateText);
                if (duration <= 0 || videoKbps <= 0)
                    return "長さと映像ビットレートを入力してください。";

                var r = TargetSizeCalculator.CalculateFromBitrate(
                    videoKbps, duration, AudioBitrateKbps, 1920, 1080);
                string size = r.EstimatedSizeMB >= 1024.0
                    ? $"{r.EstimatedSizeMB:F1} MB ({r.EstimatedSizeMB / 1024.0:F2} GB)"
                    : $"{r.EstimatedSizeMB:F1} MB";
                return $"推定容量: {size}";
            }
        }

        /// <summary>推定容量が各上限に収まるかの表示。</summary>
        public string FitText
        {
            get
            {
                double duration = DurationSeconds;
                double videoKbps = Parse(_videoBitrateText);
                if (duration <= 0 || videoKbps <= 0)
                    return "";

                double estimated = TargetSizeCalculator.EstimateSizeMB(
                    videoKbps + AudioBitrateKbps, duration);
                string Fit(double limitMB, string label) =>
                    $"{label}: {(estimated <= limitMB ? "○ 収まります" : "× 超えます")}";
                return string.Join("\n",
                    Fit(10, "10MB (Discord無料)"),
                    Fit(50, "50MB (Nitro Basic)"),
                    Fit(512, "512MB (X)"));
            }
        }

        /// <summary>目標容量から必要な映像ビットレートの逆算表示 (安全マージン3%込み)。</summary>
        public string ReverseText
        {
            get
            {
                double duration = DurationSeconds;
                double targetMB = Parse(_targetSizeText);
                if (duration <= 0 || targetMB <= 0)
                    return "長さと目標容量を入力してください。";

                var r = TargetSizeCalculator.Calculate(
                    targetMB, duration, AudioBitrateKbps, 3.0, 1920, 1080);
                if (r.Warning == QualityWarning.Impossible)
                    return r.Message;
                return $"必要な映像ビットレート: {r.VideoBitrateKbps:F0} kbps 以下" +
                       $" (安全マージン3%込み、音声 {r.AudioBitrateKbps} kbps)";
            }
        }

        private static double Parse(string text)
            => double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out var value)
                ? value
                : 0;

        private void SetField(ref string field, string value, [CallerMemberName] string? propertyName = null)
        {
            if (field == value) return;
            field = value;
            OnPropertyChanged(propertyName);
            OnPropertyChanged(nameof(EstimateText));
            OnPropertyChanged(nameof(FitText));
            OnPropertyChanged(nameof(ReverseText));
        }

        private void OnPropertyChanged(string? propertyName)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
