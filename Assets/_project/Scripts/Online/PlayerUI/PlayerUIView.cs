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
        [Header("Характеристики")]
        [SerializeField] private TextMeshProUGUI[] _characteristicsTens;
        [SerializeField] private TextMeshProUGUI[] _characteristicsUnits;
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
        private PlayingToken _selectedToken;
        private CompositeDisposable _listSubscriptions = new();
        private readonly List<GameObject> _generatedRows = new();

        private void Awake()
        {
            _takeDamage.OnClickAsObservable().Subscribe(_ => OpenHealthInput(true)).AddTo(this);
            _takeHeal.OnClickAsObservable().Subscribe(_ => OpenHealthInput(false)).AddTo(this);
            _healthInputView.Submitted.Subscribe(SubmitHealthInput).AddTo(this);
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

        public void BindToken(PlayingToken token, List<EquipmentData> equipment, List<PsyData> powers)
        {
            _combatSubscription?.Dispose();
            _healthInputView.Close();
            _selectedToken = token;
            _takeDamage.interactable = token.CanControl && token.Combat != null;
            _takeHeal.interactable = token.CanControl && token.Combat != null;
            _combatSubscription = token.CombatChanged.Subscribe(UpdateCombat);
            UpdateCombat(token.Combat);
            _weaponView.Bind(token, equipment, powers);
        }

        private void UpdateCombat(CombatSnapshot snapshot)
        {
            if (snapshot == null) return;
            _takeDamage.interactable = _selectedToken != null && _selectedToken.CanControl;
            _takeHeal.interactable = _selectedToken != null && _selectedToken.CanControl;
            _wounds.text = $"{snapshot.wounds}/{snapshot.maximumWounds}";
            _characterArmor.text = snapshot.armor.ToString();
        }

        private void OnDestroy()
        {
            _combatSubscription?.Dispose();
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

        public void ShowNpc(NpcDto npc, Sprite portrait)
        {
            ShowCommon(npc.Name, npc.Speed, npc.Characteristics, portrait);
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
            _listSubscriptions.Add(row.Clicked.Subscribe(_ => _inputD100View.Show()));
        }

        private void ShowCommon(string name, string speed, List<Characteristic> characteristics, Sprite portrait)
        {
            _nameCharacter.text = name;
            _speedCharacter.text = speed;
            _portraitCharacter.sprite = portrait;
            for (var i = 0; i < CharacteristicNames.Length; i++)
            {
                var value = GetCharacteristic(characteristics, CharacteristicNames[i]);
                if (i < _characteristicsTens.Length && _characteristicsTens[i] != null)
                    _characteristicsTens[i].text = (value / 10).ToString();
                if (i < _characteristicsUnits.Length && _characteristicsUnits[i] != null)
                    _characteristicsUnits[i].text = (value % 10).ToString();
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
