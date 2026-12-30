#if !SPT41
using BepInEx.Unity.IL2CPP;
#endif

namespace DynamicLights
{
    /// <summary>Other mods that this one makes room for.</summary>
    internal static class Others
    {
        private static bool? _trace;

        /// <summary>
        /// TraceSix by matsix, ray tracing for the whole picture. Asked in a raid, when all mods are loaded.
        /// </summary>
        internal static bool TraceSix
        {
            get
            {
                if (_trace == null)
                {
#if SPT41
                    _trace = BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.matsix.tracesix");
#else
                    _trace = IL2CPPChainloader.Instance.Plugins.ContainsKey("com.matsix.tracesix");
#endif
                    if (_trace.Value)
                    {
                        Plugin.Log.LogInfo("TraceSix found: the shadow distance is left to it");
                    }
                }

                return _trace.Value;
            }
        }
    }
}
