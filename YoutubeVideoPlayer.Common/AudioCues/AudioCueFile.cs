using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using YouTubeVideoPlayer.Infrastructure;

namespace YouTubeVideoPlayer.AudioCues
{
    /// <summary>What reading <c>audiocues.json</c> gave.</summary>
    /// <param name="Settings">The settings; <c>null</c> if the file could not be read at all (<paramref name="Error"/> says why).</param>
    /// <param name="Problems">Cues that could not be read and were left out.</param>
    /// <param name="IsNewerVersion">Written by a newer version of the app: read as far as understood, never written.</param>
    public sealed record AudioCueLoadResult(
        AudioCueSettings? Settings, IReadOnlyList<string> Problems, string? Error = null, bool IsNewerVersion = false);

    /// <summary>Reads the audio cue settings and tells when they were changed: all the player needs (it never writes them).</summary>
    public interface IAudioCueReader
    {
        /// <summary>The file.</summary>
        string Path { get; }

        /// <summary>Reads the file; a missing file is created with the defaults and no cues. Never throws.</summary>
        AudioCueLoadResult Load();

        /// <summary>The file's stamp, to notice a change; <c>null</c> if it cannot be told at the moment.</summary>
        FileStamp? GetStamp();
    }

    /// <summary>Reads and writes the audio cue settings (the editor).</summary>
    public interface IAudioCueStore : IAudioCueReader
    {
        /// <summary>Writes the settings atomically (a reader never sees half a file). Throws if that fails.</summary>
        void Save(AudioCueSettings settings);
    }

    /// <summary>
    /// <c>audiocues.json</c>: camel-case keys, events and anchors as camel-case strings. Settings the file lacks get their
    /// defaults (only in memory: two programs use the file, so it is never written behind the editor's back, except to
    /// create it). A cue that cannot be read is left out with a problem, the others are used.
    /// </summary>
    public sealed class AudioCueFile : IAudioCueStore
    {
        private static readonly JsonSerializer Serializer = JsonSerializer.Create(new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            Converters = { new StringEnumConverter(new CamelCaseNamingStrategy()) },
            NullValueHandling = NullValueHandling.Include
        });

        private readonly ILog _log;

        public AudioCueFile(ILog log, string path)
        {
            _log = log;
            Path = path;
        }

        public string Path { get; }

        public AudioCueLoadResult Load()
        {
            try
            {
                var text = JsonFile.ReadText(Path);
                if (text == null)
                {
                    var created = new AudioCueSettings();
                    TryCreate(created);
                    return new AudioCueLoadResult(created, Array.Empty<string>());
                }

                if (JToken.Parse(text) is not JObject file)
                    return new AudioCueLoadResult(null, Array.Empty<string>(), "The file does not contain a JSON object.");

                return Read(file);
            }
            catch (JsonException ex)
            {
                return new AudioCueLoadResult(null, Array.Empty<string>(), $"The file is not valid JSON: {ex.Message}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return new AudioCueLoadResult(null, Array.Empty<string>(), $"The file could not be read: {ex.Message}");
            }
        }

        public FileStamp? GetStamp() => FileStamp.Of(Path);

        public void Save(AudioCueSettings settings)
        {
            settings.Version = AudioCueSettings.CurrentVersion;
            JsonFile.WriteAtomic(Path, ToJson(settings));
        }

        /// <summary>The settings as they are written (camel case, enums as strings).</summary>
        public static JObject ToJson(AudioCueSettings settings) => JObject.FromObject(settings, Serializer);

        private static AudioCueLoadResult Read(JObject file)
        {
            var problems = new List<string>();
            var defaults = ToJson(new AudioCueSettings());

            // The cues are read one by one, so one wrong value does not take the others with it.
            var cues = file.Property("cues", StringComparison.OrdinalIgnoreCase)?.Value as JArray;
            var withoutCues = (JObject)file.DeepClone();
            withoutCues.Property("cues", StringComparison.OrdinalIgnoreCase)?.Remove();

            var completed = JsonSettings.AddMissing(withoutCues, defaults);
            completed["cues"] = new JArray();
            completed["version"] = AudioCueSettings.CurrentVersion; // see IsNewer: a number of any size

            AudioCueSettings settings;
            try
            {
                settings = completed.ToObject<AudioCueSettings>(Serializer) ?? new AudioCueSettings();
            }
            catch (JsonException ex)
            {
                problems.Add($"The general settings could not be read ({ex.Message}); the defaults are used.");
                settings = new AudioCueSettings();
            }

            settings.Defaults ??= new AudioCueDefaults();
            AudioCueValidator.Normalize(settings.Defaults);
            settings.Cues = new List<AudioCueEntry>();

            var number = 0;
            foreach (var token in cues ?? new JArray())
            {
                number++;
                try
                {
                    if (token is not JObject cue)
                        throw new JsonSerializationException("not a JSON object");

                    var entry = cue.ToObject<AudioCueEntry>(Serializer) ?? throw new JsonSerializationException("empty");
                    entry.Name ??= string.Empty;
                    entry.Offset ??= "0:00";
                    entry.File ??= string.Empty;
                    settings.Cues.Add(entry);
                }
                catch (JsonException ex)
                {
                    problems.Add($"Cue {number} could not be read and is left out: {ex.Message}");
                }
            }

            return new AudioCueLoadResult(settings, problems, IsNewerVersion: IsNewer(file));
        }

        /// <summary>Whether the file says it is from a newer version (a whole number too large for <see cref="int"/> as well).</summary>
        private static bool IsNewer(JObject file) =>
            file.Property("version", StringComparison.OrdinalIgnoreCase)?.Value is JValue { Type: JTokenType.Integer } version
            && (version.Value is not long number || number > AudioCueSettings.CurrentVersion);

        private void TryCreate(AudioCueSettings settings)
        {
            try
            {
                Save(settings);
                _log.Log($"Created {System.IO.Path.GetFileName(Path)} without cues.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Log($"Could not create {System.IO.Path.GetFileName(Path)}; no audio cues are played.", ex);
            }
        }
    }
}
