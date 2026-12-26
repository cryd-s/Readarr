using System;
using NzbDrone.Core.MetadataSource.Goodreads;

namespace NzbDrone.Core.MetadataSource.Hardcover
{
    // Derives from GoodreadsException because that is what callers of the metadata
    // interfaces catch when a lookup fails.
    public class HardcoverException : GoodreadsException
    {
        public HardcoverException(string message)
            : base(message)
        {
        }

        public HardcoverException(string message, params object[] args)
            : base(message, args)
        {
        }

        public HardcoverException(string message, Exception innerException, params object[] args)
            : base(message, innerException, args)
        {
        }
    }
}
