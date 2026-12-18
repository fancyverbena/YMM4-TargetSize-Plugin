// EncoderSelection.cs
// ffmpeg の利用可能エンコーダ一覧から H.264 エンコーダを選ぶ純関数群。
// YMM4 / ffmpeg プロセスに依存しないので単体テストできる。
//
// 背景 (2026-12-18 実機確認):
//   YMM4 同梱 ffmpeg (Resources\bin\x64\ffmpeg\ffmpeg.exe) は
//   --disable-libx264 --disable-libx265 でビルドされており、libx264 が無い。
//   代わりに libopenh264 / h264_amf 等が入っている。
//   そのため決め打ちせず、ffmpeg -encoders を調べて使えるものを選ぶ。
namespace YMM4TargetSizePlugin
{
    internal static class EncoderSelection
    {
        /// <summary>MP4 向け H.264 エンコーダの優先順位。</summary>
        public static readonly string[] PreferredEncoders =
        {
            "libx264",      // 画質・ビットレート追従が最も良い
            "libopenh264",  // YMM4 同梱 ffmpeg に入っているソフトウェアエンコーダ
            "h264_amf",     // AMD GPU
            "h264_nvenc",   // NVIDIA GPU
            "h264_qsv",     // Intel GPU
        };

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

        /// <summary>利用可能な中から優先順位で1つ選ぶ。無ければ null。</summary>
        public static string? ChooseEncoder(IReadOnlyCollection<string> available)
        {
            foreach (string preferred in PreferredEncoders)
            {
                if (available.Contains(preferred)) return preferred;
            }
            return null;
        }

        /// <summary>優先順位の順位 (小さいほど優先)。対象外は int.MaxValue。</summary>
        public static int PreferenceRank(string encoder)
        {
            int index = Array.IndexOf(PreferredEncoders, encoder);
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
