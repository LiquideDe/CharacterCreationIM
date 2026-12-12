using R3;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zenject;

namespace CharacterCreation
{
    public class UpgradePsyPresenter : ICharacterPresenter
    {
        private readonly Subject<Character> _nextClicked = new();
        private readonly Subject<Character> _prevClicked = new();
        public Observable<Character> NextClicked => _nextClicked;
        public Observable<Character> PrevClicked => _prevClicked;
        private readonly AudioManager _audioManager;
        private UpgradePsyView _view;
        private readonly CompositeDisposable _cd = new CompositeDisposable();
        private Character _character;
        private bool _isFreeEdit;
        [Inject] private PsycanaCreator _psyCreator;
        [Inject] private PatronEffects _patronEffects;
        private Patron _patron;
        private PsyData _currentPsy;
        private int _currentPsyIdSchool;
        private List<string> _schools = new List<string>() { "Биомантия", "Прорицание", "Пиромантия", "Телекинез", "Телепатия", "Нечестивая демонология", "Священная демонология", "Мороз Пустоты", "Хаос Неделимый", "Нургл", "Слаанеш", "Тзинч", "Возвышенные психосилы" };
        private List<List<PsyData>> _psyDatas = new List<List<PsyData>>();
        private readonly UpgradeItemsListPresenter _upgradeItemsListPresenter;

        public UpgradePsyPresenter(AudioManager audioManager, UpgradePsyView view, UpgradeItemsListPresenter upgradeItemsListPresenter)
        {
            _audioManager = audioManager;
            _view = view;
            _upgradeItemsListPresenter = upgradeItemsListPresenter;
        }

        public void Dispose()
        {
            _upgradeItemsListPresenter.UpgradeCancelled -= RefreshPsyPowers;
            _cd.Dispose();
        }

        public void Initialize()
        {
            _upgradeItemsListPresenter.UpgradeCancelled += RefreshPsyPowers;
            _view.OnButtonBuyClick.Subscribe(_ => { BuyPsyPower(); }).AddTo(_cd);
            _view.OnButtonNextClick.Subscribe(_ => { GoNext(); }).AddTo(_cd);
            _view.OnButtonPrevClick.Subscribe(_ => { GoPrev(); }).AddTo(_cd);
            _view.OnButtonNextSchoolClick.Subscribe(_ => { _audioManager.PlayClick(); NextSchool(); }).AddTo(_cd);
            _view.OnButtonPrevSchoolClick.Subscribe(_ => { _audioManager.PlayClick(); PrevSchool(); }).AddTo(_cd);
            _view.ShowPsyClicked.Subscribe(name => { _audioManager.PlayClick(); ShowPsy(name); }).AddTo(_cd);
        }

        public void SetFreeEdit(bool isFreeEdit)
        {
            _isFreeEdit = isFreeEdit;
        }

        private void GoNext()
        {
            _audioManager.PlayClick();
            _view.HideAndDestroyToLeft(() => _nextClicked.OnNext(_character));
        }

        private void GoPrev()
        {
            _audioManager.PlayClick();
            _prevClicked.OnNext(_character);
            _view.HideAndDestroyToRight();
        }

