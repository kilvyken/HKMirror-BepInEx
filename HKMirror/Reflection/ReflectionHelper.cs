using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;

namespace HKMirror.Reflection
{
    /// <summary>Cached reflection helper independent of Hollow Knight's Modding API.</summary>
    public static class ReflectionHelper
    {
        private const BindingFlags Visibility = BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags AllMembers = Visibility | BindingFlags.Instance | BindingFlags.Static;
        private static readonly ConcurrentDictionary<string, FieldInfo> Fields = new ConcurrentDictionary<string, FieldInfo>();
        private static readonly ConcurrentDictionary<string, PropertyInfo> Properties = new ConcurrentDictionary<string, PropertyInfo>();
        private static readonly ConcurrentDictionary<string, MethodInfo> Methods = new ConcurrentDictionary<string, MethodInfo>();

        public static FieldInfo GetFieldInfo(Type type, string name)
        {
            Validate(type, name);
            return Fields.GetOrAdd(Key(type, name), _ =>
            {
                for (var current = type; current != null; current = current.BaseType)
                {
                    var field = current.GetField(name, AllMembers | BindingFlags.DeclaredOnly);
                    if (field != null)
                    {
                        return field;
                    }
                }

                throw new MissingFieldException(type.FullName, name);
            });
        }

        public static PropertyInfo GetPropertyInfo(Type type, string name)
        {
            Validate(type, name);
            return Properties.GetOrAdd(Key(type, name), _ =>
            {
                for (var current = type; current != null; current = current.BaseType)
                {
                    var property = current.GetProperty(name, AllMembers | BindingFlags.DeclaredOnly);
                    if (property != null)
                    {
                        return property;
                    }
                }

                throw new MissingMemberException(type.FullName, name);
            });
        }

        public static MethodInfo GetMethodInfo(Type type, string name, bool instance = true)
        {
            return GetMethodInfo(type, name, instance, null);
        }

        public static MethodInfo GetMethodInfo(Type type, string name, bool instance, params Type[] parameterTypes)
        {
            Validate(type, name);
            var signature = parameterTypes == null
                ? "*"
                : string.Join("|", parameterTypes.Select(t => t == null ? "null" : t.AssemblyQualifiedName));
            var cacheKey = Key(type, name) + "|" + instance + "|" + signature;
            return Methods.GetOrAdd(cacheKey, _ => ResolveMethod(type, name, instance, parameterTypes));
        }

        public static TField GetField<TClass, TField>(TClass instance, string name)
        {
            return (TField)GetFieldInfo(typeof(TClass), name).GetValue(instance);
        }

        public static TField GetField<TField>(Type type, string name)
        {
            return (TField)GetFieldInfo(type, name).GetValue(null);
        }

        public static object GetField(object instance, string name)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            return GetFieldInfo(instance.GetType(), name).GetValue(instance);
        }

