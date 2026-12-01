using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;

namespace RC3PO.Barcode.Benchmarks;

/// <summary>
/// Full statistics plus every in-process diagnoser: GC generations and allocated bytes, thread-pool work and lock
/// contention, and exceptions thrown (a library that throws internally would show here).
/// </summary>
public static class DetailedConfig
{
    public static IConfig Create() => DefaultConfig.Instance
        .AddColumn(StatisticColumn.Median, StatisticColumn.Min, StatisticColumn.Max, StatisticColumn.P95,
            StatisticColumn.OperationsPerSecond)
        .AddDiagnoser(new MemoryDiagnoser(new MemoryDiagnoserConfig(displayGenColumns: true)))
        .AddDiagnoser(ThreadingDiagnoser.Default)
        .AddDiagnoser(ExceptionDiagnoser.Default); // DefaultConfig already exports GitHub markdown, CSV and HTML
}