        private void BuyPsyPower()
        {
            if (_isFreeEdit)
            {
                var cmdFree = new FreeUpgradePsyPowerCommand(_character, _currentPsy);
                var okFree = cmdFree.Execute();
                if (!okFree)
                    _audioManager.PlayError();
                else
                {
                    _view.SetExperience(_character.Experience.Value.experiencePoints);
                    _audioManager.PlayClick();
                    _psyDatas[_currentPsyIdSchool].Remove(_currentPsy);
                    ConvertPsyToStringAndShow();
                    _upgradeItemsListPresenter.AddUpgrade($"Пси-сила: {_currentPsy.name}", 0, cmdFree, RefreshPsyPowers);
                }
                return;
            }

            int cost = _currentPsy.experienceCost > 0 ? _currentPsy.experienceCost : (_currentPsy.isLesser ? 60 : 100);
            int discount = _patronEffects.PsyPowerDiscount(_patron);
            cost = Math.Max(0, cost - discount);
            Debug.Log($"[PatronEffects] Психосила «{_currentPsy.name}»: скидка {discount}, итог {cost}.");

            var cmd = new UpgradePsyPowerCommand(_character, _currentPsy, cost);
            var ok = cmd.Execute();
            if (!ok)
                _audioManager.PlayError();
            else
            {
                _view.SetExperience(_character.Experience.Value.experiencePoints);
                _audioManager.PlayClick();
                _psyDatas[_currentPsyIdSchool].Remove(_currentPsy);
                ConvertPsyToStringAndShow();
                var purchased = _currentPsy;
                _upgradeItemsListPresenter.AddUpgrade($"Пси-сила: {purchased.name}", cost, cmd, RefreshPsyPowers,
                    () => string.IsNullOrWhiteSpace(purchased.requiredPower) || !IsCharacterHasNotPsyPower(purchased.requiredPower));
            }
        }

        private void RefreshPsyPowers()
        {
            if (_view == null)
                return;

            _view.SetExperience(_character.Experience.Value.experiencePoints);
            SetPsyPowers();
            ConvertPsyToStringAndShow();
        }

        private void ShowPsy(string name)
        {
            foreach (var item in _psyDatas[_currentPsyIdSchool])            
                if(string.Compare(item.name, name, true) == 0)
                {
                    _currentPsy = item;
                    _view.ShowPsy(item);
                    break;
                }                                
        }

        public void SetCharacter(Character character)
        {
            _character = character;
            _patron = _patronEffects.ResolvePatron(character);
            if (character.IsPsyker)
                character.EnsurePsychicStrike(_psyCreator.PsyPowerByName("Психический удар"));
            SetPsyPowers();
            _currentPsyIdSchool = 0;
            ConvertPsyToStringAndShow();
            _view.SetFree(character);
            _view.SetExperience(character.Experience.Value.experiencePoints);
            
        }

        private void SetPsyPowers()
        {
            _psyDatas.Clear();
            foreach (var school in _schools)
            {
                var powers = new List<PsyData>();
                _psyDatas.Add(powers);
                SetPsyInList(school, powers);
            }
        }

        private void SetPsyInList(string school, List<PsyData> psyDatas)
        {
            var list = _psyCreator.PsyPowers.Where(psy => string.Compare(psy.specialization, school, true) == 0);
            foreach (var psyData in list)
            {
                if (IsCharacterHasNotPsyPower(psyData.name) && (_isFreeEdit || IsCharacterHasSpecialization(school) || psyData.isLesser) &&
                    (_isFreeEdit || string.IsNullOrWhiteSpace(psyData.requiredPower) || !IsCharacterHasNotPsyPower(psyData.requiredPower)))
                {
                    psyDatas.Add(new PsyData()
                    {
                        description = psyData.description,
                        name = psyData.name,
                        warpCharge = psyData.warpCharge,
                        duration = psyData.duration,
                        isLesser = psyData.isLesser,
                        isObvious = psyData.isObvious,
                        range = psyData.range,
                        specialization = psyData.specialization,
                        target = psyData.target,
                        testDifficulty = psyData.testDifficulty,
                        rangeText = psyData.rangeText,
                        warpChargeText = psyData.warpChargeText,
                        alternativeNames = psyData.alternativeNames,
                        typeText = psyData.typeText,
                        corruptionOnPurchase = psyData.corruptionOnPurchase,
                        experienceCost = psyData.experienceCost,
                        requiredPower = psyData.requiredPower,
                        tables = psyData.tables,
                    });
                }
            }
        }

        private bool IsCharacterHasNotPsyPower(string name)
        {
            foreach (var item in _character.PsyPowers)
                if (string.Compare(name, item.name, true) == 0)
                    return false;

            return true;
        }
        
