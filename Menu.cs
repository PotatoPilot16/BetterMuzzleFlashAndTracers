using BepInEx.Configuration;

namespace DynamicLights
{
    /// <summary>
    /// The F12 menu reads this by its name and its fields: the order, and what only shows with "Advanced
    /// settings" ticked.
    /// </summary>
    internal sealed class ConfigurationManagerAttributes
    {
        public int? Order;
        public bool? IsAdvanced;
    }

    internal static class Menu
    {
        /// <summary>For everybody. order: from 1, top to bottom.</summary>
        internal static ConfigDescription Simple(int order, string text, AcceptableValueBase range = null) =>
            new ConfigDescription(text, range, new ConfigurationManagerAttributes { Order = 100 - order });

        /// <summary>Only with "Advanced settings" ticked at the top of the F12 menu.</summary>
        internal static ConfigDescription Advanced(string text, AcceptableValueBase range = null) =>
            new ConfigDescription(text, range, new ConfigurationManagerAttributes { IsAdvanced = true });
    }
}
