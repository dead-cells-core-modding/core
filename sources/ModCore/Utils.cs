
using Hashlink;
using Hashlink.Proxy.Objects;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Security.Cryptography;

namespace ModCore
{
    internal static class Utils
    {
        public static Type?[] SafeGetAllTypes( this Assembly assembly )
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                return ex.Types;
            }
        }
    }
}
