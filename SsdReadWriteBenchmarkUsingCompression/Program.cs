using SsdReadWriteBenchmarkUsingCompression;
using System.Runtime.CompilerServices;

class Program
{
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    static async Task Main(string[] args)
    {
        string testFolder = @"C:\SSD_Stress_Test";
        if (!Directory.Exists(testFolder))
            Directory.CreateDirectory(testFolder);
        string filePath = Path.Combine(testFolder, "stress_test_data.lz4");
        int matrixSize = 16384;
        int iterations = 20;

        try
        {
            await SsdStressProvider.ExecuteStressTestAsync(matrixSize, iterations, filePath);
            Console.WriteLine("\n--- PAUZA 2s PENTRU FLUSH CACHE ---");
            await Task.Delay(2000); 
            await SsdStressProvider.ExecuteReadTestAsync(matrixSize, iterations, filePath);
            if (File.Exists(filePath))
            {
                FileInfo fi = new FileInfo(filePath);
                Console.WriteLine($"\n[INFO] Curatare fisier de test ({fi.Length / (1024.0 * 1024.0):F2} MB)...");
            }
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"\n[ERROR] A aparut o problema: {ex.Message}");
            if (ex.InnerException != null) Console.WriteLine($"Detalii: {ex.InnerException.Message}");
            Console.ResetColor();
        }
        Console.WriteLine("\n===========================================================");
        Console.WriteLine("Benchmark complet finalizat. Apasa orice tasta pentru inchidere...");
        Console.WriteLine("===========================================================");
        Console.ReadKey();
    }
}