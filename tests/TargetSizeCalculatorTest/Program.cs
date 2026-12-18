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
Run(25, 60, 128, 3, 1920, 1080, "60s / 25MB / 128kbps (1分, Discord無料枠)");
Run(512, 1800, 192, 3, 1920, 1080, "1800s / 512MB / 192kbps (30分, X等)");
// 追加ケース
Run(10, 60, 128, 3, 1920, 1080, "60s / 10MB (プラグイン動作テスト用: 小容量)");
Run(100, 600, 128, 3, 1280, 720, "600s / 100MB / 720p");
Run(8, 3600, 128, 3, 1920, 1080, "3600s / 8MB (不可能に近いケース)");
Run(1, 600, 320, 3, 1920, 1080, "600s / 1MB / audio 320kbps (Impossibleケース)");

// EstimateSizeMB の往復チェック: 8000+128kbps, 600s
double est = TargetSizeCalculator.EstimateSizeMB(8128, 600);
Console.WriteLine($"--- EstimateSizeMB(8128kbps, 600s) = {est:F2} MB");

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

Console.WriteLine("Done.");
