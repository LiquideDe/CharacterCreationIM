using System;
using System.Collections.Generic;
using CharacterCreation;

namespace OnlineIM
{
    internal static class AttackCheckRules
    {
        public static bool TryTarget(IReadOnlyList<Characteristic> characteristics, IReadOnlyList<SkillData> skills,
            IReadOnlyList<SpecializationData> specializations, string skillName, string specializationName,
            string fallbackCharacteristic, out int target)
        {
            target = 0;
            SkillData skill = null;
            if (skills != null)
                foreach (var item in skills)
                    if (item != null && string.Equals(item.name, skillName, StringComparison.OrdinalIgnoreCase)) { skill = item; break; }
            var characteristicName = string.IsNullOrWhiteSpace(skill?.characteristic) ? fallbackCharacteristic : skill.characteristic;
            Characteristic characteristic = null;
            if (characteristics != null)
                foreach (var item in characteristics)
                    if (item != null && CharacteristicNamesMatch(item.Name, characteristicName)) { characteristic = item; break; }
            if (characteristic == null) return false;
            target = characteristic.Level + (skill?.level ?? 0) * 5;
            if (specializations != null && !string.IsNullOrEmpty(specializationName))
                foreach (var item in specializations)
                    if (item != null && string.Equals(item.name, specializationName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(item.skill, skillName, StringComparison.OrdinalIgnoreCase)) { target += item.level * 5; break; }
            return true;
        }

        public static bool CharacteristicNamesMatch(string first, string second)
        {
            if (string.Equals(first, second, StringComparison.OrdinalIgnoreCase)) return true;
            return (string.Equals(first, "Товарищество", StringComparison.OrdinalIgnoreCase) && string.Equals(second, "Общительность", StringComparison.OrdinalIgnoreCase)) ||
                   (string.Equals(first, "Общительность", StringComparison.OrdinalIgnoreCase) && string.Equals(second, "Товарищество", StringComparison.OrdinalIgnoreCase));
        }

        public static int BurstLevel(RangedWeaponData weapon, string propertyName)
            => WeaponPropertyLevel(weapon, propertyName);

        public static int WeaponPropertyLevel(MeleeWeaponData weapon, string propertyName)
        {
            if (weapon?.properties == null) return 0;
            foreach (var property in weapon.properties)
            {
                if (string.IsNullOrWhiteSpace(property)) continue;
                var text = property.Trim();
                var paren = text.IndexOf('(');
                var name = (paren < 0 ? text : text.Substring(0, paren)).Trim();
                if (!string.Equals(name.Replace('ё', 'е').Replace('Ё', 'Е'), propertyName.Replace('ё', 'е').Replace('Ё', 'Е'), StringComparison.OrdinalIgnoreCase)) continue;
                if (paren < 0) return 1;
                var end = text.IndexOf(')', paren + 1);
                return end > paren && int.TryParse(text.Substring(paren + 1, end - paren - 1), out var level) && level > 0 ? level : 0;
            }
            return 0;
        }
    }
}
