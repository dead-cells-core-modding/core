using Hashlink;
using Hashlink.Marshaling;
using Hashlink.Reflection.Types;
using HaxeProxy.Runtime;
using HaxeProxy.Runtime.Internals;
using System.Reflection;

namespace TestRunner
{
    /// <summary>
    /// Checks the mapping between generated C# delegate types and the HL function
    /// types bound to them. Several HL function types can share one generated
    /// C# delegate type (for example when pointer-like argument kinds are
    /// flattened), so the C# type's representative HL type must be safely
    /// castable to and from every bound HFUN type.
    /// </summary>
    public unsafe class HaxeProxyFunctionBindingTest
    {
        private sealed record HfunBindingGroup(
            Type ManagedType,
            IReadOnlyList<HashlinkFuncType> HfunTypes );

        private static Assembly GetGameProxyAssembly()
        {
            var asm = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "GameProxy");
            Assert.NotNull(asm);
            return asm!;
        }

        private static List<HfunBindingGroup> GetSharedHfunBindingGroups()
        {
            var asm = GetGameProxyAssembly();
            var module = HashlinkMarshal.Module;

            return asm.GetCustomAttributes<HaxeProxyBindingAttribute>()
                .Where(a => a.TypeIndex >= 0 && a.TypeIndex < module.Types.Length)
                .Select(a => (a.Type, HlType: module.Types[a.TypeIndex]))
                .Where(x => x.HlType.TypeKind == TypeKind.HFUN && x.HlType is HashlinkFuncType)
                .Select(x => (x.Type, FuncType: (HashlinkFuncType)x.HlType))
                .GroupBy(x => x.Type)
                .Where(g => g.Select(x => x.FuncType.TypeIndex).Distinct().Count() > 1)
                .Select(g => new HfunBindingGroup(
                    g.Key,
                    g.GroupBy(x => x.FuncType.TypeIndex)
                        .Select(x => x.First().FuncType)
                        .ToList()))
                .ToList();
        }

        [Fact]
        public void SharedCSharpDelegateTypes_AreSafeCastableWithAllBoundHfuns()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var groups = GetSharedHfunBindingGroups();

            Assert.NotEmpty(groups);
            Assert.True(
                groups.Any(g => g.HfunTypes.Select(t => t.Name).Distinct().Count() > 1),
                "No shared C# delegate type has HFUN bindings with different HL signatures; " +
                "the HL-kind compatibility path would not be exercised.");

            var failures = new List<string>();

            foreach (var group in groups)
            {
                var managedType = group.ManagedType;

                HashlinkType resolved;
                try
                {
                    resolved = HaxeProxyUtils.GetHashlinkType(managedType);
                }
                catch (Exception ex)
                {
                    failures.Add(
                        $"{managedType.FullName}: GetHashlinkType() threw " +
                        $"{ex.GetType().Name}: {ex.Message}");
                    continue;
                }

                if (resolved is not HashlinkFuncType representative ||
                    resolved.TypeKind != TypeKind.HFUN)
                {
                    failures.Add(
                        $"{managedType.FullName}: C# type resolved to " +
                        $"{resolved.TypeKind} #{resolved.TypeIndex} ({resolved.Name}), expected HFUN.");
                    continue;
                }

                if (!group.HfunTypes.Any(t => t.TypeIndex == representative.TypeIndex))
                {
                    failures.Add(
                        $"{managedType.FullName}: C# representative HFUN #{representative.TypeIndex} " +
                        $"({representative.Name}) is not one of the HFUN bindings for this C# type.");
                }

                foreach (var hfun in group.HfunTypes)
                {
                    if (!HashlinkNative.hl_safe_cast(hfun.NativeType, representative.NativeType))
                    {
                        failures.Add(
                            $"{managedType.FullName}: HL HFUN #{hfun.TypeIndex} ({hfun.Name}) -> " +
                            $"C# representative HFUN #{representative.TypeIndex} ({representative.Name}) " +
                            $"failed hl_safe_cast.");
                    }

                    if (!HashlinkNative.hl_safe_cast(representative.NativeType, hfun.NativeType))
                    {
                        failures.Add(
                            $"{managedType.FullName}: C# representative HFUN #{representative.TypeIndex} " +
                            $"({representative.Name}) -> HL HFUN #{hfun.TypeIndex} ({hfun.Name}) " +
                            $"failed hl_safe_cast.");
                    }

                    var proxyType = HaxeProxyUtils.GetProxyType(hfun);
                    if (proxyType != managedType)
                    {
                        failures.Add(
                            $"{managedType.FullName}: HL HFUN #{hfun.TypeIndex} maps to " +
                            $"{proxyType?.FullName ?? "<null>"} instead of the expected C# type.");
                    }
                }
            }

            Assert.True(
                failures.Count == 0,
                $"Found {failures.Count} HFUN/C# type mapping failure(s) across " +
                $"{groups.Count} shared C# delegate type(s):" +
                Environment.NewLine +
                string.Join(Environment.NewLine, failures));
        }

        [Fact]
        public void CSharpDelegateTypes_WithHfunAndHmethodBindings_ResolveToHfun()
        {
            HashlinkMarshal.EnsureThreadRegistered();

            var asm = GetGameProxyAssembly();
            var module = HashlinkMarshal.Module;

            var delegateTypes = asm.GetCustomAttributes<HaxeProxyBindingAttribute>()
                .Where(a => a.TypeIndex >= 0 && a.TypeIndex < module.Types.Length)
                .Select(a => (a.Type, Kind: module.Types[a.TypeIndex].TypeKind))
                .Where(x => typeof(Delegate).IsAssignableFrom(x.Type))
                .GroupBy(x => x.Type)
                .Where(g => g.Any(x => x.Kind == TypeKind.HFUN) &&
                            g.Any(x => x.Kind == TypeKind.HMETHOD))
                .Select(g => g.Key)
                .ToList();

            Assert.NotEmpty(delegateTypes);

            var failures = new List<string>();
            foreach (var delegateType in delegateTypes)
            {
                HashlinkType resolved;
                try
                {
                    resolved = HaxeProxyUtils.GetHashlinkType(delegateType);
                }
                catch (Exception ex)
                {
                    failures.Add(
                        $"{delegateType.FullName}: GetHashlinkType() threw " +
                        $"{ex.GetType().Name}: {ex.Message}");
                    continue;
                }

                if (resolved.TypeKind != TypeKind.HFUN)
                {
                    failures.Add(
                        $"{delegateType.FullName}: resolved to {resolved.TypeKind} " +
                        $"#{resolved.TypeIndex} ({resolved.Name}); expected HFUN.");
                }
            }

            Assert.True(
                failures.Count == 0,
                $"Found {failures.Count} C# delegate type(s) with HFUN and HMETHOD " +
                $"bindings that did not resolve to HFUN:" +
                Environment.NewLine +
                string.Join(Environment.NewLine, failures));
        }
    }
}
