using System;
using System.Collections.Generic;
using System.IO;
using CharacterCreation;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace OnlineIM
{
    internal static class EquipmentCheckBonusResolver
    {
        private static Dictionary<string, List<EquipmentCheckBonus>> _catalog;

        public static int GetSuccessBonus(IEnumerable<EquipmentData> equipment, string skill, string specialization)
        {
            if (equipment == null || string.IsNullOrWhiteSpace(skill)) return 0;
            EnsureCatalog();
            var groups = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var total = 0;
            foreach (var item in equipment)
            {
                if (item == null) continue;
                var bonuses = item.checkSuccessBonuses;
                if (bonuses == null && !string.IsNullOrEmpty(item.name)) _catalog.TryGetValue(item.name, out bonuses);
                if (bonuses == null) continue;
                foreach (var bonus in bonuses)
                {
                    if (bonus == null || bonus.successes <= 0 || !string.Equals(bonus.skill, skill, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrWhiteSpace(bonus.specialization) && !string.Equals(bonus.specialization, specialization, StringComparison.OrdinalIgnoreCase))) continue;
                    if (string.IsNullOrWhiteSpace(bonus.stackingGroup)) total += bonus.successes;
                    else if (!groups.TryGetValue(bonus.stackingGroup, out var current) || bonus.successes > current)
                        groups[bonus.stackingGroup] = bonus.successes;
                }
            }
            foreach (var value in groups.Values) total += value;
            return total;
        }

        private static void EnsureCatalog()
        {
            if (_catalog != null) return;
            _catalog = new Dictionary<string, List<EquipmentCheckBonus>>(StringComparer.OrdinalIgnoreCase);
            var directory = Path.Combine(Application.streamingAssetsPath, "Арсенал");
            if (!Directory.Exists(directory)) return;
            foreach (var file in Directory.GetFiles(directory, "*.json"))
            {
                try
                {
                    var entries = JObject.Parse(File.ReadAllText(file))["data"] as JArray;
                    if (entries == null) continue;
                    foreach (var entry in entries)
                    {
                        var name = (string)entry["name"];
                        var bonuses = entry["checkSuccessBonuses"];
                        if (!string.IsNullOrWhiteSpace(name) && bonuses is JArray)
                            _catalog[name] = bonuses.ToObject<List<EquipmentCheckBonus>>();
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[EquipmentCheckBonusResolver] Cannot read '{file}': {exception.Message}");
                }
            }
        }
    }
}
