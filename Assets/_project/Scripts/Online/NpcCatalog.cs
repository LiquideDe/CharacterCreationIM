using System;
using System.Collections.Generic;
using System.IO;
using CharacterCreation;
using Newtonsoft.Json;
using UnityEngine;

namespace OnlineIM
{
    public sealed class NpcCatalog
    {
        private readonly Dictionary<string, NpcDto> _npcsByName = new(StringComparer.Ordinal);

        private static readonly JsonSerializerSettings SerializerSettings = new()
        {
            TypeNameHandling = TypeNameHandling.None,
            Converters = { new EquipmentDataJsonConverter() }
        };

        public IReadOnlyDictionary<string, NpcDto> NpcsByName => _npcsByName;

        public void Load()
        {
            _npcsByName.Clear();

            var directoryPath = Path.Combine(
                Application.streamingAssetsPath,
                "Online",
                "NPCs");
            if (!Directory.Exists(directoryPath))
            {
                Debug.LogWarning($"[NpcCatalog.Load] NPC directory '{directoryPath}' does not exist.");
                return;
            }

            foreach (var filePath in Directory.GetFiles(directoryPath, "*.json", SearchOption.TopDirectoryOnly))
                LoadFile(filePath);

            Debug.Log($"[NpcCatalog.Load] Loaded {_npcsByName.Count} NPC entries.");
        }

        public bool TryGetByTokenFileName(string tokenFileName, out NpcDto npc)
        {
            var npcName = Path.GetFileNameWithoutExtension(tokenFileName);
            return _npcsByName.TryGetValue(npcName, out npc);
        }

        public bool TryGetByName(string npcName, out NpcDto npc)
        {
            return _npcsByName.TryGetValue(npcName, out npc);
        }

        private void LoadFile(string filePath)
        {
            try
            {
                var json = File.ReadAllText(filePath);
                var npc = JsonConvert.DeserializeObject<NpcDto>(json, SerializerSettings);
                if (npc == null)
                {
                    Debug.LogWarning($"[NpcCatalog.LoadFile] '{filePath}' contains no NPC data.");
                    return;
                }

                npc.EnsureCollections();
                var fileName = Path.GetFileNameWithoutExtension(filePath);
                if (!string.Equals(npc.Name, fileName, StringComparison.Ordinal))
                {
                    Debug.LogError($"[NpcCatalog.LoadFile] NPC name '{npc.Name}' must match file name '{fileName}'.");
                    return;
                }

                if (_npcsByName.ContainsKey(npc.Name))
                {
                    Debug.LogError($"[NpcCatalog.LoadFile] Duplicate NPC name '{npc.Name}'.");
                    return;
                }

                _npcsByName.Add(npc.Name, npc);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[NpcCatalog.LoadFile] Failed to load '{filePath}': {exception.Message}");
            }
        }
    }
}
