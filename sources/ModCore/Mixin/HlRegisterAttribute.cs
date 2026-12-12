namespace ModCore.Mixin
{
    /// <summary>
    ///     Binds an injector parameter to a specific register (argument or local) of
    ///     the target function.
    /// </summary>
    [AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = false)]
    public sealed class HlRegisterAttribute : Attribute
    {
        /// <summary>
        ///     Initializes a new instance of the <see cref="HlRegisterAttribute"/> class.
        /// </summary>
        /// <param name="index">The register index to bind.</param>
        public HlRegisterAttribute( int index )
        {
            Index = index;
        }

        /// <summary>
        ///     Gets the register index to bind.
        /// </summary>
        public int Index { get; }
    }
}
