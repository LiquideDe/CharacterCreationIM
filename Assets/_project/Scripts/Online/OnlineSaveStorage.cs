using System;
using System.Collections.Generic;
using UnityEngine;

namespace OnlineIM
{
    public sealed class OnlineSaveStorage
    {
        private const string Key = "OnlineIM.SessionSaves.v1";

        public List<string> GetNames()
        {
            var names = new List<string>();
            foreach (var save in Read().saves)
                if (save != null && !string.IsNullOrWhiteSpace(save.name)) names.Add(save.name);
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        public bool TryGet(string name, out OnlineSaveData save)
        {
            save = Read().saves.Find(item => item != null && string.Equals(item.name, name, StringComparison.Ordinal));
            return save != null;
        }

        public bool TryAdd(OnlineSaveData save)
        {
            if (save == null || string.IsNullOrWhiteSpace(save.name)) return false;
            var collection = Read();
            if (collection.saves.Exists(item => item != null && string.Equals(item.name, save.name, StringComparison.Ordinal)))
                return false;
            collection.saves.Add(save);
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(collection));
            PlayerPrefs.Save();
            return true;
        }

        private static OnlineSaveCollection Read()
        {
            if (!PlayerPrefs.HasKey(Key)) return new OnlineSaveCollection();
            var collection = JsonUtility.FromJson<OnlineSaveCollection>(PlayerPrefs.GetString(Key));
            if (collection?.saves == null) throw new InvalidOperationException("Invalid online save collection.");
            return collection;
        }
    }
}
