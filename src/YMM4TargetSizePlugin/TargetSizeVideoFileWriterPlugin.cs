// TargetSizeVideoFileWriterPlugin.cs
// 公式サンプル YMM4SamplePlugin/FileWriter/SampleVideoFileWriterPlugin.cs に基づく。
// 確認済み API (サンプル実物より):
//   namespace : YukkuriMovieMaker.Plugin.FileWriter
//   interface : IVideoFileWriterPlugin
//   members   : string Name { get; }
//               VideoFileWriterOutputPath OutputPathMode { get; }
//               IVideoFileWriter CreateVideoFileWriter(string path, VideoInfo videoInfo)
//               string GetFileExtention()   // ※サンプル上の綴りは "Extention"
//               System.Windows.UIElement GetVideoConfigView(string projectName, VideoInfo videoInfo, int length)
//               bool NeedDownloadResources()
//               Task DownloadResources(ProgressMessage progress, CancellationToken token)
//   VideoInfo は YukkuriMovieMaker.Project 名前空間。
//   ProgressMessage は YukkuriMovieMaker.Commons 名前空間。
using YukkuriMovieMaker.Commons;
using YukkuriMovieMaker.Plugin.FileWriter;
using YukkuriMovieMaker.Project;

namespace YMM4TargetSizePlugin
{
    public class TargetSizeVideoFileWriterPlugin : IVideoFileWriterPlugin
    {
        public string Name => "目標容量出力プラグイン (Target Size)";

        public VideoFileWriterOutputPath OutputPathMode => VideoFileWriterOutputPath.File;

        public IVideoFileWriter CreateVideoFileWriter(string path, VideoInfo videoInfo)
        {
            // 対応する設定画面の保留エントリから、設定のスナップショット (複製) と
            // フレーム数を取る。ライター/エンコーダはこのスナップショットだけを読むため、
            // 生成後に別の出力の設定を変えてもこの出力へ影響しない。
            // 対応付けは VideoInfo の一致で行う (API が対応付け情報を渡さないため。
            // 詳細と残る理論上の窓は TargetSizeSettings.cs のコメント参照)。
            // VideoInfo のプロパティ名・型は公式 YMM4 v4.58.0.0 の実 DLL で確認済み:
            // FPS / Hz / Width / Height はすべて int。
            var settings = TargetSizeSettingsStore.TakeSnapshotForWriter(
                videoInfo.Width, videoInfo.Height, videoInfo.FPS, videoInfo.Hz,
                out int lengthFrames, out _);
            double fps = videoInfo.FPS;
            double durationSeconds = (fps > 0 && lengthFrames > 0)
                ? lengthFrames / fps
                : 0;

            var result = settings.Mode == OutputMode.Bitrate
                ? TargetSizeCalculator.CalculateFromBitrate(
                    settings.VideoBitrateKbps > 0
                        ? settings.VideoBitrateKbps
                        : TargetSizeCalculator.DefaultVideoBitrateKbps(videoInfo.Width, videoInfo.Height),
                    durationSeconds,
                    settings.AudioBitrateKbps,
                    videoInfo.Width,
                    videoInfo.Height)
                : TargetSizeCalculator.Calculate(
                    settings.TargetSizeMB,
                    durationSeconds,
                    settings.AudioBitrateKbps,
                    settings.MarginPercent,
                    videoInfo.Width,
                    videoInfo.Height);

            return new TargetSizeVideoFileWriter(path, videoInfo, result, settings);
        }

        public string GetFileExtention()
        {
            return ".mp4";
        }

        public System.Windows.UIElement GetVideoConfigView(string projectName, VideoInfo videoInfo, int length)
        {
            // length はフレーム数 (サンプルのコメント: 「動画の長さ（フレーム数）」)
            // 設定画面ごとに専用の設定インスタンスを作り、長さと一緒に保留する。
            // 他の設定画面や進行中の出力と設定を共有しない。
            var pending = TargetSizeSettingsStore.CreateConfigSettings(
                projectName, videoInfo.Width, videoInfo.Height,
                videoInfo.FPS, videoInfo.Hz, length);
            return new TargetSizeConfigView(pending.Settings, videoInfo, length);
        }

        public bool NeedDownloadResources()
        {
            // TODO: ffmpeg を同梱/ダウンロード配布する場合は true にして
            // DownloadResources で取得する。現時点では未実装のため false。
            return false;
        }

        public Task DownloadResources(ProgressMessage progress, CancellationToken token)
        {
            return Task.CompletedTask;
        }
    }
}
