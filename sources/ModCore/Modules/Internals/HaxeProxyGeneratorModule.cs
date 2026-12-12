using HashlinkNET.Bytecode;
using HashlinkNET.Compiler;
using HaxeProxy.Runtime.Internals;
using ModCore.Events;
using ModCore.Events.Interfaces;
using ModCore.Events.Interfaces.VM;
using ModCore.Storage;
using Mono.Cecil;
using System.Diagnostics;
using System.Reflection;
using System.Runtime;
using System.Security.Cryptography;

namespace ModCore.Modules.Internals
{
    [CoreModule(CoreModuleAttribute.CoreModuleKind.Preload | CoreModuleAttribute.CoreModuleKind.Important)]
    internal class HaxeProxyGeneratorModule : CoreModule<HaxeProxyGeneratorModule>,
        IOnCodeLoading,
        IOnHashlinkVMReady
    {
        public readonly CacheFile hlbootCache = new("hlboot.dat");
        public readonly CacheFile proxyCache = new("GameProxy.dll");
        public override int Priority => 10000;

        public HlCode? Code { get; private set; }

        private Assembly? proxyAssembly;

        void IOnCodeLoading.OnCodeLoading( ref ReadOnlySpan<byte> data )
        {
            var gameHash = SHA384.HashData(data);

            GameInfo.HlbootHash = gameHash;

            proxyCache.UpdateMetadata("code", gameHash);
            proxyCache.UpdateMetadata("version", GetType().Assembly.GetName().Version?.ToString() ?? "None");
            proxyCache.UpdateMetadata("generate_p", Core.Config.Value.GeneratePseudocodeAssembly ? "true" : "false");

            hlbootCache.UpdateMetadata("code", gameHash);

            if (!hlbootCache.IsValid)
            {
                hlbootCache.UpdateCache(data);
            }

            var code = Code = HlCode.FromBytes(data);
            var hlboot = data.ToArray();

            EventSystem.BroadcastEvent<IOnInjectingGameProxyMetadata, IOnInjectingGameProxyMetadata.Data>(
                new(code, hlboot, proxyCache));

            if (!proxyCache.IsValid)
            {
                Logger.Information("Generating Haxe Proxy Assembly");

                var config = new CompileConfig
                {
                    AllowParalle = true,
                    GeneratePseudocode = Core.Config.Value.GeneratePseudocodeAssembly,
                };
                EventSystem.BroadcastEvent<IOnConfiguringGameProxyCompiler, IOnConfiguringGameProxyCompiler.Data>(
                    new(code, hlboot, config));

                var asm = AssemblyDefinition.CreateAssembly(new("GameProxy", new()), "GameProxy", ModuleKind.Dll);
                var compiler = new HashlinkCompiler(code, asm, config);
                compiler.Compile();
                asm.Write(proxyCache.CachePath);

                compiler = null;
                asm.MainModule.Types.Clear();
                asm.Dispose();
                asm = null;

                GC.Collect();

                proxyCache.UpdateCache();

                if (Core.Config.Value.GeneratePseudocodeAssembly)
                {
                    File.Copy(proxyCache.CachePath, FolderInfo.Cache.GetFilePath("GamePseudocode.dll"), true);
                }
            }

            AppDomain.CurrentDomain.AssemblyResolve += CurrentDomain_AssemblyResolve;
            proxyAssembly = Assembly.LoadFrom(proxyCache.CachePath);

            Logger.Information("Loading Haxe Proxy Assembly from {path}", proxyAssembly.Location);

            // The proxy is now loaded, so mods can be constructed (their types
            // may depend on GameProxy) and register their receivers before the
            // bytecode is read into the VM.
            EventSystem.BroadcastEvent<IOnGameProxyLoaded>();

            // Allow mods to patch the parsed bytecode after the GameProxy has
            // been generated, so the proxy keeps matching the original shape.
            if (EventSystem.FindReceivers<IOnModifyingHlCode>().Any())
            {
                EventSystem.BroadcastEvent<IOnModifyingHlCode, HlCode>(code);
                data = code.ToBytes();

                File.WriteAllBytes(FolderInfo.Cache.GetFilePath("hlboot.patched.dat"), data);
            }

            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        private Assembly? CurrentDomain_AssemblyResolve( object? sender, ResolveEventArgs args )
        {
            var asmName = new AssemblyName(args.Name);
            if (asmName.Name == "GameProxy")
            {
                return proxyAssembly;
            }
            return null;
        }

        void IOnHashlinkVMReady.OnHashlinkVMReady()
        {
            Debug.Assert(proxyAssembly != null);

            Logger.Information("Initializing Haxe Proxy");

            HaxeProxyManager.Initialize(proxyAssembly);

            Logger.Information("Loading advanced modules");

            Core.LoadCoreModules(typeof(Core).Assembly, CoreModuleAttribute.CoreModuleKind.Normal);

            EventSystem.BroadcastEvent<IOnAdvancedModuleInitializing>();
        }
    }
}
