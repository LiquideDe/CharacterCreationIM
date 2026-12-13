using System;
using System.Collections.Generic;
using System.IO;
using CharacterCreation;
using UnityEngine;

namespace OnlineIM
{
    public sealed class CharacterCatalog
    {
        private readonly Dictionary<string, CharacterDto> _charactersByName = new(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, CharacterDto> CharactersByName => _charactersByName;

        public void Load()
        {
            _charactersByName.Clear();

            var directoryPath = Path.Combine(Application.streamingAssetsPath, "Персонажи");
            if (!Directory.Exists(directoryPath))
            {
                Debug.LogWarning($"[CharacterCatalog.Load] Character directory '{directoryPath}' does not exist.");
                return;
            }

            foreach (var filePath in Directory.GetFiles(directoryPath, "*.json", SearchOption.AllDirectories))
                LoadFile(filePath);

            Debug.Log($"[CharacterCatalog.Load] Loaded {_charactersByName.Count} character entries.");
        }

        public bool TryGetByTokenFileName(string tokenFileName, out CharacterDto character)
        {
            var characterName = Path.GetFileNameWithoutExtension(tokenFileName);
            return _charactersByName.TryGetValue(characterName, out character);
        }

        public bool TryGetByName(string characterName, out CharacterDto character)
        {
            return _charactersByName.TryGetValue(characterName, out character);
        }

        private void LoadFile(string filePath)
        {
            try
            {
                var character = CharacterStorage.LoadDtoFromFile(filePath);
                if (character == null)
                {
                    Debug.LogWarning($"[CharacterCatalog.LoadFile] '{filePath}' contains no character data.");
                    return;
                }

                var fileName = Path.GetFileNameWithoutExtension(filePath);
                if (!string.Equals(character.Name, fileName, StringComparison.Ordinal))
                {
                    Debug.LogError($"[CharacterCatalog.LoadFile] Character name '{character.Name}' must match file name '{fileName}'.");
                    return;
                }

                if (_charactersByName.ContainsKey(character.Name))
                {
                    Debug.LogError($"[CharacterCatalog.LoadFile] Duplicate character name '{character.Name}'.");
                    return;
                }

                _charactersByName.Add(character.Name, character);
            }
            catch (Exception exception)
            {
                Debug.LogError($"[CharacterCatalog.LoadFile] Failed to load '{filePath}': {exception.Message}");
            }
        }
    }
}
