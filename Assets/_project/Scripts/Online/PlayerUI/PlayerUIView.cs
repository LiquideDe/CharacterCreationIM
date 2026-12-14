using TMPro;
using UnityEngine;
using UnityEngine.UI;
using CharacterCreation;
using System.Collections.Generic;
using R3;

namespace OnlineIM
{

    public class PlayerUIView : MonoBehaviour
    {
        [Header("Персонаж")]
        [SerializeField] private TextMeshProUGUI _nameCharacter;
        [SerializeField] private TextMeshProUGUI _speedCharacter;
        [SerializeField] private Image _portraitCharacter;
        [SerializeField] private Button _takeDamage;
        [SerializeField] private Button _takeHeal;
        [SerializeField] private Button _deleteToken;
        [Header("Характеристики")]
        [SerializeField] private TextMeshProUGUI[] _characteristicsTens;
        [SerializeField] private Button[] _characteristicButtons;
        [SerializeField] private TMP_Dropdown _checkModifierDropdown;
        [Header("Раны")]
        [SerializeField] private TextMeshProUGUI _wounds;
        [SerializeField] private TextMeshProUGUI _crit_wounds;
        [SerializeField] private GameObject _npcRes;
        [SerializeField] private GameObject _playerFate;
        [SerializeField] private TextMeshProUGUI _npcResAmount;
        [SerializeField] private TextMeshProUGUI _playerFateAmount;
        [SerializeField] private TextMeshProUGUI _characterArmor;
        [SerializeField] private TMP_InputField _armorInput;
        [SerializeField] private Toggle _armorToggle;
        [Header("Судьба")]
        [SerializeField] private GameObject _fateObject;
        [SerializeField] private Button _useFateButton;

        [Header("Навыки")]
        [SerializeField] private Transform _skillContent;
        [SerializeField] private PlayerUISkillView _skillViewprefab;

        [Header("Таланты")]
        [SerializeField] private Transform _talentContent;
        [SerializeField] private Button _talentPrefab;

        [Header("Оружие")]
        [SerializeField] private PlayerUIWeaponView _weaponView;
        [Header("Состояния")]
        [SerializeField] private Transform _conditionsContent;
        [SerializeField] private Button _conditionPrefab;
        [SerializeField] private Button _addConditionButton;

        [Header("Поле ввода")]
        [SerializeField] private PlayerUIInputD100View _inputD100View;
        [SerializeField] private PlayerUIInfoView _infoView;
        [SerializeField] private PlayerUIInputView _healthInputView;

        private static readonly string[] CharacteristicNames =
        {
            "Ближний бой", "Дальний бой", "Сила", "Выносливость", "Ловкость",
            "Интеллект", "Восприятие", "Сила воли", "Общительность"
        };
        private System.IDisposable _combatSubscription;
        private System.IDisposable _removedSubscription;
        private PlayingToken _selectedToken;
        private CompositeDisposable _listSubscriptions = new();
        private readonly List<GameObject> _generatedRows = new();
        private readonly int?[] _characteristicValues = new int?[CharacteristicNames.Length];

        private void Awake()
        {
            if (_checkModifierDropdown != null)
            {
                _checkModifierDropdown.ClearOptions();
                _checkModifierDropdown.AddOptions(new List<string> { "Нет модификатора", "Преимущество", "Помеха" });
                _checkModifierDropdown.SetValueWithoutNotify(0);
                _checkModifierDropdown.RefreshShownValue();
            }
            SubscribeCharacteristicButtons();
            _takeDamage.OnClickAsObservable().Subscribe(_ => OpenHealthInput(true)).AddTo(this);
            _takeHeal.OnClickAsObservable().Subscribe(_ => OpenHealthInput(false)).AddTo(this);
            if (_deleteToken != null)
                _deleteToken.OnClickAsObservable().Subscribe(_ => _selectedToken?.RequestRemoval()).AddTo(this);
            _healthInputView.Submitted.Subscribe(SubmitHealthInput).AddTo(this);
            if (_armorInput != null)
                _armorInput.onValueChanged.AsObservable().Subscribe(_ => SubmitCoverSettings()).AddTo(this);
            if (_armorToggle != null)
                _armorToggle.OnValueChangedAsObservable().Subscribe(_ => SubmitCoverSettings()).AddTo(this);
        }

        private void SubscribeCharacteristicButtons()
        {
            if (_characteristicButtons == null) return;
            for (var index = 0; index < _characteristicButtons.Length && index < CharacteristicNames.Length; index++)
            {
                var button = _characteristicButtons[index];
                if (button == null) continue;
                var characteristicIndex = index;
                button.OnClickAsObservable().Subscribe(_ =>
                {
                    var value = _characteristicValues[characteristicIndex];
                    if (value.HasValue && _inputD100View != null)
                        _inputD100View.Show(value.Value, GetCheckModifier());
                }).AddTo(this);
            }
        }

