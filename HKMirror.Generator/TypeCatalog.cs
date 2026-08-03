using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace HKMirror.Generator
{
    internal static class TypeCatalog
    {
        public static IReadOnlyList<Type> ReadGameTypes(Assembly assembly, Options options, GenerationReport report)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types.Where(x => x != null).ToArray();
                foreach (var loaderException in (exception.LoaderExceptions ?? Array.Empty<Exception>()).Where(x => x != null))
                {
                    report.Skip("Assembly type load", loaderException.GetType().Name + ": " + loaderException.Message);
                }
            }

            var selected = types
                .Where(type => type != null)
                .Where(options.MatchesType)
                .OrderBy(type => type.FullName, StringComparer.Ordinal)
                .ToArray();

            report.Increment("Assembly types inspected", selected.Length);
            return selected;
        }

        public static bool CanGenerateType(Type type, out string reason)
        {
            if (type == null)
            {
                reason = "null type";
                return false;
            }

            if (!type.IsClass)
            {
                reason = "not a class";
                return false;
            }

            if (!type.IsVisible)
            {
                reason = "type is not public/visible to another assembly";
                return false;
            }

            if (type.IsGenericType || type.ContainsGenericParameters)
            {
                reason = "generic type";
                return false;
            }

            if (type.Name.IndexOf('<') >= 0)
            {
                reason = "compiler-generated type";
                return false;
            }

            if (typeof(MulticastDelegate).IsAssignableFrom(type.BaseType))
            {
                reason = "delegate type";
                return false;
            }

            reason = null;
            return true;
        }
    }
}
