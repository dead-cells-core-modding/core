using BenchmarkDotNet.Attributes;

namespace DCCMBenchmark
{
    /// <summary>
    /// Measures the cost of plain, volatile and interlocked primitive memory
    /// operations. These are the building blocks for a lightweight replacement
    /// of the handle table's reader-writer lock.
    /// </summary>
    [MemoryDiagnoser]
    public class AtomicOperationBenchmarks
    {
        private const int LoopCount = 1024;

        private long value64;
        private int value32;

        private readonly long[] readData64 = new long[LoopCount];
        private readonly int[] readData32 = new int[LoopCount];
        private readonly long[] writeData64 = new long[LoopCount];
        private readonly int[] writeData32 = new int[LoopCount];

        [GlobalSetup]
        public void Setup()
        {
            value64 = 1;
            value32 = 1;

            for (var i = 0; i < LoopCount; i++)
            {
                readData64[i] = i;
                readData32[i] = i;
            }
        }

        // ---------------------------------------------------------------------
        // Plain reads and writes
        //
        // The read/write loops touch every array element so the JIT cannot
        // hoist a repeated field access or collapse repeated stores.
        // ---------------------------------------------------------------------

        [Benchmark(OperationsPerInvoke = LoopCount, Baseline = true)]
        public long Plain_Read_Int64()
        {
            var data = readData64;
            long sum = 0;
            for (var i = 0; i < data.Length; i++)
            {
                sum += data[i];
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = LoopCount)]
        public long[] Plain_Write_Int64()
        {
            var data = writeData64;
            for (var i = 0; i < data.Length; i++)
            {
                data[i] = i;
            }
            return data;
        }

        [Benchmark(OperationsPerInvoke = LoopCount)]
        public int Plain_Read_Int32()
        {
            var data = readData32;
            var sum = 0;
            for (var i = 0; i < data.Length; i++)
            {
                sum += data[i];
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = LoopCount)]
        public int[] Plain_Write_Int32()
        {
            var data = writeData32;
            for (var i = 0; i < data.Length; i++)
            {
                data[i] = i;
            }
            return data;
        }

        // ---------------------------------------------------------------------
        // Volatile reads and writes
        // ---------------------------------------------------------------------

        [Benchmark(OperationsPerInvoke = LoopCount)]
        public long Volatile_Read_Int64()
        {
            var data = readData64;
            long sum = 0;
            for (var i = 0; i < data.Length; i++)
            {
                sum += Volatile.Read(ref data[i]);
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = LoopCount)]
        public long[] Volatile_Write_Int64()
        {
            var data = writeData64;
            for (var i = 0; i < data.Length; i++)
            {
                Volatile.Write(ref data[i], i);
            }
            return data;
        }

        [Benchmark(OperationsPerInvoke = LoopCount)]
        public int Volatile_Read_Int32()
        {
            var data = readData32;
            var sum = 0;
            for (var i = 0; i < data.Length; i++)
            {
                sum += Volatile.Read(ref data[i]);
            }
            return sum;
        }

        [Benchmark(OperationsPerInvoke = LoopCount)]
        public int[] Volatile_Write_Int32()
        {
            var data = writeData32;
            for (var i = 0; i < data.Length; i++)
            {
                Volatile.Write(ref data[i], i);
            }
            return data;
        }

        // ---------------------------------------------------------------------
        // Interlocked operations
        // ---------------------------------------------------------------------

        [Benchmark]
        public long Interlocked_Read_Int64()
        {
            return Interlocked.Read(ref value64);
        }

        [Benchmark]
        public long Interlocked_Exchange_Int64()
        {
            return Interlocked.Exchange(ref value64, 1);
        }

        [Benchmark]
        public long Interlocked_CompareExchange_Int64_Success()
        {
            return Interlocked.CompareExchange(ref value64, 1, 1);
        }

        [Benchmark]
        public long Interlocked_CompareExchange_Int64_Fail()
        {
            return Interlocked.CompareExchange(ref value64, 2, 0);
        }

        [Benchmark]
        public int Interlocked_Exchange_Int32()
        {
            return Interlocked.Exchange(ref value32, 1);
        }

        [Benchmark]
        public int Interlocked_CompareExchange_Int32_Success()
        {
            return Interlocked.CompareExchange(ref value32, 1, 1);
        }

        [Benchmark]
        public int Interlocked_CompareExchange_Int32_Fail()
        {
            return Interlocked.CompareExchange(ref value32, 2, 0);
        }

        [Benchmark]
        public int Interlocked_Increment_Int32()
        {
            return Interlocked.Increment(ref value32);
        }

        [Benchmark]
        public int Interlocked_Add_Int32()
        {
            return Interlocked.Add(ref value32, 1);
        }
    }
}
