using System;
using System.Collections.Generic;
using R3;

namespace OnlineIM
{
    /// <summary>
    /// Изменяемое состояние участника конкретной онлайн-сцены.
    /// Базовый CharacterDto или NpcDto этот класс не изменяет.
    /// </summary>
    public sealed class CombatantState : IDisposable
    {
        private readonly ReactiveProperty<int> _currentWounds;
        private readonly ReactiveProperty<int> _maximumWounds;
        private readonly ReactiveProperty<int> _criticalWounds;
        private readonly ReactiveProperty<int> _baseArmor;
        private readonly ReactiveProperty<int> _coverArmor;
        private readonly ReactiveProperty<int> _effectiveArmor;
        private readonly ReactiveProperty<int> _additionalSuccesses;
        private readonly ReactiveProperty<int> _warpCharges;
        private readonly Dictionary<string, RangedWeaponAmmoState> _rangedWeaponAmmoByName = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _conditions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _conditionTurns = new(StringComparer.Ordinal);

        public string TokenId { get; }
        public string DisplayName { get; private set; }
        public int CurrentWounds => _currentWounds.Value;
        public int MaximumWounds => _maximumWounds.Value;
        public int CriticalWounds => _criticalWounds.Value;
        public int MaximumCriticalWounds { get; private set; }
        public bool IsDead => CurrentWounds == 0 && CriticalWounds == 0;
        public int BaseArmor => _baseArmor.Value;
        public int CoverArmor => _coverArmor.Value;
        public int CoverValue { get; private set; }
        public bool CoverEnabled { get; private set; }
        public int EffectiveArmor => _effectiveArmor.Value;
        public int AdditionalSuccesses => _additionalSuccesses.Value;
        public int WarpCharges => _warpCharges.Value;
        public int MaximumWarpCharges { get; private set; }
        public int FatePoints { get; private set; }
        public string EquippedWeapon { get; private set; }
        public int Reactions { get; private set; } = 1;
        public int CounterattacksRemaining { get; private set; }
        public int MaximumCounterattacks { get; private set; }
        public Observable<int> WarpChargesChanged => _warpCharges;
        public IReadOnlyDictionary<string, RangedWeaponAmmoState> RangedWeaponAmmoByName => _rangedWeaponAmmoByName;
        public IReadOnlyDictionary<string, int> Conditions => _conditions;

        public Observable<int> CurrentWoundsChanged => _currentWounds;
        public Observable<int> MaximumWoundsChanged => _maximumWounds;
        public Observable<int> EffectiveArmorChanged => _effectiveArmor;
        public Observable<int> AdditionalSuccessesChanged => _additionalSuccesses;

        internal CombatantState(string tokenId, string displayName, int maximumWounds, int maximumWarpCharges, int maximumCriticalWounds)
        {
            if (string.IsNullOrWhiteSpace(tokenId))
                throw new ArgumentException("Token id is required.", nameof(tokenId));

            TokenId = tokenId;
            DisplayName = displayName ?? string.Empty;
            _maximumWounds = new ReactiveProperty<int>(Math.Max(0, maximumWounds));
            _currentWounds = new ReactiveProperty<int>(_maximumWounds.Value);
            MaximumCriticalWounds = Math.Max(0, maximumCriticalWounds);
            _criticalWounds = new ReactiveProperty<int>(MaximumCriticalWounds);
            _baseArmor = new ReactiveProperty<int>();
            _coverArmor = new ReactiveProperty<int>();
            _effectiveArmor = new ReactiveProperty<int>();
            _additionalSuccesses = new ReactiveProperty<int>();
            MaximumWarpCharges = Math.Max(0, maximumWarpCharges);
            _warpCharges = new ReactiveProperty<int>(0);
        }

        internal void ChangeWarpCharges(int amount)
        {
            _warpCharges.Value = (int)Math.Clamp((long)_warpCharges.Value + amount, 0L, (long)MaximumWarpCharges);
        }

