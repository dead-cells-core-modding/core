using ModCore.Modules;
using System.Reflection;

namespace ModCore.Abstractions
{
    /// <summary>
    /// Holds the feature-specific platform implementations. The platform core modules in
    /// <c>ModCore.Desktop</c> and <c>ModCore.Mobile</c> register the implementations through
    /// <see cref="Register{T}"/>; the shortcut properties read them through <see cref="Get{T}"/>.
    /// </summary>
    internal static class Platform
    {
        private static readonly Dictionary<Type, Func<object>> factories = [];
        private static readonly Dictionary<Type, object> instances = [];

        /// <summary>
        /// Gets the name of the platform assembly that contains the implementations and platform modules.
        /// </summary>
        internal static string AssemblyName =>
            (Core.CurrentPlatformOS & CoreModuleAttribute.SupportOSKind.Android) != 0
                ? "ModCore.Mobile"
                : "ModCore.Desktop";

        /// <summary>
        /// Loads the platform assembly so its core modules are visible to <see cref="Core.LoadCoreModules(CoreModuleAttribute.CoreModuleKind)"/>.
        /// </summary>
        internal static void EnsureLoaded()
        {
            _ = Assembly.Load(AssemblyName);
        }

        /// <summary>
        /// Registers an implementation for every feature interface it implements in this namespace.
        /// </summary>
        /// <typeparam name="T">The implementation type, which must have a parameterless constructor.</typeparam>
        internal static void Register<T>() where T : new()
        {
            var implementation = typeof(T);
            foreach (var abstraction in implementation.GetInterfaces())
            {
                if (abstraction.Namespace == typeof(Platform).Namespace)
                {
                    factories[abstraction] = static () => new T();
                }
            }
        }

        /// <summary>
        /// Gets the registered implementation of the specified feature interface, creating it on first use.
        /// </summary>
        /// <typeparam name="T">The feature interface to resolve.</typeparam>
        /// <returns>The registered implementation.</returns>
        internal static T Get<T>() where T : class
        {
            lock (instances)
            {
                if (instances.TryGetValue(typeof(T), out var instance))
                {
                    return (T)instance;
                }

                if (!factories.TryGetValue(typeof(T), out var factory))
                {
                    throw new InvalidOperationException(
                        $"Platform abstraction {typeof(T).Name} is not registered. " +
                        $"The platform core module in {AssemblyName} must register it.");
                }

                var service = (T)factory();
                instances.Add(typeof(T), service);
                return service;
            }
        }

        internal static IPlatformUtils PlatformUtils => Get<IPlatformUtils>();

        internal static ISplashUtils SplashUtils => Get<ISplashUtils>();

        internal static IPakUtils PakUtils => Get<IPakUtils>();

        internal static ITextUtils TextUtils => Get<ITextUtils>();

        internal static IFileUtils FileUtils => Get<IFileUtils>();

        internal static IOptionsWidgetUtils OptionsWidgetUtils => Get<IOptionsWidgetUtils>();
    }
}
