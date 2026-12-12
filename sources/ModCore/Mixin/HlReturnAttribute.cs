namespace ModCore.Mixin
{
    /// <summary>
    ///     Binds an injector parameter to the return value register of the target
    ///     method. Only valid when injecting at <see cref="HlInjectionPoint.Return"/>
    ///     or <see cref="HlInjectionPoint.Tail"/>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = false)]
    public sealed class HlReturnAttribute : Attribute
    {
    }
}
