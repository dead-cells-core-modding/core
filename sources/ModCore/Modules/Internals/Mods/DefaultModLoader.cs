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
        IOnBeforeGameInit,
        IOnInjectingGameProxyMetadata,
        IOnConfiguringGameProxyCompiler
    {
        private readonly List<DefaultModInfo> mods = [];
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

        void IOnBeforeGameInit.OnBeforeGameInit()
        {

            foreach (var v in mods)
            {
                try
                {
                    if (v.LoadedAssemblies.Count == 0)
                    {
                        continue;
                    }
                    Logger.Information("Loading mod: {name} {version}", v.Name, v.Version);
                    var mt = v.MainModType;
                    if (string.IsNullOrEmpty(mt))
                    {
                        Logger.Information("Loaded as library");
                        continue;
                    }
                    Type? type = null;
                    foreach (var a in v.LoadedAssemblies)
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
                    Logger.Information("Constructing mod instance");
                    var mod = (ModBase)Activator.CreateInstance(type, v)!;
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
