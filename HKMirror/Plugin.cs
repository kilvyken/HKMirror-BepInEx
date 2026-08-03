using BepInEx;
using BepInEx.Logging;
using HKMirror.Runtime;

namespace HKMirror
{
    /// <summary>BepInEx 5 Mono entry point for HKMirror.</summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class HKMirrorMod : BaseUnityPlugin
    {
        public const string PluginGuid = "themulhima.hkmirror.bepinex";
        public const string PluginName = "HKMirror";
        public const string PluginVersion = "2.1.0.1";
        public const string DisplayVersion = "2.1.0-bepinex.1";

        internal static HKMirrorMod Instance { get; private set; }
        internal static ManualLogSource LogSource { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Logger.LogWarning("A second HKMirror instance was created; ignoring it.");
                return;
            }

            Instance = this;
            LogSource = Logger;
            HKMirrorRuntime.Initialize(Logger);
            Logger.LogInfo($"Loaded {PluginName} {DisplayVersion}.");
        }

        private void OnDestroy()
        {
            if (Instance != this)
            {
                return;
            }

            HKMirrorRuntime.Dispose();
            Instance = null;
            LogSource = null;
        }

        /// <summary>Returns the compatibility version string used by the original Modding API entry point.</summary>
        public string GetVersion() => "v" + DisplayVersion;

        /// <summary>Compatibility helper used by generated hook dispatchers.</summary>
        public static void DoLogError(object value)
        {
            if (LogSource != null)
            {
                LogSource.LogError(value);
            }
        }
    }
}
