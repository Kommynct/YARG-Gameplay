using System;
using System.IO;
using System.IO.Compression;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using YARG.Themes;

var temporary = Path.Combine(Path.GetTempPath(), "yarg-guitar-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temporary);
try
{
    var root = Path.Combine(temporary, "themes");
    var source = Path.Combine(temporary, "original");
    var child = Path.Combine(temporary, "child");
    Directory.CreateDirectory(root);
    Directory.CreateDirectory(source);
    Directory.CreateDirectory(child);
    var id = Guid.NewGuid();
    var manifest = new JObject
    {
        ["version"] = 1,
        ["id"] = id,
        ["name"] = "Guitar Test",
        ["notes"] = new JObject
        {
            ["normal"] = new JObject { ["model"] = "note.obj", ["emission"] = 0.2 }
        }
    };
    File.WriteAllText(Path.Combine(source, "theme.json"), manifest.ToString());
    File.WriteAllText(Path.Combine(source, "note.obj"), "v 0 0 0");

    var childManifest = (JObject) manifest.DeepClone();
    childManifest["id"] = Guid.NewGuid();
    childManifest["extends"] = id;
    childManifest["notes"] = new JObject
    {
        ["normal"] = new JObject { ["emission"] = 0.6, ["texture"] = "texture.png" }
    };
    File.WriteAllText(Path.Combine(child, "theme.json"), childManifest.ToString());
    var chain = new[]
    {
        new GuitarThemeDefinition(source, GuitarThemeFiles.Read(source)),
        new GuitarThemeDefinition(child, GuitarThemeFiles.Read(child))
    };
    var properties = GuitarThemeDefinition.Resolve(chain, "notes.normal");
    Assert(properties["model"].Folder == source, "Inherited asset resolves against the parent folder.");
    Assert(properties["texture"].Folder == child, "Child asset resolves against the child folder.");
    Assert((double) properties["emission"].Value == 0.6, "Child overrides exactly one existing property.");
    chain[1].Manifest["notes"]["normal"]["emission"] = JValue.CreateNull();
    properties = GuitarThemeDefinition.Resolve(chain, "notes.normal");
    Assert(!properties.ContainsKey("emission"), "A null resets a single inherited property.");

    var goodArchive = Path.Combine(temporary, "good.zip");
    GuitarThemeFiles.Export(source, goodArchive);
    string imported = GuitarThemeFiles.Import(goodArchive, root, _ => false);
    Assert(Guid.Parse((string) GuitarThemeFiles.Read(imported)["id"]) == id, "ZIP preserves the theme ID.");
    Assert(File.ReadAllText(Path.Combine(imported, "note.obj")) == "v 0 0 0", "ZIP preserves the asset.");
    ExpectRejected(() => GuitarThemeFiles.Import(goodArchive, root, identifier => identifier == id), "Duplicate ID");

    int fixture = 0;
    foreach (var unsafeName in new[] { "../outside.obj", "/outside.obj", "sub/payload.obj",
                 "sub\\payload.obj", "notes.shader", "code.dll", "CON.obj" })
    {
        var rejectedArchive = Path.Combine(temporary, $"rejected-{fixture++}.zip");
        using (var archive = ZipFile.Open(rejectedArchive, ZipArchiveMode.Create))
        {
            archive.CreateEntryFromFile(Path.Combine(source, "theme.json"), "theme.json");
            archive.CreateEntry(unsafeName);
        }
        ExpectRejected(() => GuitarThemeFiles.Import(rejectedArchive, root, _ => false), unsafeName);
    }

    var symlinkArchive = Path.Combine(temporary, "link.zip");
    using (var archive = ZipFile.Open(symlinkArchive, ZipArchiveMode.Create))
    {
        archive.CreateEntryFromFile(Path.Combine(source, "theme.json"), "theme.json");
        archive.CreateEntry("linked.obj").ExternalAttributes = unchecked((int) 0xa1ff0000);
    }
    ExpectRejected(() => GuitarThemeFiles.Import(symlinkArchive, root, _ => false), "ZIP symbolic link");
    Assert(Directory.GetDirectories(root).Length == 1, "Rejected archives leave no partial installations.");

    File.WriteAllText(Path.Combine(child, "theme.json"), "{\"version\":1,\"version\":1}");
    ExpectRejected(() => GuitarThemeFiles.Read(child), "Duplicate manifest property");
    Console.WriteLine("Guitar theme folder, inheritance, and ZIP checks passed.");
}
finally
{
    Directory.Delete(temporary, true);
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static void ExpectRejected(Action run, string description)
{
    try
    {
        run();
    }
    catch (Exception error) when (error is InvalidDataException or JsonException)
    {
        return;
    }
    throw new InvalidOperationException("Expected rejection: " + description);
}
