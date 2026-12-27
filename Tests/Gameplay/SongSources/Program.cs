using System.IO.Compression;
using Newtonsoft.Json;
using static YARG.Song.SongSourcePack;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static byte[] Pack(string name, string omit = "", bool malformed = false, bool noDefault = false)
{
    using var stream = new MemoryStream();
    using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
    {
        void Add(string path, string contents)
        {
            if (path == omit) return;
            using var file = new StreamWriter(zip.CreateEntry(Repository + "/" + path).Open());
            file.Write(contents);
        }
        Add("ignore/test", "unused");
        Add("README.md", "unused");
        foreach (string type in new[] { "base", "extra" })
        {
            string icon = name + type;
            var sources = new[] { new { icon, ids = new[] { type == "base" && !noDefault ? "$DEFAULT$" : icon },
                names = new Dictionary<string, string> { ["en-US"] = icon } } };
            Add(type + "/index.json", malformed && type == "extra" ? "{" :
                JsonConvert.SerializeObject(new { type, sources }));
            Add(type + "/icons/" + icon + ".png", "fixture");
        }
    }
    return stream.ToArray();
}

string temp = Directory.CreateTempSubdirectory().FullName;
try
{
    string assets = Path.Combine(temp, "StreamingAssets", "sources");
    string data = Path.Combine(temp, "persistent", "song-sources");
    string bundled = Path.Combine(assets, Repository);
    string cache = Path.Combine(data, Repository);
    Install(Pack("offline"), assets);
    Check(SelectRoot(bundled, cache) == bundled && IsComplete(bundled), "fresh offline pack");
    Check(IndexTypes(bundled).SequenceEqual(new[] { "base", "extra" }), "both indexes");
    Check(Directory.GetFileSystemEntries(bundled).Length == 2, "exclude non-pack files");
    Install(Pack("old"), data);
    Install(Pack("new"), data);
    Check(SelectRoot(bundled, cache) == cache, "prefer updated complete pack");
    string[] roots = IconRoots("custom", cache);
    Check(roots[0] == "custom" && File.Exists(Path.Combine(roots[1], "newbase.png")) &&
        File.Exists(Path.Combine(roots[2], "newextra.png")), "custom priority and matching cached icons");
    Check(File.ReadAllText(IndexPath(bundled, "extra")).Contains("offlineextra"), "immutable bundle");
    foreach (var bad in new[] { Pack("bad", "base/index.json"), Pack("bad", "extra/index.json"),
        Pack("bad", "extra/icons/badextra.png"), Pack("bad", malformed: true), Pack("bad", noDefault: true) })
    {
        try
        {
            Install(bad, data);
            throw new Exception("Accepted a broken update");
        }
        catch (Exception e) when (e is FileNotFoundException or InvalidDataException or JsonReaderException) { }
        Check(File.ReadAllText(IndexPath(cache, "extra")).Contains("newextra"), "retain last good cache");
        Check(Directory.GetFileSystemEntries(data).Length == 1, "remove staging files");
    }

    File.Delete(IndexPath(cache, "extra"));
    Check(SelectRoot(bundled, cache) == bundled, "fall back from incomplete cache");
    File.Delete(IndexPath(bundled, "extra"));
    Check(IndexTypes(bundled).SequenceEqual(new[] { "base" }), "legacy offline install");
    File.Delete(IndexPath(bundled, "base"));
    Check(IndexTypes(bundled).Contains("base"), "mandatory base errors still reach the loader");
    if (args.Length == 1)
    {
        Install(File.ReadAllBytes(args[0]), assets);
        Check(IsComplete(bundled), "real pack");
    }
    Console.WriteLine("Song source build, offline loading, cache replacement and recovery passed.");
}
finally
{
    Directory.Delete(temp, true);
}
