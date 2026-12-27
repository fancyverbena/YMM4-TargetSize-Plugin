// TargetSizeSettings.cs
// 出力設定画面 (GetVideoConfigView) と VideoFileWriter の間で設定を受け渡すための共有オブジェクト。
//
// TODO(要検証): YMM4 が GetVideoConfigView と CreateVideoFileWriter を
// 「同じプラグインインスタンス」に対して「設定画面 → ライター生成」の順で呼ぶことは
// 公式サンプルからは読み取れない。サンプル (SampleVideoFileWriterPlugin) は
// 両メソッドを持つことだけを示している。
// もし別インスタンス/別順序だった場合、この共有方式ではなく
// 設定をファイルに保存して読み直す方式に切り替える必要がある。
// Windows + Visual Studio の IntelliSense / 実機デバッグで要確認。
namespace YMM4TargetSizePlugin
{
    public sealed class TargetSizeSettings
    {
        /// <summary>プロセス内で共有される現在の設定。</summary>
        public static TargetSizeSettings Current { get; } = new TargetSizeSettings();

        /// <summary>出力モード。既定は目標容量指定。</summary>
        public OutputMode Mode { get; set; } = OutputMode.TargetSize;

        /// <summary>目標容量 (MB)。プリセット例: 10 (Discord無料) / 50 (Nitro Basic) / 512 (X)</summary>
        public double TargetSizeMB { get; set; } = 100;

        /// <summary>
        /// ビットレート指定モードの映像ビットレート (kbps)。
        /// 0 = 未設定。設定画面が解像度に応じた初期値
        /// (TargetSizeCalculator.DefaultVideoBitrateKbps) で埋める。
        /// </summary>
        public int VideoBitrateKbps { get; set; } = 0;

        /// <summary>音声ビットレート (kbps)</summary>
        public int AudioBitrateKbps { get; set; } = 128;

        /// <summary>コンテナ多重化などの誤差を吸収するマージン (%)</summary>
        public double MarginPercent { get; set; } = 3;

        /// <summary>
        /// 映像エンコーダの選択モード。既定は自動 (画質優先)。
        /// GPU優先にすると NVENC / AMF / QSV を先に試し、使えなければ
        /// ソフトウェアエンコーダへ自動でフォールバックする。
        /// </summary>
        public EncoderPreference EncoderPreference { get; set; } = EncoderPreference.Auto;

        /// <summary>ffmpeg.exe のパス。空なら候補を自動探索する。</summary>
        public string FfmpegPath { get; set; } = "";

        // ---- GetVideoConfigView から CreateVideoFileWriter へ渡す動画情報 ----
        // GetVideoConfigView には length (フレーム数) が渡されるが、
        // CreateVideoFileWriter には渡されないため、ここに保持する。
        public int LengthFrames { get; set; }
        public string ProjectName { get; set; } = "";
    }
}
