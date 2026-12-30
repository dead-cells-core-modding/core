using System.Collections.Concurrent;
using System.Threading;
using Hashlink.Marshaling;
using ModCore.Native;

namespace TestRunner
{
    /// <summary>
    /// Stress-style tests for <see cref="ExecutableMemoryManager{T}"/>:
    /// alternating allocation and release, and unique concurrent allocations.
    /// </summary>
    public unsafe class ExecutableMemoryManagerTest
    {
        public ExecutableMemoryManagerTest()
        {
            HashlinkMarshal.EnsureThreadRegistered();
        }

        [Fact]
        public void AllocFree_Alternating_ReleasesOwnership()
        {
            var manager = new ExecutableMemoryManager<int>();
            const int count = 10_000;

            for (var i = 0; i < count; i++)
            {
                var cell = manager.Alloc();
                Assert.True(cell != null);

                cell->value = i;
                Assert.Equal(i, cell->value);

                manager.Free(cell);
                Assert.Equal(-1, cell->ownerThread);
            }
        }

        [Fact]
        public void AllocFree_Concurrent_AllocatesUniqueCells()
        {
            var manager = new ExecutableMemoryManager<int>();
            const int threadCount = 8;
            const int perThread = 2_000;
            const int total = threadCount * perThread;

            using var start = new ManualResetEventSlim(false);
            using var allAllocated = new CountdownEvent(threadCount);
            var allHeld = new ConcurrentDictionary<nint, byte>();
            var errors = new ConcurrentQueue<Exception>();
            var threads = new Thread[threadCount];

            for (var t = 0; t < threadCount; t++)
            {
                var threadIndex = t;
                threads[t] = new Thread(() =>
                {
                    var cells = new nint[perThread];
                    var allocatedCount = 0;

                    try
                    {
                        start.Wait();

                        for (var i = 0; i < perThread; i++)
                        {
                            var cell = manager.Alloc();
                            if (cell == null)
                            {
                                throw new InvalidOperationException("Alloc returned null.");
                            }

                            var value = (threadIndex * perThread) + i;
                            cell->value = value;
                            if (cell->value != value)
                            {
                                throw new InvalidOperationException("Cell value round-trip failed.");
                            }

                            var ptr = (nint)cell;
                            cells[allocatedCount++] = ptr;

                            if (!allHeld.TryAdd(ptr, 0))
                            {
                                throw new InvalidOperationException(
                                    $"Duplicate cell pointer 0x{ptr:X} while all threads are holding cells.");
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Enqueue(ex);
                    }
                    finally
                    {
                        allAllocated.Signal();
                    }

                    // Keep every cell alive until all threads have allocated.
                    // Otherwise a freed cell could legitimately be reused and
                    // would look like a duplicate.
                    allAllocated.Wait();

                    try
                    {
                        for (var i = 0; i < allocatedCount; i++)
                        {
                            manager.Free((ExecutableMemoryManager<int>.Cell*)cells[i]);
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Enqueue(ex);
                    }
                })
                {
                    IsBackground = true,
                    Name = $"ExecutableMemoryManagerTest-{t}",
                };

                threads[t].Start();
            }

            start.Set();

            foreach (var thread in threads)
            {
                thread.Join();
            }

            Assert.Empty(errors);
            Assert.Equal(total, allHeld.Count);
        }
    }
}
