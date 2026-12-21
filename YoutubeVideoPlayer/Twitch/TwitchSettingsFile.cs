using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.Twitch
{
    /// <summary>
    /// Reads <c>twitchsettings.json</c> into <see cref="TwitchSettings"/>. A file of an older layout is migrated
    /// (<see cref="TwitchSettingsMigration"/>) and written back; the original is kept as a backup. Settings the file does
    /// not have are added with their defaults, so the file always shows every setting.
    /// </summary>
    internal static class TwitchSettingsFile
    {
        /// <summary>
        /// Loads the settings; returns <c>null</c> if the file is missing or cannot be read. A file of an older layout is
        /// migrated and written back (the original is kept as <c>twitchsettings.v&lt;version&gt;.json.bak</c>). Settings the
        /// file does not have (new ones, or ones the user removed) are added with their defaults
        /// (<see cref="JsonSettings.AddMissing"/>) and the file is written back too, so it always shows every
        /// setting. If writing fails, the settings are used anyway and it is tried again on the next start. A file of a
        /// newer version (a later app) is never written.
        /// </summary>
        /// <param name="baseDirectory">Folder containing the file; the application folder by default.</param>
        /// <param name="time">The clock for the name of a second backup; <see cref="TimeProvider.System"/> by default.</param>
        public static TwitchSettings? Load(ILog log, string? baseDirectory = null, TimeProvider? time = null)
        {
            var fileName = TwitchSettings.FileName;
            var path = Path.Combine(baseDirectory ?? AppDomain.CurrentDomain.BaseDirectory, fileName);
            try
            {
                var text = JsonFile.ReadText(path);
                if (text == null)
                {
                    log.Log($"No {fileName} found; the Twitch bot is disabled.");
                    return null;
                }

                if (JToken.Parse(text) is not JObject json)
                {
                    log.Log($"{fileName} does not contain a JSON object; the Twitch bot is disabled.");
                    return null;
                }

                var (migrated, fromVersion) = TwitchSettingsMigration.Migrate(json);
                if (fromVersion > TwitchSettingsMigration.CurrentVersion)
                {
                    log.Log($"{fileName} has version {fromVersion}, written by a newer version of the app; " +
                               $"it is read as version {TwitchSettingsMigration.CurrentVersion} and not changed.");
                }
                else
                {
                    if (fromVersion == TwitchSettingsMigration.CurrentVersion)
                        migrated = TwitchSettingsMigration.RenamePreReleaseKeys(migrated);

                    var added = new List<string>();
                    migrated = JsonSettings.AddMissing(migrated, TwitchSettings.DefaultJson(), added);
                    if (fromVersion < TwitchSettingsMigration.CurrentVersion)
                        SaveMigrated(log, path, migrated, fromVersion, added, time ?? TimeProvider.System);
                    else if (!JToken.DeepEquals(migrated, json))
                        SaveCompleted(log, path, migrated, added);
                }

                var settings = migrated.ToObject<TwitchSettings>(JsonSerializer.CreateDefault()) ?? new TwitchSettings();
                settings.Normalize();
                return settings;
            }
            catch (Exception ex)
            {
                log.Log($"Could not read {fileName}; the Twitch bot is disabled.", ex);
                return null;
            }
        }

        /// <summary>
        /// <c>twitchsettings.v1.json.bak</c>, or with the local time (<c>twitchsettings.v1-20261221-143005.json.bak</c>) if
        /// that exists already: an earlier backup is never replaced.
        /// </summary>
        internal static string BackupPath(string path, int fromVersion, TimeProvider time)
        {
            var directory = Path.GetDirectoryName(path) ?? string.Empty;
            var name = Path.GetFileNameWithoutExtension(path);
            var backup = Path.Combine(directory, $"{name}.v{fromVersion}.json.bak");
            return File.Exists(backup)
                ? Path.Combine(directory, $"{name}.v{fromVersion}-{time.GetLocalNow():yyyyMMdd-HHmmss}.json.bak")
                : backup;
        }

        /// <summary>Keeps the original next to it and writes the migrated file; a failure is only logged.</summary>
        private static void SaveMigrated(ILog log, string path, JObject migrated, int fromVersion, IReadOnlyList<string> added, TimeProvider time)
        {
            var fileName = TwitchSettings.FileName;
            var target = $"version {TwitchSettingsMigration.CurrentVersion}";
            try
            {
                var backup = BackupPath(path, fromVersion, time);
                File.Copy(path, backup); // the original bytes
                JsonFile.WriteAtomic(path, migrated);
                log.Log($"Migrated {fileName} from version {fromVersion} to {target}; the old file is kept as {Path.GetFileName(backup)}." +
                           Added(added));
            }
            catch (Exception ex)
            {
                log.Log($"Could not write {fileName} migrated to {target}; the migrated settings are used for now, " +
                           "and the migration is tried again on the next start.", ex);
                DeleteTemporaryFile(path);
            }
        }

        /// <summary>Writes a current file back with the settings it did not have; a failure is only logged.</summary>
        private static void SaveCompleted(ILog log, string path, JObject completed, IReadOnlyList<string> added)
        {
            try
            {
                JsonFile.WriteAtomic(path, completed);
                log.Log($"Wrote {TwitchSettings.FileName} with every setting." + Added(added));
            }
            catch (Exception ex)
            {
                log.Log($"Could not add the missing settings to {TwitchSettings.FileName}; their defaults are used for now, " +
                           "and they are added on the next start.", ex);
                DeleteTemporaryFile(path);
            }
        }

        private static string Added(IReadOnlyList<string> added) =>
            added.Count == 0 ? string.Empty : $" Added with their defaults: {string.Join(", ", added)}.";

        private static void DeleteTemporaryFile(string path)
        {
            try
            {
                File.Delete(path + ".tmp"); // what WriteAtomic may have left behind
            }
            catch (Exception)
            {
                // nothing more to do
            }
        }
    }
}
