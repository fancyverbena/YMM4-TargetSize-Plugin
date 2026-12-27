// EncoderSelection.cs
// ffmpeg の利用可能エンコーダ一覧から H.264 エンコーダを選ぶ純関数群。
// YMM4 / ffmpeg プロセスに依存しないので単体テストできる。
//
// 背景 (2026-12-18 実機確認):
//   YMM4 同梱 ffmpeg (Resources\bin\x64\ffmpeg\ffmpeg.exe) は
//   --disable-libx264 --disable-libx265 でビルドされており、libx264 が無い。
//   代わりに libopenh264 / h264_amf 等が入っている。
//   そのため決め打ちせず、ffmpeg -encoders を調べて使えるものを選ぶ。
//
// エンコーダ選択モード (v1.2.0):
//   自動 (既定・画質優先) / GPU優先 (高速) / ソフトウェアのみ の3モード。
//   ただし -encoders に載っていることは「そのPCで実際に動く」保証にならない
//   (例: NVIDIA GPU の無いPCでも h264_nvenc は一覧に出るが実行時に失敗する)。
//   そのためハードウェアエンコーダは FfmpegEncoder 側で事前に小さなテスト
//   エンコードを行い、実際に成功したものだけを候補にする。
namespace YMM4TargetSizePlugin
{
    /// <summary>映像エンコーダの選択モード。設定画面で選ぶ。</summary>
    public enum EncoderPreference
    {
        Auto = 0,         // 自動 (画質優先): libx264 > libopenh264 > GPU
        GpuFirst = 1,     // GPU優先 (高速): NVENC > AMF > QSV > ソフトウェア
        SoftwareOnly = 2, // ソフトウェアのみ: libx264 > libopenh264
    }

    internal static class EncoderSelection
    {
        /// <summary>自動モード (画質優先) の MP4 向け H.264 エンコーダ優先順位。</summary>
        public static readonly string[] PreferredEncoders =
        {
            "libx264",      // 画質・ビットレート追従が最も良い
            "libopenh264",  // YMM4 同梱 ffmpeg に入っているソフトウェアエンコーダ
            "h264_amf",     // AMD GPU
            "h264_nvenc",   // NVIDIA GPU
            "h264_qsv",     // Intel GPU
        };

        /// <summary>GPU優先モード (高速) の優先順位。GPUが使えなければソフトウェアへ落ちる。</summary>
        public static readonly string[] GpuPreferredEncoders =
        {
            "h264_nvenc",   // NVIDIA GPU
            "h264_amf",     // AMD GPU
            "h264_qsv",     // Intel GPU
            "libx264",
            "libopenh264",
        };

        /// <summary>ソフトウェアのみモードの優先順位。</summary>
        public static readonly string[] SoftwareEncoders =
        {
            "libx264",
            "libopenh264",
        };

        /// <summary>選択モードに応じた優先順位表を返す。</summary>
        public static string[] PreferenceOrder(EncoderPreference preference) => preference switch
        {
            EncoderPreference.GpuFirst => GpuPreferredEncoders,
            EncoderPreference.SoftwareOnly => SoftwareEncoders,
            _ => PreferredEncoders,
        };

        /// <summary>GPU (ハードウェア) エンコーダかどうか。事前テストが必要なのはこちら。</summary>
        public static bool IsHardwareEncoder(string encoder) =>
            encoder is "h264_nvenc" or "h264_amf" or "h264_qsv";

        /// <summary>
        /// `ffmpeg -hide_banner -encoders` の出力からエンコーダ名の集合を取り出す。
        /// 出力形式は「 V....D libx264   libx264 H.264 ...」のような行の集まり。
        /// </summary>
        public static HashSet<string> ParseEncoderNames(string encodersOutput)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(encodersOutput)) return names;
            foreach (string rawLine in encodersOutput.Split('\n'))
            {
                string line = rawLine.Trim();
                if (line.Length == 0) continue;
                string[] parts = line.Split(
                    new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                // 1列目は6文字のフラグ (例: V....D / A....D / S.....)。
                // 見出し行 ("V..... = Video") は2列目が "=" になるので名前判定で弾く。
                if (parts[0].Length != 6) continue;
                if (parts[0][0] is not ('V' or 'A' or 'S')) continue;
                string name = parts[1];
                if (IsEncoderName(name)) names.Add(name);
            }
            return names;
        }

