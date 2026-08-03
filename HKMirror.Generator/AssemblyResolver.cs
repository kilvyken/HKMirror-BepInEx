using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace HKMirror.Generator
{
    internal sealed class AssemblyResolver : IDisposable
    {
        private readonly string[] _directories;
        private readonly Dictionary<string, Assembly> _cache = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        public AssemblyResolver(params string[] directories)
        {
            var valid = new List<string>();
            foreach (var directory in directories)
            {
                if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
                {
                    valid.Add(Path.GetFullPath(directory));
                }
            }

            _directories = valid.ToArray();
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }

        public void Dispose()
        {
            AppDomain.CurrentDomain.AssemblyResolve -= Resolve;
        }

        private Assembly Resolve(object sender, ResolveEventArgs args)
        {
            var requested = new AssemblyName(args.Name).Name;
            if (_cache.TryGetValue(requested, out var cached))
            {
                return cached;
            }

            foreach (var directory in _directories)
            {
                var candidate = Path.Combine(directory, requested + ".dll");
                if (!File.Exists(candidate))
                {
                    continue;
                }

                try
                {
                    var assembly = Assembly.LoadFrom(candidate);
                    _cache[requested] = assembly;
                    return assembly;
                }
                catch
                {
                    // Continue probing. The loader will surface the final resolution error.
                }
            }

            return null;
        }
    }
}
