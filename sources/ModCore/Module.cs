using ModCore.Events;
using Serilog;

namespace ModCore
{
    /// <summary>
    /// Base class for all modules
    /// </summary>
    /// <typeparam name="TModule">The concrete module type.</typeparam>
    public abstract class Module<TModule> : Module where TModule : Module<TModule>
    {
        /// <summary>
        /// Get the module's logger
        /// </summary>
        public static new ILogger Logger { get; } = Log.ForContext("SourceContext", typeof(TModule).Name);

        /// <summary>
        /// Initializes a new instance of the <see cref="Module{TModule}"/> class.
        /// </summary>
        /// <exception cref="InvalidOperationException">Module initialized multiple times</exception>
        public Module()
        {
            if (instance != null && instance != this)
            {
                throw new InvalidOperationException($"Module '{typeof(TModule).FullName}' has already been initialized.");
            }
            instance = (TModule)this;
        }
        private static TModule? instance;

        /// <summary>
        /// Get an instance of a module
        /// </summary>
        public static TModule Instance {
            get {
                instance ??= EventSystem.FindReceiver<TModule>();
                return instance ?? throw new NullReferenceException($"No instance of module '{typeof(TModule).FullName}' was found.");
            }
        }
    }
    /// <summary>
    /// Base class for all modules
    /// </summary>
    public abstract class Module : IEventReceiver
    {

        /// <inheritdoc/>
        public virtual int Priority => 0;

        /// <summary>
        /// Get the module's logger
        /// </summary>
        public ILogger Logger {
            get; private set;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="Module"/> class and registers it as an event receiver.
        /// </summary>
        public Module()
        {
            Logger = Log.ForContext("SourceContext", GetType().Name);
            EventSystem.AddReceiver(this);
        }
    }
}
