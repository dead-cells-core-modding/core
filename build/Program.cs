using Cake.Frosting;

namespace DCCM.Build;

/// <summary>
/// Entry point for the Cake Frosting build.
/// </summary>
public static class Program
{
    /// <summary>
    /// Runs the build.
    /// </summary>
    /// <param name="args">Command line arguments.</param>
    /// <returns>The process exit code.</returns>
    public static int Main(string[] args)
    {
        return new CakeHost()
            .UseContext<BuildContext>()
            .Run(args);
    }
}
