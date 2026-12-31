using System;
using System.IO;
using BepInEx.Configuration;

namespace DynamicLights
{
    /// <summary>
    /// In 1.1.0 the looks of the tracers got new names. The settings file holds these names, so without this step
    /// a player who chose one in an older version would be back at the default.
    /// </summary>
    internal static class OldSettings
    {
        private static readonly string[,] RenamedValues =
        {
            { "Tracers: look = Laser", "Tracers: look = Realistic" },
            { "Tracers: look = LikeTheGame", "Tracers: look = VanillaLike" }
        };

        private const string OldDefaultRange = "Light: only within (m) = 150";
        private const string NewDefaultRange = "Light: only within (m) = 500";
        private const string OldDefaultLength = "Laser: length (times) = 4";

        private static readonly string[,] RenamedSettings =
        {
            { "Laser: length (times) = ", "Realistic: length (times) = " },
            { "Laser: thickness (percent) = ", "Realistic: thickness (percent) = " },
            { "Laser: brightness (times) = ", "Realistic: brightness (times) = " }
        };

        /// <summary>Has to run before the first setting is read. A file with the new names stays as it is.</summary>
        internal static void Rename(ConfigFile config)
        {
            try
            {
                string path = config.ConfigFilePath;

                if (!File.Exists(path))
                {
                    return;
                }

                string[] lines = File.ReadAllLines(path);
                bool changed = false;

                for (int index = 0; index < lines.Length; index++)
                {
                    string renamed = RenameLine(lines[index]);

                    if (renamed != lines[index])
                    {
                        lines[index] = renamed;
                        changed = true;
                    }
                }

                if (!changed)
                {
                    return;
                }

                // Only now, while the file is still an old one: later somebody may want 150 m.
                for (int index = 0; index < lines.Length; index++)
                {
                    if (lines[index].TrimEnd() == OldDefaultRange)
                    {
                        lines[index] = NewDefaultRange;
                    }
                }

                File.WriteAllLines(path, lines);
                config.Reload();
                Plugin.Log.LogInfo("Settings of an older version carried over to the new names");
            }
            catch (Exception error)
            {
                Plugin.Log.LogWarning($"Settings of an older version not carried over: {error.Message}");
            }
        }

        private static string RenameLine(string line)
        {
            for (int index = 0; index < RenamedValues.GetLength(0); index++)
            {
                if (line.TrimEnd() == RenamedValues[index, 0])
                {
                    return RenamedValues[index, 1];
                }
            }

            for (int index = 0; index < RenamedSettings.GetLength(0); index++)
            {
                string oldName = RenamedSettings[index, 0];

                if (line.TrimEnd() == OldDefaultLength)
                {
                    // never changed by the player, so the new default counts
                    return line;
                }

                if (line.StartsWith(oldName, StringComparison.Ordinal))
                {
                    return RenamedSettings[index, 1] + line.Substring(oldName.Length);
                }
            }

            return line;
        }
    }
}
