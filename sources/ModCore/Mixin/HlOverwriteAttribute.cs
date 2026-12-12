namespace ModCore.Mixin
{
    /// <summary>
    ///     Marks a static method as a mixin overwrite. The target method body is
    ///     replaced with a call to the overwrite method.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public sealed class HlOverwriteAttribute : Attribute
    {
        /// <summary>
        ///     Initializes a new instance of the <see cref="HlOverwriteAttribute"/> class.
        /// </summary>
        public HlOverwriteAttribute()
        {
        }

        /// <summary>
        ///     Initializes a new instance of the <see cref="HlOverwriteAttribute"/> class
        ///     with the name of the target <c>GameProxy</c> method.
        /// </summary>
        /// <param name="targetMethod">The name of the target method.</param>
        public HlOverwriteAttribute( string targetMethod )
        {
            TargetMethod = targetMethod;
        }

        /// <summary>
        ///     Gets or sets the name of the target <c>GameProxy</c> method. When omitted,
        ///     the name of the overwrite method is used.
        /// </summary>
        public string? TargetMethod { get; set; }

        /// <summary>
        ///     Gets or sets the target <c>GameProxy</c> type, overriding the type
        ///     declared by <see cref="HlMixinAttribute"/>.
        /// </summary>
        public Type? Target { get; set; }

        /// <summary>
        ///     Gets or sets the full name of the target <c>GameProxy</c> type, overriding
        ///     the type declared by <see cref="HlMixinAttribute"/>.
        /// </summary>
        public string? TargetType { get; set; }

        /// <summary>
        ///     Gets or sets the target HashLink function index. When set to a
        ///     non-negative value, <see cref="TargetType"/> and
        ///     <see cref="TargetMethod"/> are ignored.
        /// </summary>
        public int FIndex { get; set; } = -1;
    }
}
