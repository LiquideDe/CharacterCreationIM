using R3;
using System;
using System.Collections.Generic;
using UnityEngine;
using Zenject;

namespace CharacterCreation
{
    public class TalentUpgradePresenter : ICharacterPresenter
    {
        private readonly Subject<Character> _nextClicked = new();
        private readonly Subject<Character> _prevClicked = new();
        public Observable<Character> NextClicked => _nextClicked;
        public Observable<Character> PrevClicked => _prevClicked;
        private readonly AudioManager _audioManager;
        private TalentUpgradeView _view;
        private readonly CompositeDisposable _cd = new CompositeDisposable();
        private Character _character;
        [Inject] private TalentCreator _talentCreator;
        [Inject] private PsycanaCreator _psyCreator;
        [Inject] private SkillCreator _skillCreator;
        [Inject] private AugmeticsCreator _augmeticsCreator;
        private List<TalentDecorator> _talents = new List<TalentDecorator>();
        private TalentDecorator _currentTalent;
        private bool _lastToggle;
        private bool _isFreeEdit;
        private bool _isCharacterCreation;
        private readonly UpgradeItemsListPresenter _upgradeItemsListPresenter;

        public TalentUpgradePresenter(AudioManager audioManager, TalentUpgradeView view, UpgradeItemsListPresenter upgradeItemsListPresenter)
        {
            _audioManager = audioManager;
            _view = view;
            _upgradeItemsListPresenter = upgradeItemsListPresenter;
        }

        public void SetCharacter(Character character)
        {
            _character = character;
            SyncCreationPsykerRank();
            try
            {
                SetTalents();
                Debug.Log("[TalentUpgradePresenter] SetTalents OK");
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                return;
            }

            try
            {
                SetListToView(true);
                Debug.Log("[TalentUpgradePresenter] SetListToView OK");
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                return;
            }

            try
            {
                _view.SetExperience(_character.Experience.Value.experiencePoints);
                Debug.Log("[TalentUpgradePresenter] SetExperience OK");
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                return;
            }

            _character.SyncPsyDisciplineAccessFromSpecializations();
            EnsurePsyDisciplineAccessPrompt();
            UpdateHatredButton();
            UpdateTalentedButton();
        }

        public void SetFreeEdit(bool isFreeEdit)
        {
            _isFreeEdit = isFreeEdit;
        }

        public void SetCharacterCreation(bool isCharacterCreation)
        {
            _isCharacterCreation = isCharacterCreation;
        }

        public void Initialize()
        {
            Debug.Log("[TalentUpgradePresenter] Initialize");
            _upgradeItemsListPresenter.UpgradeCancelled += RefreshTalents;
            _view.OnButtonBuyClick.Subscribe(_ => { BuyTalent(); }).AddTo(_cd);
            _view.OnButtonNextClick.Subscribe(_ => { Debug.Log("[TalentUpgradePresenter] Next button click"); _audioManager.PlayConfirm(); GoNext(); }).AddTo(_cd);
            _view.OnButtonPrevClick.Subscribe(_ => { _audioManager.PlayClick(); GoPrev(); }).AddTo(_cd);
            _view.ShowTalentClicked.Subscribe(name => { _audioManager.PlayClick(); ShowTalent(name); }).AddTo(_cd);
            _view.ToggleShowAvailableClicked.Subscribe(avalaible => 
            { 
                _audioManager.PlayClick(); 
                SetListToView(avalaible); 
                _lastToggle = avalaible; 
            }).AddTo(_cd);
            _view.DisciplineChosen.Subscribe(name => { AddPsyDisciplineAccess(name); }).AddTo(_cd);
        }

        private void GoNext()
        {
            Debug.Log($" GoNext emit. HasObservers? {_nextClicked}");
            _view.HideAndDestroyToLeft(() => _nextClicked.OnNext(_character));
        }

        private void GoPrev()
        {
            _prevClicked.OnNext(_character);
            _view.HideAndDestroyToRight();                       
        }