        public static void SetField(object instance, string name, object value)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            GetFieldInfo(instance.GetType(), name).SetValue(instance, value);
        }

        public static void SetField(Type type, string name, object value)
        {
            GetFieldInfo(type, name).SetValue(null, value);
        }

        public static TProperty GetProperty<TClass, TProperty>(TClass instance, string name)
        {
            return (TProperty)GetPropertyInfo(typeof(TClass), name).GetValue(instance, null);
        }

        public static TProperty GetProperty<TProperty>(Type type, string name)
        {
            return (TProperty)GetPropertyInfo(type, name).GetValue(null, null);
        }

        public static object GetProperty(object instance, string name)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            return GetPropertyInfo(instance.GetType(), name).GetValue(instance, null);
        }

        public static void SetProperty(object instance, string name, object value)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            GetPropertyInfo(instance.GetType(), name).SetValue(instance, value, null);
        }

        public static void SetProperty(Type type, string name, object value)
        {
            GetPropertyInfo(type, name).SetValue(null, value, null);
        }

        public static object CallMethod(object instance, string name, params object[] arguments)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            var method = ResolveByArguments(instance.GetType(), name, true, arguments);
            return method.Invoke(instance, arguments);
        }

        public static TReturn CallMethod<TClass, TReturn>(TClass instance, string name, params object[] arguments)
        {
            return (TReturn)CallMethod(instance, name, arguments);
        }

        public static object CallMethod(Type type, string name, params object[] arguments)
        {
            var method = ResolveByArguments(type, name, false, arguments);
            return method.Invoke(null, arguments);
        }

        public static TReturn CallMethod<TReturn>(Type type, string name, params object[] arguments)
        {
            return (TReturn)CallMethod(type, name, arguments);
        }

        /// <summary>Invokes an exact instance overload. Used by generated wrappers to handle null and overloaded arguments safely.</summary>
        public static object InvokeMethod(object instance, string name, Type[] parameterTypes, object[] arguments)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            var method = GetMethodInfo(instance.GetType(), name, true, parameterTypes ?? Type.EmptyTypes);
            return method.Invoke(instance, arguments ?? Array.Empty<object>());
        }

        /// <summary>Invokes an exact static overload.</summary>
        public static object InvokeMethod(Type type, string name, Type[] parameterTypes, object[] arguments)
        {
            if (type == null) throw new ArgumentNullException(nameof(type));
            var method = GetMethodInfo(type, name, false, parameterTypes ?? Type.EmptyTypes);
            return method.Invoke(null, arguments ?? Array.Empty<object>());
        }

        public static object GetMember(object instance, string name)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            var type = instance.GetType();
            try
            {
                return GetFieldInfo(type, name).GetValue(instance);
            }
            catch (MissingFieldException)
            {
                return GetPropertyInfo(type, name).GetValue(instance, null);
            }
        }

        public static void SetMember(object instance, string name, object value)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            var type = instance.GetType();
            try
            {
                GetFieldInfo(type, name).SetValue(instance, value);
            }
            catch (MissingFieldException)
            {
                GetPropertyInfo(type, name).SetValue(instance, value, null);
            }
        }

        public static object GetStaticMember(Type type, string name)
        {
            try
            {
                return GetFieldInfo(type, name).GetValue(null);
            }
            catch (MissingFieldException)
            {
                return GetPropertyInfo(type, name).GetValue(null, null);
            }
        }

        public static void SetStaticMember(Type type, string name, object value)
        {
            try
            {
                GetFieldInfo(type, name).SetValue(null, value);
            }
            catch (MissingFieldException)
            {
                GetPropertyInfo(type, name).SetValue(null, value, null);
            }
        }

        public static object GetSingleton(Type type, params string[] preferredNames)
        {
            if (type == null) throw new ArgumentNullException(nameof(type));
            var names = preferredNames == null || preferredNames.Length == 0
                ? new[] { "instance", "Instance", "singleton", "Singleton" }
                : preferredNames;

            foreach (var name in names)
            {
                try
                {
                    var value = GetStaticMember(type, name);
                    if (value != null) return value;
                }
                catch (MissingMemberException)
                {
                    // Try the next conventional singleton member name.
                }
            }

            return null;
        }

        internal static void ClearCaches()
        {
            Fields.Clear();
            Properties.Clear();
            Methods.Clear();
        }

        private static MethodInfo ResolveMethod(Type type, string name, bool instance, Type[] parameterTypes)
        {
            var flags = Visibility | (instance ? BindingFlags.Instance : BindingFlags.Static);
            for (var current = type; current != null; current = current.BaseType)
            {
                var candidates = current.GetMethods(flags | BindingFlags.DeclaredOnly).Where(m => m.Name == name);
                if (parameterTypes != null)
                {
                    candidates = candidates.Where(m => ParametersEqual(m.GetParameters(), parameterTypes));
                }

                var found = candidates.ToArray();
                if (found.Length == 1) return found[0];
                if (found.Length > 1 && parameterTypes == null)
                {
                    throw new AmbiguousMatchException(type.FullName + "." + name + " has " + found.Length + " overloads; supply parameter types.");
                }
            }

            throw new MissingMethodException(type.FullName, name);
        }

        private static MethodInfo ResolveByArguments(Type type, string name, bool instance, object[] arguments)
        {
            arguments = arguments ?? Array.Empty<object>();
            var flags = Visibility | (instance ? BindingFlags.Instance : BindingFlags.Static);
            var candidates = type.GetMethods(flags).Where(m => m.Name == name && !m.IsGenericMethodDefinition).ToArray();
            foreach (var method in candidates)
            {
                var parameters = method.GetParameters();
                if (parameters.Length != arguments.Length) continue;
                var matches = true;
                for (var i = 0; i < parameters.Length; i++)
                {
                    if (arguments[i] == null) continue;
                    var parameterType = parameters[i].ParameterType;
                    if (parameterType.IsByRef) parameterType = parameterType.GetElementType();
                    if (!parameterType.IsInstanceOfType(arguments[i]) && !CanConvert(arguments[i].GetType(), parameterType))
                    {
                        matches = false;
                        break;
                    }
                }

                if (matches) return method;
            }

            throw new MissingMethodException(type.FullName, name);
        }

        private static bool ParametersEqual(ParameterInfo[] parameters, Type[] types)
        {
            if (parameters.Length != types.Length) return false;
            for (var i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].ParameterType != types[i]) return false;
            }

            return true;
        }

        private static bool CanConvert(Type from, Type to)
        {
            if (to.IsAssignableFrom(from)) return true;
            if (to.IsEnum) return from.IsPrimitive;
            return typeof(IConvertible).IsAssignableFrom(from) && typeof(IConvertible).IsAssignableFrom(to);
        }

        private static string Key(Type type, string name)
        {
            return type.AssemblyQualifiedName + "|" + name;
        }

        private static void Validate(Type type, string name)
        {
            if (type == null) throw new ArgumentNullException(nameof(type));
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Member name cannot be empty.", nameof(name));
        }
    }
}
