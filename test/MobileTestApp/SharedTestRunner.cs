using Hashlink.Marshaling;

using Android.Util;
using System.Reflection;
using System.Text;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

namespace DccmMobileTestApp
{
    internal static class SharedTestRunner
    {
        private const string Tag = DccmHostRunner.Tag;

        private sealed class XunitOptions : ITestFrameworkDiscoveryOptions, ITestFrameworkExecutionOptions
        {
            private readonly Dictionary<string, string> values = new(StringComparer.Ordinal);

            public TValue? GetValue<TValue>( string name )
            {
                if (!values.TryGetValue(name, out var value))
                {
                    return default;
                }

                var target = Nullable.GetUnderlyingType(typeof(TValue)) ?? typeof(TValue);
                return (TValue)Convert.ChangeType(value, target, System.Globalization.CultureInfo.InvariantCulture);
            }

            public void SetValue<TValue>( string name, TValue value )
            {
                values[name] = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
            }

            public string ToJson() => "{}";
        }

        private sealed class ResultSink( string resultsPath ) : IMessageSink
        {
            private readonly Lock sync = new();
            private readonly StringBuilder output = new();
            private readonly Dictionary<string, string> names = new(StringComparer.Ordinal);
            private int passed;
            private int failed;
            private int skipped;

            public int ExitCode => failed == 0 ? 0 : 1;
            public int Passed => passed;
            public int Failed => failed;
            public int Skipped => skipped;

            public bool OnMessage( IMessageSinkMessage message )
            {
                switch (message)
                {
                    case ITestStarting testStarting:
                        names[testStarting.TestUniqueID] = testStarting.TestDisplayName;
                        Append("START " + testStarting.TestDisplayName);
                        break;
                    case ITestPassed testPassed:
                        Interlocked.Increment(ref passed);
                        Write("PASS", GetName(testPassed.TestUniqueID, testPassed.TestUniqueID), testPassed.ExecutionTime);
                        break;
                    case ITestFailed testFailed:
                        Interlocked.Increment(ref failed);
                        Write("FAIL", GetName(testFailed.TestUniqueID, testFailed.TestUniqueID), testFailed.ExecutionTime);
                        for (var i = 0; i < testFailed.Messages.Length; i++)
                        {
                            var type = i < testFailed.ExceptionTypes.Length ? testFailed.ExceptionTypes[i] : "";
                            Append($"  {type}: {testFailed.Messages[i]}");
                            if (i < testFailed.StackTraces.Length && !string.IsNullOrEmpty(testFailed.StackTraces[i]))
                            {
                                Append(testFailed.StackTraces[i]!);
                            }
                        }
                        break;
                    case ITestSkipped testSkipped:
                        Interlocked.Increment(ref skipped);
                        Write("SKIP", GetName(testSkipped.TestUniqueID, testSkipped.TestUniqueID), testSkipped.ExecutionTime);
                        Append("  " + testSkipped.Reason);
                        break;
                    case ITestOutput testOutput:
                        if (!string.IsNullOrEmpty(testOutput.Output))
                        {
                            Append("OUT " + testOutput.Output);
                        }
                        break;
                    case ITestAssemblyFinished finished:
                        Write("SUMMARY",
                            $"total={finished.TestsTotal} passed={passed} failed={failed} skipped={skipped} time={finished.ExecutionTime:0.###}s",
                            0);
                        Append($"EXIT={ExitCode}");
                        break;
                }
                return true;
            }

            private string GetName( string id, string fallback )
                => names.TryGetValue(id, out var name) ? name : fallback;

            private void Write( string kind, string name, decimal time )
            {
                var line = $"{kind} {name} ({time:0.###}s)";
                Append(line);
                Log.Info(Tag, "xunit." + line);
            }

            private void Append( string line )
            {
                lock (sync)
                {
                    output.AppendLine(line);
                    File.WriteAllText(resultsPath, output.ToString());
                }
            }
        }

