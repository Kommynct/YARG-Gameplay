using System;
using System.IO;
using System.Net;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using YARG.Song;

namespace Editor
{
    public class SourceIconsBuilder : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            string folder = Path.Combine(Application.streamingAssetsPath, "sources");
            try
            {
                using var client = new WebClient();
                SongSourcePack.Install(client.DownloadData(SongSources.SOURCE_ZIP_URL), folder);
                File.Delete(Path.Combine(folder, "version.txt"));
            }
            catch (Exception e)
            {
                throw new BuildFailedException($"Failed to prepare song source indexes and icons. {e}");
            }
        }
    }
}
