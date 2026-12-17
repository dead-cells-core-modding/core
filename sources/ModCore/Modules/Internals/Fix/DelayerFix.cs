using dc.libs;
using Hashlink.Proxy;
using HashlinkNET.Bytecode;
using HaxeProxy.Runtime;
using ModCore.Events.Interfaces.VM;
using ModCore.Mixin;

namespace ModCore.Modules.Internals.Fix
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload)]
    internal class DelayerFix : CoreModule<DelayerFix>,
        IOnModifyingHlCode
    {
        void IOnModifyingHlCode.OnModifyingHlCode( HlCode code )
        {
            if (!Core.Config.Value.EnableDelayerFix)
            {
                return;
            }

            HlMixin.Apply(code, typeof(DelayerMixin));
        }

        [HlMixin(typeof(Delayer))]
        private static class DelayerMixin
        {
            private static HaxeObjectFieldFastAccessor<dc.libs._Delayer.Task>? accessor_t;

            [HlOverwrite(nameof(Delayer.addMs))]
            public static void AddMs( Delayer self, dc.String id, HlAction cb, double ms )
            {
                InsertTask(self, new(id, self.now + (ms / 1000) * self.fps, cb));
            }

            [HlOverwrite(nameof(Delayer.addS))]
            public static void AddS( Delayer self, dc.String id, HlAction cb, double sec )
            {
                InsertTask(self, new(id, self.now + sec * self.fps, cb));
            }

            [HlOverwrite(nameof(Delayer.addF))]
            public static void AddF( Delayer self, dc.String id, HlAction cb, double frames )
            {
                InsertTask(self, new(id, self.now + frames, cb));
            }

            private static void InsertTask( Delayer self, dc.libs._Delayer.Task task )
            {
                var list = self.delays;
                list.push(task);

                var count = list.length;
                var items = list.array.AsSpan<HashlinkObjPtr>();

                var accessor = accessor_t ??= new("t");

                int i = count - 1;
                var t = task.t;
                for (; i > 0;)
                {
                    var prev = items[i - 1];
                    if (!(t < accessor.GetValue<double>(prev)))
                    {
                        break;
                    }
                    items[i] = prev;
                    i--;
                }
                items[i] = HashlinkObjPtr.Get(task.HashlinkPointer);
            }
        }
    }
}
