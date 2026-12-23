using System.Data.SQLite;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Core.Datastore;
using NzbDrone.Core.Datastore.Migration.Framework;
using NzbDrone.Core.Download.History;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Download;

namespace Ocularr.Plugin.Suwayomi.Test.Download
{
    [TestFixture]
    public class SuwayomiGrabRepositoryFixture : TestBase<SuwayomiGrabRepository>
    {
        [Test]
        public void should_track_active_grabs_across_polls_and_deletions()
        {
            Mocker.GetMock<IAppFolderInfo>().SetupGet(info => info.AppDataFolder).Returns(TempFolder);
            Mocker.SetConstant<IConnectionStringFactory>(Mocker.Resolve<ConnectionStringFactory>());
            Mocker.SetConstant<IMigrationController>(Mocker.Resolve<MigrationController>());
            Mocker.SetConstant<IMainDatabase>(new MainDatabase(Mocker.Resolve<DbFactory>().Create()));

            var first = InsertGrab(DownloadHistoryEventType.DownloadGrabbed, 0);
            Subject.GetHistory(7).Should().ContainSingle(history => history.Id == first.Id);
            Subject.GetHistory(8).Should().BeEmpty();
            InsertGrab(DownloadHistoryEventType.FileImported, 1);
            Subject.GetHistory(7).Should().ContainSingle(history => history.Id == first.Id);
            InsertGrab(DownloadHistoryEventType.DownloadImported, 2);
            Subject.GetHistory(7).Should().BeEmpty();
            Subject.GetHistory(7).Should().BeEmpty();

            var retry = InsertGrab(DownloadHistoryEventType.DownloadGrabbed, 3);
            Subject.GetHistory(7).Should().ContainSingle(history => history.Id == retry.Id);
            Subject.Delete(retry.Id);
            Subject.GetHistory(7).Should().BeEmpty();
        }

        [TearDown]
        public void ClearConnections()
        {
            SQLiteConnection.ClearAllPools();
        }

        private DownloadHistory InsertGrab(DownloadHistoryEventType eventType, int minutes)
        {
            var grab = SuwayomiDownloadClientFixture.Grab("Suwayomi_101", "Chapter", eventType, minutes, 0);
            grab.Protocol = SuwayomiDownloadProtocol.Suwayomi;
            grab.SeriesId = 1;
            return Subject.Insert(grab);
        }
    }
}
