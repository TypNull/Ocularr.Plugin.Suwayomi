using System;
using Ocularr.Plugin.Suwayomi.Api;

namespace Ocularr.Plugin.Suwayomi.Indexers
{
    public record SuwayomiSourceStatus(DateTime? LastSuccess = null, int ConsecutiveFailures = 0, DateTime? CooldownUntil = null, bool RateLimited = false, double AverageResponseMs = 0, string LastError = null);

    public class SuwayomiSourceHealth
    {
        private readonly object _gate = new();
        private SuwayomiSourceStatus _status = new();
        private long _searches;

        public SuwayomiSourceStatus Read(DateTime now)
        {
            lock (_gate)
            {
                return _status.CooldownUntil <= now ? _status with { CooldownUntil = null, RateLimited = false } : _status;
            }
        }

        public void Record(DateTime now, TimeSpan elapsed, SuwayomiException error)
        {
            lock (_gate)
            {
                _searches++;
                var average = _status.AverageResponseMs + ((elapsed.TotalMilliseconds - _status.AverageResponseMs) / _searches);

                if (error == null)
                {
                    _status = new SuwayomiSourceStatus(now, AverageResponseMs: average, LastError: _status.LastError);
                    return;
                }

                var failures = _status.ConsecutiveFailures + 1;
                var delay = error.RetryAfter ?? TimeSpan.FromSeconds(Math.Min(900, 30 * Math.Pow(2, Math.Min(failures - 1, 5))));
                _status = new SuwayomiSourceStatus(_status.LastSuccess, failures, now + delay, error.RetryAfter.HasValue, average, error.Message);
            }
        }
    }
}
