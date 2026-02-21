using K4os.Compression.LZ4;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SsdReadWriteBenchmarkUsingCompression
{
    public static class SsdStressProvider
    {
        private const int ChunkCount = 8;

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static async Task ExecuteStressTestAsync(int n, int iterations, string filePath)
        {
            long elementsCount = (long)n * n;
            int rawByteSize = (int)elementsCount * sizeof(float);
            double totalRawGB = (double)rawByteSize * iterations / 1024.0 / 1024.0 / 1024.0;
            Stopwatch totalSw = Stopwatch.StartNew();
            using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024 * 1024, FileOptions.Asynchronous))
            {
                for (int i = 1; i <= iterations; i++)
                {
                    float[] buffer = GC.AllocateUninitializedArray<float>((int)elementsCount, pinned: true);
                    byte[][] compressedResults = new byte[ChunkCount][];
                    int rowsPerChunk = n / ChunkCount;
                    Parallel.For(0, ChunkCount, c => {
                        int startRow = c * rowsPerChunk;
                        int endRow = startRow + rowsPerChunk;
                        uint prev = 0;

                        unsafe
                        {
                            fixed (float* pBuf = &buffer[startRow * n])
                            {
                                uint* pUint = (uint*)pBuf;
                                for (int r = startRow; r < endRow; r++)
                                {
                                    int rowOffset = (r - startRow) * n;
                                    for (int col = 0; col < n; col++)
                                    {
                                        uint current = BitConverter.SingleToUInt32Bits((float)(r + col));
                                        if ((col & 0x7) == 0) current ^= (uint)(r ^ col);
                                        pUint[rowOffset + col] = current ^ prev;
                                        prev = current;
                                    }
                                }
                            }
                        }

                        var sourceSpan = MemoryMarshal.Cast<float, byte>(buffer.AsSpan(startRow * n, rowsPerChunk * n));
                        byte[] target = new byte[LZ4Codec.MaximumOutputSize(sourceSpan.Length) + 4];
                        int encSize = LZ4Codec.Encode(sourceSpan, target.AsSpan(4), LZ4Level.L00_FAST);
                        MemoryMarshal.Write(target.AsSpan(0, 4), in encSize);
                        compressedResults[c] = new byte[encSize + 4];
                        Buffer.BlockCopy(target, 0, compressedResults[c], 0, encSize + 4);
                    });

                    for (int c = 0; c < ChunkCount; c++)
                        await fs.WriteAsync(compressedResults[c]);
                }
            }

            totalSw.Stop();
            FinalReport("WRITE", totalRawGB, new FileInfo(filePath).Length, totalSw.Elapsed.TotalSeconds);
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public static async Task ExecuteReadTestAsync(int n, int iterations, string filePath)
        {
            long elementsCount = (long)n * n;
            int rawByteSize = (int)elementsCount * sizeof(float);
            double totalRawGB = (double)rawByteSize * iterations / 1024.0 / 1024.0 / 1024.0;
            int rowsPerChunk = n / ChunkCount;
            Stopwatch totalSw = Stopwatch.StartNew();
            long totalRead = 0;

            using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.None, 64 * 1024 * 1024, FileOptions.SequentialScan))
            {
                for (int i = 1; i <= iterations; i++)
                {
                    float[] outputBuffer = GC.AllocateUninitializedArray<float>((int)elementsCount, pinned: true);
                    byte[][] compressedChunks = new byte[ChunkCount][];
                    for (int c = 0; c < ChunkCount; c++)
                    {
                        byte[] header = new byte[4];
                        fs.ReadExactly(header);
                        int cSize = MemoryMarshal.Read<int>(header);
                        compressedChunks[c] = new byte[cSize];
                        fs.ReadExactly(compressedChunks[c]);
                        totalRead += (cSize + 4);
                    }

                    Parallel.For(0, ChunkCount, c => {
                        int startRow = c * rowsPerChunk;
                        var targetSpan = MemoryMarshal.Cast<float, byte>(outputBuffer.AsSpan(startRow * n, rowsPerChunk * n));
                        LZ4Codec.Decode(compressedChunks[c], targetSpan);

                        unsafe
                        {
                            fixed (float* pBuf = &outputBuffer[startRow * n])
                            {
                                uint* pUint = (uint*)pBuf;
                                uint prev = 0;
                                int limit = rowsPerChunk * n;
                                for (int j = 0; j < limit; j++)
                                {
                                    uint current = pUint[j] ^ prev;
                                    pUint[j] = current;
                                    prev = current;
                                }
                            }
                        }
                    });

                    if (i == iterations)
                        Console.WriteLine($"[Verify] Ultimul element: {outputBuffer[elementsCount - 1]} (Asteptat: {32766})");
                }
            }

            totalSw.Stop();
            FinalReport("READ", totalRawGB, totalRead, totalSw.Elapsed.TotalSeconds);
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        private static void FinalReport(string label, double rawGB, long compBytes, double sec)
        {
            Console.ForegroundColor = label == "WRITE" ? ConsoleColor.Yellow : ConsoleColor.Cyan;
            Console.WriteLine($"\n--- REZULTATE {label} ---");
            Console.WriteLine($"{sec:F2}s | Logic: {rawGB / sec:F2} GB/s | Fizic: {(compBytes / 1024.0 / 1024.0) / sec:F2} MB/s");
            Console.ResetColor();
        }
    }
}
