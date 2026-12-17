using System;
using System.Collections.Generic;
using CharacterCreation;

namespace OnlineIM
{
    /// <summary>
    /// Единая точка изменения состояния участников онлайн-сцены.
    /// В дальнейшем здесь будут проверки, атаки, урон и эффекты.
    /// </summary>
    public sealed class CombatantStateController : IDisposable
    {
        private readonly Dictionary<string, CombatantState> _statesByTokenId = new(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, CombatantState> StatesByTokenId => _statesByTokenId;

        public CombatantState CreateForCharacter(string tokenId, CharacterDto character)
        {
            if (character == null)
                throw new ArgumentNullException(nameof(character));

            var state = CreateOrReplace(tokenId, character.Name, CalculateMaximumWounds(character.Characteristics), CalculateMaximumWarpCharges(character.Characteristics, character.Talents), GetCharacteristicBonus(character.Characteristics, "Выносливость"));
            state.SetFatePoints(character.FatePoints);
            state.SetMaximumCounterattacks(CountCounterattacks(character.Talents));
            state.SetBaseArmor(CalculateBodyArmor(character.Equipments, character.Augmetics));
            return state;
        }

        public CombatantState CreateForNpc(string tokenId, NpcDto npc)
        {
            if (npc == null)
                throw new ArgumentNullException(nameof(npc));

            var state = CreateOrReplace(tokenId, npc.Name, CalculateMaximumWounds(npc.Characteristics), CalculateMaximumWarpCharges(npc.Characteristics, npc.Talents), npc.CriticalWounds);
            state.SetMaximumCounterattacks(CountCounterattacks(npc.Talents));
            state.SetBaseArmor(CalculateBodyArmor(npc.Equipments, npc.Augmetics));
            return state;
        }

        public bool TryGet(string tokenId, out CombatantState state)
        {
            return _statesByTokenId.TryGetValue(tokenId, out state);
        }

        public void AddCondition(string tokenId, ConditionDefinition definition, int durationTurns = 0) => GetRequiredState(tokenId).AddCondition(definition, durationTurns);
        public void RemoveCondition(string tokenId, string conditionId) => GetRequiredState(tokenId).RemoveCondition(conditionId);
        public bool AdvanceConditionTurns(string tokenId) => GetRequiredState(tokenId).AdvanceConditionTurns();

        public void Restore(string tokenId, CombatSnapshot snapshot, int baseArmor, int coverArmor)
        {
            GetRequiredState(tokenId).Restore(snapshot, baseArmor, coverArmor);
        }

        public void Remove(string tokenId)
        {
            if (!_statesByTokenId.Remove(tokenId, out var state))
                return;

            state.Dispose();
        }

        public void SetMaximumWounds(string tokenId, int maximumWounds, bool healToMaximum = false)
        {
            GetRequiredState(tokenId).SetMaximumWounds(maximumWounds, healToMaximum);
        }

        public void ApplyDamage(string tokenId, int damage)
        {
            if (damage < 0)
                throw new ArgumentOutOfRangeException(nameof(damage));

            GetRequiredState(tokenId).ApplyDamage(damage);
        }

        public void Heal(string tokenId, int wounds)
        {
            if (wounds < 0)
                throw new ArgumentOutOfRangeException(nameof(wounds));

            var state = GetRequiredState(tokenId);
            if (!state.IsDead) state.ChangeWounds(wounds);
        }

        public void SetArmor(string tokenId, int baseArmor, int coverArmor)
        {
            var state = GetRequiredState(tokenId);
            state.SetBaseArmor(baseArmor);
            state.SetCoverArmor(coverArmor);
        }

        public void SetCoverSettings(string tokenId, int value, bool enabled)
        {
            GetRequiredState(tokenId).SetCoverSettings(value, enabled);
        }

        public void SetAdditionalSuccesses(string tokenId, int successes)
        {
            GetRequiredState(tokenId).SetAdditionalSuccesses(successes);
        }

        public int GetModifiedSuccesses(string tokenId, int rolledSuccesses)
        {
            return rolledSuccesses + GetRequiredState(tokenId).AdditionalSuccesses;
        }

        public void ChangeWarpCharges(string tokenId, int amount)
        {
            GetRequiredState(tokenId).ChangeWarpCharges(amount);
        }

        public bool AddMagazine(string tokenId, string weaponName)
        {
            var state = GetRequiredState(tokenId);
            if (!state.TryGetRangedWeaponAmmo(weaponName, out var ammo))
                return false;
            ammo.AddMagazine();
            return true;
        }

        public void SetRangedWeaponAmmo(string tokenId, string weaponName, int magazineCapacity, int currentMagazine, int reserveAmmo)
        {
            GetRequiredState(tokenId).SetRangedWeaponAmmo(weaponName, magazineCapacity, currentMagazine, reserveAmmo);
        }

        public bool TrySpendAmmo(string tokenId, string weaponName, int amount = 1)
        {
            var state = GetRequiredState(tokenId);
            return state.TryGetRangedWeaponAmmo(weaponName, out var ammo) && ammo.TrySpend(amount);
        }

        public int Reload(string tokenId, string weaponName)
        {
            var state = GetRequiredState(tokenId);
            return state.TryGetRangedWeaponAmmo(weaponName, out var ammo) ? ammo.Reload() : 0;
        }

        public void Dispose()
        {
            foreach (var state in _statesByTokenId.Values)
                state.Dispose();

            _statesByTokenId.Clear();
        }

        private CombatantState CreateOrReplace(string tokenId, string displayName, int maximumWounds, int maximumWarpCharges, int maximumCriticalWounds)
        {
            Remove(tokenId);

            var state = new CombatantState(tokenId, displayName, maximumWounds, maximumWarpCharges, maximumCriticalWounds);
            _statesByTokenId.Add(tokenId, state);
            return state;
        }

        private CombatantState GetRequiredState(string tokenId)
        {
            if (TryGet(tokenId, out var state))
                return state;

            throw new KeyNotFoundException($"Combatant state for token '{tokenId}' was not found.");
        }

        private static int CalculateMaximumWounds(IReadOnlyCollection<Characteristic> characteristics)
        {
            return GetCharacteristicBonus(characteristics, "Сила")
                + GetCharacteristicBonus(characteristics, "Сила воли")
                + GetCharacteristicBonus(characteristics, "Выносливость") * 2;
        }

        private static int CountCounterattacks(IEnumerable<TalentData> talents)
        {
            var count = 0;
            if (talents != null)
                foreach (var talent in talents)
                    if (talent != null && string.Equals(talent.name?.Trim(), "Контратака", StringComparison.OrdinalIgnoreCase))
                        count++;
            return count;
        }

        private static int CalculateBodyArmor(IEnumerable<EquipmentData> equipment, IEnumerable<AugmeticData> augmetics)
        {
            var armor = 0;
            if (equipment != null)
                foreach (var item in equipment)
                    if (item is ArmorData protection && protection.protectionZones != null)
                        foreach (var zone in protection.protectionZones)
                            if (IsBodyZone(zone))
                                armor = Math.Max(armor, protection.armorPoints);

            if (augmetics != null)
                foreach (var augmetic in augmetics)
                    if (augmetic != null && augmetic.armor > 0 && IsBodyZone(augmetic.place))
                        armor = (int)Math.Min(int.MaxValue, (long)armor + augmetic.armor);

            return armor;
        }

        private static bool IsBodyZone(string zone)
        {
            if (string.IsNullOrWhiteSpace(zone)) return false;
            var normalized = zone.Trim().ToLowerInvariant().Replace('ё', 'е');
            return normalized == "тело" || normalized == "торс" || normalized == "грудь" ||
                   normalized == "body" || normalized == "torso" || normalized == "chest" || normalized == "все";
        }

        private static int CalculateMaximumWarpCharges(IReadOnlyCollection<Characteristic> characteristics, IReadOnlyCollection<TalentData> talents)
        {
            var bonus = GetCharacteristicBonus(characteristics, "Сила воли");
            if (talents != null)
                foreach (var talent in talents)
                    if (talent != null && string.Equals(talent.name, "Санкционированный псайкер", StringComparison.OrdinalIgnoreCase))
                        return bonus * 2;
            return bonus;
        }

        private static int GetCharacteristicBonus(IReadOnlyCollection<Characteristic> characteristics, string characteristicName)
        {
            if (characteristics != null)
            {
                foreach (var characteristic in characteristics)
                {
                    if (characteristic != null && string.Equals(characteristic.Name, characteristicName, StringComparison.Ordinal))
                        return Math.Max(0, characteristic.Level / 10);
                }
            }

            return 0;
        }
    }
}
