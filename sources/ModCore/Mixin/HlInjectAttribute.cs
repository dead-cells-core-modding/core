namespace ModCore.Mixin
{
    /// <summary>
    ///     Marks a static method as a mixin injector. The injector is called from the
    ///     target method at the position selected by <see cref="At"/>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public sealed class HlInjectAttribute : Attribute
    {
        /// <summary>
        ///     Initializes a new instance of the <see cref="HlInjectAttribute"/> class.
        /// </summary>
        public HlInjectAttribute()
        {
        }

        /// <summary>
        ///     Initializes a new instance of the <see cref="HlInjectAttribute"/> class
        ///     with the name of the target <c>GameProxy</c> method.
        /// </summary>
        /// <param name="targetMethod">The name of the target method.</param>
        public HlInjectAttribute( string targetMethod )
        {
            TargetMethod = targetMethod;
        }

        /// <summary>
        ///     Gets or sets the name of the target <c>GameProxy</c> method. When omitted,
        ///     the name of the injector method is used.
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

        /// <summary>
        ///     Gets or sets the position at which the injector is called.
        /// </summary>
        public HlInjectionPoint At { get; set; } = HlInjectionPoint.Head;

        /// <summary>
        ///     Gets or sets an optional call/field name filter for
        ///     <see cref="HlInjectionPoint.BeforeCall"/>, <see cref="HlInjectionPoint.AfterCall"/>,
        ///     <see cref="HlInjectionPoint.BeforeField"/> and <see cref="HlInjectionPoint.AfterField"/>.
        ///     When <see langword="null"/>, every matching instruction is used.
        /// </summary>
        public string? SiteTarget { get; set; }

        /// <summary>
        ///     Gets or sets the zero-based index of the injection site to use when
        ///     <see cref="At"/> matches multiple instructions. A negative value selects
        ///     every match.
        /// </summary>
        public int Ordinal { get; set; } = -1;
    }
}
