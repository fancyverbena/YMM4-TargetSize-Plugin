// TargetSizeConfigView.cs
// GetVideoConfigView が返す設定画面。
// 公式サンプルは `return new System.Windows.Controls.Control();` と空のコントロールを返すだけなので、
// 「設定項目をどう宣言すれば YMM4 が自動で UI を作るか」という仕組みはサンプルには無い。
// (プロパティエディタ系の属性ベース UI は別プラグイン種別の話で、動画出力設定には使えない可能性が高い)
// よってここでは WPF コントロールをコードで直接組み立てる方式にする。
// XAML を使わないので .csproj 側の余計な設定も不要。
//
// モードは2つ:
//   目標容量指定 (既定): 目標容量 (MB) から映像ビットレートを逆算する
//   ビットレート指定 (容量指定なし): 映像ビットレートを直接指定し、
//     出力前に推定容量だけを表示する (容量の上限は無い)
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using YukkuriMovieMaker.Project;

namespace YMM4TargetSizePlugin
{
    public class TargetSizeConfigView : UserControl
    {
        private readonly TargetSizeSettings _settings;
        private readonly RadioButton _targetModeRadio;
        private readonly RadioButton _bitrateModeRadio;
        private readonly TextBox _targetSizeBox;
        private readonly TextBox _videoBitrateBox;
        private readonly TextBox _audioBitrateBox;
        private readonly TextBox _marginBox;
        private readonly RadioButton _encoderAutoRadio;
        private readonly RadioButton _encoderGpuRadio;
        private readonly RadioButton _encoderSoftwareRadio;
        private readonly TextBlock _estimateText;

        public TargetSizeConfigView(TargetSizeSettings settings, VideoInfo videoInfo, int lengthFrames)
        {
            _settings = settings;

            // ビットレート未設定なら解像度に応じた初期値を入れる
            // (1080p=12000 / 720p=6000 等。詳細は DefaultVideoBitrateKbps)。
            if (_settings.VideoBitrateKbps <= 0)
                _settings.VideoBitrateKbps =
                    TargetSizeCalculator.DefaultVideoBitrateKbps(videoInfo.Width, videoInfo.Height);

            var panel = new StackPanel { Margin = new Thickness(8) };

            panel.Children.Add(new TextBlock
            {
                Text = "目標容量に収まるように映像ビットレートを自動計算するか、\n" +
                       "容量を指定せず映像ビットレートを直接指定して推定容量だけ確認できます。",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            _targetModeRadio = new RadioButton
            {
                Content = "目標容量指定",
                GroupName = "OutputMode",
                IsChecked = _settings.Mode == OutputMode.TargetSize,
                Margin = new Thickness(0, 2, 0, 2)
            };
            _bitrateModeRadio = new RadioButton
            {
                Content = "ビットレート指定（容量指定なし）",
                GroupName = "OutputMode",
                IsChecked = _settings.Mode == OutputMode.Bitrate,
                Margin = new Thickness(0, 2, 0, 6)
            };
            panel.Children.Add(_targetModeRadio);
            panel.Children.Add(_bitrateModeRadio);

            _targetSizeBox = AddRow(panel, "目標容量 (MB)", settings.TargetSizeMB.ToString(CultureInfo.InvariantCulture));
            _videoBitrateBox = AddRow(panel, "映像ビットレート (kbps)", settings.VideoBitrateKbps.ToString(CultureInfo.InvariantCulture));
            panel.Children.Add(new TextBlock
            {
                // 容量計算ツール (SizeEstimatorToolView) と同じ文言
                Text = SizeEstimatorToolView.RecommendedBitrateHint,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(180, 0, 0, 2)
            });
            _audioBitrateBox = AddRow(panel, "音声ビットレート (kbps)", settings.AudioBitrateKbps.ToString(CultureInfo.InvariantCulture));
            _marginBox = AddRow(panel, "安全マージン (%)", settings.MarginPercent.ToString(CultureInfo.InvariantCulture));

            panel.Children.Add(new TextBlock
            {
                Text = "エンコーダ選択",
                Margin = new Thickness(0, 8, 0, 2)
            });
            _encoderAutoRadio = new RadioButton
            {
                Content = "自動（画質優先・libx264優先）",
                GroupName = "EncoderPreference",
                IsChecked = _settings.EncoderPreference == EncoderPreference.Auto,
                Margin = new Thickness(0, 2, 0, 2)
            };
            _encoderGpuRadio = new RadioButton
            {
                Content = "GPU優先（高速）",
                GroupName = "EncoderPreference",
                IsChecked = _settings.EncoderPreference == EncoderPreference.GpuFirst,
                Margin = new Thickness(0, 2, 0, 2)
            };
            _encoderSoftwareRadio = new RadioButton
            {
                Content = "ソフトウェアのみ",
                GroupName = "EncoderPreference",
                IsChecked = _settings.EncoderPreference == EncoderPreference.SoftwareOnly,
                Margin = new Thickness(0, 2, 0, 2)
            };
            panel.Children.Add(_encoderAutoRadio);
            panel.Children.Add(_encoderGpuRadio);
            panel.Children.Add(_encoderSoftwareRadio);
            panel.Children.Add(new TextBlock
            {
                Text = "GPUエンコード（NVIDIA NVENC / AMD AMF / Intel QSV）は高速ですが、" +
                       "同ビットレートでは画質がやや劣り、容量の精度もソフトウェアより粗くなります" +
                       "（超過した場合は自動リトライで補正します）。" +
                       "使えるGPUが無い場合は自動でソフトウェアエンコードに切り替わります。",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 2)
            });

            panel.Children.Add(new TextBlock
            {
                Text = "プリセット目安 (目標容量指定): 10MB=動作テスト / 25MB=Discord無料 / 100MB / 512MB=X",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0)
            });

            _estimateText = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            panel.Children.Add(_estimateText);

            void Refresh() { SyncToSettings(); UpdateModeEnabled(); UpdateEstimate(videoInfo, lengthFrames); }
            _targetModeRadio.Checked += (_, _) => Refresh();
            _bitrateModeRadio.Checked += (_, _) => Refresh();
            _targetSizeBox.TextChanged += (_, _) => Refresh();
            _videoBitrateBox.TextChanged += (_, _) => Refresh();
            _audioBitrateBox.TextChanged += (_, _) => Refresh();
            _marginBox.TextChanged += (_, _) => Refresh();
            _encoderAutoRadio.Checked += (_, _) => Refresh();
            _encoderGpuRadio.Checked += (_, _) => Refresh();
            _encoderSoftwareRadio.Checked += (_, _) => Refresh();

            Content = panel;
            UpdateModeEnabled();
            UpdateEstimate(videoInfo, lengthFrames);
        }

