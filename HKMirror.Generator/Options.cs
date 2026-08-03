using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HKMirror.Generator
{
    internal sealed class Options
    {
        public string ManagedDirectory { get; private set; }
        public string BepInExCoreDirectory { get; private set; }
        public string OutputDirectory { get; private set; }
        public bool GeneratePlayerData { get; private set; } = true;
        public bool GenerateReflection { get; private set; } = true;
        public bool GenerateHooks { get; private set; } = true;
        public IReadOnlyList<string> TypeFilters { get; private set; } = Array.Empty<string>();

        public static Options Parse(string[] args)
        {
            var values = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < args.Length; i++)
            {
                var arg = args[i];
                if (!arg.StartsWith("--", StringComparison.Ordinal))
                {
                    throw new ArgumentException("Unexpected argument: " + arg);
                }

                var key = arg.Substring(2);
                if (string.Equals(key, "help", StringComparison.OrdinalIgnoreCase) || key == "h")
                {
                    throw new HelpRequestedException();
                }

                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    throw new ArgumentException("Missing value for --" + key);
                }

                if (!values.TryGetValue(key, out var list))
                {
                    list = new List<string>();
                    values[key] = list;
                }

                list.Add(args[++i]);
            }

            var options = new Options
            {
                ManagedDirectory = FullPath(Required(values, "managed")),
                OutputDirectory = FullPath(Required(values, "output")),
                BepInExCoreDirectory = Optional(values, "bepinex-core")
            };

            if (!string.IsNullOrWhiteSpace(options.BepInExCoreDirectory))
            {
                options.BepInExCoreDirectory = FullPath(options.BepInExCoreDirectory);
            }

            var features = Optional(values, "features");
            if (!string.IsNullOrWhiteSpace(features) && !string.Equals(features, "all", StringComparison.OrdinalIgnoreCase))
            {
                var selected = new HashSet<string>(
                    features.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => x.Trim()),
                    StringComparer.OrdinalIgnoreCase);

                var valid = new HashSet<string>(new[] { "playerdata", "reflection", "hooks" }, StringComparer.OrdinalIgnoreCase);
                var invalid = selected.Where(x => !valid.Contains(x)).ToArray();
                if (invalid.Length > 0)
                {
                    throw new ArgumentException("Unknown feature(s): " + string.Join(", ", invalid));
                }

                options.GeneratePlayerData = selected.Contains("playerdata");
                options.GenerateReflection = selected.Contains("reflection");
                options.GenerateHooks = selected.Contains("hooks");
            }

            if (values.TryGetValue("type", out var typeValues))
            {
                options.TypeFilters = typeValues
                    .SelectMany(x => x.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                    .Select(x => x.Trim())
                    .Where(x => x.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }

            options.Validate();
            return options;
        }

        public bool MatchesType(Type type)
        {
            if (TypeFilters.Count == 0)
            {
                return true;
            }

            var fullName = type.FullName ?? type.Name;
            return TypeFilters.Any(filter =>
                string.Equals(type.Name, filter, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fullName, filter, StringComparison.OrdinalIgnoreCase) ||
                fullName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private void Validate()
        {
            if (!Directory.Exists(ManagedDirectory))
            {
                throw new DirectoryNotFoundException("Managed directory not found: " + ManagedDirectory);
            }

            var assemblyCSharp = Path.Combine(ManagedDirectory, "Assembly-CSharp.dll");
            if (!File.Exists(assemblyCSharp))
            {
                throw new FileNotFoundException("Assembly-CSharp.dll was not found.", assemblyCSharp);
            }

            if (!string.IsNullOrWhiteSpace(BepInExCoreDirectory) && !Directory.Exists(BepInExCoreDirectory))
            {
                throw new DirectoryNotFoundException("BepInEx core directory not found: " + BepInExCoreDirectory);
            }

            Directory.CreateDirectory(OutputDirectory);
        }

        private static string Required(Dictionary<string, List<string>> values, string key)
        {
            var value = Optional(values, key);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("Required option missing: --" + key);
            }

            return value;
        }

        private static string Optional(Dictionary<string, List<string>> values, string key)
        {
            return values.TryGetValue(key, out var list) && list.Count > 0 ? list[list.Count - 1] : null;
        }

        private static string FullPath(string path)
        {
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim('"')));
        }
    }

    internal sealed class HelpRequestedException : Exception
    {
    }
}
