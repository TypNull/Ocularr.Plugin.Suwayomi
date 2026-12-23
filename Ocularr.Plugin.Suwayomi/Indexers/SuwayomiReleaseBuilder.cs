using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NzbDrone.Common.Extensions;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Qualities;
using NzbDrone.Core.Works;
using Ocularr.Plugin.Suwayomi.Api;

namespace Ocularr.Plugin.Suwayomi.Indexers
{
    public static class SuwayomiReleaseBuilder
    {
        public const string GuidPrefix = "Suwayomi-";

        private static readonly long DefaultPageSize = Quality.DefaultQualityDefinitions.Single(d => d.Quality == Quality.WebRipLQ).PreferredSize.Value.Megabytes();

        public static ReleaseInfo Build(SuwayomiManga manga, SuwayomiChapter chapter, SuwayomiSource source, string baseUrl, SuwayomiPageMeasurement measurement = null)
        {
            var language = IsoLanguages.Find(source.Lang)?.Language;

            return new ReleaseInfo
            {
                Guid = $"{GuidPrefix}{chapter.Id}",
                Title = BuildTitle(manga.Title, chapter.ChapterNumber, IsoLanguages.GetTag(language)?.ToUpperInvariant(), CleanTag(source.Name), chapter.Scanlator, measurement),
                DownloadUrl = $"{baseUrl.TrimEnd('/')}/api/v1/chapter/{chapter.Id}/download",
                InfoUrl = chapter.RealUrl.IsNotNullOrWhiteSpace() ? chapter.RealUrl : manga.RealUrl,
                PublishDate = chapter.UploadDate > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(chapter.UploadDate).UtcDateTime : DateTime.UtcNow,
                Size = measurement?.ChapterSize ?? EstimateSize(chapter.PageCount),
                DownloadProtocol = SuwayomiDownloadProtocol.Suwayomi,
                Languages = language == null ? new List<Language>() : new List<Language> { language }
            };
        }

        private static string BuildTitle(string mangaTitle, decimal chapterNumber, string languageTag, string sourceName, string scanlator, SuwayomiPageMeasurement measurement)
        {
            var number = chapterNumber.ToString("000.##", CultureInfo.InvariantCulture);
            var size = measurement == null ? string.Empty : $" {measurement.Width}x{measurement.Height}";
            var language = languageTag == null ? string.Empty : $" [{languageTag}]";
            var title = $"{mangaTitle} - c{number} (WebRip{size}){language} [{sourceName}]";
            const string prefix = "Uploaded by ";
            var name = scanlator?.TrimStart();

            if (name?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true)
            {
                var uploader = CleanTag(name[prefix.Length..]);

                return uploader.IsNullOrWhiteSpace() ? title : $"[{uploader} from {sourceName}] {title}";
            }

            var group = CleanTag(name);

            return group.IsNullOrWhiteSpace() ? title : $"{title} [{group}]";
        }

        private static long EstimateSize(int pageCount)
        {
            var pages = pageCount > 0 ? pageCount : SeriesWorks.DefaultPagesPerChapter;

            return pages * DefaultPageSize;
        }

        private static string CleanTag(string value)
        {
            return value?.Replace("[", string.Empty).Replace("]", string.Empty).Trim();
        }
    }
}
