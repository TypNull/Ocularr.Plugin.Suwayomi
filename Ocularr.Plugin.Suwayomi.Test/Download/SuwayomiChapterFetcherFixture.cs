using System.IO;
using System.IO.Compression;
using System.Text;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Download;

namespace Ocularr.Plugin.Suwayomi.Test.Download
{
    [TestFixture]
    public class SuwayomiChapterFetcherFixture : TestBase<SuwayomiChapterFetcher>
    {
        private SuwayomiPluginSettings _settings;
        private string _folder;
        private string _partialPath;
        private string _finalPath;

        [SetUp]
        public void Setup()
        {
            _settings = new SuwayomiPluginSettings();
            _folder = @"C:\Downloads\Suwayomi".AsOsAgnostic();
            _finalPath = Path.Combine(_folder, "Series Title - c001 (WebRip) [Suwayomi].cbz");
            _partialPath = _finalPath + ".partial";

            var archivePath = GetTempFilePath();

            using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
            {
                using var page = archive.CreateEntry("001.jpg").Open();
                page.WriteByte(1);
            }

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.OpenReadStream(It.IsAny<string>()))
                  .Returns(() => File.OpenRead(archivePath));

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.OpenWriteStream(It.IsAny<string>()))
                  .Returns(() => File.Create(GetTempFilePath()));
        }

        [Test]
        public void should_write_archive_to_partial_file_then_move_it()
        {
            var path = Subject.Fetch(101, "Series Title - c001 (WebRip) [Suwayomi]", _folder, _settings);

            path.Should().Be(_finalPath);

            Mocker.GetMock<IDiskProvider>().Verify(s => s.EnsureFolder(_folder), Times.Once());
            Mocker.GetMock<ISuwayomiProxy>().Verify(s => s.DownloadChapterArchive(101, It.IsAny<Stream>(), _settings), Times.Once());
            Mocker.GetMock<IDiskProvider>().Verify(s => s.MoveFile(_partialPath, _finalPath, true), Times.Once());
        }

        [Test]
        public void should_not_fetch_again_when_archive_exists()
        {
            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FileExists(_finalPath))
                  .Returns(true);

            Subject.Fetch(101, "Series Title - c001 (WebRip) [Suwayomi]", _folder, _settings).Should().Be(_finalPath);

            Mocker.GetMock<ISuwayomiProxy>().Verify(s => s.DownloadChapterArchive(It.IsAny<int>(), It.IsAny<Stream>(), It.IsAny<SuwayomiPluginSettings>()), Times.Never());
        }

        [Test]
        public void should_replace_corrupt_cached_archive()
        {
            var corrupt = GetTempFilePath();
            File.WriteAllText(corrupt, "not a zip");
            Mocker.GetMock<IDiskProvider>().Setup(s => s.FileExists(_finalPath)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(s => s.OpenReadStream(_finalPath)).Returns(() => File.OpenRead(corrupt));

            Subject.Fetch(101, "Series Title - c001 (WebRip) [Suwayomi]", _folder, _settings);

            Mocker.GetMock<IDiskProvider>().Verify(s => s.MoveFile(_partialPath, _finalPath, true), Times.Once());
        }

        [TestCase(true)]
        [TestCase(false)]
        public void should_not_publish_invalid_or_pageless_archive(bool corrupt)
        {
            var invalid = GetTempFilePath();

            if (corrupt)
            {
                File.WriteAllText(invalid, "<html>Login</html>");
            }
            else
            {
                using var archive = ZipFile.Open(invalid, ZipArchiveMode.Create);
                archive.CreateEntry("ComicInfo.xml");
            }

            Mocker.GetMock<IDiskProvider>().Setup(s => s.OpenReadStream(_partialPath)).Returns(() => File.OpenRead(invalid));
            Assert.Throws<SuwayomiException>(() => Subject.Fetch(101, "Series Title - c001 (WebRip) [Suwayomi]", _folder, _settings));
            Mocker.GetMock<IDiskProvider>().Verify(s => s.DeleteFile(_partialPath), Times.Once());
            Mocker.GetMock<IDiskProvider>().Verify(s => s.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }

        [Test]
        public void should_shorten_series_title_in_long_file_name()
        {
            var path = Subject.Fetch(101, new string('S', 300) + " - c001 (WebRip) [EN] [Suwayomi]", _folder, _settings);

            var name = Path.GetFileName(path);

            name.Length.Should().BeLessThanOrEqualTo(204);
            name.Should().EndWith(" - c001 (WebRip) [EN] [Suwayomi].cbz").And.StartWith("SSS");
        }

        [Test]
        public void should_shorten_file_name_with_long_group()
        {
            var path = Subject.Fetch(101, "Series Title - c001 (WebRip) [EN] [MangaDex] [" + new string('G', 300) + "]", _folder, _settings);

            Path.GetFileName(path).Should().HaveLength(204).And.StartWith("Series Title - c001 (WebRip) [EN] [MangaDex] [GGG").And.EndWith(".cbz");
        }

        [Test]
        public void should_shorten_file_name_by_bytes()
        {
            var path = Subject.Fetch(101, new string('漫', 100) + " - c001 (WebRip) [JA] [MangaDex]", _folder, _settings);

            var name = Path.GetFileNameWithoutExtension(path);

            Encoding.UTF8.GetByteCount(name).Should().BeLessThanOrEqualTo(200);
            name.Should().StartWith("漫").And.EndWith(" - c001 (WebRip) [JA] [MangaDex]");
        }

        [Test]
        public void should_keep_chapter_number_when_group_contains_separator()
        {
            var path = Subject.Fetch(101, new string('S', 300) + " - c001 (WebRip) [EN] [MangaDex] [Group - comics]", _folder, _settings);

            Path.GetFileName(path).Should().EndWith(" - c001 (WebRip) [EN] [MangaDex] [Group - comics].cbz").And.StartWith("SSS");
        }

        [Test]
        public void should_clean_file_name()
        {
            var path = Subject.Fetch(101, "Series/Title?", _folder, _settings);

            Path.GetFileName(path).Should().Be("Series+Title!.cbz");
        }

        [Test]
        public void should_delete_partial_file_when_fetch_fails()
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.DownloadChapterArchive(101, It.IsAny<Stream>(), _settings))
                  .Throws(new SuwayomiException("Suwayomi returned HTTP 500"));

            Assert.Throws<SuwayomiException>(() => Subject.Fetch(101, "Series Title - c001 (WebRip) [Suwayomi]", _folder, _settings));

            Mocker.GetMock<IDiskProvider>().Verify(s => s.DeleteFile(_partialPath), Times.Once());
            Mocker.GetMock<IDiskProvider>().Verify(s => s.MoveFile(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()), Times.Never());
        }
    }
}
