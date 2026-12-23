using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NzbDrone.Common.Cache;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Download.History;
using NzbDrone.Core.Messaging.Events;

namespace Ocularr.Plugin.Suwayomi.Download
{
    public interface ISuwayomiGrabRepository : IBasicRepository<DownloadHistory>
    {
        List<DownloadHistory> GetHistory(int downloadClientId);
    }

    public class SuwayomiGrabRepository : BasicRepository<DownloadHistory>, ISuwayomiGrabRepository
    {
        private readonly ICached<GrabSnapshot> _snapshots;

        public SuwayomiGrabRepository(IMainDatabase database, IEventAggregator eventAggregator, ICacheManager cacheManager)
            : base(database, eventAggregator)
        {
            _snapshots = cacheManager.GetCache<GrabSnapshot>(GetType(), "activeGrabs");
        }

        public List<DownloadHistory> GetHistory(int downloadClientId)
        {
            var snapshot = _snapshots.Get(downloadClientId.ToString(CultureInfo.InvariantCulture), () => new GrabSnapshot(), TimeSpan.FromMinutes(30));

            lock (snapshot)
            {
                var cursor = snapshot.Cursor;
                var activeIds = snapshot.ActiveIds;
                var changes = activeIds.Count == 0
                    ? Query(history => history.DownloadClientId == downloadClientId && history.Id > cursor && history.DownloadId != null && history.EventType != DownloadHistoryEventType.FileImported)
                    : Query(history => history.DownloadClientId == downloadClientId && (history.Id > cursor || activeIds.Contains(history.Id)) && history.DownloadId != null && history.EventType != DownloadHistoryEventType.FileImported);

                var active = SuwayomiGrabHistory.GetActiveGrabs(changes).ToList();
                snapshot.ActiveIds = active.Select(history => history.Id).ToList();
                snapshot.Cursor = changes.Aggregate(cursor, (latest, history) => Math.Max(latest, history.Id));

                return active;
            }
        }

        private sealed class GrabSnapshot
        {
            public int Cursor { get; set; }
            public List<int> ActiveIds { get; set; } = new();
        }
    }
}
