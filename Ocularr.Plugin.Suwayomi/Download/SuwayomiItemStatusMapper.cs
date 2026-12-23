using System;
using NzbDrone.Core.Download;
using Ocularr.Plugin.Suwayomi.Api;

namespace Ocularr.Plugin.Suwayomi.Download
{
    public static class SuwayomiItemStatusMapper
    {
        public static DownloadItemStatus Map(SuwayomiDownloaderState downloaderState, SuwayomiDownloadState state)
        {
            if (state == SuwayomiDownloadState.Error)
            {
                return DownloadItemStatus.Failed;
            }

            if (downloaderState == SuwayomiDownloaderState.Stopped)
            {
                return DownloadItemStatus.Paused;
            }

            return state == SuwayomiDownloadState.Queued ? DownloadItemStatus.Queued : DownloadItemStatus.Downloading;
        }

        public static void ApplyProgress(DownloadClientItem item, long totalSize, decimal progress)
        {
            if (totalSize <= 0)
            {
                return;
            }

            item.TotalSize = totalSize;
            item.RemainingSize = (long)(totalSize * (1 - Math.Clamp(progress, 0, 1)));
        }
    }
}
