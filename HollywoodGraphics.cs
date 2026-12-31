using BepInEx.Configuration;
#if SPT41
using BepInEx.Bootstrap;
#else
using BepInEx.Unity.IL2CPP;
#endif

namespace DynamicLights
{
    /// <summary>
    /// Hollywood Graphics by Janky takes over the bloom of the game, for the whole picture: a different strength
    /// and curve, and without the two finest levels. The look Cinematic lives from that bloom and would look much
    /// like Realistic. So with that mod installed the glow is painted along with the tracer. Nothing of that mod is
    /// touched.
    /// </summary>
    internal static class HollywoodGraphics
    {
        internal const string Guid = "com.janky.hollywoodgraphics";

        // chosen by eye, 100 percent in the menu
        private const float UsualStrength = 1.2f;
        private static ConfigEntry<float> _glowPercent;

        /// <summary>Strength of the painted bloom. 0: none, the bloom of the game does it.</summary>
        internal static float OwnBloom => _glowPercent == null ? 0f : _glowPercent.Value * .01f * UsualStrength;

        /// <summary>Only with Hollywood Graphics installed there is a setting.</summary>
        internal static void Bind(ConfigFile config, string section)
        {
#if SPT41
            bool isInstalled = Chainloader.PluginInfos.ContainsKey(Guid);
#else
            bool isInstalled = IL2CPPChainloader.Instance.Plugins.ContainsKey(Guid);
#endif
            if (!isInstalled)
            {
                return;
            }

            _glowPercent = config.Bind(section, "Hollywood Graphics: glow of Cinematic (percent)", 100f,
                Menu.Simple(7, "Hollywood Graphics changes the bloom of the whole picture, and the tracer look "
                    + "Cinematic would lose its strong glow. This mod paints that glow itself then. Higher: more "
                    + "glow. 0: only the bloom of Hollywood Graphics. Can be changed in a raid.",
                    new AcceptableValueRange<float>(0f, 300f)));
            Plugin.Log.LogInfo($"Hollywood Graphics found, own glow of Cinematic: {_glowPercent.Value:0} percent");
        }
    }
}