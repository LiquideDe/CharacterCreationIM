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
        [SerializeField] private ConditionItemView _conditionPrefab;
        [SerializeField] private Button _addConditionButton;
        [SerializeField] private ConditionIconCatalog _conditionIcons;
        [SerializeField] private GameObject _conditionSelectionPanel;
        [SerializeField] private Transform _conditionSelectionContent;
        [SerializeField] private Button _closeConditionSelection;

        [Header("Поле ввода")]
        [SerializeField] private PlayerUIInputD100View _inputD100View;
        [SerializeField] private PlayerUIInfoView _infoView;
        [SerializeField] private PlayerUIInputView _healthInputView;
        [SerializeField] private PlayerUIInputView _healInputView;

        private static readonly string[] CharacteristicNames =
        {
            "Ближний бой", "Дальний бой", "Сила", "Выносливость", "Ловкость",
            "Интеллект", "Восприятие", "Сила воли", "Товарищество"
        };
        private System.IDisposable _combatSubscription;
        private System.IDisposable _removedSubscription;
        private PlayingToken _selectedToken;
        private PlayingToken _rollToken;
        private string _rollDescription;
        private string _rollContext;
        private CompositeDisposable _listSubscriptions = new();
        private readonly List<GameObject> _generatedRows = new();
        private readonly List<GameObject> _conditionRows = new();
        private readonly List<GameObject> _conditionChoices = new();
        private CompositeDisposable _conditionSubscriptions = new();
        private CompositeDisposable _choiceSubscriptions = new();
        private readonly int?[] _characteristicValues = new int?[CharacteristicNames.Length];

        private void Awake()
        {
            if (_conditionPrefab != null && _conditionPrefab.gameObject.scene.IsValid()) _conditionPrefab.gameObject.SetActive(false);
            if (_conditionSelectionPanel != null) _conditionSelectionPanel.SetActive(false);
            SubscribeCharacteristicButtons();
            _takeDamage.OnClickAsObservable().Subscribe(_ => OpenHealthInput(true)).AddTo(this);
            _takeHeal.OnClickAsObservable().Subscribe(_ => OpenHealthInput(false)).AddTo(this);
            if (_deleteToken != null)
                _deleteToken.OnClickAsObservable().Subscribe(_ => _selectedToken?.RequestRemoval()).AddTo(this);
            if (_healthInputView != null)
                _healthInputView.Submitted.Subscribe(SubmitHealthInput).AddTo(this);
            if (_healInputView != null && _healInputView != _healthInputView)
                _healInputView.Submitted.Subscribe(SubmitHealthInput).AddTo(this);
            _inputD100View.ResultRolled.Subscribe(ReportRoll).AddTo(this);
            if (_armorInput != null)
                _armorInput.onValueChanged.AsObservable().Subscribe(_ => SubmitCoverSettings()).AddTo(this);
            if (_armorToggle != null)
                _armorToggle.OnValueChangedAsObservable().Subscribe(_ => SubmitCoverSettings()).AddTo(this);
            if (_addConditionButton != null)
                _addConditionButton.OnClickAsObservable().Subscribe(_ => OpenConditionSelection()).AddTo(this);
            if (_closeConditionSelection != null)
                _closeConditionSelection.OnClickAsObservable().Subscribe(_ => CloseConditionSelection()).AddTo(this);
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
                        ShowCheck(_selectedToken, $"делает проверку {CharacteristicNames[characteristicIndex]}", value.Value);
                }).AddTo(this);
            }
        }

        private void OpenHealthInput(bool isDamage)
        {
            if (_selectedToken == null || !_selectedToken.CanControl || _selectedToken.Combat == null) return;
            var inputView = isDamage ? _healthInputView : _healInputView;
            if (inputView == null)
            {
                Debug.LogWarning($"[PlayerUIView] Окно {(isDamage ? "урона" : "лечения")} не назначено.", this);
                return;
            }
            var otherView = isDamage ? _healInputView : _healthInputView;
            if (otherView != null && otherView != inputView) otherView.Close();
            inputView.Show(isDamage);
        }

        private void SubmitHealthInput(HealthInput input)
        {
            if (_selectedToken != null)
                _selectedToken.RequestHealthChange(input.IsDamage, input.Amount, input.IgnoreArmor, input.Penetration);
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
            CloseConditionSelection();
            if (_addConditionButton != null) _addConditionButton.interactable = token.CanRemove;
            if (_deleteToken != null) _deleteToken.interactable = token.CanRemove;
            if (_armorInput != null) _armorInput.interactable = token.CanControl;
            if (_armorToggle != null) _armorToggle.interactable = token.CanControl;
            _removedSubscription = token.Removed.Subscribe(_ => CloseRemovedToken());
            _takeDamage.interactable = token.CanControl && token.Combat != null;
            _takeHeal.interactable = token.CanControl && token.Combat != null;
            _combatSubscription = token.CombatChanged.Subscribe(UpdateCombat);
            UpdateCombat(token.Combat);
            _weaponView.Bind(token, equipment, powers, _inputD100View, this);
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
            if (snapshot.fateVersion > 0 && _playerFateAmount != null)
                _playerFateAmount.text = snapshot.fatePoints.ToString();
            if (snapshot.criticalWoundsVersion > 0)
                _crit_wounds.text = snapshot.criticalWounds.ToString();
            var baseArmor = snapshot.coverSettingsVersion > 0 ? snapshot.baseArmor : snapshot.armor;
            _characterArmor.text = snapshot.coverEnabled ? $"{baseArmor} + {snapshot.coverValue}" : baseArmor.ToString();
            if (_armorInput != null && !_armorInput.isFocused)
                _armorInput.SetTextWithoutNotify(snapshot.coverValue.ToString());
            if (_armorToggle != null)
                _armorToggle.SetIsOnWithoutNotify(snapshot.coverEnabled);
            ShowConditions(snapshot);
        }

        private void OnDestroy()
        {
            _combatSubscription?.Dispose();
            _removedSubscription?.Dispose();
            _listSubscriptions.Dispose();
            _conditionSubscriptions.Dispose();
            _choiceSubscriptions.Dispose();
        }

        private void ShowConditions(CombatSnapshot snapshot)
        {
            _conditionSubscriptions.Dispose();
            _conditionSubscriptions = new CompositeDisposable();
            foreach (var row in _conditionRows) if (row != null) Destroy(row);
            _conditionRows.Clear();
            if (_conditionsContent == null || _conditionPrefab == null || snapshot.conditions == null) return;
            foreach (var condition in snapshot.conditions)
            {
                if (condition == null) continue;
                var definition = ConditionCatalog.Find(condition.id);
                if (definition == null) continue;
                var row = Instantiate(_conditionPrefab, _conditionsContent);
                row.gameObject.SetActive(true);
                var name = ConditionCatalog.DisplayName(definition, condition.severity);
                if (condition.remainingTurns > 0) name += $" — осталось ходов: {condition.remainingTurns}";
                row.Setup(name, _conditionIcons != null ? _conditionIcons.Find(condition.id, condition.severity) : null, _selectedToken != null && _selectedToken.CanRemove);
                _conditionRows.Add(row.gameObject);
                var id = condition.id;
                _conditionSubscriptions.Add(row.InfoRequested.Subscribe(_ => ShowInfo(definition.description)));
                _conditionSubscriptions.Add(row.RemoveRequested.Subscribe(_ => _selectedToken?.RequestCondition(id, true)));
            }
        }

        private void OpenConditionSelection()
        {
            if (_selectedToken == null || !_selectedToken.CanRemove || _conditionSelectionPanel == null || _conditionSelectionContent == null || _conditionPrefab == null) return;
            CloseConditionSelection();
            foreach (var definition in ConditionCatalog.Definitions)
            {
                if (definition == null) continue;
                var item = Instantiate(_conditionPrefab, _conditionSelectionContent);
                item.gameObject.SetActive(true);
                item.SetupChoice(definition.name, _conditionIcons != null ? _conditionIcons.Find(definition.id, 1) : null);
                _conditionChoices.Add(item.gameObject);
                var id = definition.id;
                _choiceSubscriptions.Add(item.InfoRequested.Subscribe(_ => { _selectedToken?.RequestCondition(id, false); CloseConditionSelection(); }));
            }
            _conditionSelectionPanel.SetActive(true);
        }

        private void CloseConditionSelection()
        {
            _choiceSubscriptions.Dispose();
            _choiceSubscriptions = new CompositeDisposable();
            foreach (var item in _conditionChoices) if (item != null) Destroy(item);
            _conditionChoices.Clear();
            if (_conditionSelectionPanel != null) _conditionSelectionPanel.SetActive(false);
        }

        public void ShowCharacter(CharacterDto character, Sprite portrait)
        {
            ShowCommon(character.Name, "Средняя", character.Characteristics, portrait);
            _npcRes.SetActive(false);
            _playerFate.SetActive(true);
            _fateObject.SetActive(true);
            _playerFateAmount.text = character.FatePoints.ToString();
            _crit_wounds.text = (GetCharacteristic(character.Characteristics, "Выносливость") / 10).ToString();
            ShowSkillsAndTalents(character.Characteristics, character.Skills, character.Specializations, character.Talents, character.Equipments);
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
            ShowSkillsAndTalents(npc.Characteristics, npc.Skills, npc.Specializations, npc.Talents, npc.Equipments);
        }

        private void ShowSkillsAndTalents(List<Characteristic> characteristics, List<SkillData> skills, List<SpecializationData> specializations, List<TalentData> talents, List<EquipmentData> equipment)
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
                    var characteristic = characteristics?.Find(item => item != null && AttackCheckRules.CharacteristicNamesMatch(item.Name, skill.characteristic));
                    AddSkillRow(skill.name, characteristic == null ? null : (int?)(characteristic.Level + skill.level * 5), EquipmentCheckBonusResolver.GetSuccessBonus(equipment, skill.name, null));
                    if (specializations != null)
                        foreach (var specialization in specializations)
                            if (specialization != null && string.Equals(specialization.skill, skill.name, System.StringComparison.OrdinalIgnoreCase))
                                AddSkillRow(specialization.name, characteristic == null ? null : (int?)(characteristic.Level + skill.level * 5 + specialization.level * 5), EquipmentCheckBonusResolver.GetSuccessBonus(equipment, skill.name, specialization.name));
                }

            if (specializations != null)
                foreach (var specialization in specializations)
                    if (specialization != null && (skills == null || !skills.Exists(skill => skill != null && string.Equals(skill.name, specialization.skill, System.StringComparison.OrdinalIgnoreCase))))
                    {
                        Debug.LogWarning($"[PlayerUIView] Skill '{specialization.skill}' for specialization '{specialization.name}' was not found.", this);
                        AddSkillRow(specialization.name, null, 0);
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

        private void AddSkillRow(string name, int? value, int bonusSuccesses)
        {
            var row = Instantiate(_skillViewprefab, _skillContent);
            row.SetSkill(name, value);
            row.gameObject.SetActive(true);
            _generatedRows.Add(row.gameObject);
            _listSubscriptions.Add(row.Clicked.Subscribe(_ =>
            {
                if (value.HasValue)
                    ShowCheck(_selectedToken, $"делает проверку {name}", value.Value, bonusSuccesses: bonusSuccesses);
                else
                    Debug.LogWarning($"[PlayerUIView] Cannot roll '{name}': skill value is unavailable.", this);
            }));
        }

        public void ShowCheck(PlayingToken token, string description, int target, int targetModifier = 0, int bonusSuccesses = 0, string contextId = null)
        {
            _rollToken = token;
            _rollDescription = description;
            _rollContext = contextId;
            _inputD100View.Show(target, targetModifier, bonusSuccesses, contextId);
        }

        private void ReportRoll(CheckRollResult result)
        {
            if (_rollToken == null || result.ContextId != _rollContext) return;
            _rollToken.RequestLogCheck(_rollDescription, result.Roll, result.EffectiveTarget, result.Passed, result.Degrees);
            _rollToken = null;
        }

        public void ShowInfo(string message)
        {
            if (_infoView != null) _infoView.Show(message);
            else Debug.LogWarning($"[PlayerUIView] {message}", this);
        }

        private void ShowCommon(string name, string speed, List<Characteristic> characteristics, Sprite portrait)
        {
            _nameCharacter.text = name;
            _speedCharacter.text = speed;
            _portraitCharacter.sprite = portrait;
            for (var i = 0; i < CharacteristicNames.Length; i++)
            {
                var characteristic = characteristics?.Find(item => item != null && AttackCheckRules.CharacteristicNamesMatch(item.Name, CharacteristicNames[i]));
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
                    if (characteristic != null && AttackCheckRules.CharacteristicNamesMatch(characteristic.Name, name))
                        return characteristic.Level;
            return 0;
        }

    }
}