        private void BuyTalent()
        {
            if (string.Equals(_currentTalent.TalentData.name, "Верующий", StringComparison.OrdinalIgnoreCase))
            {
                var variants = GetAvailableFaiths();
                var names = new List<string>();
                foreach (var variant in variants)
                    names.Add(GetFaithName(variant.name));
                _view.ShowFaithChoice(names, selected =>
                {
                    foreach (var variant in variants)
                        if (string.Equals(GetFaithName(variant.name), selected, StringComparison.OrdinalIgnoreCase))
                        { BuyHatred(variant, null); break; }
                });
                return;
            }
            if (string.Equals(_currentTalent.TalentData.name, "Одарённый", StringComparison.OrdinalIgnoreCase))
            {
                var source = _currentTalent.TalentData;
                _view.ShowTalentedChoice(GetTalentedSkills(_isFreeEdit), target => BuyHatred(source, target));
                return;
            }
            if (string.Equals(_currentTalent.TalentData.name, "Ненависть", StringComparison.OrdinalIgnoreCase))
            {
                var source = _currentTalent.TalentData;
                _view.ShowHatredChoice(target => BuyHatred(source, target));
                return;
            }
            bool isEpsilon = string.Equals(_currentTalent.TalentData.name, "Психический ранг Эпсилон", StringComparison.OrdinalIgnoreCase);
            bool isDelta = string.Equals(_currentTalent.TalentData.name, "Психический ранг Дельта", StringComparison.OrdinalIgnoreCase);
            bool isGamma = string.Equals(_currentTalent.TalentData.name, "Психический ранг Гамма", StringComparison.OrdinalIgnoreCase);
            bool isBeta = string.Equals(_currentTalent.TalentData.name, "Психический ранг Бета", StringComparison.OrdinalIgnoreCase);
            bool isAlpha = string.Equals(_currentTalent.TalentData.name, "Психический ранг Альфа", StringComparison.OrdinalIgnoreCase);
            int cost = _isFreeEdit ? 0 : (isAlpha ? 1000 : isBeta ? 600 : isGamma ? 500 : isDelta ? 400 : isEpsilon ? 250 : 100);
            IGameCommand cmd = new UpgradeTalentCommand(_character, _currentTalent.TalentData, cost);
            if (isEpsilon)
                cmd = new UpgradePsykerRankCommand(_character, _currentTalent.TalentData, "Психический ранг Дзета", cost);
            if (isDelta)
                cmd = new UpgradePsykerRankCommand(_character, _currentTalent.TalentData, "Психический ранг Эпсилон", cost);
            if (isGamma)
                cmd = new UpgradePsykerRankCommand(_character, _currentTalent.TalentData, "Психический ранг Дельта", cost);
            if (isBeta)
                cmd = new UpgradePsykerRankCommand(_character, _currentTalent.TalentData, "Психический ранг Гамма", cost);
            if (isAlpha)
                cmd = new UpgradePsykerRankCommand(_character, _currentTalent.TalentData, "Психический ранг Бета", cost);
            if (string.Compare(_currentTalent.TalentData.name, "Псайкер", true) == 0)
                cmd = new UpgradePsykerTalentCommand(_character, _currentTalent.TalentData, cost, _psyCreator.PsyPowerByName("Психический удар"));
            if (string.Compare(_currentTalent.TalentData.name, "Свой среди чужих", true) == 0)
                cmd = new UpgradeTalentWithCorruptionCommand(_character, _currentTalent.TalentData, cost, 2);

            var ok = cmd.Execute();
            if (!ok)
                _audioManager.PlayError();
            else
            {
                SyncCreationPsykerRank();
                _view.SetExperience(_character.Experience.Value.experiencePoints);
                _audioManager.PlayClick();
                SetTalents();
                SetListToView(_lastToggle);
                var talent = _currentTalent.TalentData;
                _upgradeItemsListPresenter.AddUpgrade($"Талант: {talent.name}", cost, cmd, RefreshTalents,
                    () => isAlpha
                        ? ((UpgradePsykerRankCommand)cmd).PreviousIsValid && GetTalentCount("Психический ранг Дзета") == 0 && GetTalentCount("Психический ранг Эпсилон") == 0 && GetTalentCount("Психический ранг Дельта") == 0 && GetTalentCount("Психический ранг Гамма") == 0 && (_isFreeEdit || (GetTalentCount("Псайкер") > 0 && CheckCharacteristic("Сила воли", 65)))
                        : isBeta
                        ? ((UpgradePsykerRankCommand)cmd).PreviousIsValid && GetTalentCount("Психический ранг Дзета") == 0 && GetTalentCount("Психический ранг Эпсилон") == 0 && GetTalentCount("Психический ранг Дельта") == 0 && (_isFreeEdit || (GetTalentCount("Псайкер") > 0 && CheckCharacteristic("Сила воли", 55)))
                        : isGamma
                        ? ((UpgradePsykerRankCommand)cmd).PreviousIsValid && GetTalentCount("Психический ранг Дзета") == 0 && GetTalentCount("Психический ранг Эпсилон") == 0 && (_isFreeEdit || (GetTalentCount("Псайкер") > 0 && CheckCharacteristic("Сила воли", 45)))
                        : isDelta
                        ? ((UpgradePsykerRankCommand)cmd).PreviousIsValid && GetTalentCount("Психический ранг Дзета") == 0 && (_isFreeEdit || (GetTalentCount("Псайкер") > 0 && CheckCharacteristic("Сила воли", 40)))
                        : _isFreeEdit || (isEpsilon ? GetTalentCount("Псайкер") > 0 && CheckCharacteristic("Сила воли", 35)
                        : IsTalentRequireDone(talent)));
                if (string.Compare(_currentTalent.TalentData.name, "Псайкер", true) == 0)
                    ShowChooseDiscipline();
            }
        }