        internal void SetFatePoints(int value) => FatePoints = Math.Max(0, value);
        internal void SetEquippedWeapon(string value) => EquippedWeapon = value ?? string.Empty;
        internal void SetMaximumCounterattacks(int value)
        {
            MaximumCounterattacks = Math.Max(0, value);
            CounterattacksRemaining = MaximumCounterattacks;
        }
        internal void RestoreTurnResources()
        {
            Reactions = 1;
            CounterattacksRemaining = MaximumCounterattacks;
        }
        internal bool TrySpendCounterattack()
        {
            if (CounterattacksRemaining <= 0) return false;
            CounterattacksRemaining--;
            return true;
        }
        internal bool TrySpendReaction()
        {
            if (Reactions <= 0) return false;
            Reactions = 0;
            return true;
        }

        internal bool TrySpendFate()
        {
            if (FatePoints <= 0) return false;
            FatePoints--;
            return true;
        }

        internal void Restore(CombatSnapshot snapshot, int baseArmor, int coverArmor)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            SetMaximumWounds(snapshot.maximumWounds, false);
            _currentWounds.Value = Math.Clamp(snapshot.wounds, 0, _maximumWounds.Value);
            if (snapshot.criticalWoundsVersion > 0)
            {
                MaximumCriticalWounds = Math.Max(0, snapshot.maximumCriticalWounds);
                _criticalWounds.Value = Math.Clamp(snapshot.criticalWounds, 0, MaximumCriticalWounds);
            }
            SetBaseArmor(baseArmor);
            SetCoverSettings(snapshot.coverSettingsVersion > 0 ? snapshot.coverValue : coverArmor,
                snapshot.coverSettingsVersion > 0 ? snapshot.coverEnabled : coverArmor > 0);
            SetAdditionalSuccesses(snapshot.additionalSuccesses);
            MaximumWarpCharges = Math.Max(0, snapshot.maximumWarp);
            _warpCharges.Value = Math.Clamp(snapshot.warp, 0, MaximumWarpCharges);
            if (snapshot.fateVersion > 0) SetFatePoints(snapshot.fatePoints);
            if (snapshot.equippedWeaponVersion > 0) SetEquippedWeapon(snapshot.equippedWeapon);
            if (snapshot.reactionVersion > 0) Reactions = Math.Clamp(snapshot.reactions, 0, 1);
            if (snapshot.counterattacksVersion > 0)
                CounterattacksRemaining = Math.Clamp(snapshot.counterattacksRemaining, 0, MaximumCounterattacks);
            _rangedWeaponAmmoByName.Clear();
            _conditions.Clear();
            _conditionTurns.Clear();
            if (snapshot.conditions != null)
                foreach (var condition in snapshot.conditions)
                    if (condition != null && !string.IsNullOrWhiteSpace(condition.id) && condition.severity >= 1 && condition.severity <= 2)
                    {
                        _conditions[condition.id] = condition.severity;
                        if (condition.remainingTurns > 0) _conditionTurns[condition.id] = condition.remainingTurns;
                    }
            if (snapshot.ammo != null)
                foreach (var item in snapshot.ammo)
                    if (item != null && !string.IsNullOrWhiteSpace(item.name))
                        SetRangedWeaponAmmo(item.name, item.capacity, item.current, item.reserve);
        }

