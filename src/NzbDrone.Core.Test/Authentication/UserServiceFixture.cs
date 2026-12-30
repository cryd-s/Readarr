using System;
using FluentAssertions;
using Moq;
using NUnit.Framework;
using NzbDrone.Core.Authentication;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.Authentication
{
    [TestFixture]
    public class UserServiceFixture : CoreTest<UserService>
    {
        private User _stored;

        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<IUserRepository>()
                .Setup(x => x.Insert(It.IsAny<User>()))
                .Returns<User>(u => _stored = u);

            Mocker.GetMock<IUserRepository>()
                .Setup(x => x.Update(It.IsAny<User>()))
                .Returns<User>(u => _stored = u);

            Mocker.GetMock<IUserRepository>()
                .Setup(x => x.FindUser(It.IsAny<string>()))
                .Returns<string>(name => _stored != null && _stored.Username == name ? _stored : null);

            Mocker.GetMock<IUserRepository>()
                .Setup(x => x.SingleOrDefault())
                .Returns(() => _stored);
        }

        [Test]
        public void should_store_a_salted_hash_and_not_the_plain_sha256()
        {
            Subject.Add("Admin", "correct horse");

            _stored.Username.Should().Be("admin");
            _stored.Salt.Should().NotBeNullOrWhiteSpace();
            _stored.Iterations.Should().BeGreaterThan(100000);
            _stored.Password.Should().NotBe("correct horse".SHA256Hash());
        }

        [Test]
        public void should_give_two_users_with_the_same_password_different_hashes()
        {
            Subject.Add("one", "same");
            var first = _stored.Password;

            Subject.Add("two", "same");

            _stored.Password.Should().NotBe(first);
        }

        [Test]
        public void should_accept_the_right_password_only()
        {
            Subject.Add("admin", "correct horse");

            Subject.FindUser("ADMIN", "correct horse").Should().NotBeNull();
            Subject.FindUser("admin", "correct horse").Should().NotBeNull();
            Subject.FindUser("admin", "wrong").Should().BeNull();
            Subject.FindUser("admin", string.Empty).Should().BeNull();
            Subject.FindUser("nobody", "correct horse").Should().BeNull();
        }

        [Test]
        public void should_not_accept_the_stored_hash_as_password()
        {
            Subject.Add("admin", "correct horse");

            Subject.FindUser("admin", _stored.Password).Should().BeNull();
        }

        [Test]
        public void should_accept_an_old_sha256_hash_once_and_replace_it()
        {
            _stored = new User { Identifier = Guid.NewGuid(), Username = "admin", Password = "old password".SHA256Hash() };

            Subject.FindUser("admin", "wrong").Should().BeNull();
            _stored.Salt.Should().BeNull();

            Subject.FindUser("admin", "old password").Should().NotBeNull();

            _stored.Salt.Should().NotBeNullOrWhiteSpace();
            _stored.Password.Should().NotBe("old password".SHA256Hash());
            Subject.FindUser("admin", "old password").Should().NotBeNull();
            Subject.FindUser("admin", "wrong").Should().BeNull();
        }

        [Test]
        public void should_keep_the_password_when_the_settings_page_sends_the_stored_hash_back()
        {
            Subject.Add("admin", "correct horse");
            var hash = _stored.Password;

            Subject.Upsert("renamed", hash);

            _stored.Username.Should().Be("renamed");
            _stored.Password.Should().Be(hash);
            Subject.FindUser("renamed", "correct horse").Should().NotBeNull();
        }

        [Test]
        public void should_change_the_password()
        {
            Subject.Add("admin", "correct horse");

            Subject.Upsert("admin", "new one");

            Subject.FindUser("admin", "correct horse").Should().BeNull();
            Subject.FindUser("admin", "new one").Should().NotBeNull();
        }
    }
}
