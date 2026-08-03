using System;

namespace HKMirror.Reflection.SingletonClasses
{
    internal static class SingletonFacade
    {
        internal static dynamic Get(Type type, params string[] names)
        {
            var instance = ReflectionHelper.GetSingleton(type, names);
            return instance == null ? null : new DynamicMirror(instance);
        }
    }

    // These partial classes are augmented by the generated source set.
    public static partial class GameManagerR { public static dynamic Dynamic => SingletonFacade.Get(typeof(global::GameManager), "instance"); }
    public static partial class HeroControllerR { public static dynamic Dynamic => SingletonFacade.Get(typeof(global::HeroController), "instance"); }
    public static partial class UIManagerR { public static dynamic Dynamic => SingletonFacade.Get(typeof(global::UIManager), "instance"); }
    public static partial class SceneDataR { public static dynamic Dynamic => SingletonFacade.Get(typeof(global::SceneData), "instance"); }
    public static partial class InputHandlerR { public static dynamic Dynamic => SingletonFacade.Get(typeof(global::InputHandler), "Instance", "instance"); }
    public static partial class GameCamerasR { public static dynamic Dynamic => SingletonFacade.Get(typeof(global::GameCameras), "instance"); }
}
