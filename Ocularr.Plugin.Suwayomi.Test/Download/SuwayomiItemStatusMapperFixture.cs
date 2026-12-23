using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Download;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Download;

namespace Ocularr.Plugin.Suwayomi.Test.Download
{
    [TestFixture]
    public class SuwayomiItemStatusMapperFixture : TestBase
    {
        [TestCase(SuwayomiDownloaderState.Started, SuwayomiDownloadState.Queued, DownloadItemStatus.Queued)]
        [TestCase(SuwayomiDownloaderState.Started, SuwayomiDownloadState.Downloading, DownloadItemStatus.Downloading)]
        [TestCase(SuwayomiDownloaderState.Started, SuwayomiDownloadState.Finished, DownloadItemStatus.Downloading)]
        [TestCase(SuwayomiDownloaderState.Started, SuwayomiDownloadState.Error, DownloadItemStatus.Failed)]
        [TestCase(SuwayomiDownloaderState.Stopped, SuwayomiDownloadState.Queued, DownloadItemStatus.Paused)]
        [TestCase(SuwayomiDownloaderState.Stopped, SuwayomiDownloadState.Downloading, DownloadItemStatus.Paused)]
        [TestCase(SuwayomiDownloaderState.Stopped, SuwayomiDownloadState.Error, DownloadItemStatus.Failed)]
        public void should_map_queue_state(SuwayomiDownloaderState downloaderState, SuwayomiDownloadState state, DownloadItemStatus expected)
        {
            SuwayomiItemStatusMapper.Map(downloaderState, state).Should().Be(expected);
        }

        [TestCase(0, 10_000_000)]
        [TestCase(0.25, 7_500_000)]
        [TestCase(1, 0)]
        public void should_apply_progress_to_sizes(decimal progress, long remaining)
        {
            var item = new DownloadClientItem();

            SuwayomiItemStatusMapper.ApplyProgress(item, 10_000_000, progress);

            item.TotalSize.Should().Be(10_000_000);
            item.RemainingSize.Should().Be(remaining);
        }

        [Test]
        public void should_leave_sizes_unknown_without_total_size()
        {
            var item = new DownloadClientItem();

            SuwayomiItemStatusMapper.ApplyProgress(item, 0, 0.5m);

            item.TotalSize.Should().Be(0);
            item.RemainingSize.Should().Be(0);
        }
    }
}
