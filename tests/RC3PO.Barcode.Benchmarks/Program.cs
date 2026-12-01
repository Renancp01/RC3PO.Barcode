using BenchmarkDotNet.Running;
using RC3PO.Barcode.Benchmarks;

// `-- --validate` checks every measured output; `-- --gc-report` runs the sustained-load GC report;
// anything else goes to BenchmarkDotNet with the detailed config (e.g. `--filter *`).
if (args.Contains("--validate")) return Validation.Run();
if (args.Contains("--gc-report")) return GcReport.Run();

BenchmarkSwitcher.FromAssembly(typeof(Inputs).Assembly).Run(args, DetailedConfig.Create());
return 0;
