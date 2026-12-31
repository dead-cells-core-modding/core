// This file is used by Code Analysis to maintain SuppressMessage
// attributes that are applied to this project.
// Project-level suppressions either have no target or are given
// a specific target and scoped to a namespace, type, member, etc.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

[assembly: SuppressMessage("Interoperability", "CA1401:P/Invokes 应该是不可见的")]

[assembly: InternalsVisibleTo("ModCore")]
[assembly: InternalsVisibleTo("ModCore.Mobile")]
[assembly: InternalsVisibleTo("HaxeProxy")]
[assembly: InternalsVisibleTo("TestMod")]
[assembly: InternalsVisibleTo("Haxe2CSharp")]
[assembly: InternalsVisibleTo("DCCMBenchmark")]
[assembly: InternalsVisibleTo("TestRunner")]
