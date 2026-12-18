using System;
using System.IO;
using Newtonsoft.Json;

namespace RevitMCP.Addin.Core
{
    /// <summary>
    /// Persistent user settings for the Revit MCP Bridge, stored at %APPDATA%\RevitMCP\settings.json.
    /// </summary>
    public sealed class BridgeSettings
    {
        public string Host { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 48884;
        public bool AutoStart { get; set; } = true;

        /// <summary>
        /// Disabled by default for safety. Must be explicitly enabled by the user in the Revit Ribbon
        /// before AI clients can run dynamic C# scripts via revit_execute_csharp.
        /// </summary>
        public bool AllowDynamicScripts { get; set; } = false;

        /// <summary>
        /// Shows a native Revit TaskDialog showing the C# code and asking Allow/Deny before executing.
        /// </summary>
        public bool ConfirmDynamicScripts { get; set; } = true;

        /// <summary>
        /// Shows a native Revit TaskDialog before destructive actions (e.g. deleting elements).
        /// </summary>
        public bool ConfirmDestructiveActions { get; set; } = false;

        /// <summary>
        /// Optional shared secret required in JSON-RPC requests when non-empty.
        /// </summary>
        public string AuthToken { get; set; } = string.Empty;

        [JsonIgnore]
        public static string SettingsDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RevitMCP");

        [JsonIgnore]
        public static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

        public static BridgeSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    string json = File.ReadAllText(SettingsFilePath);
                    var loaded = JsonConvert.DeserializeObject<BridgeSettings>(json);
                    if (loaded != null)
                    {
                        if (loaded.Port <= 0 || loaded.Port > 65535) loaded.Port = 48884;
                        if (string.IsNullOrWhiteSpace(loaded.Host)) loaded.Host = "127.0.0.1";
                        return loaded;
                    }
                }
            }
            catch
            {
                // Fall back to defaults on corrupt settings file
            }

            var defaults = new BridgeSettings();
            defaults.Save();
            return defaults;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                string json = JsonConvert.SerializeObject(this, Formatting.Indented);
                File.WriteAllText(SettingsFilePath, json);
            }
            catch
            {
                // Ignore disk write failure in non-interactive environments
            }
        }
    }
}
