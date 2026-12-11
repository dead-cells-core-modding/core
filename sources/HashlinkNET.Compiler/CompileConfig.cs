using HashlinkNET.Bytecode;
using HaxeDocs;
using Mono.Cecil;

namespace HashlinkNET.Compiler
{
    public class CompileConfig
    {
        public bool AllowParalle { get; set; }
        public bool GeneratePseudocode { get; set; }
        /// <summary>
        /// Decides whether pseudocode is generated for a function. Receives the
        /// emitted method definition and its source Hashlink function. A null value
        /// (the default) generates pseudocode for every function; returning true
        /// generates it for the function, while returning false skips it. Ignored
        /// when <see cref="GeneratePseudocode"/> is false.
        /// </summary>
        public Func<MethodDefinition, HlFunction, bool>? PseudocodeFilter { get; set; }
        public HaxeDocument? HaxeDocument { get; set; }


    }
}
