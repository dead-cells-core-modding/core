namespace ModCore.Mixin
{
    /// <summary>
    ///     The position at which an <see cref="HlInjectAttribute"/> call is inserted.
    /// </summary>
    public enum HlInjectionPoint
    {
        /// <summary>
        ///     Before the first instruction of the target method.
        /// </summary>
        Head,

        /// <summary>
        ///     Before the last <c>Ret</c> instruction of the target method.
        /// </summary>
        Tail,

        /// <summary>
        ///     Before every <c>Ret</c> instruction of the target method.
        /// </summary>
        Return,
    }
}
