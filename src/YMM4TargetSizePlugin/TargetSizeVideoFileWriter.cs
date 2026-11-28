// TargetSizeVideoFileWriter.cs
// 公式サンプル YMM4SamplePlugin/FileWriter/SampleVideoFileWriter.cs に基づく。
// 確認済み API (サンプル実物より):
//   interface : IVideoFileWriter (YukkuriMovieMaker.Plugin.FileWriter)
//   members   : VideoFileWriterSupportedStreams SupportedStreams { get; }
//               void WriteAudio(float[] samples)
//               void WriteVideo(byte[] frame)
//               void Dispose()
using YukkuriMovieMaker.Plugin.FileWriter;
using YukkuriMovieMaker.Project;

namespace YMM4TargetSizePlugin
{
    internal class TargetSizeVideoFileWriter : IVideoFileWriter
    {
        private readonly FfmpegEncoder _encoder;
        private bool _started;
        private bool _disposed;

        // 実機検証用: 最初に受け取ったフレーム/音声のサイズを記録する。
        // frame.Length が Width*Height*4 なら BGRA32 の可能性が高い、という切り分けに使う。
        public int FirstFrameBytesObserved { get; private set; } = -1;
        public int FirstAudioSamplesObserved { get; private set; } = -1;
        public long VideoFrameCount { get; private set; }
        public long AudioSampleCount { get; private set; }

        public VideoFileWriterSupportedStreams SupportedStreams =>
            VideoFileWriterSupportedStreams.Audio | VideoFileWriterSupportedStreams.Video;

        public TargetSizeVideoFileWriter(string path, VideoInfo videoInfo, TargetSizeResult calc, TargetSizeSettings settings)
        {
            if (calc.Warning == QualityWarning.Impossible)
            {
                throw new InvalidOperationException(
                    "目標容量に収まるビットレートを計算できませんでした: " + calc.Message);
            }
            // TODO(要検証): VideoInfo.FPS / Hz の型 (int か double か) は DLL 参照時に要確認。
            _encoder = new FfmpegEncoder(path, settings, calc,
                videoInfo.Width, videoInfo.Height, (int)videoInfo.FPS, videoInfo.Hz);
        }

        private void EnsureStarted()
        {
            if (_started) return;
            _started = true;
            _encoder.Start(); // 現時点では TODO スタブ: ログを書いて NotImplementedException を投げる
        }

        public void WriteAudio(float[] samples)
        {
            if (FirstAudioSamplesObserved < 0) FirstAudioSamplesObserved = samples.Length;
            AudioSampleCount += samples.Length;
            EnsureStarted();
            _encoder.WriteAudioSamples(samples);
        }

        public void WriteVideo(byte[] frame)
        {
            if (FirstFrameBytesObserved < 0) FirstFrameBytesObserved = frame.Length;
            VideoFrameCount++;
            EnsureStarted();
            _encoder.WriteVideoFrame(frame);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_started)
            {
                // TODO: ここで実ファイル容量を測り、目標を超過していたら
                // マージンを増やして再計算する「超過時リトライ」を実装する予定。
                _encoder.Finish();
            }
        }
    }
}