        private void BuyHatred(TalentData source, string target)
        {
            var talent = new TalentData { name = source.name, description = source.description,
                requirements = source.requirements, isMultiple = source.isMultiple, maxMultiple = source.maxMultiple,
                uniqeText = source.uniqeText, character_creation_only = source.character_creation_only, chosenTarget = target };
            int cost = _isFreeEdit ? 0 : 100;
            var cmd = new UpgradeTalentCommand(_character, talent, cost);
            if (!cmd.Execute()) { _audioManager.PlayError(); return; }
            _audioManager.PlayClick();
            _upgradeItemsListPresenter.AddUpgrade($"Талант: {talent.DisplayName}", cost, cmd, RefreshTalents,
                () => _isFreeEdit || (IsTalentRequireDone(talent) &&
                    (!string.Equals(talent.name, "Одарённый", StringComparison.OrdinalIgnoreCase) || CheckSkill(talent.chosenTarget, 2))));
            RefreshTalents();
        }

        private void UpdateHatredButton()
        {
            TalentData missing = null;
            foreach (var talent in _character.Talents)
                if (string.Equals(talent.name, "Ненависть", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(talent.chosenTarget))
                { missing = talent; break; }
            _view.SetHatredMissing(missing != null, () => _view.ShowHatredChoice(target =>
            {
                int index = _character.Talents.IndexOf(missing);
                if (index < 0) return;
                _character.Talents[index] = new TalentData { name = missing.name, description = missing.description,
                    requirements = missing.requirements, isMultiple = missing.isMultiple, maxMultiple = missing.maxMultiple,
                    currentMultiple = missing.currentMultiple, uniqeText = missing.uniqeText,
                    character_creation_only = missing.character_creation_only, chosenTarget = target };
                RefreshTalents();
            }));
        }

        private List<string> GetTalentedSkills(bool includeAll)
        {
            var result = new List<string>();
            foreach (var skill in _skillCreator.Skills)
                if (includeAll || CheckSkill(skill.name, 2))
                    result.Add(skill.name);
            return result;
        }

        private void UpdateTalentedButton()
        {
            TalentData missing = null;
            foreach (var talent in _character.Talents)
                if (string.Equals(talent.name, "Одарённый", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(talent.chosenTarget))
                { missing = talent; break; }
            _view.SetTalentedMissing(missing != null, () => _view.ShowTalentedChoice(GetTalentedSkills(true), target =>
            {
                int index = _character.Talents.IndexOf(missing);
                if (index < 0) return;
                _character.Talents[index] = new TalentData { name = missing.name, description = missing.description,
                    requirements = missing.requirements, isMultiple = missing.isMultiple, maxMultiple = missing.maxMultiple,
                    currentMultiple = missing.currentMultiple, uniqeText = missing.uniqeText,
                    character_creation_only = missing.character_creation_only, chosenTarget = target };
                RefreshTalents();
            }));
        }

        private void RefreshTalents()
        {
            SyncCreationPsykerRank();
            if (_view == null)
                return;

            _view.SetExperience(_character.Experience.Value.experiencePoints);
            SetTalents();
            SetListToView(_lastToggle);
            EnsurePsyDisciplineAccessPrompt();
            UpdateHatredButton();
            UpdateTalentedButton();
        }

        public void Dispose()
        {
            Debug.LogAssertion("Dispose");
            _upgradeItemsListPresenter.UpgradeCancelled -= RefreshTalents;
            _cd.Dispose();
        }

        private void SetTalents()
        {
            _talents.Clear();
            foreach (var item in _talentCreator.Talents)
            {
                if (string.Equals(item.name, "Психический ранг Дзета", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (IsFaithVariant(item.name))
                    continue;
                if (item.character_creation_only && !_isCharacterCreation)
                    continue;

                if (IsCharacterHasNotTalent(item.name))
                {
                    TalentDecorator decorator = new TalentDecorator();
                    if (item.isMultiple)
                        decorator.TalentData = item;
                    else
                        decorator.TalentData = new TalentData() { 
                            name = item.name,
                            description = item.description,
                            character_creation_only = item.character_creation_only,
                            isMultiple = item.isMultiple,
                            maxMultiple = item.maxMultiple,
                            requirements = item.requirements,
                            uniqeText = item.uniqeText,                            
                        };
                    decorator.IsAvailable = string.Equals(item.name, "Верующий", StringComparison.OrdinalIgnoreCase)
                        ? GetAvailableFaiths().Count > 0
                        : (_isFreeEdit ? true : IsTalentRequireDone(item));
                    _talents.Add(decorator);
                }
            }
        }

        private void SyncCreationPsykerRank()
        {
            if (!_isCharacterCreation || _character == null) return;

            TalentData rank = null;
            foreach (var talent in _character.Talents)
                if (string.Equals(talent.name, "Психический ранг Дзета", StringComparison.OrdinalIgnoreCase))
                { rank = talent; break; }

            bool eligible = GetTalentCount("Псайкер") > 0 && CheckCharacteristic("Сила воли", 30);
            bool hasHigherRank = GetTalentCount("Психический ранг Эпсилон") > 0 || GetTalentCount("Психический ранг Дельта") > 0 || GetTalentCount("Психический ранг Гамма") > 0 || GetTalentCount("Психический ранг Бета") > 0 || GetTalentCount("Психический ранг Альфа") > 0;
            if (eligible && !hasHigherRank && rank == null)
            {
                var data = _talentCreator.TalentByName("Психический ранг Дзета");
                if (data != null) _character.Talents.Add(data);
                else Debug.LogError("Не найден талант «Психический ранг Дзета» для автоматической выдачи.");
            }
            else if (!eligible && rank != null)
                _character.Talents.Remove(rank);
        }

        private static bool IsFaithVariant(string name)
        {
            return string.Equals(name, "Набожность (Имперский культ)", StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrWhiteSpace(name) && name.StartsWith("Верующий (", StringComparison.OrdinalIgnoreCase) && name.EndsWith(")"));
        }

        private static string GetFaithName(string name)
        {
            if (string.Equals(name, "Набожность (Имперский культ)", StringComparison.OrdinalIgnoreCase))
                return "Имперский культ";
            return name.Substring("Верующий (".Length, name.Length - "Верующий (".Length - 1);
        }

        private List<TalentData> GetAvailableFaiths()
        {
            var available = new List<TalentData>();
            foreach (var variant in _talentCreator.Talents)
            {
                if (!IsFaithVariant(variant.name) || (!_isFreeEdit && !IsTalentRequireDone(variant))) continue;
                bool owned = false;
                foreach (var acquired in _character.Talents)
                    if (TalentMatches(acquired, variant.name)) { owned = true; break; }
                if (!owned) available.Add(variant);
            }
            return available;
        }

        private bool IsCharacterHasNotTalent(string name)
        {
            int count = 0;
            TalentData data = null;
            foreach (var item in _character.Talents)
            {
                if (string.Compare(item.name, name, true) == 0)
                {
                    count++;
                    if (data == null)
                        data = item;
                }
            }

            if (string.Compare(name, "Псайкер", true) == 0)
            {
                int wpBonus = GetCharacteristicBonus("Сила воли");
                return count < wpBonus;
            }

            if (count == 0) return true;
            if (data == null) return false;

            if (!data.isMultiple) return false;

            // maxMultiple == 0 считаем "без лимита"
            if (data.maxMultiple <= 0) return true;

            return count < data.maxMultiple;
        }

        private int GetCharacteristicBonus(string name)
        {
            foreach (var item in _character.Characteristics)
                if (string.Compare(name, item.Name, true) == 0)
                    return item.Level / 10;
            return 0;
        }

        private void ShowChooseDiscipline()
        {
            var disciplines = new List<string>();
            foreach (var spec in _skillCreator.Specializations)
            {
                if (string.Compare(spec.skill, "Психическое мастерство", true) != 0)
                    continue;
                if (_character.HasPsyDisciplineAccess(spec.name))
                    continue;
                disciplines.Add(spec.name);
            }

            if (disciplines.Count == 0)
                return;

            _view.ShowChooseDiscipline(disciplines);
        }

        private void AddPsyDisciplineAccess(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return;

            var cmd = new AddPsyDisciplineAccessCommand(_character, name);
            var ok = cmd.Execute();
            if (!ok)
                _audioManager.PlayError();
            else
            {
                _audioManager.PlayClick();
                _upgradeItemsListPresenter.AddUpgrade($"Дисциплина псайкера: {name}", 0, cmd, EnsurePsyDisciplineAccessPrompt);
            }

            EnsurePsyDisciplineAccessPrompt();
        }

        private void EnsurePsyDisciplineAccessPrompt()
        {
            int psykerCount = GetTalentCount("Псайкер");
            int accessCount = _character.PsyDisciplineAccess.Count;
            if (psykerCount <= 0)
                return;
            if (accessCount >= psykerCount)
                return;
            ShowChooseDiscipline();
        }

        private int GetTalentCount(string name)
        {
            int count = 0;
            foreach (var item in _character.Talents)
                if (string.Compare(item.name, name, true) == 0)
                    count++;
            return count;
        }

        private bool IsTalentRequireDone(TalentData talent)
        {
            bool answer = true;
            if (talent.requirements == null)
                return true;

            foreach (var item in talent.requirements)            
                answer &= CheckRequirement(item);            

            return answer;
        }

        private bool CheckRequirement(TalentRequirement requirement)
        {
            if (requirement == null) return true;
            switch (requirement.type)
            {
                case "specialization_improvement":
                    return CheckSpecialization(requirement.specialization, requirement.amount);

                case "skill_improvement":
                    return LogRequirementResult(
                        requirement.type,
                        requirement.skill,
                        requirement.amount,
                        CheckSkill(requirement.skill, requirement.amount));

                case "attribute_min":
                    return CheckCharacteristic(requirement.attribute, requirement.value);

                case "attribute_max":
                    foreach (var characteristic in _character.Characteristics)
                        if (string.Equals(characteristic.Name, requirement.attribute, StringComparison.OrdinalIgnoreCase))
                            return characteristic.Level <= requirement.value;
                    return false;

                case "any_faction_influence_min":
                    foreach (var influence in _character.Influence)
                        if (!string.IsNullOrWhiteSpace(influence.Key) && influence.Value >= requirement.value)
                            return true;
                    return false;

                case "faction_or_influence":
                    if (string.Equals(_character.Faction.Value?.Trim(), requirement.attribute?.Trim(), StringComparison.OrdinalIgnoreCase))
                        return !string.IsNullOrWhiteSpace(requirement.attribute);
                    foreach (var influence in _character.Influence)
                        if (!string.IsNullOrWhiteSpace(requirement.attribute) &&
                            string.Equals(influence.Key?.Trim(), requirement.attribute.Trim(), StringComparison.OrdinalIgnoreCase) &&
                            influence.Value >= requirement.value)
                            return true;
                    return false;

                case "faction_required":
                    return !string.IsNullOrWhiteSpace(requirement.attribute) &&
                        string.Equals(_character.Faction.Value?.Trim(), requirement.attribute.Trim(), StringComparison.OrdinalIgnoreCase);

                case "faction_influence_or_specialization":
                    return CheckRequirement(new TalentRequirement { type = "faction_or_influence", attribute = requirement.attribute, value = requirement.value }) ||
                        (!string.IsNullOrWhiteSpace(requirement.specialization) && CheckSpecialization(requirement.specialization, requirement.amount));

                case "cybernetic_limb":
                    foreach (var augmetic in _character.Augmetics)
                    {
                        if (augmetic == null) continue;
                        if (augmetic.cyberneticLimb) return true;
                        if (!string.IsNullOrWhiteSpace(augmetic.name) &&
                            _augmeticsCreator.TryGet(augmetic.name, out var catalogAugmetic) &&
                            catalogAugmetic is AugmeticData data && data.cyberneticLimb)
                            return true;
                    }
                    return false;

                case "requirement_any_augmetic":
                    if (requirement.augmetics == null) return false;
                    foreach (var augmetic in _character.Augmetics)
                        if (augmetic != null && !string.IsNullOrWhiteSpace(augmetic.name))
                            foreach (var name in requirement.augmetics)
                                if (!string.IsNullOrWhiteSpace(name) && string.Equals(augmetic.name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase))
                                    return true;
                    return false;


                case "no_improvement":
                    return NoSkill(requirement.skill);

                case "no_skill_or_specialization_improvement":
                    foreach (var skill in _character.Skills)
                        if (string.Equals(skill.name, requirement.skill, StringComparison.OrdinalIgnoreCase) && skill.level > 0)
                            return false;
                    foreach (var specialization in _character.Specializations)
                        if (string.Equals(specialization.skill, requirement.skill, StringComparison.OrdinalIgnoreCase) && specialization.level > 0)
                            return false;
                    return true;

                case "requirement_talent":
                    return IsTalents(requirement.talents);

                case "requirement_any_talent":
                    return IsAnyTalent(requirement.talents);

                case "requirement_any_specialization":
                    return IsAnySpecialization(requirement.specializations, requirement.amount);

                case "requirement_any_improvement":
                    return IsAnyImprovement(requirement.skills, requirement.specializations, requirement.amount);

                case "requirement_talent_or_specialization":
                    return (requirement.talents != null && IsAnyTalent(requirement.talents)) ||
                        (requirement.specializations != null && IsAnySpecialization(requirement.specializations, requirement.amount));

                case "multi_specialization_improvement":
                    return CheckMultiSpecialization(requirement.skill, requirement.amount, requirement.count);

                case "development_requirement_talent":
                    return CheckDevelopmentTalentRequirement(requirement.talents);

                case "exclusive_with":
                    return IsNoTalent(requirement.talents[0]);

                default:
                    throw new Exception($"Не нашли requirement.type {requirement.type}");
            }
        }

        private bool CheckSpecialization(string name, int level)
        {
            foreach (var item in _character.Specializations)            
                if(string.Compare(item.name, name, true) == 0)
                    if(item.level >= level)
                        return true;
            
            return false;
        }

        private bool CheckMultiSpecialization(string skill, int level, int count)
        {
            int met = 0;
            foreach (var item in _character.Specializations)
                if (string.Compare(item.skill, skill, true) == 0 && item.level >= level)
                    met++;

            return met >= count;
        }

        private static bool LogRequirementResult(string type, string subject, int requiredAmount, bool isMet)
        {
            var amountDescription = requiredAmount > 0 ? $", required level: {requiredAmount}" : string.Empty;
            Debug.Log($"[FIX:TalentRequirements] {type}, subject: {subject}{amountDescription}, met: {isMet}");
            return isMet;
        }

        private bool CheckDevelopmentTalentRequirement(List<string> talents)
        {
            bool isMet = _isCharacterCreation || IsTalents(talents);
            string requiredTalents = talents == null ? "<none>" : string.Join(", ", talents);
            Debug.Log($"[FIX:TalentRequirements] development_requirement_talent, talents: {requiredTalents}, character creation: {_isCharacterCreation}, met: {isMet}");
            return isMet;
        }

        private bool CheckSkill(string name, int level)
        {
            foreach (var item in _character.Skills)
                if (string.Compare(item.name, name, true) == 0)
                    if (item.level >= level)
                        return true;

            return false;
        }

        private bool CheckCharacteristic(string name, int level)
        {
            foreach (var item in _character.Characteristics)
            
                if(string.Compare(name, item.Name, true) == 0)
                    if(item.Level >= level)
                        return true;
            
            return false;
        }

        private bool NoSkill(string name)
        {
            foreach (var item in _character.Skills)            
                if (string.Compare(name, item.name, true) == 0)
                    return false;
            
            return true;
        }

        private bool IsTalents(List<string> talents)
        {
            if (talents == null)
                return true;

            int count = 0;
            foreach (var talent in talents)            
                foreach (var item in _character.Talents)
                {
                    if (TalentMatches(item, talent))
                    {
                        count++;
                        break;
                    }                        
                }
            
            if(count == talents.Count)
                return true;

            return false;
        }

        private bool IsAnyTalent(List<string> talents)
        {
            if (talents == null)
                return true;

            foreach (var talent in talents)
                foreach (var item in _character.Talents)
                    if (TalentMatches(item, talent))
                        return true;

            return false;
        }

        private static bool TalentMatches(TalentData item, string required)
        {
            if (string.Equals(required, "Верующий (X)", StringComparison.OrdinalIgnoreCase) &&
                IsFaithVariant(item.name))
                return true;
            if (string.Equals(item.name, "Набожность (Имперский культ)", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(required, "Верующий (Имперский культ)", StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(item.name, "Верующий (Имперский культ)", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(required, "Набожность (Имперский культ)", StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(item.name, required, StringComparison.OrdinalIgnoreCase)) return true;
            return (string.Equals(item.name, "Ненависть", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(item.name, "Одарённый", StringComparison.OrdinalIgnoreCase)) &&
                !string.IsNullOrWhiteSpace(item.chosenTarget) &&
                string.Equals($"{item.name} ({item.chosenTarget.Trim()})", required, StringComparison.OrdinalIgnoreCase);
        }

        private bool IsAnySpecialization(List<string> specializations, int level)
        {
            if (specializations == null)
                return true;

            foreach (var specialization in specializations)
                if (CheckSpecialization(specialization, level))
                    return true;

            return false;
        }

        private bool IsAnyImprovement(List<string> skills, List<string> specializations, int level)
        {
            if (skills != null)
                foreach (var skill in skills)
                    if (CheckSkill(skill, level))
                        return true;

            if (specializations != null)
                foreach (var specialization in specializations)
                    if (CheckSpecialization(specialization, level))
                        return true;

            return false;
        }

        private bool IsNoTalent(string name)
        {
            foreach (var item in _character.Talents)           
                if(string.Compare(name, item.name, true) == 0)
                    return false;
            
            return true;
        }

        private void SetListToView(bool showOnlyAvailable)
        {
            List<string> strings = new List<string>();
            foreach (var item in _talents)  
                if(!showOnlyAvailable)
                    strings.Add(item.TalentData.name);
                else if(item.IsAvailable)
                    strings.Add(item.TalentData.name);

            _view.SetTalents(strings);
        }

        private void ShowTalent(string name)
        {
            foreach (var item in _talents)            
                if(string.Compare(name, item.TalentData.name, true) == 0)
                    _currentTalent = item;
            
            _view.ShowTalent(_currentTalent.TalentData, _currentTalent.IsAvailable);
        }
    }

    public class TalentDecorator
    {
        public TalentData TalentData { get; set; }
        public bool IsAvailable {  get; set; }
    }

    public sealed class UpgradePsykerRankCommand : IGameCommand
    {
        private readonly Character _character;
        private readonly TalentData _epsilon;
        private readonly int _cost;
        private readonly string _previousName;
        private TalentData _previous;
        private bool _applied;
        public bool PreviousIsValid => _previous != null && !_previous.rankUpgradeUndone;

        public UpgradePsykerRankCommand(Character character, TalentData epsilon, string previousName, int cost)
        {
            _character = character;
            _epsilon = epsilon;
            _previousName = previousName;
            _cost = cost;
        }

        public bool Execute()
        {
            if (_applied || _character.Experience.Value.experiencePoints < _cost) return false;
            foreach (var talent in _character.Talents)
            {
                if (string.Equals(talent.name, _epsilon.name, StringComparison.OrdinalIgnoreCase)) return false;
                if (string.Equals(talent.name, _previousName, StringComparison.OrdinalIgnoreCase)) _previous = talent;
            }
            if (_previous == null) return false;
            _character.Experience.Value.experiencePoints -= _cost;
            _character.Experience.Value.experienceSpent += _cost;
            _character.Talents.Remove(_previous);
            _epsilon.rankUpgradeUndone = false;
            _character.Talents.Add(_epsilon);
            _applied = true;
            return true;
        }

        public void Undo()
        {
            if (!_applied) return;
            _character.Talents.Remove(_epsilon);
            _epsilon.rankUpgradeUndone = true;
            bool hasZeta = false;
            bool hasEpsilon = false;
            bool hasDelta = false;
            bool hasGamma = false;
            foreach (var talent in _character.Talents)
            {
                if (string.Equals(talent.name, "Психический ранг Дзета", StringComparison.OrdinalIgnoreCase)) hasZeta = true;
                if (string.Equals(talent.name, "Психический ранг Эпсилон", StringComparison.OrdinalIgnoreCase)) hasEpsilon = true;
                if (string.Equals(talent.name, "Психический ранг Дельта", StringComparison.OrdinalIgnoreCase)) hasDelta = true;
                if (string.Equals(talent.name, "Психический ранг Гамма", StringComparison.OrdinalIgnoreCase)) hasGamma = true;
            }
            bool restoringZeta = string.Equals(_previousName, "Психический ранг Дзета", StringComparison.OrdinalIgnoreCase);
            bool restoringEpsilon = string.Equals(_previousName, "Психический ранг Эпсилон", StringComparison.OrdinalIgnoreCase);
            bool restoringDelta = string.Equals(_previousName, "Психический ранг Дельта", StringComparison.OrdinalIgnoreCase);
            bool restoringGamma = string.Equals(_previousName, "Психический ранг Гамма", StringComparison.OrdinalIgnoreCase);
            if (!_previous.rankUpgradeUndone && (restoringZeta || (!hasZeta && (restoringEpsilon || (!hasEpsilon && (restoringDelta || (!hasDelta && (restoringGamma || !hasGamma))))))))
                _character.Talents.Add(_previous);
            _character.Experience.Value.experiencePoints += _cost;
            _character.Experience.Value.experienceSpent -= _cost;
            _applied = false;
        }
    }

    public sealed class UpgradeTalentCommand : IGameCommand
    {
        private readonly Character _character;
        private readonly TalentData _talent; 
        private readonly int _xpCost;
        private bool _applied;

        public UpgradeTalentCommand(Character player, TalentData ch, int xpCost)
        {
            _character = player;
            _talent = ch;
            _xpCost = xpCost;
        }

        public bool Execute()
        {
            if (_character.Experience.Value.experiencePoints < _xpCost) return false;

            _character.Experience.Value.experiencePoints -= _xpCost;
            _character.Experience.Value.experienceSpent += _xpCost;
            _character.Talents.Add(_talent);

            _applied = true;
            return true;
        }

        public void Undo()
        {
            if (!_applied) return;
            _character.Talents.Remove(_talent);
            _character.Experience.Value.experiencePoints += _xpCost;
            _character.Experience.Value.experienceSpent -= _xpCost;
            _applied = false;
        }
    }

    public sealed class UpgradePsykerTalentCommand : IGameCommand
    {
        private readonly Character _character;
        private readonly TalentData _talent;
        private readonly int _xpCost;
        private readonly PsyData _psychicStrike;
        private bool _applied;

        public UpgradePsykerTalentCommand(Character player, TalentData ch, int xpCost, PsyData psychicStrike)
        {
            _character = player;
            _talent = ch;
            _xpCost = xpCost;
            _psychicStrike = psychicStrike;
        }

        public bool Execute()
        {
            if (_character.Experience.Value.experiencePoints < _xpCost) return false;

            _character.Experience.Value.experiencePoints -= _xpCost;
            _character.Experience.Value.experienceSpent += _xpCost;
            _character.Talents.Add(_talent);
            _character.EnsurePsychicStrike(_psychicStrike);
            _character.FreeSmallPsyPower.Value += 1;
            _character.FreePsyPower.Value += 1;

            _applied = true;
            return true;
        }

        public void Undo()
        {
            if (!_applied) return;
            _character.Talents.Remove(_talent);
            _character.RemovePsychicStrikeIfNoPsyker();
            _character.Experience.Value.experiencePoints += _xpCost;
            _character.Experience.Value.experienceSpent -= _xpCost;
            _character.FreeSmallPsyPower.Value -= 1;
            _character.FreePsyPower.Value -= 1;
            _applied = false;
        }
    }

    public sealed class UpgradeTalentWithCorruptionCommand : IGameCommand
    {
        private readonly Character _character;
        private readonly TalentData _talent;
        private readonly int _xpCost;
        private readonly int _corruption;
        private bool _applied;

        public UpgradeTalentWithCorruptionCommand(Character player, TalentData ch, int xpCost, int corruption)
        {
            _character = player;
            _talent = ch;
            _xpCost = xpCost;
            _corruption = corruption;
        }

        public bool Execute()
        {
            if (_character.Experience.Value.experiencePoints < _xpCost) return false;

            _character.Experience.Value.experiencePoints -= _xpCost;
            _character.Experience.Value.experienceSpent += _xpCost;
            _character.Talents.Add(_talent);
            _character.CorruptionPoints.Value += _corruption;

            _applied = true;
            return true;
        }

        public void Undo()
        {
            if (!_applied) return;
            _character.Talents.Remove(_talent);
            _character.Experience.Value.experiencePoints += _xpCost;
            _character.Experience.Value.experienceSpent -= _xpCost;
            _character.CorruptionPoints.Value -= _corruption;
            _applied = false;
        }
    }

    public sealed class AddPsyDisciplineAccessCommand : IGameCommand
    {
        private readonly Character _character;
        private readonly string _disciplineName;
        private bool _added;

        public AddPsyDisciplineAccessCommand(Character player, string disciplineName)
        {
            _character = player;
            _disciplineName = disciplineName;
        }

        public bool Execute()
        {
            foreach (var item in _character.PsyDisciplineAccess)
                if (string.Compare(item, _disciplineName, true) == 0)
                    return true;

            _character.PsyDisciplineAccess.Add(_disciplineName);
            _added = true;
            return true;
        }

        public void Undo()
        {
            if (!_added) return;
            _character.PsyDisciplineAccess.Remove(_disciplineName);
            _added = false;
        }
    }
}

