namespace Cowlook.Server.Services.Operations;

/// <summary>What the free space of the disk still allows (architecture/12, section 7.10).</summary>
internal enum StorageLevel
{
    Normal,

    /// <summary>Nothing more is cached and nothing is fetched ahead. Everything else goes on.</summary>
    Low,

    /// <summary>Files are not accepted either. Mail without attachments still leaves.</summary>
    Critical
}