        private static bool IsEncoderName(string name)
        {
            if (name.Length == 0) return false;
            foreach (char c in name)
            {
                if (!(char.IsAsciiLetterOrDigit(c) || c == '_' || c == '-')) return false;
            }
            return true;
        }

        /// <summary>利用可能な中から自動モードの優先順位で1つ選ぶ。無ければ null。</summary>
        public static string? ChooseEncoder(IReadOnlyCollection<string> available) =>
            ChooseEncoder(available, EncoderPreference.Auto);

        /// <summary>
        /// 利用可能な中から選択モードの優先順位で1つ選ぶ。無ければ null。
        /// 注意: ここでの「利用可能」は -encoders 一覧にあるという意味で、
        /// ハードウェアエンコーダが実際に動くかは別途事前テストで確認する。
        /// </summary>
        public static string? ChooseEncoder(
            IReadOnlyCollection<string> available, EncoderPreference preference)
        {
            foreach (string preferred in PreferenceOrder(preference))
            {
                if (available.Contains(preferred)) return preferred;
            }
            return null;
        }

        /// <summary>自動モードでの優先順位の順位 (小さいほど優先)。対象外は int.MaxValue。</summary>
        public static int PreferenceRank(string encoder) =>
            PreferenceRank(encoder, EncoderPreference.Auto);

        /// <summary>選択モードでの優先順位の順位 (小さいほど優先)。対象外は int.MaxValue。</summary>
        public static int PreferenceRank(string encoder, EncoderPreference preference)
        {
            int index = Array.IndexOf(PreferenceOrder(preference), encoder);
            return index >= 0 ? index : int.MaxValue;
        }

        /// <summary>
        /// エンコーダ別の引数断片 ("-c:v ... -pix_fmt yuv420p") を組み立てる。
        /// 初回エンコードと超過時リトライの両方で使う。
        /// </summary>
        public static string BuildEncoderArguments(string encoder, int kbps)
        {
            int k = Math.Max(10, kbps);
            // maxrate は平均ビットレートの2倍まで許す。
            // 実機確認 (2026-12-18): maxrate = 平均と同値だと、静止画中心の
            // ゆっくり動画ではエンコーダがビットを使い切れず、目標125MBに対して
            // 実容量86MB (68.8%) と大幅に下振れした。複雑な場面で使える余地を
            // 残しつつ、平均は -b:v で縛る。超過した場合はリトライで下げる。
            int maxrate = k * 2;
            return encoder switch
            {
                "libx264" =>
                    $"-c:v libx264 -preset medium -b:v {k}k -maxrate {maxrate}k -bufsize {maxrate * 2}k -pix_fmt yuv420p",
                // libopenh264: 公式ドキュメントで効くグローバルオプションは b / g / maxrate。
                // bufsize は効く根拠が無いので付けない。既定の rc_mode は画質モード
                // (RC_QUALITY_MODE) でビットレートを守らないため、bitrate モードを明示する
                // (FFmpeg libavcodec/libopenh264enc.c の rc_mode オプションで確認)。
                "libopenh264" =>
                    $"-c:v libopenh264 -rc_mode bitrate -b:v {k}k -maxrate {maxrate}k -pix_fmt yuv420p",
                "h264_amf" =>
                    $"-c:v h264_amf -rc vbr_peak -b:v {k}k -maxrate {maxrate}k -pix_fmt yuv420p",
                "h264_nvenc" =>
                    $"-c:v h264_nvenc -preset p5 -rc vbr -b:v {k}k -maxrate {maxrate}k -bufsize {maxrate * 2}k -pix_fmt yuv420p",
                "h264_qsv" =>
                    $"-c:v h264_qsv -b:v {k}k -maxrate {maxrate}k -bufsize {maxrate * 2}k -pix_fmt yuv420p",
                _ => throw new ArgumentOutOfRangeException(
                    nameof(encoder), encoder, "未対応の映像エンコーダです。"),
            };
        }
    }
}
