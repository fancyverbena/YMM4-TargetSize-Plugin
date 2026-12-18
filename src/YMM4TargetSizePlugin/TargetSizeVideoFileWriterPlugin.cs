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
            // 設定画面で保持したフレーム数と VideoInfo から長さ(秒)を出す。
            // VideoInfo のプロパティ名・型は公式 YMM4 v4.58.0.0 の実 DLL で確認済み:
            // FPS / Hz / Width / Height はすべて int。
            var settings = TargetSizeSettings.Current;
            double fps = videoInfo.FPS;
            double durationSeconds = (fps > 0 && settings.LengthFrames > 0)
                ? settings.LengthFrames / fps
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
            var settings = TargetSizeSettings.Current;
            settings.LengthFrames = length;
            settings.ProjectName = projectName;
            return new TargetSizeConfigView(settings, videoInfo, length);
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
