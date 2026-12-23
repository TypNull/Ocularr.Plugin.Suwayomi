using System;
using System.Linq;
using NzbDrone.Common.Exceptions;

namespace Ocularr.Plugin.Suwayomi.Api
{
    public class SuwayomiException : NzbDroneException
    {
        public SuwayomiException(string message, params object[] args)
            : base(message, args)
        {
        }

        public SuwayomiException(string message)
            : base(message)
        {
        }

        public SuwayomiException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }

        public SuwayomiException(string message, Exception innerException)
            : base(message, innerException)
        {
        }

        public TimeSpan? RetryAfter { get; init; }
        public bool MissingChapter { get; init; }

        public static SuwayomiException GraphError(string message)
        {
            var detail = message?.Split('\r', '\n').First().Trim() ?? string.Empty;
            var limited = detail.Contains("HTTP 429", StringComparison.OrdinalIgnoreCase) || detail.Contains("Too Many Requests", StringComparison.OrdinalIgnoreCase);

            return new SuwayomiException("Suwayomi returned an error: {0}", detail)
            {
                RetryAfter = limited ? TimeSpan.FromMinutes(1) : null,
                MissingChapter = detail.EndsWith("chapter was null", StringComparison.OrdinalIgnoreCase) || detail.EndsWith("chapter not found", StringComparison.OrdinalIgnoreCase)
            };
        }
    }
}