        private void OpenHealthInput(bool isDamage)
        {
            if (_selectedToken != null && _selectedToken.CanControl && _selectedToken.Combat != null)
                _healthInputView.Show(isDamage);
        }

        private void SubmitHealthInput(HealthInput input)
        {
            if (_selectedToken != null)
                _selectedToken.RequestHealthChange(input.IsDamage, input.Amount, input.IgnoreArmor);
        }

        private void SubmitCoverSettings()
        {
            if (_selectedToken == null || !_selectedToken.CanControl || _armorInput == null || _armorToggle == null)
                return;
            if (string.IsNullOrWhiteSpace(_armorInput.text))
            {
                _selectedToken.RequestCoverSettings(0, _armorToggle.isOn);
                return;
            }
            if (int.TryParse(_armorInput.text, out var value) && value >= 0)
                _selectedToken.RequestCoverSettings(value, _armorToggle.isOn);
        }

        public void BindToken(PlayingToken token, List<EquipmentData> equipment, List<PsyData> powers)
        {
            _combatSubscription?.Dispose();
            _removedSubscription?.Dispose();
            _healthInputView.Close();
            _selectedToken = token;
            if (_deleteToken != null) _deleteToken.interactable = token.CanRemove;
            if (_armorInput != null) _armorInput.interactable = token.CanControl;
            if (_armorToggle != null) _armorToggle.interactable = token.CanControl;
            _removedSubscription = token.Removed.Subscribe(_ => CloseRemovedToken());
            _takeDamage.interactable = token.CanControl && token.Combat != null;
            _takeHeal.interactable = token.CanControl && token.Combat != null;
            _combatSubscription = token.CombatChanged.Subscribe(UpdateCombat);
            UpdateCombat(token.Combat);
            _weaponView.Bind(token, equipment, powers);
        }

        private void CloseRemovedToken()
        {
            _combatSubscription?.Dispose();
            _combatSubscription = null;
            _removedSubscription?.Dispose();
            _removedSubscription = null;
            _selectedToken = null;
            if (_healthInputView != null) _healthInputView.Close();
            gameObject.SetActive(false);
        }

        private void UpdateCombat(CombatSnapshot snapshot)
        {
            if (snapshot == null) return;
            _takeDamage.interactable = _selectedToken != null && _selectedToken.CanControl;
            _takeHeal.interactable = _selectedToken != null && _selectedToken.CanControl;
            _wounds.text = $"{snapshot.wounds}/{snapshot.maximumWounds}";
            var baseArmor = snapshot.coverSettingsVersion > 0 ? snapshot.baseArmor : snapshot.armor;
            _characterArmor.text = snapshot.coverEnabled ? $"{baseArmor} + {snapshot.coverValue}" : baseArmor.ToString();
            if (_armorInput != null && !_armorInput.isFocused)
                _armorInput.SetTextWithoutNotify(snapshot.coverValue.ToString());
            if (_armorToggle != null)
                _armorToggle.SetIsOnWithoutNotify(snapshot.coverEnabled);
        }

        private void OnDestroy()
        {
            _combatSubscription?.Dispose();
            _removedSubscription?.Dispose();
            _listSubscriptions.Dispose();
        }

        public void ShowCharacter(CharacterDto character, Sprite portrait)
        {
            ShowCommon(character.Name, "Средняя", character.Characteristics, portrait);
            _npcRes.SetActive(false);
            _playerFate.SetActive(true);
            _fateObject.SetActive(true);
            _playerFateAmount.text = character.FatePoints.ToString();
            _crit_wounds.text = (GetCharacteristic(character.Characteristics, "Выносливость") / 10).ToString();
            ShowSkillsAndTalents(character.Characteristics, character.Skills, character.Specializations, character.Talents);
        }

        public void ShowNpc(NpcDto npc, Sprite portrait, int number)
        {
            var name = number > 0 ? $"{npc.Name} {number}" : npc.Name;
            if (!string.IsNullOrWhiteSpace(npc.Rank)) name += $" ({npc.Rank})";
            ShowCommon(name, npc.Speed, npc.Characteristics, portrait);
            _npcRes.SetActive(true);
            _playerFate.SetActive(false);
            _fateObject.SetActive(false);
            _npcResAmount.text = npc.Resolve.ToString();
            _crit_wounds.text = npc.CriticalWounds.ToString();
            ShowSkillsAndTalents(npc.Characteristics, npc.Skills, npc.Specializations, npc.Talents);
        }

