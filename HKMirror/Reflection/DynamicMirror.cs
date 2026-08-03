using System;
using System.Dynamic;

namespace HKMirror.Reflection
{
    /// <summary>Dynamic fallback for types that have not been source-generated yet.</summary>
    public sealed class DynamicMirror : DynamicObject
    {
        public object Original { get; }

        public DynamicMirror(object original)
        {
            Original = original ?? throw new ArgumentNullException(nameof(original));
        }

        public override bool TryGetMember(GetMemberBinder binder, out object result)
        {
            try
            {
                result = ReflectionHelper.GetMember(Original, binder.Name);
                return true;
            }
            catch (MissingMemberException)
            {
                result = null;
                return false;
            }
        }

        public override bool TrySetMember(SetMemberBinder binder, object value)
        {
            try
            {
                ReflectionHelper.SetMember(Original, binder.Name, value);
                return true;
            }
            catch (MissingMemberException)
            {
                return false;
            }
        }

        public override bool TryInvokeMember(InvokeMemberBinder binder, object[] args, out object result)
        {
            try
            {
                result = ReflectionHelper.CallMethod(Original, binder.Name, args);
                return true;
            }
            catch (MissingMethodException)
            {
                result = null;
                return false;
            }
        }

        public T Get<T>(string name) => (T)ReflectionHelper.GetMember(Original, name);
        public void Set<T>(string name, T value) => ReflectionHelper.SetMember(Original, name, value);
        public T Call<T>(string name, params object[] arguments) => (T)ReflectionHelper.CallMethod(Original, name, arguments);
        public void Call(string name, params object[] arguments) => ReflectionHelper.CallMethod(Original, name, arguments);
    }

    /// <summary>Dynamic mirror for static members.</summary>
    public sealed class DynamicStaticMirror : DynamicObject
    {
        public Type TargetType { get; }

        public DynamicStaticMirror(Type targetType)
        {
            TargetType = targetType ?? throw new ArgumentNullException(nameof(targetType));
        }

        public override bool TryGetMember(GetMemberBinder binder, out object result)
        {
            try
            {
                result = ReflectionHelper.GetStaticMember(TargetType, binder.Name);
                return true;
            }
            catch (MissingMemberException)
            {
                result = null;
                return false;
            }
        }

        public override bool TrySetMember(SetMemberBinder binder, object value)
        {
            try
            {
                ReflectionHelper.SetStaticMember(TargetType, binder.Name, value);
                return true;
            }
            catch (MissingMemberException)
            {
                return false;
            }
        }

        public override bool TryInvokeMember(InvokeMemberBinder binder, object[] args, out object result)
        {
            try
            {
                result = ReflectionHelper.CallMethod(TargetType, binder.Name, args);
                return true;
            }
            catch (MissingMethodException)
            {
                result = null;
                return false;
            }
        }
    }
}
