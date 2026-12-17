using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System;
using System.Collections.Generic;
using CharacterCreation;
using R3;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace OnlineIM
{
    public class PlayerUIWeaponView : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI _nameText;
        [SerializeField] private Button _nextWeapon;
        [SerializeField] private Button _attackButton;
        [Header("Параметры")]
        [SerializeField] private TextMeshProUGUI _damageText;
        [SerializeField] private TextMeshProUGUI _penetrationText;
        [SerializeField] private TextMeshProUGUI _farText;
        [Header("Особенности")]
        [SerializeField] private Transform _propertyContent;
        [SerializeField] private PlayerUIWeaponPropertyView _weaponPropertyViewPrefab;
        [Header("Патроны")]
        [SerializeField] private GameObject _ammosGameObject;
        [SerializeField] private TextMeshProUGUI _ammos;
        [SerializeField] private Button _reload;
        [SerializeField] private Toggle _singleFire;
        [SerializeField] private Toggle _semiAutoFire;
        [SerializeField] private Toggle _autoFire;
        [SerializeField] private Button _addAmmo;
        [Header("Пси силы")]
        [SerializeField] private GameObject _psyGameObject;
        [SerializeField] private TextMeshProUGUI _warpWounds;
        [SerializeField] private Button _minusWarpWounds;
        [SerializeField] private Button _addWarpWounds;

        private readonly List<MeleeWeaponData> _weapons = new();
        private readonly List<PsyData> _powers = new();
        private PlayingToken _token;
        private IDisposable _subscription;
        private IDisposable _attackSubscription;
        private IDisposable _rollSubscription;
        private PlayerUIInputD100View _rollView;
        private PlayerUIView _ownerView;
        private string _pendingAttackId;
        private string _pendingPsychicRoll;
        private string _pendingAttackDescription;
        private int _index;
        private readonly Dictionary<string, string> _catalogDamage = new(StringComparer.Ordinal);
        private bool _catalogLoaded;
        private readonly List<PlayerUIWeaponPropertyView> _propertyRows = new();
        private readonly Dictionary<string, string> _propertyDescriptions = new(StringComparer.OrdinalIgnoreCase);
        private MeleeWeaponData _displayedWeapon;
        private bool _propertyCatalogLoaded;

        private void Awake()
        {
            if (_weaponPropertyViewPrefab != null && _weaponPropertyViewPrefab.gameObject.scene.IsValid())
                _weaponPropertyViewPrefab.gameObject.SetActive(false);
            _nextWeapon.OnClickAsObservable().Subscribe(_ => Next()).AddTo(this);
            _attackButton.OnClickAsObservable().Subscribe(_ => RequestAttack()).AddTo(this);
            _minusWarpWounds.OnClickAsObservable().Subscribe(_ => _token?.RequestWarpChange(-1)).AddTo(this);
            _addWarpWounds.OnClickAsObservable().Subscribe(_ => _token?.RequestWarpChange(1)).AddTo(this);
            _reload.OnClickAsObservable().Subscribe(_ => { if (CurrentWeapon is RangedWeaponData weapon) _token?.RequestReload(weapon.name); }).AddTo(this);
            _addAmmo.OnClickAsObservable().Subscribe(_ => { if (CurrentWeapon is RangedWeaponData weapon) _token?.RequestAddMagazine(weapon.name); }).AddTo(this);
        }

        public void Bind(PlayingToken token, List<EquipmentData> equipment, List<PsyData> powers, PlayerUIInputD100View rollView, PlayerUIView ownerView)
        {
            LoadCatalogDamage();
            _subscription?.Dispose();
            _attackSubscription?.Dispose();
            _rollSubscription?.Dispose();
            _token = token;
            _displayedWeapon = null;
            ClearWeaponProperties();
            _rollView = rollView;
            _ownerView = ownerView;
            _pendingAttackId = null;
            _pendingPsychicRoll = null;
            _weapons.Clear();
            _powers.Clear();
            if (equipment != null)
                foreach (var item in equipment)
                    if (item is MeleeWeaponData weapon) _weapons.Add(weapon);
            if (powers != null)
                foreach (var power in powers)
                    if (power != null) _powers.Add(power);
            _index = 0;
            if (token.Combat is { equippedWeaponVersion: > 0 } combat && !string.IsNullOrEmpty(combat.equippedWeapon))
            {
                var equippedIndex = _weapons.FindIndex(weapon => weapon.name == combat.equippedWeapon);
                if (equippedIndex >= 0) _index = equippedIndex;
            }
            _subscription = token.CombatChanged.Subscribe(snapshot =>
            {
                if (snapshot != null && snapshot.equippedWeaponVersion > 0 && !string.IsNullOrEmpty(snapshot.equippedWeapon))
                {
                    var equippedIndex = _weapons.FindIndex(weapon => weapon.name == snapshot.equippedWeapon);
                    if (equippedIndex >= 0) _index = equippedIndex;
                }
                Refresh();
            });
            _attackSubscription = token.AttackConfirmed.Subscribe(HandleAttackConfirmation);
            if (_rollView != null) _rollSubscription = _rollView.ResultRolled.Subscribe(HandleRollResult);
            Refresh();
        }

        private void RequestAttack()
        {
            if (_token == null || !_token.CanControl || _rollView == null || _pendingAttackId != null) return;
            var weapon = CurrentWeapon;
            var powerIndex = _index - _weapons.Count;
            var isPsychic = weapon == null && powerIndex >= 0 && powerIndex < _powers.Count;
            if (weapon == null && !isPsychic) return;
            var fireMode = weapon is RangedWeaponData ? (_autoFire.isOn ? 2 : _semiAutoFire.isOn ? 1 : 0) : 0;
            if (weapon != null)
            {
                var session = FindFirstObjectByType<OnlineSessionState>();
                if (session != null) session.BeginAttackSelection(_token, weapon.name, fireMode);
                else _ownerView?.ShowInfo("Сетевая сессия не найдена.");
                return;
            }
            var mode = weapon is RangedWeaponData ? (fireMode == 2 ? ". Длинная очередь" : fireMode == 1 ? ". Короткая очередь" : ". Одиночный выстрел") : string.Empty;
            var checkName = isPsychic ? "Психическое мастерство" : weapon.specialization?.specialization;
            if (string.IsNullOrWhiteSpace(checkName) && weapon != null) checkName = weapon.specialization?.skill;
            _pendingAttackDescription = $"использует {(isPsychic ? _powers[powerIndex].name : weapon.name)}{mode}. Делает проверку {checkName}";
            _pendingAttackId = Guid.NewGuid().ToString("N");
            _attackButton.interactable = false;
            _token.RequestAttack(_pendingAttackId, isPsychic ? _powers[powerIndex].name : weapon.name, isPsychic, fireMode);
        }

        private void HandleAttackConfirmation(AttackConfirmation confirmation)
        {
            if (confirmation.ActionId != _pendingAttackId) return;
            _pendingAttackId = null;
            Refresh();
            if (!confirmation.Accepted)
            {
                Debug.LogWarning($"[PlayerUIWeaponView] {confirmation.Error}", this);
                if (_ownerView != null) _ownerView.ShowInfo(confirmation.Error);
                return;
            }
            _pendingPsychicRoll = confirmation.IsPsychic ? confirmation.ActionId : null;
            _ownerView.ShowCheck(_token, _pendingAttackDescription, confirmation.Target, confirmation.TargetModifier, confirmation.BonusSuccesses, confirmation.ActionId);
        }

        private void HandleRollResult(CheckRollResult result)
        {
            if (_token == null || string.IsNullOrEmpty(_pendingPsychicRoll) || result.ContextId != _pendingPsychicRoll) return;
            var actionId = _pendingPsychicRoll;
            _pendingPsychicRoll = null;
            _token.CompletePsychicCheck(actionId, result.Roll, result.TargetModifier, result.BonusSuccesses);
        }

        private MeleeWeaponData CurrentWeapon => _index < _weapons.Count ? _weapons[_index] : null;

        private void Next()
        {
            var count = _weapons.Count + _powers.Count;
            if (count > 0) _index = (_index + 1) % count;
            _token?.RequestEquippedWeapon(CurrentWeapon?.name);
            Refresh();
        }

        private void Refresh()
        {
            if (_token == null) return;
            var snapshot = _token.Combat;
            var weapon = CurrentWeapon;
            RefreshWeaponProperties(weapon);
            var isPsy = weapon == null && _index - _weapons.Count < _powers.Count;
            _attackButton.interactable = _token.CanControl && snapshot != null && _pendingAttackId == null && (weapon != null || isPsy);
            UpdateFireModes(weapon as RangedWeaponData);
            _psyGameObject.SetActive(isPsy);
            _ammosGameObject.SetActive(weapon is RangedWeaponData);
            _minusWarpWounds.interactable = _token.CanControl && snapshot != null;
            _addWarpWounds.interactable = _token.CanControl && snapshot != null;
            _reload.interactable = _token.CanControl && snapshot != null;
            _addAmmo.interactable = _token.CanControl && snapshot != null;
            _warpWounds.text = snapshot == null ? "—" : $"{snapshot.warp}/{snapshot.maximumWarp}";
            _nameText.text = weapon != null ? weapon.name : isPsy ? _powers[_index - _weapons.Count].name : "Нет оружия";
            var damage = isPsy ? GetPowerDamage(_powers[_index - _weapons.Count]) : null;
            _damageText.text = weapon != null ? $"Урон {weapon.damage} |" : !string.IsNullOrWhiteSpace(damage) ? $"Урон {damage} |" : string.Empty;
            _penetrationText.text = string.Empty;
            _farText.text = weapon is RangedWeaponData ranged ? $"Дальность {ranged.range}" : isPsy ? $"Дальность {_powers[_index - _weapons.Count].DisplayRange}" : string.Empty;
            _ammos.text = "—";
            if (weapon is RangedWeaponData && snapshot?.ammo != null)
                foreach (var ammo in snapshot.ammo)
                    if (ammo.name == weapon.name) { _ammos.text = $"{ammo.current}/{ammo.capacity} (запас: {ammo.reserve})"; break; }
        }

        private void UpdateFireModes(RangedWeaponData weapon)
        {
            var hasLongBurst = HasWeaponProperty(weapon, "Длинная очередь");
            var hasShortBurst = hasLongBurst || HasWeaponProperty(weapon, "Короткая очередь");
            var canControl = weapon != null && _token.CanControl;

            _singleFire.interactable = canControl;
            _semiAutoFire.interactable = canControl && hasShortBurst;
            _autoFire.interactable = canControl && hasLongBurst;

            if (weapon != null && ((_autoFire.isOn && !hasLongBurst) || (_semiAutoFire.isOn && !hasShortBurst)))
            {
                _singleFire.isOn = true;
                _semiAutoFire.SetIsOnWithoutNotify(false);
                _autoFire.SetIsOnWithoutNotify(false);
            }
        }

        private void RefreshWeaponProperties(MeleeWeaponData weapon)
        {
            if (ReferenceEquals(_displayedWeapon, weapon)) return;
            _displayedWeapon = weapon;
            ClearWeaponProperties();
            if (weapon?.properties == null || _propertyContent == null || _weaponPropertyViewPrefab == null) return;

            LoadPropertyDescriptions();
            foreach (var property in weapon.properties)
            {
                if (string.IsNullOrWhiteSpace(property)) continue;
                var name = property.Trim();
                var parameterIndex = name.IndexOf('(');
                var lookupName = parameterIndex >= 0 ? name.Substring(0, parameterIndex).Trim() : name;
                _propertyDescriptions.TryGetValue(lookupName, out var description);
                var row = Instantiate(_weaponPropertyViewPrefab, _propertyContent);
                row.Setup(name, description, _ownerView);
                row.gameObject.SetActive(true);
                _propertyRows.Add(row);
            }

            // Сначала вычисляем ширину строк по тексту, затем раскладываем их в контейнере.
            foreach (var row in _propertyRows)
                if (row.transform is RectTransform rowRect)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(rowRect);
            if (_propertyContent is RectTransform contentRect)
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        }

        private void ClearWeaponProperties()
        {
            foreach (var row in _propertyRows)
                if (row != null)
                {
                    row.gameObject.SetActive(false);
                    Destroy(row.gameObject);
                }
            _propertyRows.Clear();
        }

        private void LoadPropertyDescriptions()
        {
            if (_propertyCatalogLoaded) return;
            _propertyCatalogLoaded = true;
            foreach (var fileName in new[] { "Свойства.json", "Качество.json" })
            {
                var path = Path.Combine(Application.streamingAssetsPath, "Арсенал", fileName);
                try
                {
                    var entries = JObject.Parse(File.ReadAllText(path))["data"] as JArray;
                    if (entries == null) continue;
                    foreach (var entry in entries)
                    {
                        var name = (string)entry["name"];
                        if (!string.IsNullOrWhiteSpace(name))
                            _propertyDescriptions[name.Trim()] = (string)entry["description"];
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[PlayerUIWeaponView] Cannot load weapon properties from {fileName}: {exception.Message}", this);
                }
            }
        }

        private static bool HasWeaponProperty(RangedWeaponData weapon, string propertyName)
        {
            if (weapon?.properties == null) return false;
            foreach (var property in weapon.properties)
            {
                if (string.IsNullOrWhiteSpace(property)) continue;
                var name = property.Trim();
                var parameterIndex = name.IndexOf('(');
                if (parameterIndex >= 0) name = name.Substring(0, parameterIndex).Trim();
                if (string.Equals(name, propertyName, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private string GetPowerDamage(PsyData power)
        {
            if (!string.IsNullOrWhiteSpace(power.damage)) return power.damage;
            return power.name != null && _catalogDamage.TryGetValue(power.name, out var damage) ? damage : null;
        }

        private void LoadCatalogDamage()
        {
            if (_catalogLoaded) return;
            _catalogLoaded = true;
            var path = Path.Combine(Application.streamingAssetsPath, "Психосилы", "Психосилы.json");
            try
            {
                var catalog = JsonConvert.DeserializeObject<PsyPowersList>(File.ReadAllText(path));
                if (catalog?.data == null) return;
                foreach (var power in catalog.data)
                    if (power != null && !string.IsNullOrWhiteSpace(power.name) && !string.IsNullOrWhiteSpace(power.damage))
                        _catalogDamage[power.name] = power.damage;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[PlayerUIWeaponView] Cannot load psychic power damage: {exception.Message}", this);
            }
        }

        private void OnDestroy()
        {
            _subscription?.Dispose();
            _attackSubscription?.Dispose();
            _rollSubscription?.Dispose();
        }

    }
}

