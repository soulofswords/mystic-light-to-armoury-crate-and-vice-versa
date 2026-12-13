using System;
using System.Collections.Generic;
using System.Linq;

namespace MSI_ASUS_RGB_Bridge
{
    /// <summary>
    /// Bridge Engine - core logic for bridging ASUS AuraSDK and MSI Mystic Light.
    /// Handles state tracking, timestamps, and conflict resolution.
    /// </summary>
    public static class BridgeEngine
    {
        public static readonly string BridgeVersion = "1.5.0";

        // State tracking for bidirectional sync with conflict resolution
        public static DateTime LastAsusUpdate { get; set; } = DateTime.MinValue;
        public static DateTime LastMsiUpdate { get; set; } = DateTime.MinValue;
        public static int LastSyncColor { get; set; } = 0;
        public static int LastSyncBrightness { get; set; } = 100;
        public static int LastSyncSpeed { get; set; } = 50;
        public static int LastSyncEffect { get; set; } = 0;

        // Override tracking - which side has priority
        public static SyncSource LastWriteSource { get; set; } = SyncSource.None;

        public enum SyncSource
        {
            None,
            Asus,
            Msi,
            User
        }

        public static string FormatColor(int rgb)
        {
            return $"#{(rgb & 0xFFFFFF):X6}";
        }

        public static int ParseColor(string hex)
        {
            hex = hex.TrimStart('#');
            if (hex.Length == 6 && int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out int color))
                return color;
            throw new ArgumentException($"Invalid color format: {hex}. Use RRGGBB (e.g. FF0000)");
        }

        public static string[] GetAsusDeviceTypes()
        {
            return Enum.GetNames(typeof(AuraDeviceType));
        }

        public static string[] GetMsiEffectNames()
        {
            return new[]
            {
                "Static", "Breathing", "Flashing", "Marquee", "Double Flashing",
                "Random", "Rainbow Flashing", "Rainbow Double Flashing", "Horizon",
                "Reactive", "GAMING", "Rainbow", "Meteor", "Lightning",
                "CPU Temperature", "Shining", "Heartbeat", "Jumping",
                "Extending", "Laminating", "Rhythm", "Wriggling", "Lasting",
                "REACTOR", "FIRE WHEEL", "HEART OF STEEL", "ADDRESSABLE"
            };
        }

        /// <summary>
        /// Determines if sync should proceed based on timestamps and source priority.
        /// Prevents infinite sync loops between ASUS and MSI.
        /// </summary>
        public static bool ShouldSync(SyncSource source, DateTime operationTime)
        {
            // User commands always sync
            if (source == SyncSource.User)
                return true;

            // Check if this source was the last writer (prevent echo)
            if (source == LastWriteSource)
                return false;

            // Timestamp-based conflict resolution: last-writer-wins
            if (source == SyncSource.Asus && operationTime > LastAsusUpdate)
                return true;
            if (source == SyncSource.Msi && operationTime > LastMsiUpdate)
                return true;

            return false;
        }

        /// <summary>
        /// Updates state tracking after a successful sync operation.
        /// </summary>
        public static void RecordSync(SyncSource source, int color, int brightness, int speed, int effect)
        {
            var now = DateTime.Now;
            LastWriteSource = source;
            LastSyncColor = color;
            LastSyncBrightness = brightness;
            LastSyncSpeed = speed;
            LastSyncEffect = effect;

            if (source == SyncSource.Asus)
                LastAsusUpdate = now;
            else if (source == SyncSource.Msi)
                LastMsiUpdate = now;
        }
    }
}
