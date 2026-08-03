using System;
using BepInEx.Logging;

namespace HKMirror.Runtime
{
    internal static class HKMirrorRuntime
    {
        private static bool _initialized;

        internal static ManualLogSource Logger { get; private set; }

        internal static void Initialize(ManualLogSource logger)
        {
            if (_initialized)
            {
                return;
            }

            Logger = logger ?? throw new ArgumentNullException(nameof(logger));
            HookRuntime.Initialize(logger);
            _initialized = true;
        }

        internal static void Dispose()
        {
            if (!_initialized)
            {
                return;
            }

            HookRuntime.DisposeAll();
            global::HKMirror.Reflection.ReflectionHelper.ClearCaches();
            Logger = null;
            _initialized = false;
        }
    }
}
