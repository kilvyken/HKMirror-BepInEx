using System;
using System.Runtime.CompilerServices;

namespace HKMirror.Reflection.InstanceClasses
{
    /// <summary>Base class used by generated strongly typed reflection wrappers.</summary>
    public class InstanceClassWrapper<TInstance>
    {
        public TInstance orig;

        public InstanceClassWrapper(TInstance original)
        {
            orig = original;
        }

        protected TField GetField<TField>([CallerMemberName] string name = null)
            => ReflectionHelper.GetField<TInstance, TField>(orig, name);

        protected TField GetFieldStatic<TField>([CallerMemberName] string name = null)
            => ReflectionHelper.GetField<TField>(typeof(TInstance), name);

        protected void SetField<TField>(TField value, [CallerMemberName] string name = null)
            => ReflectionHelper.SetField(orig, name, value);

        protected void SetFieldStatic<TField>(TField value, [CallerMemberName] string name = null)
            => ReflectionHelper.SetField(typeof(TInstance), name, value);

        protected TProperty GetProperty<TProperty>([CallerMemberName] string name = null)
            => ReflectionHelper.GetProperty<TInstance, TProperty>(orig, name);

        protected TProperty GetPropertyStatic<TProperty>([CallerMemberName] string name = null)
            => ReflectionHelper.GetProperty<TProperty>(typeof(TInstance), name);

        protected void SetProperty<TProperty>(TProperty value, [CallerMemberName] string name = null)
            => ReflectionHelper.SetProperty(orig, name, value);

        protected void SetPropertyStatic<TProperty>(TProperty value, [CallerMemberName] string name = null)
            => ReflectionHelper.SetProperty(typeof(TInstance), name, value);

        protected void CallMethod(object[] arguments, [CallerMemberName] string name = null)
            => ReflectionHelper.CallMethod(orig, name, arguments);

        protected TReturn CallMethod<TReturn>(object[] arguments, [CallerMemberName] string name = null)
            => ReflectionHelper.CallMethod<TInstance, TReturn>(orig, name, arguments);

        protected void CallMethodStatic(object[] arguments, [CallerMemberName] string name = null)
            => ReflectionHelper.CallMethod(typeof(TInstance), name, arguments);

        protected TReturn CallMethodStatic<TReturn>(object[] arguments, [CallerMemberName] string name = null)
            => ReflectionHelper.CallMethod<TReturn>(typeof(TInstance), name, arguments);

        protected void CallMethod([CallerMemberName] string name = null)
            => ReflectionHelper.CallMethod(orig, name, Array.Empty<object>());

        protected TReturn CallMethod<TReturn>([CallerMemberName] string name = null)
            => ReflectionHelper.CallMethod<TInstance, TReturn>(orig, name, Array.Empty<object>());

        protected void CallMethodStatic([CallerMemberName] string name = null)
            => ReflectionHelper.CallMethod(typeof(TInstance), name, Array.Empty<object>());

        protected TReturn CallMethodStatic<TReturn>([CallerMemberName] string name = null)
            => ReflectionHelper.CallMethod<TReturn>(typeof(TInstance), name, Array.Empty<object>());
    }
}
