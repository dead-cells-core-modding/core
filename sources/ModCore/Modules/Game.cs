using dc;
using dc.en;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Events.Interfaces.Game;
using ModCore.Events.Interfaces.Game.Hero;
using System.Collections.Concurrent;
using System.Diagnostics;

namespace ModCore.Modules
{
    /// <summary>
    /// Manages game lifecycle hooks and the main thread synchronization context.
    /// </summary>
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Normal)]
    public class Game : CoreModule<Game>,
        IOnFrameUpdate,
        IOnAdvancedModuleInitializing
    {
        private static readonly ConcurrentQueue<(SendOrPostCallback, object?)> queues = [];
        class SyncContext : SynchronizationContext
        {
            public override void Post( SendOrPostCallback d, object? state )
            {
                queues.Enqueue((d, state));
            }
            public override void Send( SendOrPostCallback d, object? state )
            {
                if (Core.InMainThread)
                {
                    d(state);
                    return;
                }
                EventWaitHandle wait = new(false, EventResetMode.ManualReset);
                Exception? exception = null;
                queues.Enqueue((state =>
                {
                    try
                    {
                        d(state);
                    }
                    catch (Exception ex)
                    {
                        exception = ex;
                    }
                    wait.Set();
                }, state));
                wait.WaitOne();
                wait.Dispose();

                if (exception != null)
                {
                    throw new AggregateException("An exception occurred while executing a callback in the synchronization context.", exception);
                }
            }
        }
        /// <summary>
        /// Gets the synchronization context used to marshal execution to the appropriate thread or context.
        /// </summary>
        public static SynchronizationContext SynchronizationContext { get; } = new SyncContext();
        /// <inheritdoc/>
        public override int Priority => ModulePriorities.Game;

        /// <summary>
        /// Get an instance of Hero
        /// </summary>
        public Hero? HeroInstance { get; private set; }

        private void Hook_Hero_dispose( Hook_Hero.orig_dispose orig, Hero self )
        {
            EventSystem.BroadcastEvent<IOnHeroDispose>();
            HeroInstance = null;
            orig(self);
        }

        private void Hook_Hero_init( Hook_Hero.orig_init orig, Hero self )
        {
            HeroInstance = self;
            EventSystem.BroadcastEvent<IOnHeroInit>();
            orig(self);
        }

        void IOnFrameUpdate.OnFrameUpdate( double dt )
        {
            if (HeroInstance != null)
            {
                EventSystem.BroadcastEvent<IOnHeroUpdate, double>(dt);
            }
        }

        void IOnAdvancedModuleInitializing.OnAdvancedModuleInitializing()
        {
            System.Threading.SynchronizationContext.SetSynchronizationContext(SynchronizationContext);

            Hook_Boot.mainLoop += Hook_Boot_mainLoop;
            Hook_Boot.forceRender += Hook_Boot_forceRender;
            Hook_Boot.render += Hook_Boot_render;

            Hook_Hero.init += Hook_Hero_init;
            Hook_Hero.dispose += Hook_Hero_dispose;
        }

        private void Hook_Boot_render( Hook_Boot.orig_render orig, Boot self, dc.h3d.Engine e )
        {
            orig(self, e);
            FlushSyncTasks();
        }

        private void Hook_Boot_forceRender( Hook_Boot.orig_forceRender orig, Boot self )
        {
            orig(self);
            FlushSyncTasks();
        }

        private void FlushSyncTasks()
        {
            while (queues.TryDequeue(out var req))
            {
                try
                {
                    SynchronizationContext.SetSynchronizationContext(SynchronizationContext);
                    req.Item1(req.Item2);
                }
                catch (Exception ex)
                {
                    Logger.Fatal(ex, "An exception occurred during task execution.");
                    Debugger.BreakForUserUnhandledException(ex);
                    throw;
                }
            }
            SynchronizationContext.SetSynchronizationContext(SynchronizationContext);
        }

        private void Hook_Boot_mainLoop( Hook_Boot.orig_mainLoop orig, Boot self )
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(SynchronizationContext);
                FlushSyncTasks();
                orig(self);
            }
            catch (Exception ex)
            {
                Debugger.BreakForUserUnhandledException(ex);
                throw;
            }
        }
    }
}
