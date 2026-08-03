using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace HKMirror.Generator
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try
            {
                var options = Options.Parse(args);
                return Run(options);
            }
            catch (HelpRequestedException)
            {
                PrintUsage();
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine("HKMirror.Generator failed:");
                Console.Error.WriteLine(exception);
                Console.Error.WriteLine();
                PrintUsage();
                return 1;
            }
        }

        private static int Run(Options options)
        {
            CleanGeneratedSources(options.OutputDirectory);
            var report = new GenerationReport();
            var assemblyPath = Path.Combine(options.ManagedDirectory, "Assembly-CSharp.dll");

            using (new AssemblyResolver(options.ManagedDirectory, options.BepInExCoreDirectory))
            {
                Console.WriteLine("Loading " + assemblyPath);
                var gameAssembly = Assembly.LoadFrom(assemblyPath);
                var types = TypeCatalog.ReadGameTypes(gameAssembly, options, report);

                if (options.GeneratePlayerData)
                {
                    PlayerDataEmitter.Emit(types, options.OutputDirectory, report);
                }

                if (options.GenerateReflection)
                {
                    ReflectionEmitter.Emit(types, options.OutputDirectory, report);
                }

                if (options.GenerateHooks)
                {
                    HookEmitter.Emit(types, options.OutputDirectory, report);
                }
            }

            report.Write(options.OutputDirectory, assemblyPath, options.TypeFilters);
            Console.WriteLine("Generation complete: " + options.OutputDirectory);
            Console.WriteLine("See GENERATION_REPORT.txt for skipped signatures and totals.");
            return 0;
        }

        private static void CleanGeneratedSources(string outputDirectory)
        {
            Directory.CreateDirectory(outputDirectory);
            foreach (var file in Directory.EnumerateFiles(outputDirectory, "*.g.cs", SearchOption.AllDirectories).ToArray())
            {
                File.Delete(file);
            }
        }

        private static void PrintUsage()
        {
            Console.WriteLine("HKMirror.Generator");
            Console.WriteLine("  --managed <Hollow Knight/hollow_knight_Data/Managed>");
            Console.WriteLine("  --output <HKMirror/Generated>");
            Console.WriteLine("  [--bepinex-core <Hollow Knight/BepInEx/core>]");
            Console.WriteLine("  [--features all|playerdata,reflection,hooks]");
            Console.WriteLine("  [--type <full-or-partial-type-name>] (repeatable)");
        }
    }
}
