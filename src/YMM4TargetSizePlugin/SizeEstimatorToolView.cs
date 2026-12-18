// SizeEstimatorToolView.cs
// 容量計算ツールの画面。設定画面 (TargetSizeConfigView) と同じく
// WPF コントロールをコードで組み立てる (XAML なし)。
// 入力欄は ViewModel の文字列プロパティにバインドし、
// 推定容量などは入力のたびにその場で更新される。
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace YMM4TargetSizePlugin
{
    public class SizeEstimatorToolView : UserControl
    {
        // おすすめビットレートの目安。出力設定画面 (TargetSizeConfigView) でも同じ文言を使う。
        internal const string RecommendedBitrateHint =
            "おすすめ: 1080p=12000 / 720p=6000 / 480p=2500 kbps（音声128kbps）";

        public SizeEstimatorToolView()
        {
            var panel = new StackPanel { Margin = new Thickness(8), MinWidth = 340 };

            panel.Children.Add(new TextBlock
            {
                Text = "標準出力のビットレート設定と動画の長さから、出力前に容量を概算します。",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            });

            // 動画の長さ (分 : 秒)
            var lengthRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 2, 0, 2)
            };
            lengthRow.Children.Add(new TextBlock
            {
                Text = "動画の長さ",
                Width = 180,
                VerticalAlignment = VerticalAlignment.Center
            });
            lengthRow.Children.Add(BoundTextBox(nameof(SizeEstimatorToolViewModel.MinutesText), 50));
            lengthRow.Children.Add(new TextBlock
            {
                Text = " 分 ",
                VerticalAlignment = VerticalAlignment.Center
            });
            lengthRow.Children.Add(BoundTextBox(nameof(SizeEstimatorToolViewModel.SecondsText), 50));
            lengthRow.Children.Add(new TextBlock
            {
                Text = " 秒",
                VerticalAlignment = VerticalAlignment.Center
            });
            panel.Children.Add(lengthRow);

            panel.Children.Add(AddRow("映像ビットレート (kbps)",
                nameof(SizeEstimatorToolViewModel.VideoBitrateText)));
            panel.Children.Add(new TextBlock
            {
                Text = RecommendedBitrateHint,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(180, 0, 0, 2)
            });
            panel.Children.Add(AddRow("音声ビットレート (kbps)",
                nameof(SizeEstimatorToolViewModel.AudioBitrateText)));

            panel.Children.Add(BoundTextBlock(
                nameof(SizeEstimatorToolViewModel.EstimateText),
                new Thickness(0, 8, 0, 0)));
            panel.Children.Add(BoundTextBlock(
                nameof(SizeEstimatorToolViewModel.FitText),
                new Thickness(0, 4, 0, 0)));

            panel.Children.Add(new Separator { Margin = new Thickness(0, 10, 0, 10) });

            panel.Children.Add(new TextBlock
            {
                Text = "逆算: 目標容量に収めるには",
                Margin = new Thickness(0, 0, 0, 4)
            });
            panel.Children.Add(AddRow("目標容量 (MB)",
                nameof(SizeEstimatorToolViewModel.TargetSizeText)));
            panel.Children.Add(BoundTextBlock(
                nameof(SizeEstimatorToolViewModel.ReverseText),
                new Thickness(0, 4, 0, 0)));

            panel.Children.Add(new TextBlock
            {
                Text = "標準出力のビットレート設定と長さから概算。実際の容量は内容により下振れします。",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            });

            Content = panel;
        }

        private static StackPanel AddRow(string label, string bindingPath)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 2, 0, 2)
            };
            row.Children.Add(new TextBlock
            {
                Text = label,
                Width = 180,
                VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(BoundTextBox(bindingPath, 100));
            return row;
        }

        private static TextBox BoundTextBox(string bindingPath, double width)
        {
            var box = new TextBox { Width = width };
            box.SetBinding(TextBox.TextProperty, new Binding(bindingPath)
            {
                UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
            });
            return box;
        }

        private static TextBlock BoundTextBlock(string bindingPath, Thickness margin)
        {
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = margin };
            text.SetBinding(TextBlock.TextProperty, new Binding(bindingPath));
            return text;
        }
    }
}
