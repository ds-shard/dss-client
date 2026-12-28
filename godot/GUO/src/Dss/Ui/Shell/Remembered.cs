// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using GUO.Configuration;
using GUO.Dss.ShardUi;
using GUO.Utility.Logging;

namespace GUO.Dss.Ui
{
    /// <summary>
    /// What our windows keep from one time to the next, such as the open page and the place of the panel:
    /// words by name, in a file beside the client's settings. Name a thing after its page:
    /// <c>bolsa.arrumacao</c>.
    /// </summary>
    internal static class Remembered
    {
        private const string FileName = "painel.json";

        private static Dictionary<string, string> _all;

        private static string FilePath => Path.Combine(Path.GetDirectoryName(Settings.GetSettingsFilepath()) ?? ".", FileName);

        public static string Get(string name, string otherwise = "") => All().GetValueOrDefault(name, otherwise);

        public static int Get(string name, int otherwise) => int.TryParse(Get(name), out int number) ? number : otherwise;

        /// <summary>Keeps a thing, at once: a client may end at any time.</summary>
        public static void Set(string name, string value)
        {
            if (Get(name, null) == value)
                return;
            All()[name] = value;
            if (ShardPane.Staged != null)
                return;
            try
            {
                File.WriteAllText(FilePath, JsonSerializer.Serialize(_all, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Warn($"panel: cannot write {FilePath}: {e.Message}");
            }
        }

        public static void Set(string name, int value) => Set(name, value.ToString());

        /// <summary>The name of a thing that each character has of its own, such as what is on the bar of keys.</summary>
        public static string Mine(string name) => $"{Client.Game?.UO?.World?.Player?.Name?.Trim()}/{name}";

        private static Dictionary<string, string> All()
        {
            if (_all != null)
                return _all;
            // A picture for tools/dss_ui is the same whatever the player did last.
            if (ShardPane.Staged != null)
                return _all = new();
            try
            {
                _all = File.Exists(FilePath) ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) : null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
                Log.Warn($"panel: cannot read {FilePath}: {e.Message}");
            }
            return _all ??= new();
        }
    }
}
