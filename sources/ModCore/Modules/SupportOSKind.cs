namespace ModCore.Modules
{
    /// <summary>
    /// Specifies the operating systems supported by a core module.
    /// </summary>
    [Flags]
    internal enum SupportOSKind
    {
        Windows = 1,
        Linux = 2,
        Android = 4,

        Desktop = Windows | Linux,
    }
}
