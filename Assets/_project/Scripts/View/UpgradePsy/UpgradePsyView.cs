using R3;
using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CharacterCreation
{
    public class UpgradePsyView : ViewBase
    {
        [SerializeField] private TextMeshProUGUI _textExperience;
        [SerializeField] private TextMeshProUGUI _textNamePsy;
        [SerializeField] private TextMeshProUGUI _textNameSchool;
        [SerializeField] private TextMeshProUGUI _textDescriptionPsy;
        [SerializeField] private TextMeshProUGUI _textFreeSmall;
        [SerializeField] private TextMeshProUGUI _textFree;
        [SerializeField] private VirtualListView _virtualListView;
        [SerializeField] private Button _nextButton;
        [SerializeField] private Button _nextSchoolButton;
        [SerializeField] private Button _prevButton;
        [SerializeField] private Button _prevSchoolButton;
        [SerializeField] private Button _buyButton;

        private CompositeDisposable _cd = new CompositeDisposable();
        private CompositeDisposable _psyDisposables = new CompositeDisposable();
        private Subject<string> _showPsyClick = new Subject<string>();
        public Observable<string> ShowPsyClicked => _showPsyClick;
        public Observable<Unit> OnButtonBuyClick => _buyButton.OnClickAsObservable();
        public Observable<Unit> OnButtonNextClick => _nextButton.OnClickAsObservable();
        public Observable<Unit> OnButtonNextSchoolClick => _nextSchoolButton.OnClickAsObservable();
        public Observable<Unit> OnButtonPrevClick => _prevButton.OnClickAsObservable();
        public Observable<Unit> OnButtonPrevSchoolClick => _prevSchoolButton.OnClickAsObservable();

        private void Start()
        {
            Show();

            _buyButton.OnClickAsObservable().Subscribe(_ => ClearTexts()).AddTo(_cd);
        }

        public void SetPsyPowers(List<string> names, string nameSchool)
        {
            _psyDisposables.Clear();
            _virtualListView.SetNames(names);
            _virtualListView.ItemClicked
            .Subscribe(t => _showPsyClick.OnNext(t.name))
            .AddTo(_psyDisposables);

            _textNameSchool.text = nameSchool;
        }

        public void SetFree(Character character)
        {
            _textFreeSmall.text = $"Бесплатные малые силы: {character.FreeSmallPsyPower.Value}";
            _textFree.text = $"Бесплатные пси-силы: {character.FreePsyPower.Value}";

            character.FreeSmallPsyPower
                .Subscribe(v => _textFreeSmall.text = $"Бесплатные малые силы: {v}")
                .AddTo(_cd);

            character.FreePsyPower
                .Subscribe(v => _textFree.text = $"Бесплатные пси-силы: {v}")
                .AddTo(_cd);
        }

        public void ShowPsy(PsyData psy)
        {
            _textNamePsy.text = psy.name;            
            _textDescriptionPsy.text = psy.isLesser ? "Малая психосила \n" : string.Empty;
            if (!string.IsNullOrWhiteSpace(psy.typeText))
                _textDescriptionPsy.text += $"Тип: {psy.typeText}\n";
            _textDescriptionPsy.text += $"Цель {psy.target}. \n";
            _textDescriptionPsy.text += $"Дальность {psy.DisplayRange}.\n";
            _textDescriptionPsy.text += $"Длительность {psy.duration}.\n";
            _textDescriptionPsy.text += $"Сложность {psy.testDifficulty}. \n";
            _textDescriptionPsy.text += $"Рейтинг варпа {psy.DisplayWarpCharge}\n";
            if (!string.IsNullOrWhiteSpace(psy.alternativeNames))
                _textDescriptionPsy.text += $"Другие названия: {psy.alternativeNames}\n";
            if (psy.experienceCost > 0)
                _textDescriptionPsy.text += $"Стоимость: {psy.experienceCost} опыта до скидок\n";
            if (!string.IsNullOrWhiteSpace(psy.requiredPower))
                _textDescriptionPsy.text += $"Требуется психосила: {psy.requiredPower}\n";
            if (psy.corruptionOnPurchase > 0)
                _textDescriptionPsy.text += $"При покупке: +{psy.corruptionOnPurchase} к Порче\n";
            _textDescriptionPsy.text += $"\n{psy.DisplayDescription}";

            _buyButton.gameObject.SetActive(true);
        }

        private void ClearTexts()
        {
            _textNamePsy.text = string.Empty;
            _textDescriptionPsy.text = string.Empty;
            _buyButton.gameObject.SetActive(false);
        }

        internal void SetExperience(int experiencePoints)
        {
            _textExperience.text = $"Опыт: {experiencePoints}";
        }
        
    }
}

