using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace OnlineIM
{
    [Serializable]
    public sealed class ConditionDefinition
    {
        public string id;
        public string name;
        public bool hasSeverityLevels;
        public string minorLabel;
        public string seriousLabel;
        public string description;
    }

    [Serializable]
    public sealed class ConditionEntry
    {
        public string id;
        public int severity;
        public int remainingTurns;
    }

    [Serializable]
    internal sealed class ConditionDefinitionList
    {
        public List<ConditionDefinition> data;
    }

    public static class ConditionCatalog
    {
        public const string Burning = "burning";
        public const string Bleeding = "bleeding";
        public const string Blindness = "blindness";
        public const string Deafness = "deafness";
        public const string Poisoned = "poisoned";
        public const string Restrained = "restrained";
        public const string Stunned = "stunned";
        public const string Unconscious = "unconscious";
        public const string Prone = "prone";
        public const string Helplessness = "helplessness";
        private static List<ConditionDefinition> _definitions;
        public static IReadOnlyList<ConditionDefinition> Definitions
        {
            get { EnsureLoaded(); return _definitions; }
        }

        public static ConditionDefinition Find(string id)
        {
            EnsureLoaded();
            return _definitions.Find(item => item != null && item.id == id);
        }

        public static string DisplayName(ConditionDefinition definition, int severity)
        {
            if (definition == null) return string.Empty;
            if (!definition.hasSeverityLevels) return definition.name;
            var label = severity >= 2 ? definition.seriousLabel : definition.minorLabel;
            if (string.IsNullOrWhiteSpace(label)) label = severity >= 2 ? "Серьёзное" : "Малое";
            return $"{definition.name} ({label})";
        }

        private static void EnsureLoaded()
        {
            if (_definitions != null) return;
            _definitions = new List<ConditionDefinition>();
            var path = Path.Combine(Application.streamingAssetsPath, "Online", "conditions.json");
            try
            {
                var list = JsonConvert.DeserializeObject<ConditionDefinitionList>(File.ReadAllText(path));
                if (list?.data != null) _definitions = list.data;
            }
            catch (Exception exception)
            {
                Debug.LogError($"[ConditionCatalog] Cannot load '{path}': {exception.Message}");
            }
        }
    }
}
