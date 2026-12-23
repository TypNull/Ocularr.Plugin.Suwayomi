using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Common.Disk;
using NzbDrone.Core.Download;
using NzbDrone.Core.Download.Clients;
using NzbDrone.Core.Download.History;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Core.Plugins;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Api;
using Ocularr.Plugin.Suwayomi.Download;

namespace Ocularr.Plugin.Suwayomi.Test.Download
{
    [TestFixture]
    public class SuwayomiDownloadClientFixture : TestBase<SuwayomiDownloadClient>
    {
        private const string Title = "Series Title - c001 (WebRip) [EN] [Suwayomi]";

        private SuwayomiPluginSettings _pluginSettings;
        private SuwayomiDownloadClientSettings _settings;
        private List<SuwayomiDownloadQueueItem> _queue;
        private SuwayomiDownloaderState _downloaderState;

        [SetUp]
        public void Setup()
        {
            _pluginSettings = new SuwayomiPluginSettings();
            _settings = new SuwayomiDownloadClientSettings { DownloadFolder = @"C:\Downloads\Suwayomi".AsOsAgnostic() };
            _queue = new List<SuwayomiDownloadQueueItem>();
            _downloaderState = SuwayomiDownloaderState.Started;

            Mocker.GetMock<IPluginService>()
                  .Setup(s => s.GetSettings<SuwayomiPluginSettings>())
                  .Returns(_pluginSettings);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetDownloadStatus(_pluginSettings))
                  .Returns(() => new SuwayomiDownloadStatus(_downloaderState, _queue));

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapter(It.IsAny<int>(), _pluginSettings))
                  .Returns<int, SuwayomiPluginSettings>((id, _) => new SuwayomiChapter(id));

            Mocker.GetMock<ISuwayomiGrabRepository>()
                  .Setup(s => s.GetHistory(7))
                  .Returns(new List<DownloadHistory> { Grab("Suwayomi_101", Title) });

