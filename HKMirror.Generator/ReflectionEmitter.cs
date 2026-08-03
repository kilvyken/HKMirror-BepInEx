using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace HKMirror.Generator
{
    internal static class ReflectionEmitter
    {
        private static readonly string[] CommonSingletonNames =
        {
            "GameManager", "HeroController", "UIManager", "SceneData", "InputHandler", "GameCameras"
        };

        public static void Emit(IReadOnlyList<Type> types, string outputDirectory, GenerationReport report)
        {
            var candidates = new List<Type>();
            foreach (var type in types)
            {
                if (!TypeCatalog.CanGenerateType(type, out var reason))
                {
                    continue;
                }

                candidates.Add(type);
            }

            var uniqueNames = new HashSet<string>(StringComparer.Ordinal);
            var wrappers = new List<WrapperDescriptor>();
            foreach (var type in candidates)
            {
                var wrapperName = SourceUtilities.WrapperTypeName(type);
                if (!uniqueNames.Add(wrapperName))
                {
                    report.Skip(type.FullName, "reflection wrapper name collides with another public type: " + wrapperName);
                    continue;
                }

                try
                {
                    var descriptor = BuildDescriptor(type, wrapperName, report);
                    EmitWrapper(descriptor, outputDirectory, report);
                    wrappers.Add(descriptor);
                }
                catch (Exception exception)
                {
                    report.Skip(type.FullName, "reflection wrapper generation failed: " + exception.GetType().Name + ": " + exception.Message);
                }
            }

            EmitExtensions(wrappers.Where(x => !x.IsStatic).ToArray(), outputDirectory, report);
            EmitSingletons(wrappers, outputDirectory, report);
        }

        private static WrapperDescriptor BuildDescriptor(Type type, string wrapperName, GenerationReport report)
        {
            var descriptor = new WrapperDescriptor(type, wrapperName, type.IsAbstract && type.IsSealed);
            var memberNames = new HashSet<string>(StringComparer.Ordinal)
            {
                wrapperName
            };
            if (!descriptor.IsStatic) memberNames.Add("orig");
            var methodSignatures = new HashSet<string>(StringComparer.Ordinal);

            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                         .OrderBy(x => x.Name, StringComparer.Ordinal))
            {
                if (SourceUtilities.IsCompilerGenerated(field) || !SourceUtilities.IsSourceVisible(field.FieldType))
                {
                    continue;
                }

                var generatedName = SourceUtilities.Identifier(field.Name);
                if (!memberNames.Add(generatedName))
                {
                    report.Skip(type.FullName + "." + field.Name, "reflection member name collision");
                    continue;
                }

                descriptor.Fields.Add(field);
            }

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                         .OrderBy(x => x.Name, StringComparer.Ordinal))
            {
                if (SourceUtilities.IsCompilerGenerated(property) || property.GetIndexParameters().Length != 0 ||
                    !SourceUtilities.IsSourceVisible(property.PropertyType))
                {
                    continue;
                }

                var accessor = property.GetGetMethod(true) ?? property.GetSetMethod(true);
                if (accessor == null || (descriptor.IsStatic && !accessor.IsStatic))
                {
                    continue;
                }

                var generatedName = SourceUtilities.Identifier(property.Name);
                if (!memberNames.Add(generatedName))
                {
                    report.Skip(type.FullName + "." + property.Name, "reflection member name collision");
                    continue;
                }

                descriptor.Properties.Add(property);
            }

            var methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(method => !method.IsSpecialName)
                .Where(method => !SourceUtilities.IsCompilerGenerated(method))
                .OrderBy(method => method.Name, StringComparer.Ordinal)
                .ThenBy(method => method.GetParameters().Length)
                .ToArray();

            foreach (var method in methods)
            {
                if (!CanEmitMethod(method, out var reason))
                {
                    report.Skip(type.FullName + "." + method.Name, "reflection method skipped: " + reason);
                    continue;
                }

                if (descriptor.IsStatic && !method.IsStatic)
                {
                    continue;
                }

                var generatedMethodName = SourceUtilities.Identifier(method.Name.Contains(".")
                    ? method.Name.Substring(method.Name.LastIndexOf('.') + 1)
                    : method.Name);
                if (memberNames.Contains(generatedMethodName))
                {
                    report.Skip(type.FullName + "." + method.Name, "reflection method name collides with a generated field/property or wrapper type: " + generatedMethodName);
                    continue;
                }

                var signatureKey = generatedMethodName + "|" + string.Join("|", method.GetParameters()
                    .Select(parameter => parameter.ParameterType.AssemblyQualifiedName ?? parameter.ParameterType.FullName ?? parameter.ParameterType.Name));
                if (!methodSignatures.Add(signatureKey))
                {
                    report.Skip(type.FullName + "." + method.Name, "reflection method signature collides after C# name normalization: " + generatedMethodName);
                    continue;
                }

                descriptor.Methods.Add(method);
            }

            return descriptor;
        }

        private static bool CanEmitMethod(MethodInfo method, out string reason)
        {
            if (method.IsGenericMethodDefinition || method.ContainsGenericParameters)
            {
                reason = "generic method";
                return false;
            }

            if (method.IsAbstract)
            {
                reason = "abstract method";
                return false;
            }

            if ((method.CallingConvention & CallingConventions.VarArgs) != 0)
            {
                reason = "varargs method";
                return false;
            }

            if (!SourceUtilities.IsSourceVisible(method.ReturnType))
            {
                reason = "return type is not source-visible";
                return false;
            }

            foreach (var parameter in method.GetParameters())
            {
                if (parameter.ParameterType.IsByRef || parameter.IsOut || parameter.ParameterType.IsPointer)
                {
                    reason = "ref/out/pointer parameter";
                    return false;
                }

                if (!SourceUtilities.IsSourceVisible(parameter.ParameterType))
                {
                    reason = "parameter type is not source-visible: " + parameter.ParameterType;
                    return false;
                }
            }

            reason = null;
            return true;
        }

        private static void EmitWrapper(WrapperDescriptor descriptor, string outputDirectory, GenerationReport report)
        {
            var builder = new StringBuilder();
            builder.AppendLine("// <auto-generated />");
            builder.AppendLine("namespace HKMirror.Reflection." + (descriptor.IsStatic ? "StaticClasses" : "InstanceClasses"));
            builder.AppendLine("{");

            if (descriptor.IsStatic)
            {
                builder.AppendLine("    public static class " + descriptor.WrapperName);
                builder.AppendLine("    {");
            }
            else
            {
                builder.AppendLine("    public class " + descriptor.WrapperName + " : InstanceClassWrapper<" + SourceUtilities.TypeName(descriptor.Type) + ">");
                builder.AppendLine("    {");
                builder.AppendLine("        public " + descriptor.WrapperName + "(" + SourceUtilities.TypeName(descriptor.Type) + " original) : base(original) { }");
                builder.AppendLine();
            }

            foreach (var field in descriptor.Fields)
            {
                EmitField(builder, descriptor, field);
                report.Increment("Reflection fields");
            }

            foreach (var property in descriptor.Properties)
            {
                EmitProperty(builder, descriptor, property);
                report.Increment("Reflection properties");
            }

            foreach (var method in descriptor.Methods)
            {
                EmitMethod(builder, descriptor, method);
                report.Increment("Reflection methods");
            }

            builder.AppendLine("    }");
            builder.AppendLine("}");

            var subdirectory = Path.Combine(outputDirectory, "Reflection", descriptor.IsStatic ? "StaticClasses" : "InstanceClasses");
            SourceUtilities.WriteSource(Path.Combine(subdirectory, SourceUtilities.SanitizeFileName(descriptor.WrapperName) + ".g.cs"), builder.ToString());
            report.Increment("Reflection wrapper files");
        }

        private static void EmitField(StringBuilder builder, WrapperDescriptor descriptor, FieldInfo field)
        {
            var typeName = SourceUtilities.TypeName(field.FieldType);
            var name = SourceUtilities.Identifier(field.Name);
            var staticMember = descriptor.IsStatic || field.IsStatic;
            var staticKeyword = staticMember ? "static " : string.Empty;
            builder.AppendLine("        public " + staticKeyword + typeName + " " + name);
            builder.AppendLine("        {");
            if (staticMember)
            {
                builder.AppendLine("            get => ReflectionHelper.GetField<" + typeName + ">(typeof(" + SourceUtilities.TypeName(descriptor.Type) + "), " + SourceUtilities.Quote(field.Name) + ");");
                if (!field.IsInitOnly && !field.IsLiteral)
                {
                    builder.AppendLine("            set => ReflectionHelper.SetField(typeof(" + SourceUtilities.TypeName(descriptor.Type) + "), " + SourceUtilities.Quote(field.Name) + ", value);");
                }
            }
            else
            {
                builder.AppendLine("            get => (" + typeName + ")ReflectionHelper.GetField(orig, " + SourceUtilities.Quote(field.Name) + ");");
                if (!field.IsInitOnly && !field.IsLiteral)
                {
                    builder.AppendLine("            set => ReflectionHelper.SetField(orig, " + SourceUtilities.Quote(field.Name) + ", value);");
                }
            }
            builder.AppendLine("        }");
            builder.AppendLine();
        }

        private static void EmitProperty(StringBuilder builder, WrapperDescriptor descriptor, PropertyInfo property)
        {
            var typeName = SourceUtilities.TypeName(property.PropertyType);
            var name = SourceUtilities.Identifier(property.Name);
            var getter = property.GetGetMethod(true);
            var setter = property.GetSetMethod(true);
            var isStatic = descriptor.IsStatic || (getter ?? setter).IsStatic;
            var staticKeyword = isStatic ? "static " : string.Empty;
            builder.AppendLine("        public " + staticKeyword + typeName + " " + name);
            builder.AppendLine("        {");
            if (getter != null)
            {
                builder.AppendLine(isStatic
                    ? "            get => ReflectionHelper.GetProperty<" + typeName + ">(typeof(" + SourceUtilities.TypeName(descriptor.Type) + "), " + SourceUtilities.Quote(property.Name) + ");"
                    : "            get => (" + typeName + ")ReflectionHelper.GetProperty(orig, " + SourceUtilities.Quote(property.Name) + ");");
            }
            if (setter != null)
            {
                builder.AppendLine(isStatic
                    ? "            set => ReflectionHelper.SetProperty(typeof(" + SourceUtilities.TypeName(descriptor.Type) + "), " + SourceUtilities.Quote(property.Name) + ", value);"
                    : "            set => ReflectionHelper.SetProperty(orig, " + SourceUtilities.Quote(property.Name) + ", value);");
            }
            builder.AppendLine("        }");
            builder.AppendLine();
        }

        private static void EmitMethod(StringBuilder builder, WrapperDescriptor descriptor, MethodInfo method)
        {
            var returnType = SourceUtilities.TypeName(method.ReturnType);
            var parameters = method.GetParameters();
            var parameterNames = CreateParameterNames(parameters, descriptor.IsStatic || method.IsStatic
                ? Array.Empty<string>()
                : new[] { "orig" });
            var declarations = string.Join(", ", parameters.Select((parameter, index) => SourceUtilities.ParameterDeclaration(parameter, parameterNames[index])));
            var arguments = string.Join(", ", parameterNames);
            var argumentArray = parameters.Length == 0 ? "global::System.Array.Empty<object>()" : "new object[] { " + arguments + " }";
            var typeArray = SourceUtilities.TypeArray(parameters);
            var staticMember = descriptor.IsStatic || method.IsStatic;
            var staticKeyword = staticMember ? "static " : string.Empty;
            var methodName = SourceUtilities.Identifier(method.Name.Contains(".") ? method.Name.Substring(method.Name.LastIndexOf('.') + 1) : method.Name);

            builder.AppendLine("        public " + staticKeyword + returnType + " " + methodName + "(" + declarations + ")");
            builder.AppendLine("        {");
            var invocation = staticMember
                ? "ReflectionHelper.InvokeMethod(typeof(" + SourceUtilities.TypeName(descriptor.Type) + "), " + SourceUtilities.Quote(method.Name) + ", " + typeArray + ", " + argumentArray + ")"
                : "ReflectionHelper.InvokeMethod(orig, " + SourceUtilities.Quote(method.Name) + ", " + typeArray + ", " + argumentArray + ")";

            if (method.ReturnType == typeof(void))
            {
                builder.AppendLine("            " + invocation + ";");
            }
            else
            {
                builder.AppendLine("            return (" + returnType + ")" + invocation + ";");
            }
            builder.AppendLine("        }");
            builder.AppendLine();
        }

        private static void EmitExtensions(IReadOnlyList<WrapperDescriptor> wrappers, string outputDirectory, GenerationReport report)
        {
            var builder = new StringBuilder();
            builder.AppendLine("// <auto-generated />");
            builder.AppendLine("namespace HKMirror.Reflection");
            builder.AppendLine("{");
            builder.AppendLine("    public static partial class Extensions");
            builder.AppendLine("    {");
            foreach (var wrapper in wrappers)
            {
                builder.AppendLine("        public static global::HKMirror.Reflection.InstanceClasses." + wrapper.WrapperName + " Reflect(this " + SourceUtilities.TypeName(wrapper.Type) + " original)");
                builder.AppendLine("            => new global::HKMirror.Reflection.InstanceClasses." + wrapper.WrapperName + "(original);");
                builder.AppendLine();
                report.Increment("Reflection extension methods");
            }
            builder.AppendLine("    }");
            builder.AppendLine("}");
            SourceUtilities.WriteSource(Path.Combine(outputDirectory, "Reflection", "Extensions.Generated.g.cs"), builder.ToString());
        }

        private static void EmitSingletons(IReadOnlyList<WrapperDescriptor> wrappers, string outputDirectory, GenerationReport report)
        {
            var common = wrappers
                .Where(wrapper => !wrapper.IsStatic && CommonSingletonNames.Contains(wrapper.Type.Name, StringComparer.Ordinal))
                .ToArray();
            if (common.Length == 0)
            {
                return;
            }

            var builder = new StringBuilder();
            builder.AppendLine("// <auto-generated />");
            builder.AppendLine("namespace HKMirror.Reflection.SingletonClasses");
            builder.AppendLine("{");
            foreach (var wrapper in common)
            {
                var singletonName = wrapper.Type.Name + "R";
                builder.AppendLine("    public static partial class " + singletonName);
                builder.AppendLine("    {");
                builder.AppendLine("        private static global::HKMirror.Reflection.InstanceClasses." + wrapper.WrapperName + " __HKMirror_Instance");
                builder.AppendLine("        {");
                builder.AppendLine("            get");
                builder.AppendLine("            {");
                builder.AppendLine("                var value = (" + SourceUtilities.TypeName(wrapper.Type) + ")ReflectionHelper.GetSingleton(typeof(" + SourceUtilities.TypeName(wrapper.Type) + "));");
                builder.AppendLine("                if (value == null) throw new global::System.InvalidOperationException(" + SourceUtilities.Quote(wrapper.Type.Name + " singleton is not ready.") + ");");
                builder.AppendLine("                return new global::HKMirror.Reflection.InstanceClasses." + wrapper.WrapperName + "(value);");
                builder.AppendLine("            }");
                builder.AppendLine("        }");
                builder.AppendLine();

                foreach (var field in wrapper.Fields.Where(field => !field.IsStatic))
                {
                    var typeName = SourceUtilities.TypeName(field.FieldType);
                    var name = SourceUtilities.Identifier(field.Name);
                    if (SourceUtilities.PlainIdentifier(name) == "Dynamic" || name == "__HKMirror_Instance") continue;
                    builder.AppendLine("        public static " + typeName + " " + name);
                    builder.AppendLine("        {");
                    builder.AppendLine("            get => __HKMirror_Instance." + name + ";");
                    if (!field.IsInitOnly && !field.IsLiteral) builder.AppendLine("            set => __HKMirror_Instance." + name + " = value;");
                    builder.AppendLine("        }");
                    builder.AppendLine();
                }

                foreach (var property in wrapper.Properties)
                {
                    var accessor = property.GetGetMethod(true) ?? property.GetSetMethod(true);
                    if (accessor == null || accessor.IsStatic) continue;
                    var typeName = SourceUtilities.TypeName(property.PropertyType);
                    var name = SourceUtilities.Identifier(property.Name);
                    if (SourceUtilities.PlainIdentifier(name) == "Dynamic" || name == "__HKMirror_Instance") continue;
                    builder.AppendLine("        public static " + typeName + " " + name);
                    builder.AppendLine("        {");
                    if (property.GetGetMethod(true) != null) builder.AppendLine("            get => __HKMirror_Instance." + name + ";");
                    if (property.GetSetMethod(true) != null) builder.AppendLine("            set => __HKMirror_Instance." + name + " = value;");
                    builder.AppendLine("        }");
                    builder.AppendLine();
                }

                foreach (var method in wrapper.Methods.Where(method => !method.IsStatic))
                {
                    var returnType = SourceUtilities.TypeName(method.ReturnType);
                    var parameters = method.GetParameters();
                    var parameterNames = CreateParameterNames(parameters, new[] { "__HKMirror_Instance" });
                    var declarations = string.Join(", ", parameters.Select((parameter, index) => SourceUtilities.ParameterDeclaration(parameter, parameterNames[index])));
                    var arguments = string.Join(", ", parameterNames);
                    var methodName = SourceUtilities.Identifier(method.Name.Contains(".") ? method.Name.Substring(method.Name.LastIndexOf('.') + 1) : method.Name);
                    if (SourceUtilities.PlainIdentifier(methodName) == "Dynamic" || methodName == "__HKMirror_Instance") continue;
                    builder.AppendLine("        public static " + returnType + " " + methodName + "(" + declarations + ")");
                    builder.AppendLine("        {");
                    if (method.ReturnType == typeof(void)) builder.AppendLine("            __HKMirror_Instance." + methodName + "(" + arguments + ");");
                    else builder.AppendLine("            return __HKMirror_Instance." + methodName + "(" + arguments + ");");
                    builder.AppendLine("        }");
                    builder.AppendLine();
                }

                builder.AppendLine("    }");
                builder.AppendLine();
                report.Increment("Singleton wrapper classes");
            }
            builder.AppendLine("}");
            SourceUtilities.WriteSource(Path.Combine(outputDirectory, "Reflection", "SingletonClasses", "CommonSingletons.Generated.g.cs"), builder.ToString());
        }

        private static string[] CreateParameterNames(IReadOnlyList<ParameterInfo> parameters, IEnumerable<string> reservedNames)
        {
            var used = new HashSet<string>(reservedNames ?? Array.Empty<string>(), StringComparer.Ordinal);
            var result = new string[parameters.Count];
            for (var i = 0; i < parameters.Count; i++)
            {
                var parameter = parameters[i];
                var baseName = SourceUtilities.Identifier(parameter.Name);
                var candidate = baseName;
                var suffix = 2;
                while (!used.Add(candidate))
                {
                    candidate = SourceUtilities.Identifier(SourceUtilities.PlainIdentifier(baseName) + "_" + suffix++);
                }

                result[i] = candidate;
            }

            return result;
        }

        private sealed class WrapperDescriptor
        {
            public Type Type { get; }
            public string WrapperName { get; }
            public bool IsStatic { get; }
            public List<FieldInfo> Fields { get; } = new List<FieldInfo>();
            public List<PropertyInfo> Properties { get; } = new List<PropertyInfo>();
            public List<MethodInfo> Methods { get; } = new List<MethodInfo>();

            public WrapperDescriptor(Type type, string wrapperName, bool isStatic)
            {
                Type = type;
                WrapperName = wrapperName;
                IsStatic = isStatic;
            }
        }
    }
}
