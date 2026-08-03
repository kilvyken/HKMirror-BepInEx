using System;
using System.Collections.Generic;
using BepInEx.Logging;

namespace HKMirror.Runtime
{
    /// <summary>Tracks detours and generated endpoint cleanup actions for a clean BepInEx unload.</summary>
    public static class HookRuntime
    {
        private static readonly object Gate = new object();
        private static readonly List<IDisposable> Disposables = new List<IDisposable>();
        private static readonly List<Action> Cleanups = new List<Action>();
        private static ManualLogSource _logger;

        internal static void Initialize(ManualLogSource logger)
        {
            _logger = logger;
        }

        public static T Track<T>(T disposable) where T : IDisposable
        {
            if (disposable == null)
            {
                throw new ArgumentNullException(nameof(disposable));
            }

            lock (Gate)
            {
                Disposables.Add(disposable);
            }

            return disposable;
        }

        public static void RegisterCleanup(Action cleanup)
        {
            if (cleanup == null)
            {
                throw new ArgumentNullException(nameof(cleanup));
            }

            lock (Gate)
            {
                if (!Cleanups.Contains(cleanup))
                {
                    Cleanups.Add(cleanup);
                }
            }
        }

        public static void ReportSubscriberException(Exception exception)
        {
            if (_logger != null)
            {
                _logger.LogError(exception);
            }
        }

        internal static void DisposeAll()
        {
            Action[] cleanups;
            IDisposable[] disposables;
            lock (Gate)
            {
                cleanups = Cleanups.ToArray();
                disposables = Disposables.ToArray();
                // Cleanup registrations belong to generated static types and must survive
                // a same-AppDomain reinitialization. Tracked disposable instances do not.
                Disposables.Clear();
            }

            for (var i = cleanups.Length - 1; i >= 0; i--)
            {
                try
                {
                    cleanups[i]();
                }
                catch (Exception exception)
                {
                    ReportSubscriberException(exception);
                }
            }

            for (var i = disposables.Length - 1; i >= 0; i--)
            {
                try
                {
                    disposables[i].Dispose();
                }
                catch (Exception exception)
                {
                    ReportSubscriberException(exception);
                }
            }
        }
    }
}
