// FfmpegEncoder.cs
// ffmpeg へのパイプエンコード担当 … の予定地。
//
// ============================================================
// TODO(未確認・未実装): ここは意図的にスタブである。
//
// 理由: 公式サンプル SampleVideoFileWriter は
//   WriteVideo(byte[] frame) / WriteAudio(float[] samples)
// の中身が空で、以下がサンプル/ドキュメントから確認できなかった:
//   - frame のピクセル形式 (BGRA32 想定だが未確認)、ストライド、上下方向
//   - samples のチャンネル数 (ステレオインターリーブ想定だが未確認)、
//     サンプルレートとの対応 (VideoInfo.Hz 想定)
// これらを推測で実装すると「音が出ない/色が壊れた mp4」が静かに出来てしまうため、
// 推測実装はせず、開始時点で明示的に例外を投げる。
//
// 実機で確認する手順:
//   1. WriteVideo で受けた byte[] の長さが Width*Height*4 と一致するかログで確認
//      (TargetSizeVideoFileWriter 側で frameBytesObserved に記録している)
//   2. 先頭フレームを BMP/PNG として保存し、色・上下が正しいか目視確認
//   3. WriteAudio の float[] 長さの周期からチャンネル数を特定
// 確認できたら、下の BuildArguments() が返す引数で ffmpeg を起動し、
// 標準入力 (rawvideo) と音声入力 (別パイプ or 一時 WAV) に流し込む実装に置き換える。
// ============================================================
using System.IO;

namespace YMM4TargetSizePlugin
{
    internal sealed class FfmpegEncoder
    {
        private readonly string _outputPath;
        private readonly TargetSizeSettings _settings;
        private readonly TargetSizeResult _calc;
        private readonly int _width;
        private readonly int _height;
        private readonly int _fps;
        private readonly int _hz;

        public FfmpegEncoder(string outputPath, TargetSizeSettings settings, TargetSizeResult calc,
                             int width, int height, int fps, int hz)
        {
            _outputPath = outputPath;
            _settings = settings;
            _calc = calc;
            _width = width;
            _height = height;
            _fps = fps;
            _hz = hz;
        }

        /// <summary>確認済みの計算結果から組み立てる ffmpeg 引数 (2パス前提の1パス目相当は未実装)。</summary>
        public string BuildArguments()
        {
            int videoKbps = (int)Math.Round(_calc.VideoBitrateKbps);
            // 想定する最終形の引数。rawvideo のピクセル形式 "bgra" は未確認 (上記 TODO 参照)。
            return $"-y -f rawvideo -pix_fmt bgra -s {_width}x{_height} -r {_fps} -i pipe:0 " +
                   $"-c:v libx264 -b:v {videoKbps}k -maxrate {videoKbps}k -bufsize {videoKbps * 2}k " +
                   $"-c:a aac -b:a {_settings.AudioBitrateKbps}k -ar {_hz} \"{_outputPath}\"";
        }

        public void Start()
        {
            WriteLog();
            throw new NotImplementedException(
                "エンコーダ未実装: WriteVideo(byte[]) のピクセル形式と WriteAudio(float[]) の " +
                "チャンネル構成が未確認のため、推測でのエンコードは行いません。" +
                "FfmpegEncoder.cs の TODO コメントと、出力先に書かれた .targetsize.log を確認してください。");
        }

        public void WriteVideoFrame(byte[] frame) => throw new NotImplementedException("FfmpegEncoder.Start() の TODO を参照。");
        public void WriteAudioSamples(float[] samples) => throw new NotImplementedException("FfmpegEncoder.Start() の TODO を参照。");
        public void Finish() { /* TODO: ffmpeg の終了待ちと実容量チェック (目標超過時の再計算) をここに入れる */ }

        private void WriteLog()
        {
            try
            {
                string logPath = _outputPath + ".targetsize.log";
                File.WriteAllText(logPath,
                    $"TargetSizeMB={_calc.TargetSizeMB}\r\n" +
                    $"DurationSeconds={_calc.DurationSeconds:F2}\r\n" +
                    $"VideoBitrateKbps={_calc.VideoBitrateKbps:F1}\r\n" +
                    $"AudioBitrateKbps={_calc.AudioBitrateKbps}\r\n" +
                    $"EstimatedSizeMB={_calc.EstimatedSizeMB:F2}\r\n" +
                    $"Warning={_calc.Warning} {_calc.Message}\r\n" +
                    $"PlannedFfmpegArgs={BuildArguments()}\r\n");
            }
            catch
            {
                // ログ書き込み失敗で出力自体を止めない
            }
        }
    }
}
