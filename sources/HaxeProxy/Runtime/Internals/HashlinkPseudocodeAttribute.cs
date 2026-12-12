namespace HaxeProxy.Runtime.Internals
{
    /// <summary>
    /// Marks a method whose body was generated from Hashlink pseudocode.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class HashlinkPseudocodeAttribute( string opcodesHash ) : Attribute
    {
        /// <summary>
        /// Gets the Base64 encoded SHA-256 hash of the source function's opcode
        /// count, opcode data and local variables, captured when the pseudocode
        /// was generated. Used to verify the bytecode was not modified before the
        /// generated body is switched in.
        /// </summary>
        public string OpcodesHash { get; } = opcodesHash;
    }
}