            Subject.Definition = new DownloadClientDefinition { Id = 7, Name = "Suwayomi", Settings = _settings, RemoveCompletedDownloads = false };
        }

        public static DownloadHistory Grab(string downloadId, string title, DownloadHistoryEventType eventType = DownloadHistoryEventType.DownloadGrabbed, int minutes = 0, int id = 1)
        {
            return new DownloadHistory
            {
                Id = id,
                DownloadId = downloadId,
                SourceTitle = title,
                DownloadClientId = 7,
                EventType = eventType,
                Date = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(minutes)
            };
        }

        private void GivenQueued(int chapterId, SuwayomiDownloadState state, int tries = 0)
        {
            _queue.Add(new SuwayomiDownloadQueueItem(state, 0.5m, tries, new SuwayomiChapter(chapterId)));
        }

        private void GivenDownloaded(int chapterId)
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetChapter(chapterId, _pluginSettings))
                  .Returns(new SuwayomiChapter(chapterId, IsDownloaded: true));
        }

        [Test]
        public void should_enqueue_chapter_and_return_download_id()
        {
            var remoteWork = new RemoteWork { Release = new ReleaseInfo { Guid = "Suwayomi-101", Title = Title } };

            var id = Subject.Download(remoteWork, null).GetAwaiter().GetResult();

            id.Should().Be("Suwayomi_101");
            Mocker.GetMock<ISuwayomiProxy>().Verify(s => s.EnqueueChapterDownload(101, _pluginSettings), Times.Once());
        }

        [Test]
        public void should_reject_release_from_other_indexer()
        {
            var remoteWork = new RemoteWork { Release = new ReleaseInfo { Guid = "Other-101", Title = Title } };

            Assert.ThrowsAsync<DownloadClientException>(() => Subject.Download(remoteWork, null));
        }

        [Test]
        public void should_report_unavailable_when_enqueue_fails()
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.EnqueueChapterDownload(101, _pluginSettings))
                  .Throws(new SuwayomiException("Unable to connect to Suwayomi"));

            var remoteWork = new RemoteWork { Release = new ReleaseInfo { Guid = "Suwayomi-101", Title = Title } };

            Assert.ThrowsAsync<DownloadClientUnavailableException>(() => Subject.Download(remoteWork, null));
        }

        [Test]
        public void should_report_queued_chapter()
        {
            GivenQueued(101, SuwayomiDownloadState.Queued);

            var item = Subject.GetItems().Single();

            item.DownloadId.Should().Be("Suwayomi_101");
            item.Title.Should().Be(Title);
            item.Status.Should().Be(DownloadItemStatus.Queued);
            item.DownloadClientInfo.Id.Should().Be(7);
        }

        [Test]
        public void should_report_failed_chapter_with_message()
        {
            GivenQueued(101, SuwayomiDownloadState.Error, 3);

            var item = Subject.GetItems().Single();

            item.Status.Should().Be(DownloadItemStatus.Failed);
            item.Message.Should().Be("Suwayomi failed to download the chapter after 3 tries");
        }

        [Test]
        public void should_fetch_downloaded_chapter_and_report_completed()
        {
            var path = Path.Combine(_settings.DownloadFolder, "1", Title + ".cbz");

            GivenDownloaded(101);

            Mocker.GetMock<ISuwayomiChapterFetcher>()
                  .Setup(s => s.Fetch(101, Title, Path.Combine(_settings.DownloadFolder, "1"), _pluginSettings))
                  .Returns(path);

            var item = Subject.GetItems().Single();

            item.Status.Should().Be(DownloadItemStatus.Completed);
            item.OutputPath.FullPath.Should().Be(Path.Combine(_settings.DownloadFolder, "1"));
            item.CanMoveFiles.Should().BeTrue();
            item.CanBeRemoved.Should().BeTrue();
        }

        [Test]
        public void should_report_failed_when_chapter_left_queue_without_download()
        {
            var item = Subject.GetItems().Single();

            item.Status.Should().Be(DownloadItemStatus.Failed);
            Mocker.GetMock<ISuwayomiChapterFetcher>().Verify(s => s.Fetch(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<SuwayomiPluginSettings>()), Times.Never());
        }

        [Test]
        public void should_report_warning_when_fetch_fails()
        {
            GivenDownloaded(101);

            Mocker.GetMock<ISuwayomiChapterFetcher>()
                  .Setup(s => s.Fetch(101, Title, It.IsAny<string>(), _pluginSettings))
                  .Throws(new SuwayomiException("Suwayomi returned HTTP 500"));

            var item = Subject.GetItems().Single();

            item.Status.Should().Be(DownloadItemStatus.Warning);
            item.Message.Should().Be("Suwayomi returned HTTP 500");
            ExceptionVerification.ExpectedWarns(1);
        }

        [TestCase(typeof(IOException))]
        [TestCase(typeof(UnauthorizedAccessException))]
        public void should_report_warning_and_keep_other_items_when_disk_fails(Type exceptionType)
        {
            GivenDownloaded(101);
            GivenQueued(102, SuwayomiDownloadState.Queued);

            Mocker.GetMock<ISuwayomiGrabRepository>()
                  .Setup(s => s.GetHistory(7))
                  .Returns(new List<DownloadHistory> { Grab("Suwayomi_101", Title), Grab("Suwayomi_102", "Series Title - c002 (WebRip) [EN] [Suwayomi]") });

            Mocker.GetMock<ISuwayomiChapterFetcher>()
                  .Setup(s => s.Fetch(101, Title, It.IsAny<string>(), _pluginSettings))
                  .Throws((Exception)Activator.CreateInstance(exceptionType, "There is not enough space on the disk"));

            var items = Subject.GetItems().ToList();

            items.Should().HaveCount(2);
            items.Single(i => i.DownloadId == "Suwayomi_101").Status.Should().Be(DownloadItemStatus.Warning);
            items.Single(i => i.DownloadId == "Suwayomi_101").Message.Should().Be("There is not enough space on the disk");
            items.Single(i => i.DownloadId == "Suwayomi_102").Status.Should().Be(DownloadItemStatus.Queued);
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_skip_grabs_without_chapter_id()
        {
            Mocker.GetMock<ISuwayomiGrabRepository>()
                  .Setup(s => s.GetHistory(7))
                  .Returns(new List<DownloadHistory> { Grab("Suwayomi_abc", Title), Grab(null, Title) });

            Subject.GetItems().Should().BeEmpty();
        }

        [Test]
        public void should_report_unavailable_when_status_fails()
        {
            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetDownloadStatus(_pluginSettings))
                  .Throws(new SuwayomiException("Unable to connect to Suwayomi"));

            Assert.Throws<DownloadClientUnavailableException>(() => Subject.GetItems().ToList());
        }

        [Test]
        public void should_not_query_suwayomi_without_active_grabs()
        {
            Mocker.GetMock<ISuwayomiGrabRepository>()
                  .Setup(s => s.GetHistory(7))
                  .Returns(new List<DownloadHistory>());

            Subject.GetItems().Should().BeEmpty();
            Mocker.GetMock<ISuwayomiProxy>().Verify(s => s.GetDownloadStatus(It.IsAny<SuwayomiPluginSettings>()), Times.Never());
        }

        [TestCase(true, 1)]
        [TestCase(false, 0)]
        public void should_remove_item(bool removeFromSuwayomi, int deletes)
        {
            var path = Path.Combine(_settings.DownloadFolder, "101");
            _settings.RemoveFromSuwayomi = removeFromSuwayomi;

            Mocker.GetMock<IDiskProvider>()
                  .Setup(s => s.FolderExists(path))
                  .Returns(true);

            Subject.RemoveItem(new DownloadClientItem { DownloadId = "Suwayomi_101", Title = Title, OutputPath = new OsPath(path) }, true);

            Mocker.GetMock<IDiskProvider>().Verify(s => s.DeleteFolder(path, true), Times.Once());
            Mocker.GetMock<ISuwayomiProxy>().Verify(s => s.DeleteDownloadedChapter(101, _pluginSettings), Times.Exactly(deletes));
        }

        [Test]
        public void should_report_download_folder_in_status()
        {
            var status = Subject.GetStatus();

            status.IsLocalhost.Should().BeTrue();
            status.OutputRootFolders.Single().FullPath.Should().Be(_settings.DownloadFolder);
        }

        [Test]
        public void should_fail_test_when_folder_is_missing()
        {
            Subject.Test().Errors.Should().Contain(e => e.PropertyName == "DownloadFolder");
        }

        [Test]
        public void should_fail_test_when_suwayomi_is_unreachable()
        {
            Mocker.GetMock<IDiskProvider>().Setup(s => s.FolderExists(_settings.DownloadFolder)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(s => s.FolderWritable(_settings.DownloadFolder)).Returns(true);

            Mocker.GetMock<ISuwayomiProxy>()
                  .Setup(s => s.GetAbout(_pluginSettings))
                  .Throws(new SuwayomiException("Unable to connect to Suwayomi"));

            Subject.Test().Errors.Should().ContainSingle(e => e.ErrorMessage == "Unable to connect to Suwayomi");
            ExceptionVerification.ExpectedWarns(1);
        }

        [Test]
        public void should_pass_test()
        {
            Mocker.GetMock<IDiskProvider>().Setup(s => s.FolderExists(_settings.DownloadFolder)).Returns(true);
            Mocker.GetMock<IDiskProvider>().Setup(s => s.FolderWritable(_settings.DownloadFolder)).Returns(true);

            Subject.Test().IsValid.Should().BeTrue();
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("relative/folder")]
        public void should_reject_invalid_download_folder(string folder)
        {
            new SuwayomiDownloadClientSettings { DownloadFolder = folder }.Validate().IsValid.Should().BeFalse();
        }
    }
}
