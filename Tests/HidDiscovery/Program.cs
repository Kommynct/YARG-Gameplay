using System;
using System.IO;
using System.Linq;
using System.Reflection;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

// Run against the actual player DLL, including HIDrogen's libc imports.
var assembly = Assembly.LoadFrom(args.Single());
var type = assembly.GetType("HIDrogen.Backend.LinuxHidDiscovery", throwOnError: true);
string root = Directory.CreateTempSubdirectory().FullName;
try
{
    const string path = "/dev/hidraw5";
    const int limit = 4096;
    var scan = Activator.CreateInstance(type, root);
    var visit = type.GetMethod("FirstVisit").CreateDelegate<Func<string, bool>>(scan);
    var read = type.GetMethod("ReadDescriptor").CreateDelegate<Func<string, int, byte[]>>(scan);
    Check(visit(path) && !visit(path), "Deduplicate multiple collections per scan");
    Check(visit("/dev/hidraw50"), "Do not collapse distinct interfaces");
    Check(read(path, limit) == null, "Fallback when sysfs is unavailable");

    string dir = Directory.CreateDirectory(Path.Combine(root, "hidraw5", "device")).FullName;
    string file = Path.Combine(dir, "report_descriptor");
    // Metadata is readable without a device file or raw input permissions.
    foreach (byte[] descriptor in new byte[][] {
        new byte[] { 5, 1, 9, 2, 161, 1, 192 }, // mouse
        new byte[] { 5, 1, 9, 5, 161, 1, 192 }, // gamepad
        new byte[limit] })
    {
        File.WriteAllBytes(file, descriptor);
        Check(read(path, limit).SequenceEqual(descriptor), "Preserve actual report bytes");
    }
    File.WriteAllBytes(file, new byte[limit + 1]);
    Check(read(path, limit) == null, "Reject oversized metadata");
    File.WriteAllBytes(file, Array.Empty<byte>());
    Check(read(path, limit) == null, "Fallback for empty metadata");
    File.Delete(file);
    Check(read(path, limit) == null, "Handle unplug");
    var next = Activator.CreateInstance(type, root);
    Check(type.GetMethod("FirstVisit").CreateDelegate<Func<string, bool>>(next)(path), "Reconsider reused paths on hotplug");
    Console.WriteLine("HID discovery, deduplication, ioctl fallback and hotplug checks passed.");
}
finally
{
    Directory.Delete(root, true);
}
