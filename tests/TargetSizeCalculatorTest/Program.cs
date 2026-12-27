using YMM4TargetSizePlugin;

void Run(double targetMB, double durationSec, int audioKbps, double margin, int w, int h, string label)
{
    var r = TargetSizeCalculator.Calculate(targetMB, durationSec, audioKbps, margin, w, h);
    Console.WriteLine($"--- {label}");
    Console.WriteLine($"  input : target={targetMB}MB duration={durationSec}s audio={audioKbps}kbps margin={margin}% size={w}x{h}");
    Console.WriteLine($"  total : {r.TotalBitrateKbps:F1} kbps");
    Console.WriteLine($"  video : {r.VideoBitrateKbps:F1} kbps");
    Console.WriteLine($"  estim : {r.EstimatedSizeMB:F2} MB (target {targetMB} MB, fits={r.EstimatedSizeMB <= targetMB})");
    Console.WriteLine($"  warn  : {r.Warning} suggestedHeight={r.SuggestedHeight} msg={r.Message}");
    if (r.Warning != QualityWarning.Impossible && r.EstimatedSizeMB > targetMB)
    {
        Console.WriteLine("  FAIL: estimated size exceeds target!");
        Environment.ExitCode = 1;
    }
}

// 課題で指定されたケース
Run(100, 600, 128, 3, 1920, 1080, "600s / 100MB / 128kbps (10分, Discord等)");
Run(10, 60, 128, 3, 1920, 1080, "60s / 10MB / 128kbps (1分, Discord無料枠)");
Run(512, 1800, 192, 3, 1920, 1080, "1800s / 512MB / 192kbps (30分, X等)");
// 追加ケース
Run(10, 60, 128, 3, 1920, 1080, "60s / 10MB (プラグイン動作テスト用: 小容量)");
Run(100, 600, 128, 3, 1280, 720, "600s / 100MB / 720p");
Run(8, 3600, 128, 3, 1920, 1080, "3600s / 8MB (不可能に近いケース)");
Run(1, 600, 320, 3, 1920, 1080, "600s / 1MB / audio 320kbps (Impossibleケース)");

// EstimateSizeMB の往復チェック: 8000+128kbps, 600s
double est = TargetSizeCalculator.EstimateSizeMB(8128, 600);
Console.WriteLine($"--- EstimateSizeMB(8128kbps, 600s) = {est:F2} MB");

// ---- ビットレート指定モード (容量指定なし) のチェック ----
void Check(bool condition, string label)
{
    Console.WriteLine($"  {(condition ? "OK" : "FAIL")}: {label}");
    if (!condition) Environment.ExitCode = 1;
}

// 8000+128 kbps, 600s -> 8128*1000*600/8/1048576 = 581.36 MB
var br = TargetSizeCalculator.CalculateFromBitrate(8000, 600, 128, 1920, 1080);
Console.WriteLine("--- CalculateFromBitrate(8000kbps, 600s, audio 128kbps, 1080p)");
Console.WriteLine($"  mode={br.Mode} video={br.VideoBitrateKbps:F0} total={br.TotalBitrateKbps:F0} estim={br.EstimatedSizeMB:F2} MB warn={br.Warning}");
Check(br.Mode == OutputMode.Bitrate, "mode is Bitrate");
Check(Math.Abs(br.EstimatedSizeMB - 581.36) < 0.01, $"estimated 581.36 MB (got {br.EstimatedSizeMB:F2})");
Check(br.TargetSizeMB == 0, "no target size");
Check(br.Warning == QualityWarning.None, "8000kbps at 1080p is sufficient");

// 往復整合: 目標100MB/600s の逆算ビットレートをそのまま指定すると推定は約97MB (マージン3%分)
var target = TargetSizeCalculator.Calculate(100, 600, 128, 3, 1920, 1080);
var roundTrip = TargetSizeCalculator.CalculateFromBitrate(target.VideoBitrateKbps, 600, 128, 1920, 1080);
Console.WriteLine($"--- Round-trip: target 100MB -> video {target.VideoBitrateKbps:F1}kbps -> estimate {roundTrip.EstimatedSizeMB:F2} MB");
Check(Math.Abs(roundTrip.EstimatedSizeMB - target.EstimatedSizeMB) < 0.01,
    "round-trip estimate matches target-mode estimate");
