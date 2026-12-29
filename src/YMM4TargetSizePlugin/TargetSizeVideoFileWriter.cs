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
        private readonly object _startLock = new();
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
            if (calc.Warning == QualityWarning.Impossible ||
                !double.IsFinite(calc.VideoBitrateKbps) || calc.VideoBitrateKbps <= 0)
            {
                throw new InvalidOperationException(
                    "出力ビットレートを計算できませんでした: " + calc.Message);
            }
            // VideoInfo.FPS / Hz は int (公式 YMM4 v4.58.0.0 の実 DLL で確認済み)。
            _encoder = new FfmpegEncoder(path, settings, calc,
                videoInfo.Width, videoInfo.Height, (int)videoInfo.FPS, videoInfo.Hz);
        }

        private void EnsureStarted()
        {
            // WriteVideo / WriteAudio は別スレッドから並行に呼ばれるため、開始処理を直列化する。
            lock (_startLock)
            {
                if (_started) return;
                _encoder.Start();
                _started = true;
            }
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
                // Finish 内で多重化・実容量チェック・超過時リトライまで行う。
                _encoder.Finish();
            }
        }
    }
}
