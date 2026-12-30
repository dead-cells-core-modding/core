#pragma warning disable CS1591

namespace ModCore.Modules
{
    public static class ModulePriorities
    {
        public const int Game = -100;

        public const int HashlinkVM = -1000;

        public const int Hlboot = 10000;

        public const int PlatformUtils = -990;

        public const int NativeHook = -1100;

        public const int HashlinkHook = -980;

        public const int Storage = -1200;

        public const int ModLoader = -50;

        public const int NativeModuleResolver = -100;

        public const int GameCodeInfo = -1;

        public const int GameCodeRuntimePatch = 0;
    }
}