Check(Math.Abs(roundTrip.EstimatedSizeMB - 97.0) < 0.1, "round-trip estimate approx 97 MB");

// 低ビットレート警告の再利用
var lowBr = TargetSizeCalculator.CalculateFromBitrate(1000, 600, 128, 1920, 1080);
Console.WriteLine($"--- CalculateFromBitrate(1000kbps, 1080p) warn={lowBr.Warning} suggested={lowBr.SuggestedHeight} msg={lowBr.Message}");
Check(lowBr.Warning == QualityWarning.Severe && lowBr.SuggestedHeight == 720,
    "1000kbps at 1080p warns Severe, suggests 720p");

// 不正値
var badBr = TargetSizeCalculator.CalculateFromBitrate(0, 600, 128, 1920, 1080);
Check(badBr.Warning == QualityWarning.Impossible, "video 0kbps is Impossible");

// 長さ不明でもエンコード可 (推定だけ出ない)
var noDur = TargetSizeCalculator.CalculateFromBitrate(8000, 0, 128, 1920, 1080);
Check(noDur.Warning != QualityWarning.Impossible && noDur.EstimatedSizeMB == 0,
    "unknown duration still encodable, estimate 0");

// 解像度別初期値
Console.WriteLine($"--- DefaultVideoBitrateKbps: 4K={TargetSizeCalculator.DefaultVideoBitrateKbps(3840, 2160)} " +
                  $"1080p={TargetSizeCalculator.DefaultVideoBitrateKbps(1920, 1080)} " +
                  $"720p={TargetSizeCalculator.DefaultVideoBitrateKbps(1280, 720)} " +
                  $"480p={TargetSizeCalculator.DefaultVideoBitrateKbps(854, 480)} " +
                  $"unknown={TargetSizeCalculator.DefaultVideoBitrateKbps(0, 0)}");
Check(TargetSizeCalculator.DefaultVideoBitrateKbps(1920, 1080) == 12000, "1080p default 12000");
Check(TargetSizeCalculator.DefaultVideoBitrateKbps(1280, 720) == 6000, "720p default 6000");
Check(TargetSizeCalculator.DefaultVideoBitrateKbps(0, 0) == 8000, "unknown default 8000");

// ---- エンコーダ選択のチェック ----
void CheckEncoder(string label, string encodersOutput, string? expected)
{
    var names = EncoderSelection.ParseEncoderNames(encodersOutput);
    string? chosen = EncoderSelection.ChooseEncoder(names);
    Console.WriteLine($"--- EncoderSelection: {label}");
    Console.WriteLine($"  parsed={string.Join(",", names.Order())}");
    Console.WriteLine($"  chosen={chosen ?? "(none)"} expected={expected ?? "(none)"}");
    if (chosen != expected)
    {
        Console.WriteLine("  FAIL: encoder choice mismatch!");
        Environment.ExitCode = 1;
    }
    if (chosen != null)
        Console.WriteLine($"  args(3543k)={EncoderSelection.BuildEncoderArguments(chosen, 3543)}");
}

// YMM4同梱ffmpeg相当: libx264/libx265無し、libopenh264 + amf あり
CheckEncoder("bundled ffmpeg (no libx264, has libopenh264+amf)", """
Encoders:
 V..... = Video
 A..... = Audio
 S..... = Subtitle
 .D.... = Draw horizontal band
 ------
 V....D libopenh264          libopenh264 H.264 / AVC / MPEG-4 AVC / MPEG-4 part 10 (codec h264)
 V....D h264_amf             AMD AMF H.264 Encoder (codec h264)
 V....D libaom-av1           libaom AV1 (codec av1)
 V....D libsvtav1            SVT-AV1 (codec av1)
 V....D libvpx-vp9           libvpx VP9 (codec vp9)
 A....D aac                  AAC (Advanced Audio Coding)
""", "libopenh264");

// フル版ffmpeg相当: libx264 が最優先
CheckEncoder("full ffmpeg (has libx264)", """
 ------
 V....D libx264              libx264 H.264 / AVC / MPEG-4 AVC / MPEG-4 part 10 (codec h264)
 V....D libx264rgb           libx264 H.264 RGB (codec h264)
 V....D h264_nvenc           NVIDIA NVENC H.264 encoder (codec h264)
 A....D aac                  AAC (Advanced Audio Coding)
""", "libx264");

