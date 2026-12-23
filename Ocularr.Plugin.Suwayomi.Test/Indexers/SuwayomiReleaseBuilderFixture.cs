using System;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Core.Languages;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Qualities;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Indexers;

namespace Ocularr.Plugin.Suwayomi.Test.Indexers
{
    [TestFixture]
    public class SuwayomiReleaseBuilderFixture : TestBase
    {
        private SuwayomiManga _manga;
        private SuwayomiSource _source;

        [SetUp]
        public void Setup()
        {
            _manga = new SuwayomiManga(12, "2499283573021220255", "Series Title", "https://mangadex.org/title/series");
            _source = new SuwayomiSource("2499283573021220255", "MangaDex", "MangaDex (EN)", "en", SuwayomiContentWarning.Mixed);
        }

        private static SuwayomiChapter Chapter(decimal number, long uploadDate = 1700000000000)
        {
            return new SuwayomiChapter(101, 12, $"Chapter {number}", number, null, uploadDate, 20, false, "https://mangadex.org/chapter/c101");
        }

        [Test]
        public void should_build_release()
        {
            var release = SuwayomiReleaseBuilder.Build(_manga, Chapter(1.5m), _source, "http://localhost:4567/");

            release.Guid.Should().Be("Suwayomi-101");
            release.Title.Should().Be("Series Title - c001.5 (WebRip) [EN] [MangaDex]");
            release.DownloadUrl.Should().Be("http://localhost:4567/api/v1/chapter/101/download");
            release.InfoUrl.Should().Be("https://mangadex.org/chapter/c101");
            release.PublishDate.Should().Be(DateTimeOffset.FromUnixTimeMilliseconds(1700000000000).UtcDateTime);
            release.DownloadProtocol.Should().Be(SuwayomiDownloadProtocol.Suwayomi);
            release.Languages.Should().Equal(Language.English);
        }

        [TestCase(1, "c001")]
        [TestCase(12, "c012")]
        [TestCase(105.5, "c105.5")]
        public void should_pad_chapter_number(decimal number, string expected)
        {
            SuwayomiReleaseBuilder.Build(_manga, Chapter(number), _source, "http://localhost:4567").Title.Should().Contain($" - {expected} ");
        }

        [Test]
        public void should_be_parsed_by_ocularr()
        {
            var title = SuwayomiReleaseBuilder.Build(_manga, Chapter(1.5m), _source, "http://localhost:4567").Title;

            var parsed = Parser.ParseTitle(title);

            parsed.Should().NotBeNull();
            parsed.SeriesTitle.CleanSeriesTitle().Should().Be(_manga.Title.CleanSeriesTitle());
            parsed.AbsoluteChapterNumbers.Should().Equal(1.5m);
            parsed.Languages.Should().Contain(Language.English);
            parsed.ReleaseGroup.Should().Be("MangaDex");
        }

        [TestCase("pt-BR", "[PT-BR]")]
        [TestCase("es-419", "[ES-MX]")]
        [TestCase("de", "[DE]")]
        public void should_tag_regional_language_parsed_by_ocularr(string lang, string tag)
        {
            _source = _source with { Lang = lang };

            var release = SuwayomiReleaseBuilder.Build(_manga, Chapter(3), _source, "http://localhost:4567");

            release.Title.Should().Contain($" {tag} ");
            Parser.ParseTitle(release.Title).Languages.Should().Equal(release.Languages);
        }

        [Test]
        public void should_leave_language_out_when_source_language_is_unknown()
        {
            _source = _source with { Lang = "all" };

            var release = SuwayomiReleaseBuilder.Build(_manga, Chapter(3), _source, "http://localhost:4567");

            release.Title.Should().Be("Series Title - c003 (WebRip) [MangaDex]");
            release.Languages.Should().BeEmpty();
        }

        [TestCase("Release Group", "(WebRip) [EN] [MangaDex] [Release Group]")]
        [TestCase("[Release] Group", "(WebRip) [EN] [MangaDex] [Release Group]")]
        [TestCase("Team Uploaded by Riko", "(WebRip) [EN] [MangaDex] [Team Uploaded by Riko]")]
        [TestCase("Uploaded by ", "(WebRip) [EN] [MangaDex]")]
        [TestCase(" ", "(WebRip) [EN] [MangaDex]")]
        [TestCase(null, "(WebRip) [EN] [MangaDex]")]
        public void should_name_source_and_scanlator_group(string scanlator, string tail)
        {
            var chapter = Chapter(3) with { Scanlator = scanlator };

            SuwayomiReleaseBuilder.Build(_manga, chapter, _source, "http://localhost:4567").Title.Should().Be($"Series Title - c003 {tail}");
        }

        [TestCase("MangaDex", "Riko", "Riko")]
        [TestCase("MangaDex", "Uploaded by Riko", "Riko from MangaDex")]
        [TestCase("MangaDex", "  uploaded by  Riko  ", "Riko from MangaDex")]
        [TestCase("Other", "Uploaded by Riko", "Riko from Other")]
        public void should_include_source_in_release_group_only_for_marked_uploaders(string sourceName, string scanlator, string expectedGroup)
        {
            var source = _source with { Name = sourceName };
            var chapter = Chapter(3) with { Scanlator = scanlator };
            var release = SuwayomiReleaseBuilder.Build(_manga, chapter, source, "http://localhost:4567");

            var parsed = Parser.ParseTitle(release.Title);

            release.Title.Should().Contain($"[EN] [{sourceName}]");
            parsed.SeriesTitle.CleanSeriesTitle().Should().Be(_manga.Title.CleanSeriesTitle());
            parsed.ReleaseGroup.Should().Be(expectedGroup);
        }

        [Test]
        public void should_add_page_size_to_source_tag()
        {
            var release = SuwayomiReleaseBuilder.Build(_manga, Chapter(3), _source, "http://localhost:4567", new SuwayomiPageMeasurement(1600, 2400, 12_600_000));

            release.Title.Should().Be("Series Title - c003 (WebRip 1600x2400) [EN] [MangaDex]");
            Parser.ParseTitle(release.Title).Quality.Quality.Should().Be(Quality.WebRipHQ);
            release.Size.Should().Be(12_600_000);
        }

        [TestCase(20, 4_194_300)]
        [TestCase(26, 5_452_590)]
        [TestCase(-1, 6_291_450)]
        [TestCase(0, 6_291_450)]
        public void should_estimate_size_from_page_count_without_measurement(int pageCount, long size)
        {
            var chapter = Chapter(3) with { PageCount = pageCount };

            SuwayomiReleaseBuilder.Build(_manga, chapter, _source, "http://localhost:4567").Size.Should().Be(size);
        }

        [Test]
        public void should_use_manga_url_when_chapter_has_none()
        {
            var chapter = Chapter(3) with { RealUrl = null };

            SuwayomiReleaseBuilder.Build(_manga, chapter, _source, "http://localhost:4567").InfoUrl.Should().Be("https://mangadex.org/title/series");
        }

        [Test]
        public void should_use_current_time_without_upload_date()
        {
            var release = SuwayomiReleaseBuilder.Build(_manga, Chapter(3, 0), _source, "http://localhost:4567");

            release.PublishDate.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        }
    }
}
