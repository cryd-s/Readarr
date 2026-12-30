using System;
using System.Collections.Concurrent;
using System.Linq;
using Microsoft.AspNetCore.Http;
using NLog;
using NzbDrone.Core.Authentication;
using NzbDrone.Core.Configuration;
using Readarr.Http.Extensions;

namespace Readarr.Http.Authentication
{
    public interface IAuthenticationService
    {
        void LogUnauthorized(HttpRequest context);
        User Login(HttpRequest request, string username, string password);
        void Logout(HttpContext context);
    }

    public class AuthenticationService : IAuthenticationService
    {
        private const int FreeAttempts = 5;

        private static readonly TimeSpan MaxLockout = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan ForgetAfter = TimeSpan.FromHours(1);
        private static readonly ConcurrentDictionary<string, Tuple<int, DateTime>> _failures = new ConcurrentDictionary<string, Tuple<int, DateTime>>();
        private static readonly Logger _authLogger = LogManager.GetLogger("Auth");
        private readonly IUserService _userService;

        private static AuthenticationType AUTH_METHOD;

        public AuthenticationService(IConfigFileProvider configFileProvider, IUserService userService)
        {
            _userService = userService;
            AUTH_METHOD = configFileProvider.AuthenticationMethod;
        }

        public User Login(HttpRequest request, string username, string password)
        {
            if (AUTH_METHOD == AuthenticationType.None)
            {
                return null;
            }

            var ip = request.GetRemoteIP() ?? string.Empty;

            if (IsLockedOut(ip, DateTime.UtcNow))
            {
                _authLogger.Warn("Auth-Blocked ip {0} username '{1}': too many failed attempts", ip, username);

                return null;
            }

            var user = _userService.FindUser(username, password);

            if (user != null)
            {
                _failures.TryRemove(ip, out _);
                LogSuccess(request, username);

                return user;
            }

            RecordFailure(ip, DateTime.UtcNow);
            LogFailure(request, username);

            return null;
        }

        // After FreeAttempts wrong passwords from one address, each further one doubles the wait,
        // up to MaxLockout. A correct login, or an hour without attempts, clears the count.
        public static bool IsLockedOut(string ip, DateTime now)
        {
            return _failures.TryGetValue(ip, out var failure) && now < failure.Item2 + LockoutFor(failure.Item1);
        }

        public static void RecordFailure(string ip, DateTime now)
        {
            if (_failures.Count > 10000)
            {
                foreach (var old in _failures.Where(x => now - x.Value.Item2 > ForgetAfter).ToList())
                {
                    _failures.TryRemove(old.Key, out _);
                }
            }

            _failures.AddOrUpdate(ip,
                _ => Tuple.Create(1, now),
                (_, failure) => now - failure.Item2 > ForgetAfter ? Tuple.Create(1, now) : Tuple.Create(failure.Item1 + 1, now));
        }

        public static void ClearFailures()
        {
            _failures.Clear();
        }

        private static TimeSpan LockoutFor(int failures)
        {
            if (failures < FreeAttempts)
            {
                return TimeSpan.Zero;
            }

            var seconds = 5 * Math.Pow(2, Math.Min(failures - FreeAttempts, 20));

            return TimeSpan.FromSeconds(Math.Min(seconds, MaxLockout.TotalSeconds));
        }

        public void Logout(HttpContext context)
        {
            if (AUTH_METHOD == AuthenticationType.None)
            {
                return;
            }

            if (context.User != null)
            {
                LogLogout(context.Request, context.User.Identity.Name);
            }
        }

        public void LogUnauthorized(HttpRequest context)
        {
            _authLogger.Info("Auth-Unauthorized ip {0} url '{1}'", context.GetRemoteIP(), context.Path);
        }

        private void LogInvalidated(HttpRequest context)
        {
            _authLogger.Info("Auth-Invalidated ip {0}", context.GetRemoteIP());
        }

        private void LogFailure(HttpRequest context, string username)
        {
            _authLogger.Warn("Auth-Failure ip {0} username '{1}'", context.GetRemoteIP(), username);
        }

        private void LogSuccess(HttpRequest context, string username)
        {
            _authLogger.Info("Auth-Success ip {0} username '{1}'", context.GetRemoteIP(), username);
        }

        private void LogLogout(HttpRequest context, string username)
        {
            _authLogger.Info("Auth-Logout ip {0} username '{1}'", context.GetRemoteIP(), username);
        }
    }
}
