// TargetSizeConfigView.cs
// GetVideoConfigView が返す設定画面。
// 公式サンプルは `return new System.Windows.Controls.Control();` と空のコントロールを返すだけなので、
// 「設定項目をどう宣言すれば YMM4 が自動で UI を作るか」という仕組みはサンプルには無い。
// (プロパティエディタ系の属性ベース UI は別プラグイン種別の話で、動画出力設定には使えない可能性が高い)
// よってここでは WPF コントロールをコードで直接組み立てる方式にする。
// XAML を使わないので .csproj 側の余計な設定も不要。
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using YukkuriMovieMaker.Project;

namespace YMM4TargetSizePlugin
{
    public class TargetSizeConfigView : UserControl
    {
        private readonly TargetSizeSettings _settings;
        private readonly TextBox _targetSizeBox;
        private readonly TextBox _audioBitrateBox;
        private readonly TextBox _marginBox;
        private readonly TextBlock _estimateText;

        public TargetSizeConfigView(TargetSizeSettings settings, VideoInfo videoInfo, int lengthFrames)
        {
            _settings = settings;

            var panel = new StackPanel { Margin = new Thickness(8) };

            panel.Children.Add(new TextBlock
            {
                Text = "目標容量に収まるように映像ビットレートを自動計算します。\n" +
                       "プリセット目安: 10MB=動作テスト / 25MB=Discord無料 / 100MB / 512MB=X",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            _targetSizeBox = AddRow(panel, "目標容量 (MB)", settings.TargetSizeMB.ToString(CultureInfo.InvariantCulture));
            _audioBitrateBox = AddRow(panel, "音声ビットレート (kbps)", settings.AudioBitrateKbps.ToString(CultureInfo.InvariantCulture));
            _marginBox = AddRow(panel, "安全マージン (%)", settings.MarginPercent.ToString(CultureInfo.InvariantCulture));

            _estimateText = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            panel.Children.Add(_estimateText);

            _targetSizeBox.TextChanged += (_, _) => { SyncToSettings(); UpdateEstimate(videoInfo, lengthFrames); };
            _audioBitrateBox.TextChanged += (_, _) => { SyncToSettings(); UpdateEstimate(videoInfo, lengthFrames); };
            _marginBox.TextChanged += (_, _) => { SyncToSettings(); UpdateEstimate(videoInfo, lengthFrames); };

            Content = panel;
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
            if (double.TryParse(_targetSizeBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var target))
                _settings.TargetSizeMB = target;
            if (int.TryParse(_audioBitrateBox.Text, out var audio))
                _settings.AudioBitrateKbps = audio;
            if (double.TryParse(_marginBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var margin))
                _settings.MarginPercent = margin;
        }

        private void UpdateEstimate(VideoInfo videoInfo, int lengthFrames)
        {
            // TODO(要検証): VideoInfo.FPS の型は DLL 参照時に要確認 (ここでは double として使用)。
            double fps = videoInfo.FPS;
            double duration = (fps > 0 && lengthFrames > 0) ? lengthFrames / fps : 0;
            var r = TargetSizeCalculator.Calculate(
                _settings.TargetSizeMB, duration, _settings.AudioBitrateKbps,
                _settings.MarginPercent, videoInfo.Width, videoInfo.Height);

            _estimateText.Text = duration <= 0
                ? "動画の長さが取得できなかったため、推定容量を表示できません。"
                : $"長さ: {duration:F1} 秒 / 推定容量: {r.EstimatedSizeMB:F1} MB " +
                  $"(映像 {r.VideoBitrateKbps:F0} kbps + 音声 {r.AudioBitrateKbps} kbps)\n{r.Message}";
        }
    }
}
