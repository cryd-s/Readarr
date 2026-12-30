using System;
using FluentAssertions;
using NUnit.Framework;
using Readarr.Http.Authentication;

namespace NzbDrone.Api.Test.Authentication
{
    [TestFixture]
    public class LoginLockoutFixture
    {
        private readonly DateTime _now = new DateTime(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);

        [SetUp]
        public void Setup()
        {
            AuthenticationService.ClearFailures();
        }

        private void GivenFailures(string ip, int count, DateTime at)
        {
            for (var i = 0; i < count; i++)
            {
                AuthenticationService.RecordFailure(ip, at);
            }
        }

        [Test]
        public void should_allow_a_few_wrong_passwords()
        {
            GivenFailures("1.2.3.4", 4, _now);

            AuthenticationService.IsLockedOut("1.2.3.4", _now).Should().BeFalse();
        }

        [Test]
        public void should_lock_the_address_after_five_wrong_passwords()
        {
            GivenFailures("1.2.3.4", 5, _now);

            AuthenticationService.IsLockedOut("1.2.3.4", _now.AddSeconds(4)).Should().BeTrue();
            AuthenticationService.IsLockedOut("1.2.3.4", _now.AddSeconds(6)).Should().BeFalse();
            AuthenticationService.IsLockedOut("5.6.7.8", _now).Should().BeFalse();
        }

        [Test]
        public void should_wait_longer_with_every_further_attempt_but_at_most_fifteen_minutes()
        {
            GivenFailures("1.2.3.4", 8, _now);

            AuthenticationService.IsLockedOut("1.2.3.4", _now.AddSeconds(39)).Should().BeTrue();
            AuthenticationService.IsLockedOut("1.2.3.4", _now.AddSeconds(41)).Should().BeFalse();

            GivenFailures("1.2.3.4", 40, _now);

            AuthenticationService.IsLockedOut("1.2.3.4", _now.AddMinutes(14)).Should().BeTrue();
            AuthenticationService.IsLockedOut("1.2.3.4", _now.AddMinutes(16)).Should().BeFalse();
        }

        [Test]
        public void should_start_again_after_an_hour_without_attempts()
        {
            GivenFailures("1.2.3.4", 30, _now);

            AuthenticationService.RecordFailure("1.2.3.4", _now.AddHours(2));

            AuthenticationService.IsLockedOut("1.2.3.4", _now.AddHours(2)).Should().BeFalse();
        }
    }
}