        internal void AddCondition(ConditionDefinition definition, int durationTurns = 0)
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.id)) return;
            _conditions.TryGetValue(definition.id, out var current);
            _conditions[definition.id] = definition.hasSeverityLevels ? Math.Min(2, current + 1) : 1;
            if (current == 0 && durationTurns > 0) _conditionTurns[definition.id] = durationTurns;
        }

        internal void RemoveCondition(string id)
        {
            _conditions.Remove(id);
            _conditionTurns.Remove(id);
        }

        public int GetConditionTurns(string id) => _conditionTurns.TryGetValue(id, out var turns) ? turns : 0;

        internal bool AdvanceConditionTurns()
        {
            if (_conditionTurns.Count == 0) return false;
            var ids = new List<string>(_conditionTurns.Keys);
            foreach (var id in ids)
            {
                var remaining = _conditionTurns[id] - 1;
                if (remaining <= 0) RemoveCondition(id);
                else _conditionTurns[id] = remaining;
            }
            return true;
        }

        internal void SetDisplayName(string displayName)
        {
            DisplayName = displayName ?? string.Empty;
        }

        internal void SetMaximumWounds(int maximumWounds, bool healToMaximum)
        {
            _maximumWounds.Value = Math.Max(0, maximumWounds);
            _currentWounds.Value = healToMaximum
                ? _maximumWounds.Value
                : Math.Min(_currentWounds.Value, _maximumWounds.Value);
        }

        internal void ChangeWounds(int delta)
        {
            _currentWounds.Value = (int)Math.Clamp((long)_currentWounds.Value + delta, 0L, (long)_maximumWounds.Value);
        }

        internal void ApplyDamage(int damage)
        {
            if (damage <= 0) return;
            if (CurrentWounds > 0) ChangeWounds(-damage);
            else if (_criticalWounds.Value > 0) _criticalWounds.Value--;
        }

        internal void SetBaseArmor(int armor)
        {
            _baseArmor.Value = Math.Max(0, armor);
            UpdateEffectiveArmor();
        }

        internal void SetCoverArmor(int armor)
        {
            SetCoverSettings(armor, armor > 0);
        }

        internal void SetCoverSettings(int amount, bool enabled)
        {
            CoverValue = Math.Max(0, amount);
            CoverEnabled = enabled;
            _coverArmor.Value = enabled ? CoverValue : 0;
            UpdateEffectiveArmor();
        }

        internal void SetAdditionalSuccesses(int successes)
        {
            _additionalSuccesses.Value = successes;
        }

        internal void AddAdditionalSuccesses(int successes)
        {
            _additionalSuccesses.Value += successes;
        }

        internal void SetRangedWeaponAmmo(string weaponName, int magazineCapacity, int currentMagazine, int reserveAmmo)
        {
            if (string.IsNullOrWhiteSpace(weaponName))
                throw new ArgumentException("Weapon name is required.", nameof(weaponName));

            if (_rangedWeaponAmmoByName.TryGetValue(weaponName, out var ammo))
            {
                ammo.Set(magazineCapacity, currentMagazine, reserveAmmo);
                return;
            }

            _rangedWeaponAmmoByName.Add(weaponName, new RangedWeaponAmmoState(weaponName, magazineCapacity, currentMagazine, reserveAmmo));
        }

        internal bool TryGetRangedWeaponAmmo(string weaponName, out RangedWeaponAmmoState ammo)
        {
            return _rangedWeaponAmmoByName.TryGetValue(weaponName, out ammo);
        }

        private void UpdateEffectiveArmor()
        {
            _effectiveArmor.Value = (int)Math.Min(int.MaxValue, (long)_baseArmor.Value + _coverArmor.Value);
        }

        public void Dispose()
        {
            _currentWounds.Dispose();
            _maximumWounds.Dispose();
            _criticalWounds.Dispose();
            _baseArmor.Dispose();
            _coverArmor.Dispose();
            _effectiveArmor.Dispose();
            _additionalSuccesses.Dispose();
            _warpCharges.Dispose();
        }
    }

    public sealed class RangedWeaponAmmoState
    {
        public string WeaponName { get; }
        public int MagazineCapacity { get; private set; }
        public int CurrentMagazine { get; private set; }
        public int ReserveAmmo { get; private set; }

        internal RangedWeaponAmmoState(string weaponName, int magazineCapacity, int currentMagazine, int reserveAmmo)
        {
            WeaponName = weaponName;
            Set(magazineCapacity, currentMagazine, reserveAmmo);
        }

        internal void Set(int magazineCapacity, int currentMagazine, int reserveAmmo)
        {
            MagazineCapacity = Math.Max(0, magazineCapacity);
            CurrentMagazine = Math.Clamp(currentMagazine, 0, MagazineCapacity);
            ReserveAmmo = Math.Max(0, reserveAmmo);
        }

        internal bool TrySpend(int amount)
        {
            if (amount <= 0 || CurrentMagazine < amount)
                return false;

            CurrentMagazine -= amount;
            return true;
        }

        internal int Reload()
        {
            var requiredAmmo = MagazineCapacity - CurrentMagazine;
            var loadedAmmo = Math.Min(requiredAmmo, ReserveAmmo);
            CurrentMagazine += loadedAmmo;
            ReserveAmmo -= loadedAmmo;
            return loadedAmmo;
        }

        internal void AddMagazine()
        {
            ReserveAmmo = (int)Math.Min(int.MaxValue, (long)ReserveAmmo + MagazineCapacity);
        }
    }
}
