using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace HKMirror.Generator
{
    internal static class HookEmitter
    {
        public static void Emit(IReadOnlyList<Type> types, string outputDirectory, GenerationReport report)
        {
            var classNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var type in types)
            {
                if (!TypeCatalog.CanGenerateType(type, out _))
                {
                    continue;
                }

                if (type.IsAbstract && type.IsSealed)
                {
                    // Static classes are still hookable.
                }
                else if (type.IsValueType)
                {
                    continue;
                }

                var className = SourceUtilities.HookClassTypeName(type);
                if (!classNames.Add(className))
                {
                    report.Skip(type.FullName, "hook class name collides with another public type: " + className);
                    continue;
                }

                MethodInfo[] declaredMethods;
                try
                {
                    declaredMethods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance |
                                                      BindingFlags.Static | BindingFlags.DeclaredOnly);
                }
                catch (Exception exception)
                {
                    report.Skip(type.FullName, "could not enumerate methods: " + exception.Message);
                    continue;
                }

                var overloads = declaredMethods.GroupBy(method => method.Name).ToDictionary(group => group.Key, group => group.Count() > 1);
                var generatedNames = new HashSet<string>(StringComparer.Ordinal);
                var descriptors = new List<HookMethod>();
                foreach (var method in declaredMethods.OrderBy(x => x.Name, StringComparer.Ordinal).ThenBy(x => x.GetParameters().Length))
                {
                    if (!CanEmit(method, out var reason))
                    {
                        report.Skip(type.FullName + "." + method.Name, "hook skipped: " + reason);
                        continue;
                    }

                    var eventName = SourceUtilities.MethodEventName(method, overloads[method.Name]);
                    if (eventName == "BeforeOrig" || eventName == "AfterOrig" || eventName == "WithOrig" ||
                        eventName == "Delegates" || eventName == "HookHandler" || eventName == "IL" + className)
                    {
                        report.Skip(type.FullName + "." + method.Name, "generated hook event name collides with a generated container: " + eventName);
                        continue;
                    }

                    if (!generatedNames.Add(eventName))
                    {
                        report.Skip(type.FullName + "." + method.Name, "generated hook event name collision: " + eventName);
                        continue;
                    }

                    descriptors.Add(new HookMethod(type, method, eventName));
                }

                if (descriptors.Count == 0)
                {
                    continue;
                }

                EmitOnClass(type, className, descriptors, outputDirectory, report);
                EmitIlClass(type, className, descriptors, outputDirectory, report);
            }
        }

        private static bool CanEmit(MethodInfo method, out string reason)
        {
            if (method.IsAbstract)
            {
                reason = "abstract method";
                return false;
            }

            if (method.IsGenericMethodDefinition || method.ContainsGenericParameters)
            {
                reason = "generic method";
                return false;
            }

            if ((method.CallingConvention & CallingConventions.VarArgs) != 0)
            {
                reason = "varargs method";
                return false;
            }

            var implementation = method.GetMethodImplementationFlags();
            if ((implementation & MethodImplAttributes.InternalCall) != 0 ||
                (implementation & MethodImplAttributes.Native) != 0 ||
                (implementation & MethodImplAttributes.Runtime) != 0)
            {
                reason = "runtime/native/internal-call method";
                return false;
            }

            if (method.ReturnType.IsByRef || method.ReturnType.IsPointer || !SourceUtilities.IsSourceVisible(method.ReturnType))
            {
                reason = "return type cannot be represented in generated source";
                return false;
            }

            var parameters = method.GetParameters();
            foreach (var parameter in parameters)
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

            var inputCount = parameters.Length + (method.IsStatic ? 0 : 1);
            if (inputCount > 16)
            {
                reason = "more than 16 inputs cannot use the original HKMirror Action/Func orig shape";
                return false;
            }

            reason = null;
            return true;
        }

        private static void EmitOnClass(Type type, string className, IReadOnlyList<HookMethod> methods, string outputDirectory, GenerationReport report)
        {
            var builder = new StringBuilder();
            builder.AppendLine("// <auto-generated />");
            builder.AppendLine("using MonoMod.RuntimeDetour;");
            builder.AppendLine();
            builder.AppendLine("namespace HKMirror.Hooks.OnHooks");
            builder.AppendLine("{");
            builder.AppendLine("    public static class On" + className);
            builder.AppendLine("    {");
            EmitDelegates(builder, methods);
            EmitHookHandler(builder, methods);
            EmitEventClasses(builder, methods);

            builder.AppendLine("    }");
            builder.AppendLine("}");

            var path = Path.Combine(outputDirectory, "Hooks", "OnHooks", SourceUtilities.SanitizeFileName(className) + ".g.cs");
            SourceUtilities.WriteSource(path, builder.ToString());
            report.Increment("On hook classes");
            report.Increment("On hook methods", methods.Count);
        }

        private static void EmitDelegates(StringBuilder builder, IReadOnlyList<HookMethod> methods)
        {
            builder.AppendLine("        public static class Delegates");
            builder.AppendLine("        {");
            foreach (var item in methods)
            {
                if (item.Inputs.Count > 0)
                {
                    builder.AppendLine("            public sealed class Params_" + item.EventName);
                    builder.AppendLine("            {");
                    foreach (var input in item.Inputs)
                    {
                        builder.AppendLine("                public " + input.TypeName + " " + input.Name + ";");
                    }
                    builder.AppendLine("            }");
                }

                builder.AppendLine("            public delegate void " + item.EventName + "_BeforeArgs(" +
                                   (item.Inputs.Count > 0 ? "Params_" + item.EventName + " args" : string.Empty) + ");");

                if (!item.IsIterator)
                {
                    if (item.ReturnsVoid)
                    {
                        builder.AppendLine("            public delegate void " + item.EventName + "_AfterArgs(" +
                                           (item.Inputs.Count > 0 ? "Params_" + item.EventName + " args" : string.Empty) + ");");
                    }
                    else
                    {
                        var prefix = item.Inputs.Count > 0 ? "Params_" + item.EventName + " args, " : string.Empty;
                        builder.AppendLine("            public delegate " + item.ReturnTypeName + " " + item.EventName + "_AfterArgs(" + prefix + item.ReturnTypeName + " ret);");
                    }
                }

                var withParameters = new List<string> { item.OrigDelegateType + " orig" };
                withParameters.AddRange(item.Inputs.Select(input => input.TypeName + " " + input.Name));
                builder.AppendLine("            public delegate " + item.ReturnTypeName + " " + item.EventName + "_WithArgs(" + string.Join(", ", withParameters) + ");");
                builder.AppendLine();
            }
            builder.AppendLine("        }");
            builder.AppendLine();
        }

        private static void EmitHookHandler(StringBuilder builder, IReadOnlyList<HookMethod> methods)
        {
            builder.AppendLine("        private static class HookHandler");
            builder.AppendLine("        {");
            builder.AppendLine("            private static readonly object Gate = new object();");
            builder.AppendLine();
            builder.AppendLine("            static HookHandler()");
            builder.AppendLine("            {");
            builder.AppendLine("                global::HKMirror.Runtime.HookRuntime.RegisterCleanup(DisposeAll);");
            builder.AppendLine("            }");
            builder.AppendLine();

            foreach (var item in methods)
            {
                builder.AppendLine("            private static Hook _hook_" + item.EventName + ";");
                builder.AppendLine("            private static Delegates." + item.EventName + "_BeforeArgs _before_" + item.EventName + ";");
                if (!item.IsIterator)
                {
                    builder.AppendLine("            private static Delegates." + item.EventName + "_AfterArgs _after_" + item.EventName + ";");
                }
                builder.AppendLine("            private static Delegates." + item.EventName + "_WithArgs _with_" + item.EventName + ";");
                builder.AppendLine("            private delegate " + item.ReturnTypeName + " DetourDelegate_" + item.EventName + "(" + item.DetourParameterDeclarations + ");");
                builder.AppendLine();

                EmitAddRemove(builder, item);
                EmitTargetAndLifecycle(builder, item);
                EmitDetour(builder, item);
                EmitWithChain(builder, item);
            }

            builder.AppendLine("            internal static void DisposeAll()");
            builder.AppendLine("            {");
            builder.AppendLine("                lock (Gate)");
            builder.AppendLine("                {");
            foreach (var item in methods)
            {
                builder.AppendLine("                    if (_hook_" + item.EventName + " != null)");
                builder.AppendLine("                    {");
                builder.AppendLine("                        try { _hook_" + item.EventName + ".Dispose(); } catch (global::System.Exception exception) { global::HKMirror.Runtime.HookRuntime.ReportSubscriberException(exception); }");
                builder.AppendLine("                        _hook_" + item.EventName + " = null;");
                builder.AppendLine("                    }");
                builder.AppendLine("                    _before_" + item.EventName + " = null;");
                if (!item.IsIterator) builder.AppendLine("                    _after_" + item.EventName + " = null;");
                builder.AppendLine("                    _with_" + item.EventName + " = null;");
            }
            builder.AppendLine("                }");
            builder.AppendLine("            }");
            builder.AppendLine("        }");
            builder.AppendLine();
        }

        private static void EmitAddRemove(StringBuilder builder, HookMethod item)
        {
            EmitAddRemovePair(builder, item, "Before", "_before_", "BeforeArgs");
            if (!item.IsIterator)
            {
                EmitAddRemovePair(builder, item, "After", "_after_", "AfterArgs");
            }
            EmitAddRemovePair(builder, item, "With", "_with_", "WithArgs");
        }

        private static void EmitAddRemovePair(StringBuilder builder, HookMethod item, string label, string fieldPrefix, string delegateSuffix)
        {
            var delegateType = "Delegates." + item.EventName + "_" + delegateSuffix;
            builder.AppendLine("            internal static void Add" + label + "_" + item.EventName + "(" + delegateType + " value)");
            builder.AppendLine("            {");
            builder.AppendLine("                if (value == null) return;");
            builder.AppendLine("                lock (Gate)");
            builder.AppendLine("                {");
            builder.AppendLine("                    " + fieldPrefix + item.EventName + " += value;");
            builder.AppendLine("                    Ensure_" + item.EventName + "();");
            builder.AppendLine("                }");
            builder.AppendLine("            }");
            builder.AppendLine();
            builder.AppendLine("            internal static void Remove" + label + "_" + item.EventName + "(" + delegateType + " value)");
            builder.AppendLine("            {");
            builder.AppendLine("                if (value == null) return;");
            builder.AppendLine("                lock (Gate)");
            builder.AppendLine("                {");
            builder.AppendLine("                    " + fieldPrefix + item.EventName + " -= value;");
            builder.AppendLine("                    ReleaseIfUnused_" + item.EventName + "();");
            builder.AppendLine("                }");
            builder.AppendLine("            }");
            builder.AppendLine();
        }

        private static void EmitTargetAndLifecycle(StringBuilder builder, HookMethod item)
        {
            builder.AppendLine("            private static global::System.Reflection.MethodInfo Target_" + item.EventName + "()");
            builder.AppendLine("            {");
            builder.AppendLine("                return global::HKMirror.Reflection.ReflectionHelper.GetMethodInfo(typeof(" + SourceUtilities.TypeName(item.DeclaringType) + "), " +
                               SourceUtilities.Quote(item.Method.Name) + ", " + (item.Method.IsStatic ? "false" : "true") + ", " + SourceUtilities.TypeArray(item.Parameters) + ");");
            builder.AppendLine("            }");
            builder.AppendLine();
            builder.AppendLine("            private static void Ensure_" + item.EventName + "()");
            builder.AppendLine("            {");
            builder.AppendLine("                if (_hook_" + item.EventName + " != null) return;");
            builder.AppendLine("                _hook_" + item.EventName + " = new Hook(Target_" + item.EventName + "(), new DetourDelegate_" + item.EventName + "(Detour_" + item.EventName + "));");
            builder.AppendLine("            }");
            builder.AppendLine();
            builder.AppendLine("            private static void ReleaseIfUnused_" + item.EventName + "()");
            builder.AppendLine("            {");
            var afterCondition = item.IsIterator ? string.Empty : " && _after_" + item.EventName + " == null";
            builder.AppendLine("                if (_before_" + item.EventName + " == null" + afterCondition + " && _with_" + item.EventName + " == null && _hook_" + item.EventName + " != null)");
            builder.AppendLine("                {");
            builder.AppendLine("                    _hook_" + item.EventName + ".Dispose();");
            builder.AppendLine("                    _hook_" + item.EventName + " = null;");
            builder.AppendLine("                }");
            builder.AppendLine("            }");
            builder.AppendLine();
        }

        private static void EmitDetour(StringBuilder builder, HookMethod item)
        {
            builder.AppendLine("            private static " + item.ReturnTypeName + " Detour_" + item.EventName + "(" + item.DetourParameterDeclarations + ")");
            builder.AppendLine("            {");
            if (item.Inputs.Count > 0)
            {
                builder.AppendLine("                var hookArgs = new Delegates.Params_" + item.EventName);
                builder.AppendLine("                {");
                for (var i = 0; i < item.Inputs.Count; i++)
                {
                    var input = item.Inputs[i];
                    builder.AppendLine("                    " + input.Name + " = " + input.Name + (i == item.Inputs.Count - 1 ? string.Empty : ","));
                }
                builder.AppendLine("                };");
            }

            builder.AppendLine("                var beforeHandlers = _before_" + item.EventName + " == null ? null : _before_" + item.EventName + ".GetInvocationList();");
            builder.AppendLine("                if (beforeHandlers != null)");
            builder.AppendLine("                {");
            builder.AppendLine("                    foreach (var rawHandler in beforeHandlers)");
            builder.AppendLine("                    {");
            builder.AppendLine("                        try");
            builder.AppendLine("                        {");
            builder.AppendLine("                            var handler = (Delegates." + item.EventName + "_BeforeArgs)rawHandler;");
            builder.AppendLine("                            handler(" + (item.Inputs.Count > 0 ? "hookArgs" : string.Empty) + ");");
            builder.AppendLine("                        }");
            builder.AppendLine("                        catch (global::System.Exception exception)");
            builder.AppendLine("                        {");
            builder.AppendLine("                            global::HKMirror.Runtime.HookRuntime.ReportSubscriberException(exception);");
            builder.AppendLine("                        }");
            builder.AppendLine("                    }");
            builder.AppendLine("                }");
            builder.AppendLine();

            builder.AppendLine("                var withHandlers = _with_" + item.EventName + " == null ? null : _with_" + item.EventName + ".GetInvocationList();");
            var inputNames = item.Inputs.Count == 0
                ? string.Empty
                : string.Join(", ", item.Inputs.Select(input => "hookArgs." + input.Name));
            var commaInputs = item.Inputs.Count == 0 ? string.Empty : ", " + inputNames;
            if (item.ReturnsVoid)
            {
                builder.AppendLine("                if (withHandlers == null || withHandlers.Length == 0)");
                builder.AppendLine("                {");
                builder.AppendLine("                    orig(" + inputNames + ");");
                builder.AppendLine("                }");
                builder.AppendLine("                else");
                builder.AppendLine("                {");
                builder.AppendLine("                    InvokeWith_" + item.EventName + "(withHandlers, withHandlers.Length - 1, orig" + commaInputs + ");");
                builder.AppendLine("                }");
            }
            else
            {
                builder.AppendLine("                " + item.ReturnTypeName + " result;");
                builder.AppendLine("                if (withHandlers == null || withHandlers.Length == 0)");
                builder.AppendLine("                {");
                builder.AppendLine("                    result = orig(" + inputNames + ");");
                builder.AppendLine("                }");
                builder.AppendLine("                else");
                builder.AppendLine("                {");
                builder.AppendLine("                    result = InvokeWith_" + item.EventName + "(withHandlers, withHandlers.Length - 1, orig" + commaInputs + ");");
                builder.AppendLine("                }");
            }

            if (!item.IsIterator)
            {
                builder.AppendLine();
                builder.AppendLine("                var afterHandlers = _after_" + item.EventName + " == null ? null : _after_" + item.EventName + ".GetInvocationList();");
                builder.AppendLine("                if (afterHandlers != null)");
                builder.AppendLine("                {");
                builder.AppendLine("                    foreach (var rawHandler in afterHandlers)");
                builder.AppendLine("                    {");
                builder.AppendLine("                        try");
                builder.AppendLine("                        {");
                builder.AppendLine("                            var handler = (Delegates." + item.EventName + "_AfterArgs)rawHandler;");
                if (item.ReturnsVoid)
                {
                    builder.AppendLine("                            handler(" + (item.Inputs.Count > 0 ? "hookArgs" : string.Empty) + ");");
                }
                else
                {
                    builder.AppendLine("                            result = handler(" + (item.Inputs.Count > 0 ? "hookArgs, " : string.Empty) + "result);");
                }
                builder.AppendLine("                        }");
                builder.AppendLine("                        catch (global::System.Exception exception)");
                builder.AppendLine("                        {");
                builder.AppendLine("                            global::HKMirror.Runtime.HookRuntime.ReportSubscriberException(exception);");
                builder.AppendLine("                        }");
                builder.AppendLine("                    }");
                builder.AppendLine("                }");
            }

            if (!item.ReturnsVoid)
            {
                builder.AppendLine("                return result;");
            }
            builder.AppendLine("            }");
            builder.AppendLine();
        }

        private static void EmitWithChain(StringBuilder builder, HookMethod item)
        {
            var parameters = new List<string>
            {
                "global::System.Delegate[] handlers",
                "int index",
                item.OrigDelegateType + " original"
            };
            parameters.AddRange(item.Inputs.Select(input => input.TypeName + " " + input.Name));
            builder.AppendLine("            private static " + item.ReturnTypeName + " InvokeWith_" + item.EventName + "(" + string.Join(", ", parameters) + ")");
            builder.AppendLine("            {");
            builder.AppendLine("                if (index < 0)");
            builder.AppendLine("                {");
            if (item.ReturnsVoid)
            {
                builder.AppendLine("                    original(" + item.InputNames + ");");
                builder.AppendLine("                    return;");
            }
            else
            {
                builder.AppendLine("                    return original(" + item.InputNames + ");");
            }
            builder.AppendLine("                }");
            builder.AppendLine();
            builder.AppendLine("                var current = (Delegates." + item.EventName + "_WithArgs)handlers[index];");
            builder.AppendLine("                " + item.OrigDelegateType + " next = " + item.NextLambda + ";");
            if (item.ReturnsVoid)
            {
                builder.AppendLine("                current(next" + item.CommaInputs + ");");
            }
            else
            {
                builder.AppendLine("                return current(next" + item.CommaInputs + ");");
            }
            builder.AppendLine("            }");
            builder.AppendLine();
        }

        private static void EmitEventClasses(StringBuilder builder, IReadOnlyList<HookMethod> methods)
        {
            builder.AppendLine("        public static class BeforeOrig");
            builder.AppendLine("        {");
            foreach (var item in methods)
            {
                builder.AppendLine("            public static event Delegates." + item.EventName + "_BeforeArgs " + item.EventName);
                builder.AppendLine("            {");
                builder.AppendLine("                add => HookHandler.AddBefore_" + item.EventName + "(value);");
                builder.AppendLine("                remove => HookHandler.RemoveBefore_" + item.EventName + "(value);");
                builder.AppendLine("            }");
            }
            builder.AppendLine("        }");
            builder.AppendLine();

            builder.AppendLine("        public static class AfterOrig");
            builder.AppendLine("        {");
            foreach (var item in methods.Where(x => !x.IsIterator))
            {
                builder.AppendLine("            public static event Delegates." + item.EventName + "_AfterArgs " + item.EventName);
                builder.AppendLine("            {");
                builder.AppendLine("                add => HookHandler.AddAfter_" + item.EventName + "(value);");
                builder.AppendLine("                remove => HookHandler.RemoveAfter_" + item.EventName + "(value);");
                builder.AppendLine("            }");
            }
            builder.AppendLine("        }");
            builder.AppendLine();

            builder.AppendLine("        public static class WithOrig");
            builder.AppendLine("        {");
            foreach (var item in methods)
            {
                builder.AppendLine("            public static event Delegates." + item.EventName + "_WithArgs " + item.EventName);
                builder.AppendLine("            {");
                builder.AppendLine("                add => HookHandler.AddWith_" + item.EventName + "(value);");
                builder.AppendLine("                remove => HookHandler.RemoveWith_" + item.EventName + "(value);");
                builder.AppendLine("            }");
            }
            builder.AppendLine("        }");
            builder.AppendLine();
        }

        private static void EmitIlClass(Type type, string className, IReadOnlyList<HookMethod> methods, string outputDirectory, GenerationReport report)
        {
            var builder = new StringBuilder();
            builder.AppendLine("// <auto-generated />");
            builder.AppendLine("using MonoMod.Cil;");
            builder.AppendLine("using MonoMod.RuntimeDetour.HookGen;");
            builder.AppendLine("using MonoMod.Utils;");
            builder.AppendLine();
            builder.AppendLine("namespace HKMirror.Hooks.ILHooks");
            builder.AppendLine("{");
            builder.AppendLine("    public static class IL" + className);
            builder.AppendLine("    {");
            builder.AppendLine("        private static readonly object Gate = new object();");
            builder.AppendLine();
            builder.AppendLine("        static IL" + className + "()");
            builder.AppendLine("        {");
            builder.AppendLine("            global::HKMirror.Runtime.HookRuntime.RegisterCleanup(DisposeAll);");
            builder.AppendLine("        }");
            builder.AppendLine();

            foreach (var item in methods)
            {
                builder.AppendLine("        private static ILContext.Manipulator _" + item.EventName + ";");
                builder.AppendLine("        private static global::System.Reflection.MethodBase Target_" + item.EventName + "()");
                builder.AppendLine("        {");
                builder.AppendLine("            var method = global::HKMirror.Reflection.ReflectionHelper.GetMethodInfo(typeof(" + SourceUtilities.TypeName(type) + "), " +
                                   SourceUtilities.Quote(item.Method.Name) + ", " + (item.Method.IsStatic ? "false" : "true") + ", " + SourceUtilities.TypeArray(item.Parameters) + ");");
                if (item.IsIterator)
                {
                    builder.AppendLine("            return method.GetStateMachineTarget();");
                }
                else
                {
                    builder.AppendLine("            return method;");
                }
                builder.AppendLine("        }");
                builder.AppendLine();
                builder.AppendLine("        public static event ILContext.Manipulator " + item.EventName);
                builder.AppendLine("        {");
                builder.AppendLine("            add");
                builder.AppendLine("            {");
                builder.AppendLine("                if (value == null) return;");
                builder.AppendLine("                lock (Gate)");
                builder.AppendLine("                {");
                builder.AppendLine("                    HookEndpointManager.Modify(Target_" + item.EventName + "(), value);");
                builder.AppendLine("                    _" + item.EventName + " += value;");
                builder.AppendLine("                }");
                builder.AppendLine("            }");
                builder.AppendLine("            remove");
                builder.AppendLine("            {");
                builder.AppendLine("                if (value == null) return;");
                builder.AppendLine("                lock (Gate)");
                builder.AppendLine("                {");
                builder.AppendLine("                    HookEndpointManager.Unmodify(Target_" + item.EventName + "(), value);");
                builder.AppendLine("                    _" + item.EventName + " -= value;");
                builder.AppendLine("                }");
                builder.AppendLine("            }");
                builder.AppendLine("        }");
                builder.AppendLine();
            }

            builder.AppendLine("        private static void DisposeAll()");
            builder.AppendLine("        {");
            builder.AppendLine("            lock (Gate)");
            builder.AppendLine("            {");
            foreach (var item in methods)
            {
                builder.AppendLine("                if (_" + item.EventName + " != null)");
                builder.AppendLine("                {");
                builder.AppendLine("                    foreach (ILContext.Manipulator manipulator in _" + item.EventName + ".GetInvocationList())");
                builder.AppendLine("                    {");
                builder.AppendLine("                        try { HookEndpointManager.Unmodify(Target_" + item.EventName + "(), manipulator); }");
                builder.AppendLine("                        catch (global::System.Exception exception) { global::HKMirror.Runtime.HookRuntime.ReportSubscriberException(exception); }");
                builder.AppendLine("                    }");
                builder.AppendLine("                    _" + item.EventName + " = null;");
                builder.AppendLine("                }");
            }
            builder.AppendLine("            }");
            builder.AppendLine("        }");
            builder.AppendLine("    }");
            builder.AppendLine("}");

            var path = Path.Combine(outputDirectory, "Hooks", "ILHooks", SourceUtilities.SanitizeFileName(className) + ".g.cs");
            SourceUtilities.WriteSource(path, builder.ToString());
            report.Increment("IL hook classes");
            report.Increment("IL hook methods", methods.Count);
        }

        private sealed class HookMethod
        {
            public Type DeclaringType { get; }
            public MethodInfo Method { get; }
            public string EventName { get; }
            public ParameterInfo[] Parameters { get; }
            public IReadOnlyList<InputParameter> Inputs { get; }
            public bool ReturnsVoid => Method.ReturnType == typeof(void);
            public bool IsIterator { get; }
            public string ReturnTypeName => SourceUtilities.TypeName(Method.ReturnType);
            public string OrigDelegateType { get; }
            public string InputNames => string.Join(", ", Inputs.Select(input => input.Name));
            public string CommaInputs => Inputs.Count == 0 ? string.Empty : ", " + InputNames;
            public string DetourParameterDeclarations { get; }
            public string NextLambda { get; }

            public HookMethod(Type declaringType, MethodInfo method, string eventName)
            {
                DeclaringType = declaringType;
                Method = method;
                EventName = eventName;
                Parameters = method.GetParameters();
                var inputs = new List<InputParameter>();
                if (!method.IsStatic)
                {
                    inputs.Add(new InputParameter(SourceUtilities.TypeName(declaringType), "self"));
                }

                var usedNames = new HashSet<string>(new[]
                {
                    "orig", "hookArgs", "beforeHandlers", "afterHandlers", "withHandlers", "result",
                    "rawHandler", "handler", "exception", "handlers", "index", "original", "current", "next"
                }, StringComparer.Ordinal);
                foreach (var input in inputs) usedNames.Add(input.Name);
                foreach (var parameter in Parameters)
                {
                    var baseName = SourceUtilities.Identifier(parameter.Name == "orig" ? "orig_" : parameter.Name);
                    var name = baseName;
                    var suffix = 2;
                    while (!usedNames.Add(name))
                    {
                        name = SourceUtilities.Identifier(SourceUtilities.PlainIdentifier(baseName) + "_" + suffix++);
                    }
                    inputs.Add(new InputParameter(SourceUtilities.TypeName(parameter.ParameterType), name));
                }
                Inputs = inputs;
                IsIterator = typeof(IEnumerator).IsAssignableFrom(method.ReturnType) ||
                             method.GetCustomAttributes(typeof(IteratorStateMachineAttribute), false).Length > 0;
                OrigDelegateType = BuildOrigDelegateType(inputs, method.ReturnType);
                DetourParameterDeclarations = OrigDelegateType + " orig" +
                                              (inputs.Count == 0 ? string.Empty : ", " + string.Join(", ", inputs.Select(input => input.TypeName + " " + input.Name)));
                NextLambda = BuildNextLambda(inputs, ReturnsVoid, eventName);
            }

            private static string BuildOrigDelegateType(IReadOnlyList<InputParameter> inputs, Type returnType)
            {
                var names = inputs.Select(input => input.TypeName).ToList();
                if (returnType == typeof(void))
                {
                    return names.Count == 0 ? "global::System.Action" : "global::System.Action<" + string.Join(", ", names) + ">";
                }

                names.Add(SourceUtilities.TypeName(returnType));
                return "global::System.Func<" + string.Join(", ", names) + ">";
            }

            private static string BuildNextLambda(IReadOnlyList<InputParameter> inputs, bool returnsVoid, string eventName)
            {
                var lambdaNames = inputs.Select((input, index) => "next_" + SourceUtilities.PlainIdentifier(input.Name) + "_" + index).ToArray();
                var declaration = lambdaNames.Length == 0 ? "()" : "(" + string.Join(", ", lambdaNames) + ")";
                var call = "InvokeWith_" + eventName + "(handlers, index - 1, original" +
                           (lambdaNames.Length == 0 ? string.Empty : ", " + string.Join(", ", lambdaNames)) + ")";
                return returnsVoid ? declaration + " => " + call : declaration + " => " + call;
            }
        }

        private sealed class InputParameter
        {
            public string TypeName { get; }
            public string Name { get; }

            public InputParameter(string typeName, string name)
            {
                TypeName = typeName;
                Name = name;
            }
        }
    }
}
