using NzbDrone.Core.Indexers;

namespace Ocularr.Plugin.Suwayomi
{
    public class SuwayomiDownloadProtocol : IDownloadProtocol
    {
        public static readonly DownloadProtocol Suwayomi = new("Suwayomi");

        public DownloadProtocol Protocol => Suwayomi;

        public DownloadProtocolKind Kind => DownloadProtocolKind.Bridge;
    }
}
