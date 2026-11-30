using System;

internal static class Program
{
    private static int _checks;
    internal static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); _checks++; }
    private static void Main()
    {
        try
        {
            BudgetTests.Run();
            ScannerTests.Run();
            EntryPointTests.Run();
            LoadingProgressTests.Run();
            MetadataTests.Run();
#if NETFX_RUNTIME
            RuntimeTests.Run();
            CatalogRuntimeTests.Run();
#endif
            Console.WriteLine("PASS " + _checks + " mod interception checks; owned fixtures only, no game execution");
        }
        catch (Exception error) { Console.WriteLine(error); Environment.ExitCode = 1; }
    }
}
