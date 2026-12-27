using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Newtonsoft.Json.Linq;

namespace YARG.Song
{
    // A pack's indexes and icons must come from the same revision.
    public static class SongSourcePack
    {
        public const string Repository = "OpenSource-master";

        public static string IndexPath(string root, string type) => Path.Combine(root, type, "index.json");

        public static bool IsComplete(string root) =>
            File.Exists(IndexPath(root, "base")) && File.Exists(IndexPath(root, "extra"));

        public static string SelectRoot(string bundled, string cache) =>
            IsComplete(cache) ? cache : bundled;

        public static IEnumerable<string> IndexTypes(string root)
        {
            // A missing base must still trigger the loader's error and fallback.
            // Legacy offline installs may have no extra pack.
            yield return "base";
            if (File.Exists(IndexPath(root, "extra")))
                yield return "extra";
        }

        public static string[] IconRoots(string custom, string root) => new[]
        {
            custom, Path.Combine(root, "base", "icons"), Path.Combine(root, "extra", "icons")
        };

        // Validate before replacing a working pack. A failed download must not
        // remove the last usable offline copy or pair old indexes with new icons.
        public static void Install(byte[] zip, string folder)
        {
            string staging = Path.Combine(folder, Guid.NewGuid().ToString("N"));
            string extracted = Path.Combine(staging, "extracted");
            string incoming = Path.Combine(staging, "incoming");
            string destination = Path.Combine(folder, Repository);
            string previous = Path.Combine(staging, "previous");
            Directory.CreateDirectory(incoming);
            try
            {
                using (var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
                {
                    archive.ExtractToDirectory(extracted);
                }

                string repository = Path.Combine(extracted, Repository);
                foreach (string type in new[] { "base", "extra" })
                {
                    Directory.Move(Path.Combine(repository, type), Path.Combine(incoming, type));
                }

                Validate(incoming, "base");
                Validate(incoming, "extra");

                if (Directory.Exists(destination))
                    Directory.Move(destination, previous);
                try
                {
                    Directory.Move(incoming, destination);
                }
                catch
                {
                    if (Directory.Exists(previous))
                        Directory.Move(previous, destination);
                    throw;
                }
            }
            finally
            {
                if (Directory.Exists(destination) || !Directory.Exists(previous))
                    Directory.Delete(staging, true);
            }
        }

        private static void Validate(string root, string type)
        {
            var index = JObject.Parse(File.ReadAllText(IndexPath(root, type)));
            if ((string) index["type"] != type || index["sources"] is not JArray sources || sources.Count == 0)
                throw new InvalidDataException($"Invalid {type} song source index.");

            bool hasDefault = false;
            foreach (var source in sources)
            {
                if (source["ids"] is not JArray ids || ids.Count == 0 ||
                    string.IsNullOrEmpty((string) source["names"]?["en-US"]))
                    throw new InvalidDataException($"Missing {type} song source IDs or display name.");

                foreach (var id in ids)
                    hasDefault |= (string) id == "$DEFAULT$";

                string icon = (string) source["icon"] + ".png";
                if (!File.Exists(Path.Combine(root, "base", "icons", icon)) &&
                    !File.Exists(Path.Combine(root, type, "icons", icon)))
                    throw new InvalidDataException($"Missing {type} song source icon {icon}.");
            }
            if (type == "base" && !hasDefault)
                throw new InvalidDataException("The base song source index needs a default.");
        }
    }
}
