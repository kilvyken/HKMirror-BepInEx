using System;

namespace HKMirror.Reflection.StaticClasses
{
    public static class StaticMirror
    {
        public static dynamic For<T>() => new DynamicStaticMirror(typeof(T));
        public static dynamic For(Type type) => new DynamicStaticMirror(type);
    }
}
