using Moq;
using NUnit.Framework;
using NzbDrone.Core.Authentication;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.HealthCheck.Checks;
using NzbDrone.Core.Localization;
using NzbDrone.Core.Test.Framework;

namespace NzbDrone.Core.Test.HealthCheck.Checks
{
    [TestFixture]
    public class AuthenticationDisabledCheckFixture : CoreTest<AuthenticationDisabledCheck>
    {
        [SetUp]
        public void Setup()
        {
            Mocker.GetMock<ILocalizationService>()
                  .Setup(s => s.GetLocalizedString(It.IsAny<string>()))
                  .Returns("Some Warning Message");
        }

        private void GivenAuthentication(AuthenticationType method)
        {
            Mocker.GetMock<IConfigFileProvider>()
                  .SetupGet(s => s.AuthenticationMethod)
                  .Returns(method);
        }

        [Test]
        public void should_warn_when_no_login_is_set_up()
        {
            GivenAuthentication(AuthenticationType.None);

            Subject.Check().ShouldBeWarning();
        }

        [TestCase(AuthenticationType.Basic)]
        [TestCase(AuthenticationType.Forms)]
        [TestCase(AuthenticationType.External)]
        public void should_be_ok_when_a_login_is_set_up(AuthenticationType method)
        {
            GivenAuthentication(method);

            Subject.Check().ShouldBeOk();
        }
    }
}
