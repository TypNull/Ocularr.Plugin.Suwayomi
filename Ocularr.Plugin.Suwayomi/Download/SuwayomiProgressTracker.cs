using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace Ocularr.Plugin.Suwayomi.Download
{
    public interface ISuwayomiProgressTracker
    {
        TimeSpan? GetRemainingTime(int downloadClientId, string downloadId, long remainingSize, DateTime now);
        void Retain(int downloadClientId, IEnumerable<string> downloadIds);
    }

    public class SuwayomiProgressTracker : ISuwayomiProgressTracker
    {
        private readonly ConcurrentDictionary<(int DownloadClientId, string DownloadId), (DateTime Time, long RemainingSize)> _lastUpdates = new();

        public TimeSpan? GetRemainingTime(int downloadClientId, string downloadId, long remainingSize, DateTime now)
        {
            TimeSpan? remainingTime = null;

            if (_lastUpdates.TryGetValue((downloadClientId, downloadId), out var last))
            {
                var seconds = (now - last.Time).TotalSeconds;
                var downloaded = last.RemainingSize - remainingSize;

                if (seconds > 0 && downloaded > 0)
                {
                    remainingTime = TimeSpan.FromSeconds(remainingSize / (downloaded / seconds));
                }
            }

            _lastUpdates[(downloadClientId, downloadId)] = (now, remainingSize);

            return remainingTime;
        }

        public void Retain(int downloadClientId, IEnumerable<string> downloadIds)
        {
            var active = downloadIds.ToHashSet();

            foreach (var key in _lastUpdates.Keys.Where(k => k.DownloadClientId == downloadClientId && !active.Contains(k.DownloadId)))
            {
                _lastUpdates.TryRemove(key, out _);
            }
        }
    }
}