        public static void Run( string testAssemblyPath, string resultsPath )
        {
            try
            {
                Log.Info(Tag, "xunit.runner.begin " + testAssemblyPath);
                File.WriteAllText(resultsPath, "RUNNER-BEGIN" + Environment.NewLine);
                HashlinkMarshal.EnsureThreadRegistered();
                ThreadPool.GetMinThreads(out var workerMin, out var ioMin);
                Log.Info(Tag, $"xunit.threadpool.min before workers={workerMin} io={ioMin} cpu={Environment.ProcessorCount}");
                ThreadPool.SetMinThreads(Math.Max(workerMin, 64), Math.Max(ioMin, 64));
                RunAsync(testAssemblyPath, resultsPath).GetAwaiter().GetResult();
                Log.Info(Tag, "xunit.runner.end");
            }
            catch (Exception ex)
            {
                Log.Info(Tag, "xunit.runner.fail " + ex);
                try
                {
                    File.AppendAllText(resultsPath, "RUNNER-FAIL " + ex + Environment.NewLine);
                }
                catch (Exception)
                {
                }
            }
        }

        private static async Task<int> RunAsync( string testAssemblyPath, string resultsPath )
        {
            var sink = new ResultSink(resultsPath);
            TestContext.SetForInitialization(sink, true, true);

            Log.Info(Tag, "xunit.loading.assembly");
            var testAssembly = Assembly.LoadFrom(testAssemblyPath);
            Log.Info(Tag, "xunit.loaded.assembly " + testAssembly.FullName);
            var framework = new XunitTestFramework();
            var discoverer = framework.GetDiscoverer(testAssembly);
            Log.Info(Tag, "xunit.discovering");
            var discoveryOptions = new XunitOptions();
            discoveryOptions.SetValue(TestOptionsNames.Discovery.PreEnumerateTheories, true);
            discoveryOptions.SetValue(TestOptionsNames.Discovery.SynchronousMessageReporting, true);

            var testCases = new List<ITestCase>();
            var findTask = discoverer.Find(testCase =>
            {
                testCases.Add(testCase);
                if (testCases.Count <= 3 || testCases.Count % 25 == 0)
                {
                    Log.Info(Tag, $"xunit.discovered {testCases.Count} {testCase.TestCaseDisplayName}");
                }
                return ValueTask.FromResult(true);
            }, discoveryOptions, null, CancellationToken.None);
            Log.Info(Tag, "xunit.discover.calling");
            if (!findTask.IsCompleted)
            {
                var deadline = Environment.TickCount64 + 60_000;
                while (!findTask.IsCompleted && Environment.TickCount64 < deadline)
                {
                    Thread.Sleep(10);
                }
            }
            if (!findTask.IsCompleted)
            {
                Log.Info(Tag, "xunit.discover.timeout");
                return 2;
            }
            findTask.GetAwaiter().GetResult();
            Log.Info(Tag, "xunit.discover.returned");

            Log.Info(Tag, $"xunit.discovery.count={testCases.Count}");
            File.WriteAllText(resultsPath, $"DISCOVERED {testCases.Count}{Environment.NewLine}");

            var executionOptions = new XunitOptions();
            executionOptions.SetValue(TestOptionsNames.Execution.DisableParallelization, true);
            executionOptions.SetValue(TestOptionsNames.Execution.MaxParallelThreads, 1);
            executionOptions.SetValue(TestOptionsNames.Execution.SynchronousMessageReporting, true);
            executionOptions.SetValue(TestOptionsNames.Execution.StopOnFail, false);

            TestContext.SetForInitialization(sink, true, true);
            var executor = framework.GetExecutor(testAssembly);
            Log.Info(Tag, "xunit.running");
            var runTask = executor.RunTestCases(testCases, sink, executionOptions, CancellationToken.None);
            var runDeadline = Environment.TickCount64 + 180_000;
            while (!runTask.IsCompleted && Environment.TickCount64 < runDeadline)
            {
                Thread.Sleep(50);
            }
            if (!runTask.IsCompleted)
            {
                Log.Info(Tag, "xunit.run.timeout");
                return 3;
            }
            runTask.GetAwaiter().GetResult();

            Log.Info(Tag, $"xunit.result passed={sink.Passed} failed={sink.Failed} skipped={sink.Skipped} exit={sink.ExitCode}");
            return sink.ExitCode;
        }
    }
}
