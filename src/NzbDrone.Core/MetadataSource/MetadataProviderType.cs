namespace NzbDrone.Core.MetadataSource
{
    public enum MetadataProviderType
    {
        // Goodreads data served by a BookInfo compatible server (see the MetadataSource setting)
        Goodreads = 0,
        OpenLibrary = 1,
        Hardcover = 2
    }
}
