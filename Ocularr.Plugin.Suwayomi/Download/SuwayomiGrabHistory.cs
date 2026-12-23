using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NzbDrone.Core.Download.History;

namespace Ocularr.Plugin.Suwayomi.Download
{
    public static class SuwayomiGrabHistory
    {
        public static IEnumerable<DownloadHistory> GetActiveGrabs(List<DownloadHistory> history)
        {
            return history.Where(h => h.DownloadId != null && h.EventType != DownloadHistoryEventType.FileImported)
                          .GroupBy(h => h.DownloadId)
                          .Select(g => g.OrderBy(h => h.Date).ThenBy(h => h.Id).Last())
                          .Where(h => h.EventType == DownloadHistoryEventType.DownloadGrabbed);
        }

        public static int? GetChapterId(string downloadId)
        {
            var separator = downloadId?.LastIndexOf('_') ?? -1;

            if (separator < 0 || !int.TryParse(downloadId.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var chapterId))
            {
                return null;
            }

            return chapterId;
        }
    }
}
