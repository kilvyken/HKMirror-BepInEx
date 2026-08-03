using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace HKMirror.Generator
{
    internal sealed class GenerationReport
    {
        private readonly List<string> _skipped = new List<string>();
        private readonly Dictionary<string, int> _counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public void Increment(string name, int amount = 1)
        {
            _counts.TryGetValue(name, out var current);
            _counts[name] = current + amount;
        }

        public void Skip(string subject, string reason)
        {
            _skipped.Add(subject + " :: " + reason);
            Increment("Skipped");
        }

        public void Write(string outputDirectory, string assemblyPath, IReadOnlyList<string> filters)
        {
            var builder = new StringBuilder();
            builder.AppendLine("HKMirror BepInEx source generation report");
            builder.AppendLine("Generated at (UTC): " + DateTime.UtcNow.ToString("O"));
            builder.AppendLine("Input assembly: " + assemblyPath);
            builder.AppendLine("Type filters: " + (filters.Count == 0 ? "<all>" : string.Join(", ", filters)));
            builder.AppendLine();
            builder.AppendLine("Counts:");
            foreach (var item in _counts.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
            {
                builder.AppendLine("  " + item.Key + ": " + item.Value);
            }

            builder.AppendLine();
            builder.AppendLine("Skipped items:");
            if (_skipped.Count == 0)
            {
                builder.AppendLine("  <none>");
            }
            else
            {
                foreach (var line in _skipped.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    builder.AppendLine("  " + line);
                }
            }

            File.WriteAllText(Path.Combine(outputDirectory, "GENERATION_REPORT.txt"), builder.ToString(), new UTF8Encoding(false));
        }
    }
}