        private static TextBox AddRow(StackPanel panel, string label, string initial)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            row.Children.Add(new TextBlock { Text = label, Width = 180, VerticalAlignment = VerticalAlignment.Center });
            var box = new TextBox { Text = initial, Width = 100 };
            row.Children.Add(box);
            panel.Children.Add(row);
            return box;
        }

        private void SyncToSettings()
        {
            _settings.Mode = _bitrateModeRadio.IsChecked == true
                ? OutputMode.Bitrate
                : OutputMode.TargetSize;
            if (double.TryParse(_targetSizeBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var target))
                _settings.TargetSizeMB = target;
            if (int.TryParse(_videoBitrateBox.Text, out var video))
                _settings.VideoBitrateKbps = video;
            if (int.TryParse(_audioBitrateBox.Text, out var audio))
                _settings.AudioBitrateKbps = audio;
            if (double.TryParse(_marginBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var margin))
                _settings.MarginPercent = margin;
            _settings.EncoderPreference =
                _encoderGpuRadio.IsChecked == true ? EncoderPreference.GpuFirst :
                _encoderSoftwareRadio.IsChecked == true ? EncoderPreference.SoftwareOnly :
                EncoderPreference.Auto;
        }

        private void UpdateModeEnabled()
        {
            bool bitrateMode = _settings.Mode == OutputMode.Bitrate;
            _targetSizeBox.IsEnabled = !bitrateMode;
            _marginBox.IsEnabled = !bitrateMode;
            _videoBitrateBox.IsEnabled = bitrateMode;
        }

        private void UpdateEstimate(VideoInfo videoInfo, int lengthFrames)
        {
            // VideoInfo.FPS は int (公式 YMM4 v4.58.0.0 の実 DLL で確認済み)。
            double fps = videoInfo.FPS;
            double duration = (fps > 0 && lengthFrames > 0) ? lengthFrames / fps : 0;

            if (_settings.Mode == OutputMode.Bitrate)
            {
                var r = TargetSizeCalculator.CalculateFromBitrate(
                    _settings.VideoBitrateKbps, duration, _settings.AudioBitrateKbps,
                    videoInfo.Width, videoInfo.Height);
                _estimateText.Text = duration <= 0
                    ? r.Message
                    : $"長さ: {duration:F1} 秒 / 推定容量: {r.EstimatedSizeMB:F1} MB " +
                      $"(映像 {r.VideoBitrateKbps:F0} kbps + 音声 {r.AudioBitrateKbps} kbps)\n{r.Message}";
                return;
            }

            var t = TargetSizeCalculator.Calculate(
                _settings.TargetSizeMB, duration, _settings.AudioBitrateKbps,
                _settings.MarginPercent, videoInfo.Width, videoInfo.Height);

            _estimateText.Text = duration <= 0
                ? "動画の長さが取得できなかったため、推定容量を表示できません。"
                : $"長さ: {duration:F1} 秒 / 推定容量: {t.EstimatedSizeMB:F1} MB " +
                  $"(映像 {t.VideoBitrateKbps:F0} kbps + 音声 {t.AudioBitrateKbps} kbps)\n{t.Message}";
        }
    }
}
