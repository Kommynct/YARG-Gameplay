using System;
using System.Collections.Generic;
using System.IO;
using HIDrogen.Imports.Posix;

namespace HIDrogen.Backend
{
    // One instance per hotplug scan. hidapi can report many collections for
    // one Linux node, but the kernel descriptor describes all of them.
    internal sealed class LinuxHidDiscovery
    {
        private readonly HashSet<string> _seen = new HashSet<string>();
        private readonly string _root;

        public LinuxHidDiscovery(string root = "/sys/class/hidraw")
        {
            _root = root;
        }

        public bool FirstVisit(string path) => _seen.Add(path);

        // Read public descriptor metadata, never input reports. Use the normal
        // hidraw ioctl path if sysfs is unavailable or the node disappeared.
        public byte[] ReadDescriptor(string path, int maxSize)
        {
            string file = Path.Combine(_root, Path.GetFileName(path), "device", "report_descriptor");
            // Use HIDrogen's read-only open. Mono's File.OpenRead also
            // probes write access, which is never needed on sysfs.
            using var handle = Fcntl.open(file, Fcntl.O_RDONLY);
            if (handle == null || handle.IsInvalid)
                return null;

            // sysfs advertises the maximum size. Only the bytes returned by
            // the kernel belong to this descriptor.
            byte[] data = new byte[maxSize + 1];
            int size = Fcntl.read(handle, data);
            if (size <= 0 || size > maxSize)
                return null;

            Array.Resize(ref data, size);
            return data;
        }
    }
}
