using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CharacterCreation.Vtt.Networking
{
    public static class NetworkSandboxTokenCatalog
    {
        private const string TokensDirectory = "Tokens";

        public static List<string> GetPlayerTokenFileNames()
        {
            var directoryPath = Path.Combine(Application.streamingAssetsPath, "Online", TokensDirectory);
            if (!Directory.Exists(directoryPath))
            {
                Debug.LogWarning($"[NetworkSandboxTokenCatalog.GetPlayerTokenFileNames] Directory '{TokensDirectory}' does not exist.");
                return new List<string>();
            }

            var result = new List<string>();
            foreach (var path in Directory.GetFiles(directoryPath))
            {
                var extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension == ".png" || extension == ".jpg" || extension == ".jpeg")
                    result.Add(Path.GetFileName(path));
            }

            result.Sort(System.StringComparer.Ordinal);
            return result;
        }
    }
}
