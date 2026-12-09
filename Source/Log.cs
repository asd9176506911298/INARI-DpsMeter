using BepInEx.Logging;

namespace InariDpsMeter
{
    internal static class Log
    {
        private static ManualLogSource _src;
        internal static void Init(ManualLogSource src) { _src = src; }
        internal static void Debug(object o) { _src?.LogDebug(o); }
        internal static void Info(object o) { _src?.LogInfo(o); }
        internal static void Warning(object o) { _src?.LogWarning(o); }
        internal static void Error(object o) { _src?.LogError(o); }
    }
}