        private bool IsCharacterHasSpecialization(string name)
        {
            return _character.HasPsyDisciplineAccess(name);
        }

        private void NextSchool(int delta = 0)
        {
            
            _currentPsyIdSchool = (_currentPsyIdSchool + 1 + delta) % _psyDatas.Count;
            ConvertPsyToStringAndShow();
        }

        private void PrevSchool(int delta = 0)
        {

            _currentPsyIdSchool = (_currentPsyIdSchool - 1 + _psyDatas.Count) % _psyDatas.Count;
            ConvertPsyToStringAndShow();
        }

        private void ConvertPsyToStringAndShow()
        {
            var list = new List<string>();
            foreach (var item in _psyDatas[_currentPsyIdSchool])
                list.Add(item.name);

            _view.SetPsyPowers(list, _schools[_currentPsyIdSchool]);
        }
    }

    public sealed class UpgradePsyPowerCommand : IGameCommand
    {
        private readonly Character _character;
        private readonly PsyData _psy;
        private readonly int _xpCost;
        private bool _usedFreeSmallPoint;
        private bool _usedFreePoint;
        private bool _applied;

        public UpgradePsyPowerCommand(Character player, PsyData ch, int xpCost)
        {
            _character = player;
            _psy = ch;
            _xpCost = xpCost;
        }

        public bool Execute()
        {
            if (_applied) return false;
            if (!string.IsNullOrWhiteSpace(_psy.requiredPower) &&
                !_character.PsyPowers.Any(power => string.Equals(power.name, _psy.requiredPower, StringComparison.OrdinalIgnoreCase)))
                return false;
            bool enoughExp = _character.Experience.Value.experiencePoints >= _xpCost;
            bool freeLesser = false;
            bool freeBig = false;
            if(_psy.experienceCost <= 0 && _psy.isLesser && _character.FreeSmallPsyPower.Value > 0)
                freeLesser = true;

            if(_psy.experienceCost <= 0 && !_psy.isLesser && _character.FreePsyPower.Value > 0)
                freeBig = true;

            if (!enoughExp && !freeLesser && !freeBig) return false;

            if (freeLesser)
            {
                _usedFreeSmallPoint = true;
                _character.FreeSmallPsyPower.Value -= 1;
                _character.PsyPowers.Add(_psy);
            }
            else if (freeBig)
            {
                _usedFreePoint = true;
                _character.FreePsyPower.Value -= 1;
                _character.PsyPowers.Add(_psy);
            }
            else
            {
                _character.Experience.Value.experiencePoints -= _xpCost;
                _character.Experience.Value.experienceSpent += _xpCost;
                _character.PsyPowers.Add(_psy);
            }                

            _character.CorruptionPoints.Value += _psy.corruptionOnPurchase;
            _applied = true;
            return true;
        }

        public void Undo()
        {
            if (!_applied) return;
            _character.PsyPowers.Remove(_psy);
            _character.CorruptionPoints.Value -= _psy.corruptionOnPurchase;
            if (_usedFreeSmallPoint)
                _character.FreeSmallPsyPower.Value += 1;
            else if (_usedFreePoint)
                _character.FreePsyPower.Value += 1;
            else
            {
                _character.Experience.Value.experiencePoints += _xpCost;
                _character.Experience.Value.experienceSpent -= _xpCost;
            }
            _applied = false;
        }
    }

    public sealed class FreeUpgradePsyPowerCommand : IGameCommand
    {
        private readonly Character _character;
        private readonly PsyData _psy;
        private bool _applied;

        public FreeUpgradePsyPowerCommand(Character player, PsyData psy)
        {
            _character = player;
            _psy = psy;
        }

        public bool Execute()
        {
            _character.PsyPowers.Add(_psy);
            _applied = true;
            return true;
        }

        public void Undo()
        {
            if (!_applied) return;
            _character.PsyPowers.Remove(_psy);
            _applied = false;
        }
    }
}

