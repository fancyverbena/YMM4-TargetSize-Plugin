// SizeEstimatorToolPlugin.cs
// YMM4 標準出力の前に容量を確認するための「容量計算ツール」。
// 動画出力プラグイン (TargetSizeVideoFileWriterPlugin) とは別クラスとして
// 同じアセンブリに入れる。YMM4 のツールメニューから開く想定。
//
// 確認済み API (公式 YMM4 v4.58.0.0 の YukkuriMovieMaker.Plugin.dll メタデータ):
//   namespace : YukkuriMovieMaker.Plugin
//   interface : IToolPlugin : IPlugin
//   members   : string Name { get; }              (IPlugin)
//               Type ViewModelType { get; }
//               Type ViewType { get; }
//               bool AllowMultipleInstances { get; }  (既定実装あり)
//               string DefaultGroupName { get; }      (既定実装あり)
//               int DefaultOrder { get; }             (既定実装あり)
//   IPlugin.Details / Updater にも既定実装がある。
using YukkuriMovieMaker.Plugin;

namespace YMM4TargetSizePlugin
{
    public class SizeEstimatorToolPlugin : IToolPlugin
    {
        public string Name => "容量計算ツール";

        public PluginDetailsAttribute Details => new() { AuthorName = "fancyverbena" };

        public Type ViewModelType => typeof(SizeEstimatorToolViewModel);

        public Type ViewType => typeof(SizeEstimatorToolView);
    }
}
