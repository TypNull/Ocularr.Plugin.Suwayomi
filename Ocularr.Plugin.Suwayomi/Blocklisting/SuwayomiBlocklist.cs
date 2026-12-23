using NzbDrone.Core.Blocklisting;

namespace Ocularr.Plugin.Suwayomi.Blocklisting
{
    public class SuwayomiBlocklist : BaseBlocklist<SuwayomiDownloadProtocol>
    {
        public SuwayomiBlocklist(IBlocklistRepository blocklistRepository)
            : base(blocklistRepository)
        {
        }
    }
}
