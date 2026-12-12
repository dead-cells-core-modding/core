using ModCore.Events.Interfaces.Game;
using ModCore.Events.Interfaces.Mods;
using ModCore.Events.Interfaces.VM;
using ModCore.Mods;
using System.Diagnostics;
using System.Reflection;

namespace ModCore.Modules.Internals.Mods
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload)]
    internal class DefaultModLoader : CoreModule<DefaultModLoader>,
        IOnRegisterModsType,
        IOnCollectedModInfo,
        IOnGameProxyLoaded,
        IOnBeforeGameInit,
        IOnInjectingGameProxyMetadata,
        IOnConfiguringGameProxyCompiler
    {
        private readonly List<DefaultModInfo> mods = [];
        private readonly List<ModBase> modInstances = [];
        private HashSet<string>? pseudocodeSet = [];

        void IOnCollectedModInfo.OnCollectedModInfo( ModInfo info )
        {
            if (info is not DefaultModInfo dinfo)
            {
                return;
            }
            mods.Add(dinfo);
            try
            {
                foreach (var a in dinfo.Assemblies)
                {
                    var path = dinfo.ModRoot!.GetFilePath(a);
                    Logger.Information("Loading assembly from {path}", path);
                    dinfo.LoadedAssemblies.Add(Assembly.LoadFrom(path));
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Unable to load mod assembly");
            }
        }

        void IOnGameProxyLoaded.OnGameProxyLoaded()
        {
            // GameProxy is now loaded, so mods whose types reference it can be
            // constructed. Doing it here registers their event receivers before
            // IOnModifyingHlCode is raised. Initialize() still waits for
            // IOnBeforeGameInit, when the Hashlink VM is ready.
            foreach (var dinfo in mods)
            {
                try
                {
                    if (dinfo.LoadedAssemblies.Count == 0)
                    {
                        continue;
                    }
                    var mt = dinfo.MainModType;
                    if (string.IsNullOrEmpty(mt))
                    {
                        Logger.Information("Loaded as library: {name}", dinfo.Name);
                        continue;
                    }
                    Type? type = null;
                    foreach (var a in dinfo.LoadedAssemblies)
                    {
                        type = a.GetType(mt, false, true);
                        if (type != null)
                        {
                            break;
                        }
                    }
                    if (type == null)
                    {
                        throw new MissingMemberException(mt, (string?)null);
                    }
                    if (!type.IsSubclassOf(typeof(ModBase)))
                    {
                        throw new InvalidOperationException("Main type does not inherit from ModBase");
                    }
                    Logger.Information("Constructing mod instance: {name}", dinfo.Name);
                    modInstances.Add((ModBase)Activator.CreateInstance(type, dinfo)!);
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Unable to load mod");
                }
            }
        }

        void IOnBeforeGameInit.OnBeforeGameInit()
        {
            foreach (var mod in modInstances)
            {
                try
                {
                    Logger.Information("Loading mod: {name} {version}", mod.Info.Name, mod.Info.Version);
                    mod.Initialize();
                    Logger.Information("Loading mod completed");
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Unable to load mod");
                }
            }
        }

        void IOnRegisterModsType.OnRegisterModsType( IOnRegisterModsType.AddModType add )
        {
            add("mod", typeof(DefaultModInfo));
            add("library", typeof(DefaultModInfo));
            add("default", typeof(DefaultModInfo));
        }

        void IOnInjectingGameProxyMetadata.OnInjectingGameProxyMetadata( IOnInjectingGameProxyMetadata.Data data )
        {
            var list = new List<string>();
            foreach(var v in mods)
            {
                if(v.PseudocodeFunctions != null)
                {
                    list.AddRange(v.PseudocodeFunctions);
                }
            }

            list.Sort(StringComparer.Ordinal);

            data.ProxyCache.UpdateMetadata("psedocode_list", string.Join('$', list));

            pseudocodeSet = [.. list];
        }

        void IOnConfiguringGameProxyCompiler.OnConfiguringGameProxyCompiler( IOnConfiguringGameProxyCompiler.Data data )
        {
            Debug.Assert(pseudocodeSet != null);

            if(pseudocodeSet.Count > 0)
            {
                var oldFilter = data.Config.PseudocodeFilter;
                if(oldFilter is null &&
                    data.Config.GeneratePseudocode)
                {
                    return; // All
                }
                data.Config.GeneratePseudocode = true;
                data.Config.PseudocodeFilter = ( md, func ) =>
                {
                    Debug.Assert(oldFilter != null);

                    if(oldFilter(md, func))
                    {
                        return true;
                    }

                    ReadOnlySpan<string> name = [
                        $"#{func.FunctionIndex}",
                        $"{md.DeclaringType.FullName}.{md.Name}",
                        $"{md.DeclaringType.FullName}",
                        ];

                    foreach(var v in name)
                    {
                        if(pseudocodeSet.Contains(v))
                        {
                            return true;
                        }
                    }
                    return false;
                };
            }
        }
    }
}
