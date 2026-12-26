// Copyright © Erickson Lopez. MIT License.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using EricksonLopez.Xml.Showcase.Levels;

namespace EricksonLopez.Xml.Showcase;

public static class Program
{
    private static readonly ILevel[] Levels =
    [
        new LevelAdapter(0, "Conceptual Foundations & Anti-XXE Threat Modeling", Level00Conceptual.RunAsync),
        new LevelAdapter(1, "Standalone Quick Start (No DI)", Level01QuickStart.RunAsync),
        new LevelAdapter(2, "Full Configuration, DI & Native AOT JSON", Level02FullConfiguration.RunAsync),
        new LevelAdapter(3, "Real-World Enterprise Use Cases", Level03RealWorldUseCases.RunAsync),
        new LevelAdapter(4, "Advanced Integration & Input Modalities", Level04AdvancedIntegration.RunAsync),
        new LevelAdapter(5, "Concurrent Processing & Cooperative Cancellation", Level05ProcessingAndConcurrency.RunAsync),
        new LevelAdapter(6, "Error Taxonomy & Anti-XXE Security Defenses", Level06ErrorHandlingAndClassification.RunAsync),
        new LevelAdapter(7, "Scalability, Throughput & Memory Efficiency", Level07ScalabilityAndThroughput.RunAsync),
        new LevelAdapter(8, "Customization & Extensibility via Decorators", Level08CustomizationAndExtensibility.RunAsync),
        new LevelAdapter(9, "Architectural Boundaries & Consumer Integration", Level09ArchitecturalBoundariesAndConsumers.RunAsync),
        new LevelAdapter(10, "Enterprise Architecture & Defensive Perimeter Pipeline", Level10EnterpriseArchitecture.RunAsync),
        new LevelAdapter(11, "Comprehensive Public API Coverage Gate", Level11ComprehensiveApiGate.RunAsync),
    ];

    private static readonly Dictionary<string, int> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["0"] = 0,
        ["level00"] = 0,
        ["conceptual"] = 0,
        ["1"] = 1,
        ["level01"] = 1,
        ["quickstart"] = 1,
        ["2"] = 2,
        ["level02"] = 2,
        ["configuration"] = 2,
        ["3"] = 3,
        ["level03"] = 3,
        ["usecases"] = 3,
        ["4"] = 4,
        ["level04"] = 4,
        ["integration"] = 4,
        ["5"] = 5,
        ["level05"] = 5,
        ["concurrency"] = 5,
        ["6"] = 6,
        ["level06"] = 6,
        ["errors"] = 6,
        ["7"] = 7,
        ["level07"] = 7,
        ["scalability"] = 7,
        ["8"] = 8,
        ["level08"] = 8,
        ["customization"] = 8,
        ["9"] = 9,
        ["level09"] = 9,
        ["boundaries"] = 9,
        ["extensions"] = 9,
        ["10"] = 10,
        ["level10"] = 10,
        ["enterprise"] = 10,
        ["11"] = 11,
        ["level11"] = 11,
        ["coverage"] = 11,
        ["api-gate"] = 11,
    };

    public static async Task<int> Main(string[] args)
    {
        PrintBanner();

        var totalStopwatch = Stopwatch.StartNew();

        try
        {
            if (args.Length == 0)
            {
                if (Console.IsInputRedirected)
                {
                    await RunAllLevelsAsync();
                }
                else
                {
                    return await RunInteractiveMenuAsync();
                }
            }
            else
            {
                string arg = args[0].Trim();
                if (arg.Equals("--all", StringComparison.OrdinalIgnoreCase)
                    || arg.Equals("-a", StringComparison.OrdinalIgnoreCase)
                    || arg.Equals("all", StringComparison.OrdinalIgnoreCase))
                {
                    await RunAllLevelsAsync();
                }
                else if (Aliases.TryGetValue(arg, out int levelIndex))
                {
                    await Levels[levelIndex].RunAsync();
                }
                else
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.Error.WriteLine($"[ERROR] Unknown showcase level '{args[0]}'.");
                    Console.Error.WriteLine("Valid arguments: --all, -a, all, 0..11, level00..level11, conceptual, quickstart, configuration, usecases, integration, concurrency, errors, scalability, customization, boundaries, enterprise, coverage.");
                    Console.ResetColor();
                    return 2;
                }
            }

            totalStopwatch.Stop();
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("\n================================================================================");
            Console.WriteLine("  SUMMARY: All requested levels executed successfully.");
            Console.WriteLine($"  Total Showcase execution time: {totalStopwatch.ElapsedMilliseconds} ms");
            Console.WriteLine("================================================================================\n");
            Console.ResetColor();

            return 0;
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"\n[FATAL] Error in Showcase execution: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
            Console.ResetColor();
            return 1;
        }
    }

    private static void PrintBanner()
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine(@"
╔══════════════════════════════════════════════════════════════════════════════════╗
║               ERICKSONLOPEZ.XML.VALIDATION — OFFICIAL SHOWCASE                   ║
║               Reference Implementation & Executable Documentation                ║
╚══════════════════════════════════════════════════════════════════════════════════╝");
        Console.ResetColor();
    }

    private static async Task RunAllLevelsAsync()
    {
        foreach (var level in Levels)
        {
            var levelSw = Stopwatch.StartNew();
            await level.RunAsync();
            levelSw.Stop();
            Console.WriteLine($"[TIMING] Level {level.LevelNumber:D2} ({level.Title}) completed in {levelSw.ElapsedMilliseconds} ms.");
        }
    }

    private static async Task<int> RunInteractiveMenuAsync()
    {
        while (true)
        {
            if (!Console.IsOutputRedirected)
            {
                Console.Clear();
                PrintBanner();
            }

            Console.WriteLine("Select a showcase level to execute:");
            foreach (var level in Levels)
            {
                Console.WriteLine($"  [{level.LevelNumber,2}] {level.Title}");
            }
            Console.WriteLine("  [ A] Run all levels (00-11)");
            Console.WriteLine("  [ Q] Quit");
            Console.Write("\nChoice: ");

            string? input = Console.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(input) || input.Equals("Q", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (input.Equals("A", StringComparison.OrdinalIgnoreCase) || input.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                await RunAllLevelsAsync();
                return 0;
            }

            if (Aliases.TryGetValue(input, out int idx))
            {
                await Levels[idx].RunAsync();
                Console.WriteLine("Press ENTER to return to the menu (or Ctrl+C to exit)...");
                _ = Console.ReadLine();
            }
        }
    }

    private sealed class LevelAdapter : ILevel
    {
        private readonly Func<Task> _runner;

        public LevelAdapter(int levelNumber, string title, Func<Task> runner)
        {
            LevelNumber = levelNumber;
            Title = title;
            _runner = runner;
        }

        public int LevelNumber { get; }
        public string Title { get; }
        public Task RunAsync() => _runner();
    }
}
