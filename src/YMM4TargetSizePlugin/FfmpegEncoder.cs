// FfmpegEncoder.cs
// ffmpeg へのパイプエンコード担当。
//
// 入力形式の根拠 (2026-12-18 調査):
//   - 映像: 標準 Writer へ渡されるのは BGRA8 (プリマルチプライ済み) で、
//     BT.709 SDR として処理するのが標準経路
//     (sola5866/YMM4ColorManagementPlugin の docs/internals/components/ffmpeg-writer.md
//      「FFmpeg Writer の単体使用: 標準 BGRA8 を BT.709 SDR として処理する」、
//      FfmpegWriterSession の "CPU-readable BGRA8 premultiplied bitmap" というエラー文)。
//     ただし byte[] 経路のストライド有無は未確認のため、初回フレーム長で判定する:
//       Width*Height*4           -> bgra そのまま
//       Height で割り切れて stride > Width*4 -> 行ごとにストライドを除去
//       Width*Height*3           -> bgr24
//     それ以外は例外を投げ、フレーム長をログに残す。
//   - 音声: 左右交互 (L/R インターリーブ) の float、サンプルレートは VideoInfo.Hz
//     (同 docs「音声は左右交互の有限な float 値を…左右一組が 1 標本」;
//      Megria-Scarlet/WaveOutput は入力形式を
//      WaveFormat.CreateIeeeFloatWaveFormat(videoInfo.Hz, 2) として直接書き出している;
//      tarutaru247/YMM4_NVEncPlugin もチャンネル数フォールバックは 2)。
//
// 構成:
//   WriteVideo / WriteAudio は別スレッドから並行に呼ばれる (実機スタックトレースで確認)。
//   そのため映像と音声で ffmpeg プロセスを分け、それぞれ stdin パイプで受ける:
//     映像: rawvideo (bgra) -> 一時 mp4 (H.264, 目標ビットレート ABR)
//     音声: f32le ステレオ   -> 一時 m4a (AAC)
//   Finish() で両 stdin を閉じて終了を待ち、-c copy で最終 mp4 に多重化する。
//   実容量が目標を 2% 超えて超過していたら、映像だけビットレートを下げて
//   再エンコードしてから再多重化する (1 回だけ)。
//
// 映像エンコーダ選択 (2026-12-18 実機で判明):
//   YMM4 同梱 ffmpeg (Resources\bin\x64\ffmpeg\ffmpeg.exe) は
//   --disable-libx264 でビルドされており libx264 が使えない
//   (libopenh264 / h264_amf 等は入っている)。
//   そのため ffmpeg の候補ごとに -encoders を調べて、
//   EncoderSelection の優先順位 (libx264 > libopenh264 > h264_amf >
//   h264_nvenc > h264_qsv) で最も良い組み合わせを選ぶ。
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;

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

        private readonly object _videoLock = new();
        private readonly object _audioLock = new();
        private readonly object _logLock = new();

        // ffmpeg パス -> 利用可能エンコーダ名の集合 (出力のたびに調べ直さない)
        private static readonly ConcurrentDictionary<string, HashSet<string>> EncoderCache = new();

        private string? _ffmpegPath;
        private string? _videoEncoder;
        private string? _tempDir;
        private FfmpegProcess? _videoProcess;
        private FfmpegProcess? _audioProcess;
        private string? _videoTempPath;
        private string? _audioTempPath;
        private int _videoStride; // 0 = ストライドなし
        private bool _started;
        private bool _finished;
        private long _videoFrames;
        private long _audioSamples; // L/R 合計の float 数

        public FfmpegEncoder(string outputPath, TargetSizeSettings settings, TargetSizeResult calc,
                             int width, int height, int fps, int hz)
        {
            _outputPath = outputPath;
            _settings = settings;
            _calc = calc;
            _width = width;
            _height = height;
            _fps = Math.Max(1, fps);
            _hz = hz > 0 ? hz : 44100;
        }

        private int VideoKbps => Math.Max(10, (int)Math.Round(_calc.VideoBitrateKbps));

        public void Start()
        {
            if (_started) return;
            _started = true;
            WriteInitialLog();
            var candidates = FindFfmpegCandidates();
            if (candidates.Count == 0)
            {
                throw new InvalidOperationException(
                    "ffmpeg.exe が見つかりませんでした。次のいずれかの場所に ffmpeg.exe を置いてください: " +
                    "(1) このプラグインのフォルダ (user\\plugin\\YMM4TargetSizePlugin\\), " +
                    "(2) YMM4 のインストールフォルダ以下, (3) PATH の通ったフォルダ。" +
                    "YMM4 本体の FFmpeg 出力機能を一度使うと YMM4 フォルダ以下にダウンロードされる場合があります。");
            }
            // 候補ごとに使えるエンコーダを調べ、優先順位が最も良い組み合わせを選ぶ。
            // (例: YMM4同梱ffmpegはlibx264無しだが、PATH側にlibx264入りがあればそちらを使う)
            string? bestPath = null;
            string? bestEncoder = null;
            int bestRank = int.MaxValue;
            foreach (string candidate in candidates)
            {
                string? encoder = EncoderSelection.ChooseEncoder(ProbeEncoders(candidate));
                if (encoder == null) continue;
                int rank = EncoderSelection.PreferenceRank(encoder);
                if (rank < bestRank)
                {
                    bestRank = rank;
                    bestPath = candidate;
                    bestEncoder = encoder;
                    if (rank == 0) break; // libx264 が見つかればそれ以上探さない
                }
            }
            if (bestPath == null || bestEncoder == null)
            {
                throw new InvalidOperationException(
                    "使える H.264 エンコーダ (libx264 / libopenh264 / h264_amf / h264_nvenc / h264_qsv) " +
                    "を持つ ffmpeg が見つかりませんでした。" +
                    "libx264 入りの ffmpeg.exe をこのプラグインのフォルダ " +
                    "(user\\plugin\\YMM4TargetSizePlugin\\) に置いて再試行してください。");
            }
            _ffmpegPath = bestPath;
            _videoEncoder = bestEncoder;
            _tempDir = Path.Combine(Path.GetTempPath(), "YMM4TargetSize_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _videoTempPath = Path.Combine(_tempDir, "video.mp4");
            _audioTempPath = Path.Combine(_tempDir, "audio.m4a");
            AppendLog($"FfmpegPath={_ffmpegPath}");
            AppendLog($"VideoEncoder={_videoEncoder}");
        }

        // ---------------- 映像 ----------------

        public void WriteVideoFrame(byte[] frame)
        {
            lock (_videoLock)
            {
                if (_videoProcess == null)
                {
                    string pixFmt = DecidePixelFormat(frame);
                    _videoProcess = StartFfmpeg(BuildVideoArguments(pixFmt), "video");
                    AppendLog($"FirstFrameBytes={frame.Length} ExpectedBgraBytes={(long)_width * _height * 4} " +
                              $"PixelFormat={pixFmt} Stride={_videoStride} " +
                              $"FirstPixelBytes={string.Join(",", frame.Take(4))}");
                }
                try
                {
                    var stdin = _videoProcess.Stdin;
                    if (_videoStride > 0)
                    {
                        int rowBytes = _width * 4;
                        for (int y = 0; y < _height; y++)
                            stdin.Write(frame, y * _videoStride, rowBytes);
                    }
                    else
                    {
                        stdin.Write(frame, 0, frame.Length);
                    }
                }
                catch (IOException ex)
                {
                    throw new InvalidOperationException(
                        "ffmpeg (映像) への書き込みに失敗しました。ffmpeg が途中で終了した可能性があります。\n" +
                        _videoProcess.StderrTail(), ex);
                }
                _videoFrames++;
            }
        }

        private string DecidePixelFormat(byte[] frame)
        {
            long bgra = (long)_width * _height * 4;
            long bgr = (long)_width * _height * 3;
            if (frame.Length == bgra) { _videoStride = 0; return "bgra"; }
            if (frame.Length == bgr) { _videoStride = 0; return "bgr24"; }
            if (_height > 0 && frame.Length % _height == 0)
            {
                int stride = frame.Length / _height;
                if (stride > _width * 4) { _videoStride = stride; return "bgra"; }
            }
            AppendLog($"UnknownFrameBytes={frame.Length} Width={_width} Height={_height}");
            throw new InvalidOperationException(
                $"想定外のフレームサイズです: {frame.Length} bytes " +
                $"(Width={_width}, Height={_height}, BGRA想定={(long)_width * _height * 4} bytes)。" +
                ".targetsize.log を確認してください。");
        }

        private string BuildVideoArguments(string pixFmt)
        {
            string vf = (_width % 2 != 0 || _height % 2 != 0)
                ? "-vf scale=trunc(iw/2)*2:trunc(ih/2)*2 "
                : "";
            return $"-y -f rawvideo -pix_fmt {pixFmt} -s {_width}x{_height} -r {_fps} -i pipe:0 -an " +
                   $"{vf}{EncoderSelection.BuildEncoderArguments(_videoEncoder!, VideoKbps)} \"{_videoTempPath}\"";
        }

        // ---------------- 音声 ----------------

        public void WriteAudioSamples(float[] samples)
        {
            if (samples.Length == 0) return;
            lock (_audioLock)
            {
                _audioProcess ??= StartFfmpeg(
                    $"-y -f f32le -ar {_hz} -ac 2 -i pipe:0 -vn " +
                    $"-c:a aac -b:a {_settings.AudioBitrateKbps}k -ar {_hz} \"{_audioTempPath}\"",
                    "audio");
                var bytes = new byte[samples.Length * sizeof(float)];
                Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
                try
                {
                    _audioProcess.Stdin.Write(bytes, 0, bytes.Length);
                }
                catch (IOException ex)
                {
                    throw new InvalidOperationException(
                        "ffmpeg (音声) への書き込みに失敗しました。ffmpeg が途中で終了した可能性があります。\n" +
                        _audioProcess.StderrTail(), ex);
                }
                _audioSamples += samples.Length;
            }
        }

        // ---------------- 終了・多重化 ----------------

        public void Finish()
        {
            if (_finished) return;
            _finished = true;
            try
            {
                // 両プロセスの stdin を閉じてエンコード完了を待つ。
                // 長時間の出力では正当に時間がかかるため、ここではタイムアウトで殺さない。
                _videoProcess?.CloseStdinAndWait("映像");
                _audioProcess?.CloseStdinAndWait("音声");

                if (_videoProcess == null || _videoTempPath == null || !File.Exists(_videoTempPath))
                    throw new InvalidOperationException("映像データを受け取れなかったため、出力できませんでした。");

                bool hasAudio = _audioSamples > 0 && _audioTempPath != null && File.Exists(_audioTempPath);
                Mux(_videoTempPath, hasAudio ? _audioTempPath : null, _outputPath);

                long actualBytes = new FileInfo(_outputPath).Length;
                AppendLog($"VideoFrames={_videoFrames} AudioFloatSamples={_audioSamples} " +
                          $"AudioSeconds={_audioSamples / 2.0 / _hz:F2}");

                if (_calc.Mode == OutputMode.Bitrate)
                {
                    // 容量指定なし: 目標が無いので超過リトライはしない。
                    // 推定容量に対する実容量の割合だけ記録する。
                    double estimatedBytes = _calc.EstimatedSizeMB * TargetSizeCalculator.BytesPerMB;
                    AppendLog(estimatedBytes > 0
                        ? $"ActualSizeMB={actualBytes / TargetSizeCalculator.BytesPerMB:F2} " +
                          $"EstimatedSizeMB={_calc.EstimatedSizeMB:F2} " +
                          $"RatioPercent={actualBytes / estimatedBytes * 100:F1}"
                        : $"ActualSizeMB={actualBytes / TargetSizeCalculator.BytesPerMB:F2} " +
                          $"EstimatedSizeMB=0 RatioPercent=unknown");
                }
                else
                {
                    double targetBytes = _calc.TargetSizeMB * TargetSizeCalculator.BytesPerMB;
                    AppendLog($"ActualSizeMB={actualBytes / TargetSizeCalculator.BytesPerMB:F2} " +
                              $"TargetSizeMB={_calc.TargetSizeMB} " +
                              $"RatioPercent={actualBytes / targetBytes * 100:F1}");

                    if (actualBytes > targetBytes * 1.02)
                    {
                        // 目標超過: 映像ビットレートを下げて 1 回だけ再エンコードする。
                        int reducedKbps = Math.Max(10,
                            (int)(VideoKbps * (targetBytes / actualBytes) * 0.98));
                        AppendLog($"OvershootRetry: {VideoKbps}k -> {reducedKbps}k");
                        string retryPath = Path.Combine(_tempDir!, "video_retry.mp4");
                        RunFfmpegAndWait(
                            $"-y -i \"{_videoTempPath}\" -an " +
                            $"{EncoderSelection.BuildEncoderArguments(_videoEncoder!, reducedKbps)} \"{retryPath}\"",
                            "再エンコード", TimeSpan.FromHours(6));
                        Mux(retryPath, hasAudio ? _audioTempPath : null, _outputPath);
                        actualBytes = new FileInfo(_outputPath).Length;
                        AppendLog($"ActualSizeAfterRetryMB={actualBytes / TargetSizeCalculator.BytesPerMB:F2} " +
                                  $"RatioPercent={actualBytes / targetBytes * 100:F1}");
                    }
                }
            }
            finally
            {
                try
                {
                    if (_tempDir != null && Directory.Exists(_tempDir))
                        Directory.Delete(_tempDir, recursive: true);
                }
                catch
                {
                    // 一時ファイルの削除失敗で出力結果を失敗扱いにしない
                }
            }
        }

        private void Mux(string videoPath, string? audioPath, string outputPath)
        {
            string args = audioPath != null
                ? $"-y -i \"{videoPath}\" -i \"{audioPath}\" -c copy -movflags +faststart \"{outputPath}\""
                : $"-y -i \"{videoPath}\" -c copy -movflags +faststart \"{outputPath}\"";
            // 多重化はコピーだけなので、異常に長引く場合は打ち切る。
            RunFfmpegAndWait(args, "多重化", TimeSpan.FromMinutes(30));
        }

        // ---------------- ffmpeg 起動まわり ----------------

        private FfmpegProcess StartFfmpeg(string arguments, string label)
        {
            AppendLog($"FfmpegArgs[{label}]={arguments}");
            var psi = new ProcessStartInfo
            {
                FileName = _ffmpegPath!,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            };
            var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var proc = new FfmpegProcess(process, label);
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) proc.AddStderr(e.Data); };
            process.OutputDataReceived += (_, _) => { };
            process.Start();
            process.BeginErrorReadLine();
            process.BeginOutputReadLine();
            return proc;
        }

        private void RunFfmpegAndWait(string arguments, string label, TimeSpan timeout)
        {
            AppendLog($"FfmpegArgs[{label}]={arguments}");
            var psi = new ProcessStartInfo
            {
                FileName = _ffmpegPath!,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            };
            using var process = new Process { StartInfo = psi };
            var stderr = new StringBuilder();
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (stderr)
                {
                    stderr.AppendLine(e.Data);
                    if (stderr.Length > 16000) stderr.Remove(0, stderr.Length - 16000);
                }
            };
            process.OutputDataReceived += (_, _) => { };
            process.Start();
            process.BeginErrorReadLine();
            process.BeginOutputReadLine();
            if (!process.WaitForExit((int)Math.Min(timeout.TotalMilliseconds, int.MaxValue)))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                throw new InvalidOperationException($"ffmpeg ({label}) がタイムアウトしました。");
            }
            if (process.ExitCode != 0)
            {
                string tail;
                lock (stderr) tail = stderr.ToString();
                throw new InvalidOperationException(
                    $"ffmpeg ({label}) がエラーで終了しました (exit={process.ExitCode})。\n{tail}");
            }
        }

        /// <summary>
        /// ffmpeg の候補を優先順に列挙する (重複除去)。
        /// 設定で明示されたパスがある場合はそれだけを使う。
        /// </summary>
        private List<string> FindFfmpegCandidates()
        {
            string exeName = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
            var candidates = new List<string>();
            void Add(string? path)
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path) &&
                    !candidates.Contains(path, StringComparer.OrdinalIgnoreCase))
                    candidates.Add(path);
            }

            // 1. 設定で明示されたパス (あればそれだけ)
            if (!string.IsNullOrWhiteSpace(_settings.FfmpegPath) && File.Exists(_settings.FfmpegPath))
            {
                Add(_settings.FfmpegPath);
                return candidates;
            }

            // 2. このプラグインのフォルダ
            string? pluginDir = Path.GetDirectoryName(typeof(FfmpegEncoder).Assembly.Location);
            if (pluginDir != null) Add(Path.Combine(pluginDir, exeName));

            // 3. YMM4 インストールフォルダ以下 (同梱/ダウンロードされた ffmpeg を探す)
            string? ymmDir = null;
            try
            {
                ymmDir = Path.GetDirectoryName(
                    typeof(YukkuriMovieMaker.Plugin.FileWriter.IVideoFileWriter).Assembly.Location);
            }
            catch { }
            if (ymmDir != null && Directory.Exists(ymmDir))
            {
                Add(Path.Combine(ymmDir, exeName));
                try
                {
                    foreach (string found in Directory.EnumerateFiles(
                                 ymmDir, exeName, SearchOption.AllDirectories))
                        Add(found);
                }
                catch
                {
                    // アクセスできないフォルダがあっても探索失敗として次へ進む
                }
            }

            // 4. PATH
            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (pathEnv != null)
            {
                foreach (string dir in pathEnv.Split(Path.PathSeparator))
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    Add(Path.Combine(dir.Trim(), exeName));
                }
            }
            return candidates;
        }

        /// <summary>
        /// ffmpeg -encoders を実行して利用可能エンコーダ名の集合を得る (パス単位でキャッシュ)。
        /// 調べられなかった場合は空集合を返し、その候補は選ばれない。
        /// </summary>
        private HashSet<string> ProbeEncoders(string ffmpegPath)
        {
            return EncoderCache.GetOrAdd(ffmpegPath, path =>
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = path,
                        Arguments = "-hide_banner -encoders",
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true,
                    };
                    using var process = new Process { StartInfo = psi };
                    process.Start();
                    var stdoutTask = process.StandardOutput.ReadToEndAsync();
                    var stderrTask = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(30000))
                    {
                        try { process.Kill(entireProcessTree: true); } catch { }
                        AppendLog($"EncoderProbeTimeout={path}");
                        return new HashSet<string>();
                    }
                    string stdout = stdoutTask.GetAwaiter().GetResult();
                    string stderr = stderrTask.GetAwaiter().GetResult();
                    var names = EncoderSelection.ParseEncoderNames(stdout + "\n" + stderr);
                    AppendLog($"EncoderProbe[{path}]=" +
                              string.Join(",", EncoderSelection.PreferredEncoders.Where(names.Contains)));
                    return names;
                }
                catch (Exception ex)
                {
                    AppendLog($"EncoderProbeFailed[{path}]={ex.Message}");
                    return new HashSet<string>();
                }
            });
        }

        // ---------------- ログ ----------------

        private void WriteInitialLog()
        {
            lock (_logLock)
            {
                try
                {
                    File.WriteAllText(_outputPath + ".targetsize.log",
                        $"Mode={_calc.Mode}\r\n" +
                        $"TargetSizeMB={_calc.TargetSizeMB}\r\n" +
                        $"DurationSeconds={_calc.DurationSeconds:F2}\r\n" +
                        $"VideoBitrateKbps={_calc.VideoBitrateKbps:F1}\r\n" +
                        $"AudioBitrateKbps={_calc.AudioBitrateKbps}\r\n" +
                        $"EstimatedSizeMB={_calc.EstimatedSizeMB:F2}\r\n" +
                        $"Warning={_calc.Warning} {_calc.Message}\r\n" +
                        $"Width={_width} Height={_height} FPS={_fps} Hz={_hz}\r\n");
                }
                catch
                {
                    // ログ書き込み失敗で出力自体を止めない
                }
            }
        }

        private void AppendLog(string line)
        {
            lock (_logLock)
            {
                try { File.AppendAllText(_outputPath + ".targetsize.log", line + "\r\n"); }
                catch { }
            }
        }

        /// <summary>stdin パイプ付き ffmpeg プロセスと、その stderr 末尾保持。</summary>
        private sealed class FfmpegProcess
        {
            private readonly Process _process;
            private readonly string _label;
            private readonly StringBuilder _stderr = new();
            private readonly object _stderrLock = new();

            public FfmpegProcess(Process process, string label)
            {
                _process = process;
                _label = label;
            }

            public Stream Stdin => _process.StandardInput.BaseStream;

            public void AddStderr(string line)
            {
                lock (_stderrLock)
                {
                    _stderr.AppendLine(line);
                    if (_stderr.Length > 16000) _stderr.Remove(0, _stderr.Length - 16000);
                }
            }

            public string StderrTail()
            {
                lock (_stderrLock) return _stderr.ToString();
            }

            public void CloseStdinAndWait(string label)
            {
                try { _process.StandardInput.Close(); } catch { }
                _process.WaitForExit();
                if (_process.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        $"ffmpeg ({label}) がエラーで終了しました (exit={_process.ExitCode})。\n{StderrTail()}");
                }
                _process.Dispose();
            }
        }
    }
}