// GPUのみ
CheckEncoder("amf only", """
 ------
 V....D h264_amf             AMD AMF H.264 Encoder (codec h264)
 A....D aac                  AAC (Advanced Audio Coding)
""", "h264_amf");

// 対応エンコーダ無し
CheckEncoder("none", """
 ------
 V....D libvpx-vp9           libvpx VP9 (codec vp9)
 A....D aac                  AAC (Advanced Audio Coding)
""", null);

// ---- エンコーダ選択モード (自動 / GPU優先 / ソフトウェアのみ) のチェック ----
void CheckEncoderMode(string label, string[] available, EncoderPreference preference, string? expected)
{
    string? chosen = EncoderSelection.ChooseEncoder(
        new HashSet<string>(available), preference);
    Console.WriteLine($"--- EncoderSelection[{preference}]: {label}");
    Console.WriteLine($"  available={string.Join(",", available)} chosen={chosen ?? "(none)"} expected={expected ?? "(none)"}");
    Check(chosen == expected, $"{preference}: {label}");
}

// 自動 (画質優先): libx264 が GPU より先、同梱ffmpeg相当では libopenh264 が amf より先
CheckEncoderMode("libx264+nvenc -> libx264",
    new[] { "libx264", "h264_nvenc" }, EncoderPreference.Auto, "libx264");
CheckEncoderMode("libopenh264+amf -> libopenh264",
    new[] { "libopenh264", "h264_amf" }, EncoderPreference.Auto, "libopenh264");
CheckEncoderMode("amf only -> amf",
    new[] { "h264_amf" }, EncoderPreference.Auto, "h264_amf");

// GPU優先: NVENC > AMF > QSV > ソフトウェア
CheckEncoderMode("nvenc+amf+qsv+libx264 -> nvenc",
    new[] { "h264_qsv", "h264_amf", "h264_nvenc", "libx264" }, EncoderPreference.GpuFirst, "h264_nvenc");
CheckEncoderMode("amf+libx264 -> amf (AMD機)",
    new[] { "libx264", "libopenh264", "h264_amf" }, EncoderPreference.GpuFirst, "h264_amf");
CheckEncoderMode("qsv+libopenh264 -> qsv",
    new[] { "libopenh264", "h264_qsv" }, EncoderPreference.GpuFirst, "h264_qsv");
CheckEncoderMode("GPU無し -> libx264へフォールバック",
    new[] { "libopenh264", "libx264" }, EncoderPreference.GpuFirst, "libx264");
CheckEncoderMode("何も無し -> null",
    Array.Empty<string>(), EncoderPreference.GpuFirst, null);

// ソフトウェアのみ: GPUがあっても使わない
CheckEncoderMode("amf+libopenh264 -> libopenh264",
    new[] { "h264_amf", "libopenh264" }, EncoderPreference.SoftwareOnly, "libopenh264");
CheckEncoderMode("nvenc+libx264 -> libx264",
    new[] { "h264_nvenc", "libx264" }, EncoderPreference.SoftwareOnly, "libx264");
CheckEncoderMode("GPUのみ -> null",
    new[] { "h264_amf", "h264_nvenc", "h264_qsv" }, EncoderPreference.SoftwareOnly, null);

// 順位とハードウェア判定
Check(EncoderSelection.PreferenceRank("h264_nvenc", EncoderPreference.GpuFirst) == 0,
    "nvenc is rank 0 in GpuFirst");
Check(EncoderSelection.PreferenceRank("h264_amf", EncoderPreference.SoftwareOnly) == int.MaxValue,
    "amf is unranked in SoftwareOnly");
Check(EncoderSelection.PreferenceRank("libx264") == 0, "libx264 is rank 0 in Auto (default)");
Check(EncoderSelection.IsHardwareEncoder("h264_amf") &&
      EncoderSelection.IsHardwareEncoder("h264_nvenc") &&
      EncoderSelection.IsHardwareEncoder("h264_qsv") &&
      !EncoderSelection.IsHardwareEncoder("libx264") &&
      !EncoderSelection.IsHardwareEncoder("libopenh264"),
    "IsHardwareEncoder classification");

Console.WriteLine("Done.");
