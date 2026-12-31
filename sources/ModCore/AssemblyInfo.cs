

using ModCore.Events.Interfaces.VM;
using ModCore.Storage;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("TestRunner")]
[assembly: InternalsVisibleTo("TestRunnerShared")]
[assembly: InternalsVisibleTo("DCCMBenchmark")]
[assembly: InternalsVisibleTo("ModCore.Game")]
[assembly: InternalsVisibleTo("ModCore.Desktop")]
[assembly: InternalsVisibleTo("ModCore.Mobile")]
[assembly: InternalsVisibleTo("DCCMShell")]
[assembly: InternalsVisibleTo("DccmMobileTestApp")]
[assembly: InternalsVisibleTo("ModCore.Desktop")]
[assembly: InternalsVisibleTo("ModCore.Mobile")]

[assembly: TypeForwardedTo(typeof(IOnCodeLoading))]
[assembly: TypeForwardedTo(typeof(FolderInfo))]
[assembly: TypeForwardedTo(typeof(CacheFile))]
