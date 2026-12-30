using System;
using System.Security.Cryptography;
using System.Text;
using NzbDrone.Common.Disk;
using NzbDrone.Common.EnvironmentInfo;
using NzbDrone.Common.Extensions;

namespace NzbDrone.Core.Authentication
{
    public interface IUserService
    {
        User Add(string username, string password);
        User Update(User user);
        User Upsert(string username, string password);
        User FindUser();
        User FindUser(string username, string password);
        User FindUser(Guid identifier);
    }

    public class UserService : IUserService
    {
        // PBKDF2 with SHA-512; the iteration count is stored with the user so it can be raised later
        private const int Iterations = 210000;
        private const int SaltSize = 16;
        private const int HashSize = 32;

        private static readonly byte[] _processKey = RandomNumberGenerator.GetBytes(32);
        private static Tuple<string, byte[]> _verified;

        private readonly IUserRepository _repo;
        private readonly IAppFolderInfo _appFolderInfo;
        private readonly IDiskProvider _diskProvider;

        public UserService(IUserRepository repo, IAppFolderInfo appFolderInfo, IDiskProvider diskProvider)
        {
            _repo = repo;
            _appFolderInfo = appFolderInfo;
            _diskProvider = diskProvider;
        }

        public User Add(string username, string password)
        {
            var user = new User
            {
                Identifier = Guid.NewGuid(),
                Username = username.ToLowerInvariant()
            };

            SetPassword(user, password);

            return _repo.Insert(user);
        }

        public User Update(User user)
        {
            return _repo.Update(user);
        }

        public User Upsert(string username, string password)
        {
            var user = FindUser();

            if (user == null)
            {
                return Add(username, password);
            }

            // The settings page gets the stored hash and sends it back when the password was left alone
            if (user.Password != password)
            {
                SetPassword(user, password);
            }

            user.Username = username.ToLowerInvariant();

            return Update(user);
        }

        public User FindUser()
        {
            return _repo.SingleOrDefault();
        }

        public User FindUser(string username, string password)
        {
            if (username.IsNullOrWhiteSpace() || password.IsNullOrWhiteSpace())
            {
                return null;
            }

            var user = _repo.FindUser(username.ToLowerInvariant());

            if (user == null)
            {
                return null;
            }

            if (user.Salt.IsNullOrWhiteSpace())
            {
                // Stored by an older version as a plain SHA-256 hash: accept it once more and store it properly
                if (!SameHash(user.Password, password.SHA256Hash()))
                {
                    return null;
                }

                SetPassword(user, password);

                return Update(user);
            }

            // Basic authentication sends the password with every request; deriving the key each time
            // would cost a noticeable amount of CPU, so a correct password is recognised again in memory.
            var mac = HMACSHA256.HashData(_processKey, Encoding.UTF8.GetBytes(password));
            var verified = _verified;

            if (verified != null && verified.Item1 == user.Password && CryptographicOperations.FixedTimeEquals(verified.Item2, mac))
            {
                return user;
            }

            if (!SameHash(user.Password, GetHash(password, Convert.FromBase64String(user.Salt), user.Iterations ?? Iterations)))
            {
                return null;
            }

            _verified = Tuple.Create(user.Password, mac);

            return user;
        }

        private static void SetPassword(User user, string password)
        {
            var salt = RandomNumberGenerator.GetBytes(SaltSize);

            user.Salt = Convert.ToBase64String(salt);
            user.Iterations = Iterations;
            user.Password = GetHash(password, salt, Iterations);
        }

        private static string GetHash(string password, byte[] salt, int iterations)
        {
            return Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA512, HashSize));
        }

        private static bool SameHash(string stored, string computed)
        {
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(stored ?? string.Empty), Encoding.UTF8.GetBytes(computed));
        }

        public User FindUser(Guid identifier)
        {
            return _repo.FindUser(identifier);
        }
    }
}
