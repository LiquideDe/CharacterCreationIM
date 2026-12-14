using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace OnlineIM
{
    public static class OnlineAssetCatalog
    {
        public const string MapArtsDirectory = "MapArts";
        public const string MapBacksDirectory = "MapBacks";
        public const string MusicDirectory = "Music";
        public const string AmbientDirectory = "Music/Ambient";
        public const string BattleDirectory = "Music/Battle";
        public const string TokensDirectory = "Tokens";
        public const string TokensNpcDirectory = "TokensNPC";

        private static readonly HashSet<string> ImageExtensions = new() { ".png", ".jpg", ".jpeg" };
        private static readonly HashSet<string> MusicExtensions = new() { ".mp3" };

        public static List<string> GetMusicFolderNames()
        {
            var root = Path.Combine(Application.streamingAssetsPath, "Online", MusicDirectory);
            var result = new List<string>();
            if (!Directory.Exists(root))
            {
                Debug.LogWarning($"[OnlineAssetCatalog] Music directory '{root}' does not exist.");
                return result;
            }
            foreach (var directory in Directory.GetDirectories(root))
                result.Add(Path.GetFileName(directory));
            result.Sort(System.StringComparer.Ordinal);
            return result;
        }

        public static List<string> GetSupportedFileNames(string directoryName)
        {
            var directoryPath = Path.Combine(Application.streamingAssetsPath, "Online", directoryName);
            if (!Directory.Exists(directoryPath))
            {
                Debug.LogWarning($"[OnlineAssetCatalog.GetSupportedFileNames] Directory '{directoryName}' does not exist.");
                return new List<string>();
            }

            var extensions = directoryName.StartsWith(MusicDirectory) ? MusicExtensions : ImageExtensions;
            var result = new List<string>();
            foreach (var path in Directory.GetFiles(directoryPath))
            {
                if (extensions.Contains(Path.GetExtension(path).ToLowerInvariant()))
                    result.Add(Path.GetFileName(path));
            }

            result.Sort(System.StringComparer.Ordinal);
            return result;
        }

        public static bool TryGetPath(string directoryName, string fileName, out string path)
        {
            path = string.Empty;
            if (string.IsNullOrWhiteSpace(fileName))
                return false;

            var rootPath = Path.GetFullPath(Path.Combine(Application.streamingAssetsPath, "Online", directoryName));
            var candidatePath = Path.GetFullPath(Path.Combine(rootPath, fileName));
            if (!candidatePath.StartsWith(rootPath + Path.DirectorySeparatorChar, System.StringComparison.Ordinal))
                return false;

            path = candidatePath;
            return File.Exists(path);
        }
    }
}
