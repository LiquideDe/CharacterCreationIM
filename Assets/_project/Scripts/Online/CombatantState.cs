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
        private readonly ReactiveProperty<int> _baseArmor;
        private readonly ReactiveProperty<int> _coverArmor;
        private readonly ReactiveProperty<int> _effectiveArmor;
        private readonly ReactiveProperty<int> _additionalSuccesses;
        private readonly ReactiveProperty<int> _warpCharges;
        private readonly Dictionary<string, RangedWeaponAmmoState> _rangedWeaponAmmoByName = new(StringComparer.Ordinal);

        public string TokenId { get; }
        public string DisplayName { get; private set; }
        public int CurrentWounds => _currentWounds.Value;
        public int MaximumWounds => _maximumWounds.Value;
        public int BaseArmor => _baseArmor.Value;
        public int CoverArmor => _coverArmor.Value;
        public int CoverValue { get; private set; }
        public bool CoverEnabled { get; private set; }
        public int EffectiveArmor => _effectiveArmor.Value;
        public int AdditionalSuccesses => _additionalSuccesses.Value;
        public int WarpCharges => _warpCharges.Value;
        public int MaximumWarpCharges { get; private set; }
        public Observable<int> WarpChargesChanged => _warpCharges;
        public IReadOnlyDictionary<string, RangedWeaponAmmoState> RangedWeaponAmmoByName => _rangedWeaponAmmoByName;

        public Observable<int> CurrentWoundsChanged => _currentWounds;
        public Observable<int> MaximumWoundsChanged => _maximumWounds;
        public Observable<int> EffectiveArmorChanged => _effectiveArmor;
        public Observable<int> AdditionalSuccessesChanged => _additionalSuccesses;

        internal CombatantState(string tokenId, string displayName, int maximumWounds, int maximumWarpCharges)
        {
            if (string.IsNullOrWhiteSpace(tokenId))
                throw new ArgumentException("Token id is required.", nameof(tokenId));

            TokenId = tokenId;
            DisplayName = displayName ?? string.Empty;
            _maximumWounds = new ReactiveProperty<int>(Math.Max(0, maximumWounds));
            _currentWounds = new ReactiveProperty<int>(_maximumWounds.Value);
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

        internal void Restore(CombatSnapshot snapshot, int baseArmor, int coverArmor)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            SetMaximumWounds(snapshot.maximumWounds, false);
            _currentWounds.Value = Math.Clamp(snapshot.wounds, 0, _maximumWounds.Value);
            SetBaseArmor(baseArmor);
            SetCoverSettings(snapshot.coverSettingsVersion > 0 ? snapshot.coverValue : coverArmor,
                snapshot.coverSettingsVersion > 0 ? snapshot.coverEnabled : coverArmor > 0);
            SetAdditionalSuccesses(snapshot.additionalSuccesses);
            MaximumWarpCharges = Math.Max(0, snapshot.maximumWarp);
            _warpCharges.Value = Math.Clamp(snapshot.warp, 0, MaximumWarpCharges);
            _rangedWeaponAmmoByName.Clear();
            if (snapshot.ammo != null)
                foreach (var item in snapshot.ammo)
                    if (item != null && !string.IsNullOrWhiteSpace(item.name))
                        SetRangedWeaponAmmo(item.name, item.capacity, item.current, item.reserve);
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
