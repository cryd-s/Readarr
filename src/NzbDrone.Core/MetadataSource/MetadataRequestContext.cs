using System;
using System.Threading;

namespace NzbDrone.Core.MetadataSource
{
    // Marks metadata lookups that a person is waiting for (the search box, the lookup API).
    // Providers give those their own rate limit lane, so they do not queue behind a
    // library scan that is sending thousands of requests of its own.
    public static class MetadataRequestContext
    {
        private static readonly AsyncLocal<bool> InteractiveFlag = new AsyncLocal<bool>();

        public static bool IsInteractive => InteractiveFlag.Value;

        public static IDisposable Interactive()
        {
            var previous = InteractiveFlag.Value;
            InteractiveFlag.Value = true;

            return new Scope(previous);
        }

        private sealed class Scope : IDisposable
        {
            private readonly bool _previous;

            public Scope(bool previous)
            {
                _previous = previous;
            }

            public void Dispose()
            {
                InteractiveFlag.Value = _previous;
            }
        }
    }
}
