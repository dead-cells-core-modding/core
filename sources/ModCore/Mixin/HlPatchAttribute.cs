namespace ModCore.Mixin
{
    /// <summary>
    ///     Marks a static method as a mixin patch. The method receives an editor for the
    ///     target function (<see cref="HashlinkNET.Bytecode.Editing.HlCursor"/>,
    ///     <see cref="HashlinkNET.Bytecode.Editing.HlFunctionPatcher"/> or
    ///     <see cref="HashlinkNET.Bytecode.Editing.LowLevel.HlRawFunctionPatcher"/>),
    ///     edits it freely, and the patcher is applied automatically afterwards.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    public sealed class HlPatchAttribute : Attribute
    {
        /// <summary>
        ///     Initializes a new instance of the <see cref="HlPatchAttribute"/> class.
        /// </summary>
        public HlPatchAttribute()
        {
        }

        /// <summary>
        ///     Initializes a new instance of the <see cref="HlPatchAttribute"/> class
        ///     with the name of the target <c>GameProxy</c> method.
        /// </summary>
        /// <param name="targetMethod">The name of the target method.</param>
        public HlPatchAttribute( string targetMethod )
        {
            TargetMethod = targetMethod;
        }

        /// <summary>
        ///     Gets or sets the name of the target <c>GameProxy</c> method. When omitted,
        ///     the name of the patch method is used.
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