        private void ShowSkillsAndTalents(List<Characteristic> characteristics, List<SkillData> skills, List<SpecializationData> specializations, List<TalentData> talents)
        {
            _listSubscriptions.Dispose();
            _listSubscriptions = new CompositeDisposable();
            foreach (var row in _generatedRows)
                if (row != null) Destroy(row);
            _generatedRows.Clear();

            if (_skillContent == null || _skillViewprefab == null || _talentContent == null || _talentPrefab == null)
            {
                Debug.LogError("[PlayerUIView] Skill or talent list references are not assigned.", this);
                return;
            }

            if (skills != null)
                foreach (var skill in skills)
                {
                    if (skill == null) continue;
                    var characteristic = characteristics?.Find(item => item != null && item.Name == skill.characteristic);
                    AddSkillRow(skill.name, characteristic == null ? null : (int?)(characteristic.Level + skill.level * 5));
                    if (specializations != null)
                        foreach (var specialization in specializations)
                            if (specialization != null && string.Equals(specialization.skill, skill.name, System.StringComparison.OrdinalIgnoreCase))
                                AddSkillRow(specialization.name, characteristic == null ? null : (int?)(characteristic.Level + skill.level * 5 + specialization.level * 5));
                }

            if (specializations != null)
                foreach (var specialization in specializations)
                    if (specialization != null && (skills == null || !skills.Exists(skill => skill != null && string.Equals(skill.name, specialization.skill, System.StringComparison.OrdinalIgnoreCase))))
                    {
                        Debug.LogWarning($"[PlayerUIView] Skill '{specialization.skill}' for specialization '{specialization.name}' was not found.", this);
                        AddSkillRow(specialization.name, null);
                    }

            if (talents != null)
                foreach (var talent in talents)
                {
                    if (talent == null) continue;
                    var row = Instantiate(_talentPrefab, _talentContent);
                    var label = row.GetComponentInChildren<TMP_Text>(true);
                    if (label != null) label.text = talent.DisplayName;
                    else Debug.LogWarning($"[PlayerUIView] Talent button has no TMP text: {talent.name}", row);
                    row.gameObject.SetActive(true);
                    _generatedRows.Add(row.gameObject);
                    var selectedTalent = talent;
                    _listSubscriptions.Add(row.OnClickAsObservable().Subscribe(_ => _infoView.Show(selectedTalent.description)));
                }
        }

        private void AddSkillRow(string name, int? value)
        {
            var row = Instantiate(_skillViewprefab, _skillContent);
            row.SetSkill(name, value);
            row.gameObject.SetActive(true);
            _generatedRows.Add(row.gameObject);
            _listSubscriptions.Add(row.Clicked.Subscribe(_ =>
            {
                if (value.HasValue)
                    _inputD100View.Show(value.Value, GetCheckModifier());
                else
                    Debug.LogWarning($"[PlayerUIView] Cannot roll '{name}': skill value is unavailable.", this);
            }));
        }

        private CheckModifier GetCheckModifier()
        {
            return _checkModifierDropdown != null && _checkModifierDropdown.value >= 0 && _checkModifierDropdown.value <= 2
                ? (CheckModifier)_checkModifierDropdown.value
                : CheckModifier.None;
        }

        private void ShowCommon(string name, string speed, List<Characteristic> characteristics, Sprite portrait)
        {
            _nameCharacter.text = name;
            _speedCharacter.text = speed;
            _portraitCharacter.sprite = portrait;
            for (var i = 0; i < CharacteristicNames.Length; i++)
            {
                var characteristic = characteristics?.Find(item => item != null && item.Name == CharacteristicNames[i]);
                _characteristicValues[i] = characteristic?.Level;
                var value = characteristic?.Level ?? 0;
                if (_characteristicButtons != null && i < _characteristicButtons.Length && _characteristicButtons[i] != null)
                    _characteristicButtons[i].interactable = characteristic != null;
                if (i < _characteristicsTens.Length && _characteristicsTens[i] != null)
                {
                    _characteristicsTens[i].richText = true;
                    _characteristicsTens[i].text = $"<color=#F2D95E><size=120%>{value / 10}</size></color><color=#C59E62>{value % 10}</color>";
                }
            }
            var wounds = GetCharacteristic(characteristics, "Сила") / 10
                + GetCharacteristic(characteristics, "Сила воли") / 10
                + GetCharacteristic(characteristics, "Выносливость") / 10 * 2;
            _wounds.text = wounds.ToString();
            gameObject.SetActive(true);
        }

        private static int GetCharacteristic(List<Characteristic> characteristics, string name)
        {
            if (characteristics != null)
                foreach (var characteristic in characteristics)
                    if (characteristic != null && characteristic.Name == name)
                        return characteristic.Level;
            return 0;
        }

    }
}
