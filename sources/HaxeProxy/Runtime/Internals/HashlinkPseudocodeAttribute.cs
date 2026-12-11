namespace HaxeProxy.Runtime.Internals
{
    /// <summary>
    /// Marks a method whose body was generated from Hashlink pseudocode.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public class HashlinkPseudocodeAttribute : Attribute
    {
    }
}
