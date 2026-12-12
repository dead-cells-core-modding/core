namespace ModCore.Mixin
{
    /// <summary>
    ///     Declares the target class of a mixin. The target is resolved from the
    ///     loaded <c>GameProxy</c> assembly by its full type name.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class HlMixinAttribute : Attribute
    {
        /// <summary>
        ///     Initializes a new instance of the <see cref="HlMixinAttribute"/> class
        ///     without a target (method attributes must provide their own target).
        /// </summary>
        public HlMixinAttribute()
        {
        }

        /// <summary>
        ///     Initializes a new instance of the <see cref="HlMixinAttribute"/> class
        ///     with the target <c>GameProxy</c> type.
        /// </summary>
        /// <param name="targetType">The target type.</param>
        public HlMixinAttribute( Type targetType )
        {
            Target = targetType;
        }

        /// <summary>
        ///     Initializes a new instance of the <see cref="HlMixinAttribute"/> class
        ///     with the full name of the target <c>GameProxy</c> type.
        /// </summary>
        /// <param name="targetType">The full name of the target type.</param>
        public HlMixinAttribute( string targetType )
        {
            TargetType = targetType;
        }

        /// <summary>
        ///     Gets or sets the target <c>GameProxy</c> type.
        /// </summary>
        public Type? Target { get; set; }

        /// <summary>
        ///     Gets or sets the full name of the target <c>GameProxy</c> type.
        /// </summary>
        public string? TargetType { get; set; }
    }
}
