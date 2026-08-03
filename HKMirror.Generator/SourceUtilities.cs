using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace HKMirror.Generator
{
    internal static class SourceUtilities
    {
        private static readonly HashSet<string> Keywords = new HashSet<string>(new[]
        {
            "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class",
            "const", "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event",
            "explicit", "extern", "false", "finally", "fixed", "float", "for", "foreach", "goto", "if",
            "implicit", "in", "int", "interface", "internal", "is", "lock", "long", "namespace", "new", "null",
            "object", "operator", "out", "override", "params", "private", "protected", "public", "readonly",
            "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string", "struct",
            "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe",
            "ushort", "using", "virtual", "void", "volatile", "while", "add", "alias", "ascending", "async",
            "await", "by", "descending", "dynamic", "equals", "from", "get", "global", "group", "into", "join",
            "let", "nameof", "notnull", "on", "orderby", "partial", "remove", "select", "set", "unmanaged",
            "value", "var", "when", "where", "yield", "record", "init", "with"
        }, StringComparer.Ordinal);

        private static readonly Dictionary<Type, string> Aliases = new Dictionary<Type, string>
        {
            [typeof(void)] = "void",
            [typeof(bool)] = "bool",
            [typeof(byte)] = "byte",
            [typeof(sbyte)] = "sbyte",
            [typeof(short)] = "short",
            [typeof(ushort)] = "ushort",
            [typeof(int)] = "int",
            [typeof(uint)] = "uint",
            [typeof(long)] = "long",
            [typeof(ulong)] = "ulong",
            [typeof(float)] = "float",
            [typeof(double)] = "double",
            [typeof(decimal)] = "decimal",
            [typeof(char)] = "char",
            [typeof(string)] = "string",
            [typeof(object)] = "object"
        };

        public static string TypeName(Type type)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            if (Aliases.TryGetValue(type, out var alias))
            {
                return alias;
            }

            if (type.IsByRef)
            {
                return TypeName(type.GetElementType());
            }

            if (type.IsPointer)
            {
                return TypeName(type.GetElementType()) + "*";
            }

            if (type.IsArray)
            {
                var commas = new string(',', type.GetArrayRank() - 1);
                return TypeName(type.GetElementType()) + "[" + commas + "]";
            }

            if (type.IsGenericParameter)
            {
                return Identifier(type.Name);
            }

            return "global::" + NamedType(type);
        }

        public static bool IsSourceVisible(Type type)
        {
            if (type == null)
            {
                return false;
            }

            if (type == typeof(void))
            {
                return true;
            }

            if (type.IsByRef || type.IsArray)
            {
                return IsSourceVisible(type.GetElementType());
            }

            if (type.IsPointer || type.IsGenericParameter || type.ContainsGenericParameters)
            {
                return false;
            }

            if (!type.IsVisible)
            {
                return false;
            }

            return !type.IsGenericType || type.GetGenericArguments().All(IsSourceVisible);
        }

        public static string Identifier(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "value";
            }

            var builder = new StringBuilder(name.Length + 2);
            for (var i = 0; i < name.Length; i++)
            {
                var character = name[i];
                if ((i == 0 && (char.IsLetter(character) || character == '_')) ||
                    (i > 0 && (char.IsLetterOrDigit(character) || character == '_')))
                {
                    builder.Append(character);
                }
                else
                {
                    builder.Append('_');
                }
            }

            if (builder.Length == 0 || char.IsDigit(builder[0]))
            {
                builder.Insert(0, '_');
            }

            var result = builder.ToString();
            return Keywords.Contains(result) ? "@" + result : result;
        }

        public static string PlainIdentifier(string name)
        {
            var escaped = Identifier(name);
            return escaped.Length > 0 && escaped[0] == '@' ? escaped.Substring(1) : escaped;
        }

        public static string WrapperTypeName(Type type)
        {
            var names = new Stack<string>();
            for (var current = type; current != null; current = current.DeclaringType)
            {
                names.Push(StripArity(current.Name));
            }

            return PlainIdentifier(string.Join("_", names)) + "R";
        }

        public static string HookClassTypeName(Type type)
        {
            var names = new Stack<string>();
            for (var current = type; current != null; current = current.DeclaringType)
            {
                names.Push(StripArity(current.Name));
            }

            return PlainIdentifier(string.Join("_", names));
        }

        public static string MethodEventName(MethodInfo method, bool overloaded)
        {
            var raw = method.Name;
            if (raw.Contains("."))
            {
                raw = raw.Substring(raw.LastIndexOf('.') + 1);
            }

            var builder = new StringBuilder(PlainIdentifier(raw));
            if (overloaded)
            {
                foreach (var parameter in method.GetParameters())
                {
                    builder.Append('_').Append(TypeToken(parameter.ParameterType));
                }
            }

            return PlainIdentifier(builder.ToString());
        }

        public static string ParameterDeclaration(ParameterInfo parameter, bool includeDefault = true)
        {
            return ParameterDeclaration(parameter, Identifier(parameter.Name), includeDefault);
        }

        public static string ParameterDeclaration(ParameterInfo parameter, string generatedName, bool includeDefault = true)
        {
            if (parameter == null) throw new ArgumentNullException(nameof(parameter));
            if (string.IsNullOrWhiteSpace(generatedName)) throw new ArgumentException("Generated parameter name cannot be empty.", nameof(generatedName));

            var prefix = parameter.GetCustomAttributes(typeof(ParamArrayAttribute), false).Length > 0 ? "params " : string.Empty;
            var declaration = prefix + TypeName(parameter.ParameterType) + " " + generatedName;
            if (includeDefault)
            {
                var optional = OptionalDefault(parameter);
                if (optional != null)
                {
                    declaration += " = " + optional;
                }
            }

            return declaration;
        }

        public static string TypeArray(IEnumerable<ParameterInfo> parameters)
        {
            var items = parameters.Select(x => "typeof(" + TypeName(x.ParameterType) + ")").ToArray();
            return items.Length == 0 ? "global::System.Type.EmptyTypes" : "new global::System.Type[] { " + string.Join(", ", items) + " }";
        }

        public static string Quote(string value)
        {
            if (value == null)
            {
                return "null";
            }

            var builder = new StringBuilder(value.Length + 2);
            builder.Append('"');
            foreach (var character in value)
            {
                switch (character)
                {
                    case '\0': builder.Append("\\0"); break;
                    case '\a': builder.Append("\\a"); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    case '\v': builder.Append("\\v"); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '"': builder.Append("\\\""); break;
                    default:
                        if (char.IsControl(character))
                        {
                            builder.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(character);
                        }
                        break;
                }
            }

            return builder.Append('"').ToString();
        }

        public static void WriteSource(string path, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content.Replace("\r\n", "\n"), new UTF8Encoding(false));
        }

        public static bool IsCompilerGenerated(MemberInfo member)
        {
            return member.Name.IndexOf('<') >= 0 ||
                   member.GetCustomAttributes(typeof(System.Runtime.CompilerServices.CompilerGeneratedAttribute), false).Length > 0;
        }

        public static string SanitizeFileName(string value)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var builder = new StringBuilder(value.Length);
            foreach (var character in value)
            {
                builder.Append(invalid.Contains(character) ? '_' : character);
            }

            return builder.ToString();
        }

        private static string NamedType(Type type)
        {
            var localName = StripArity(type.Name);
            string prefix;
            int inheritedArgumentCount;

            if (type.IsNested)
            {
                prefix = NamedType(type.DeclaringType) + ".";
                inheritedArgumentCount = type.DeclaringType != null && type.DeclaringType.IsGenericType
                    ? type.DeclaringType.GetGenericArguments().Length
                    : 0;
            }
            else
            {
                prefix = string.IsNullOrEmpty(type.Namespace) ? string.Empty : type.Namespace + ".";
                inheritedArgumentCount = 0;
            }

            if (!type.IsGenericType)
            {
                return prefix + localName;
            }

            var arguments = type.GetGenericArguments().Skip(inheritedArgumentCount).ToArray();
            if (arguments.Length == 0)
            {
                return prefix + localName;
            }

            return prefix + localName + "<" + string.Join(", ", arguments.Select(TypeName)) + ">";
        }

        private static string StripArity(string value)
        {
            var index = value.IndexOf('`');
            return index < 0 ? value : value.Substring(0, index);
        }

        private static string TypeToken(Type type)
        {
            if (type.IsByRef)
            {
                return "ByRef_" + TypeToken(type.GetElementType());
            }

            if (type.IsArray)
            {
                return TypeToken(type.GetElementType()) + "Array" + type.GetArrayRank();
            }

            if (type.IsGenericType)
            {
                return PlainIdentifier(StripArity(type.Name) + "_" + string.Join("_", type.GetGenericArguments().Select(TypeToken)));
            }

            return PlainIdentifier(StripArity(type.Name));
        }

        private static string OptionalDefault(ParameterInfo parameter)
        {
            if (!parameter.IsOptional)
            {
                return null;
            }

            object value;
            try
            {
                value = parameter.DefaultValue;
            }
            catch
            {
                return null;
            }

            if (value == null)
            {
                return !parameter.ParameterType.IsValueType || Nullable.GetUnderlyingType(parameter.ParameterType) != null
                    ? "null"
                    : null;
            }

            if (value == DBNull.Value || value == Type.Missing)
            {
                return null;
            }

            var type = parameter.ParameterType;
            if (type.IsEnum)
            {
                var underlying = Enum.GetUnderlyingType(type);
                if (underlying == typeof(byte) || underlying == typeof(ushort) || underlying == typeof(uint) || underlying == typeof(ulong))
                {
                    var unsignedNumber = Convert.ToUInt64(value, CultureInfo.InvariantCulture);
                    return "(" + TypeName(type) + ")" + unsignedNumber.ToString(CultureInfo.InvariantCulture) + "UL";
                }

                var signedNumber = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                return "(" + TypeName(type) + ")" + signedNumber.ToString(CultureInfo.InvariantCulture) + "L";
            }

            if (value is string text) return Quote(text);
            if (value is char character) return CharLiteral(character);
            if (value is bool boolean) return boolean ? "true" : "false";
            if (value is float single)
            {
                if (float.IsNaN(single)) return "float.NaN";
                if (float.IsPositiveInfinity(single)) return "float.PositiveInfinity";
                if (float.IsNegativeInfinity(single)) return "float.NegativeInfinity";
                return single.ToString("R", CultureInfo.InvariantCulture) + "f";
            }
            if (value is double dbl)
            {
                if (double.IsNaN(dbl)) return "double.NaN";
                if (double.IsPositiveInfinity(dbl)) return "double.PositiveInfinity";
                if (double.IsNegativeInfinity(dbl)) return "double.NegativeInfinity";
                return dbl.ToString("R", CultureInfo.InvariantCulture) + "d";
            }
            if (value is decimal dec) return dec.ToString(CultureInfo.InvariantCulture) + "m";
            if (value is long lng) return lng.ToString(CultureInfo.InvariantCulture) + "L";
            if (value is ulong ulng) return ulng.ToString(CultureInfo.InvariantCulture) + "UL";
            if (value is uint uintValue) return uintValue.ToString(CultureInfo.InvariantCulture) + "U";
            if (value is byte || value is sbyte || value is short || value is ushort || value is int)
            {
                return Convert.ToString(value, CultureInfo.InvariantCulture);
            }

            return null;
        }

        private static string CharLiteral(char value)
        {
            switch (value)
            {
                case '\0': return "'\\0'";
                case '\a': return "'\\a'";
                case '\b': return "'\\b'";
                case '\f': return "'\\f'";
                case '\n': return "'\\n'";
                case '\r': return "'\\r'";
                case '\t': return "'\\t'";
                case '\v': return "'\\v'";
                case '\\': return "'\\\\'";
                case '\'': return "'\\''";
            }

            if (char.IsControl(value))
            {
                return "'\\u" + ((int)value).ToString("x4", CultureInfo.InvariantCulture) + "'";
            }

            return "'" + value + "'";
        }
    }
}
