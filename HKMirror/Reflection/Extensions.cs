namespace HKMirror.Reflection
{
    /// <summary>Fallback reflection extensions. Generated type-specific overloads take precedence.</summary>
    public static partial class Extensions
    {
        public static dynamic Reflect(this object instance)
        {
            return new DynamicMirror(instance);
        }

        public static DynamicMirror ReflectDynamic(this object instance)
        {
            return new DynamicMirror(instance);
        }
    }
}
