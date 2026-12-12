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

        /// <summary>
        ///     Before every call instruction (optionally filtered by
        ///     <see cref="HlInjectAttribute.Target"/>).
        /// </summary>
        BeforeCall,

        /// <summary>
        ///     After every call instruction (optionally filtered by
        ///     <see cref="HlInjectAttribute.Target"/>).
        /// </summary>
        AfterCall,

        /// <summary>
        ///     Before every field access (optionally filtered by
        ///     <see cref="HlInjectAttribute.Target"/>).
        /// </summary>
        BeforeField,

        /// <summary>
        ///     After every field access (optionally filtered by
        ///     <see cref="HlInjectAttribute.Target"/>).
        /// </summary>
        AfterField,

        /// <summary>
        ///     Before every object allocation.
        /// </summary>
        BeforeNew,

        /// <summary>
        ///     After every object allocation.
        /// </summary>
        AfterNew,
    }
}
