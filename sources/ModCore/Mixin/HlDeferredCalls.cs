using Hashlink.Marshaling;
using HashlinkNET.Bytecode;

namespace ModCore.Mixin
{
    /// <summary>
    ///     Holds closures that must be written into Hashlink global slots once the
    ///     native module has been created.
    /// </summary>
    internal static class HlDeferredCalls
    {
        private readonly record struct Entry( HlCode Code, int GlobalIndex, Delegate Callback );

        private static readonly List<Entry> pending = [];
        private static bool flushed;

        public static void Register( HlCode code, int globalIndex, Delegate callback )
        {
            EnsureNotFlushed();
            pending.Add(new(code, globalIndex, callback));
        }

        public static void EnsureNotFlushed()
        {
            if (flushed)
            {
                throw new InvalidOperationException(
                    "Deferred calls have already been flushed; new calls can only be emitted before the VM is ready.");
            }
        }

        public static unsafe void Flush()
        {
            flushed = true;

            if (pending.Count == 0)
            {
                return;
            }

            var loaded = HashlinkMarshal.Code;
            if (loaded is null)
            {
                return;
            }

            var globals = HashlinkMarshal.Module.Globals;
            foreach (var entry in pending)
            {
                if (!ReferenceEquals(entry.Code, loaded))
                {
                    continue;
                }
                if ((uint)entry.GlobalIndex >= (uint)globals.Length)
                {
                    continue;
                }

                HashlinkMarshal.WriteDataDyn(
                    (void*)globals[entry.GlobalIndex].GlobalPointer,
                    entry.Callback);
            }

            pending.Clear();
        }
    }
}
