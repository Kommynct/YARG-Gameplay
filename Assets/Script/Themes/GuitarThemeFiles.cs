using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using YARG.Core.Logging;

namespace YARG.Themes
{
    internal static class GuitarThemeFiles
    {
        internal const string Manifest = "theme.json";
        private const long MaxFileSize = 4 * 1024 * 1024;
        private const long MaxArchiveSize = 32 * 1024 * 1024;
        private const int MaxFiles = 64;
        private static readonly Regex SafeName = new(@"\A[a-zA-Z0-9][a-zA-Z0-9_.-]{0,79}\z",
            RegexOptions.CultureInvariant);
        private static readonly HashSet<string> AssetExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".obj", ".png"
        };

        private static bool IsThemeFileName(string name)
        {
            if (name == null || !SafeName.IsMatch(name) || name.EndsWith(".")) return false;
            var stem = name.Split('.')[0].ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL" ||
                (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsDigit(stem[3])))
                return false;
            return name == Manifest || AssetExtensions.Contains(Path.GetExtension(name));
        }

        public static string LocalFile(string folder, string name)
        {
            if (!IsThemeFileName(name))
            {
                throw new InvalidDataException("Use a plain file name and a supported extension.");
            }

            CheckDirectory(folder);
            var path = Path.Combine(folder, name);
            var info = new FileInfo(path);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                !info.Exists || info.Length > MaxFileSize)
            {
                throw new InvalidDataException("Theme file is missing, linked, or exceeds the size limit.");
            }

            return path;
        }

        public static void CheckDirectory(string folder)
        {
            // The theme root and its immediate parent are the only directories a theme can name.
            var directory = new DirectoryInfo(folder);
            if (!directory.Exists || directory.Parent == null ||
                (directory.Attributes & FileAttributes.ReparsePoint) != 0 ||
                (directory.Parent.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException("Theme directories must be ordinary folders.");
            }
        }

        public static JObject Read(string folder)
        {
            using var input = File.OpenText(LocalFile(folder, Manifest));
            using var reader = new JsonTextReader(input) { MaxDepth = 20, DateParseHandling = DateParseHandling.None };
            var value = JObject.Load(reader, new JsonLoadSettings
            {
                DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
            });
            if (reader.Read() || (int?) value["version"] != 1 ||
                !Guid.TryParse((string) value["id"], out var id) || id == Guid.Empty ||
                !IsDisplayName((string) value["name"]) ||
                (value["extends"] != null && !Guid.TryParse((string) value["extends"], out _)))
            {
                throw new InvalidDataException("Expected a version 1 theme with a name and a nonempty GUID.");
            }

            return value;
        }

        public static bool IsDisplayName(string name) =>
            name is { Length: > 0 and <= 80 } && !string.IsNullOrWhiteSpace(name) &&
            !name.Any(character => char.IsControl(character) || character is '<' or '>');

        public static IEnumerable<FileInfo> Files(string folder)
        {
            CheckDirectory(folder);
            return new DirectoryInfo(folder).EnumerateFiles()
                .Where(file => file.Name == Manifest || AssetExtensions.Contains(file.Extension))
                .Take(MaxFiles + 1);
        }

        internal sealed class FileChanges
        {
            private readonly Dictionary<string, (long Stamp, long Length, string Hash)> _files = new();

            public string[] Snapshot(IEnumerable<FileInfo> files)
            {
                var current = new Dictionary<string, (long, long, string)>(StringComparer.Ordinal);
                foreach (var file in files)
                {
                    if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || !file.Exists ||
                        file.Length > MaxFileSize || !IsThemeFileName(file.Name))
                    {
                        continue;
                    }

                    long stamp = file.LastWriteTimeUtc.Ticks;
                    long length = file.Length;
                    if (!_files.TryGetValue(file.FullName, out var previous) ||
                        previous.Stamp != stamp || previous.Length != length)
                    {
                        using var input = File.OpenRead(file.FullName);
                        using var sha = SHA256.Create();
                        previous = (stamp, length, Convert.ToBase64String(sha.ComputeHash(input)));
                    }
                    current[file.FullName] = previous;
                }

                _files.Clear();
                foreach (var pair in current) _files.Add(pair.Key, pair.Value);
                return current.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => pair.Key + ":" + pair.Value.Item3).ToArray();
            }
        }

        public static void Export(string folder, string zipPath)
        {
            var files = Files(folder).ToArray();
            if (files.Length > MaxFiles)
            {
                throw new InvalidDataException("Theme contains too many files.");
            }

            var paths = files.Select(file => LocalFile(folder, file.Name)).ToArray();
            if (files.Sum(file => file.Length) > MaxArchiveSize)
            {
                throw new InvalidDataException("Theme is too large to export.");
            }

            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            foreach (var path in paths)
            {
                zip.CreateEntryFromFile(path, Path.GetFileName(path));
            }
        }

        public static string Import(string zipPath, string root, Func<Guid, bool> idExists)
        {
            CheckDirectory(Path.Combine(root, "."));
            var staging = Path.Combine(root, ".import-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try
            {
                using var zip = ZipFile.OpenRead(zipPath);
                if (zip.Entries.Count > MaxFiles)
                {
                    throw new InvalidDataException("Theme archive contains too many files.");
                }

                long total = 0;
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var buffer = new byte[81920];
                foreach (var entry in zip.Entries)
                {
                    string name = entry.FullName;
                    if (!IsThemeFileName(name) || !names.Add(name) ||
                        (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000 ||
                        entry.Length > MaxFileSize)
                    {
                        throw new InvalidDataException("Archive must contain unique, ordinary theme files at its root.");
                    }

                    using var input = entry.Open();
                    using var output = new FileStream(Path.Combine(staging, name), FileMode.CreateNew);
                    long length = 0;
                    int count;
                    while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
                    {
                        length += count;
                        total += count;
                        if (length > MaxFileSize || total > MaxArchiveSize)
                        {
                            throw new InvalidDataException("Theme archive exceeds the extraction limit.");
                        }

                        output.Write(buffer, 0, count);
                    }
                }

                Guid id = Guid.Parse((string) Read(staging)["id"]);
                if (idExists(id))
                {
                    throw new InvalidDataException("A theme with that ID is already installed.");
                }

                var destination = Path.Combine(root, id.ToString("N"));
                Directory.Move(staging, destination);
                return destination;
            }
            finally
            {
                if (Directory.Exists(staging))
                {
                    Directory.Delete(staging, true);
                }
            }
        }

        public static bool IsDataError(Exception error) =>
            error is IOException or InvalidDataException or UnauthorizedAccessException or
                JsonException or ArgumentException or InvalidOperationException or InvalidCastException or OverflowException or FormatException;

        public static void LogError(string path, Exception error) =>
            YargLogger.LogFormatWarning<string, string>("Could not read guitar theme '{0}': {1}", path, error.Message);
    }
}
