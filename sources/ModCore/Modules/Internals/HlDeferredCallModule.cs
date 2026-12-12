using ModCore.Events.Interfaces;
using ModCore.Mixin;

namespace ModCore.Modules.Internals
{
    /// <summary>
    ///     Writes deferred delegate closures into their Hashlink global slots once the
    ///     native module has been created.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload)]
    internal class HlDeferredCallModule : CoreModule<HlDeferredCallModule>, IOnAdvancedModuleInitializing
    {
        void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
        {
            HlDeferredCalls.Flush();
        }
    }
}
