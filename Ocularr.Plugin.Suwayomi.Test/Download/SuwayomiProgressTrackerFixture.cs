using System;
using FluentAssertions;
using NUnit.Framework;
using NzbDrone.Test.Common;
using Ocularr.Plugin.Suwayomi.Download;

namespace Ocularr.Plugin.Suwayomi.Test.Download
{
    [TestFixture]
    public class SuwayomiProgressTrackerFixture : TestBase<SuwayomiProgressTracker>
    {
        private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        [Test]
        public void should_not_know_remaining_time_on_first_update()
        {
            Subject.GetRemainingTime(7, "Suwayomi_101", 100_000_000, Start).Should().BeNull();
        }

        [Test]
        public void should_compute_remaining_time_from_rate_between_updates()
        {
            Subject.GetRemainingTime(7, "Suwayomi_101", 150_000_000, Start);

            Subject.GetRemainingTime(7, "Suwayomi_101", 100_000_000, Start.AddSeconds(10)).Should().Be(TimeSpan.FromSeconds(20));
        }

        [Test]
        public void should_not_know_remaining_time_without_progress()
        {
            Subject.GetRemainingTime(7, "Suwayomi_101", 100_000_000, Start);

            Subject.GetRemainingTime(7, "Suwayomi_101", 100_000_000, Start.AddSeconds(10)).Should().BeNull();
        }

        [Test]
        public void should_track_downloads_separately()
        {
            Subject.GetRemainingTime(7, "Suwayomi_101", 150_000_000, Start);

            Subject.GetRemainingTime(7, "Suwayomi_102", 100_000_000, Start.AddSeconds(10)).Should().BeNull();
        }

        [Test]
        public void should_keep_samples_of_other_download_clients()
        {
            Subject.GetRemainingTime(7, "Suwayomi_101", 150_000_000, Start);
            Subject.Retain(8, Array.Empty<string>());

            Subject.GetRemainingTime(7, "Suwayomi_101", 100_000_000, Start.AddSeconds(10)).Should().Be(TimeSpan.FromSeconds(20));
        }

        [Test]
        public void should_forget_downloads_that_are_no_longer_active()
        {
            Subject.GetRemainingTime(7, "Suwayomi_101", 150_000_000, Start);
            Subject.Retain(7, new[] { "Suwayomi_102" });

            Subject.GetRemainingTime(7, "Suwayomi_101", 100_000_000, Start.AddSeconds(10)).Should().BeNull();
        }
    }
}
