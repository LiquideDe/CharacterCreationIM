using Newtonsoft.Json;
using R3;
using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CharacterCreation
{
    public class TalentUpgradeView : ViewBase
    {
        [SerializeField] private TextMeshProUGUI _textExperience;
        [SerializeField] private TextMeshProUGUI _textNameTalent;
        [SerializeField] private TextMeshProUGUI _textDescriptionTalent;
        [SerializeField] private VirtualListView _virtualListView;
        [SerializeField] private Button _nextButton;
        [SerializeField] private Button _prevButton;
        [SerializeField] private Button _buyButton;
        [SerializeField] private Toggle _toggleAvailable;
        [SerializeField] private ChooseDisciplineView _chooseDisciplineView;
        private CompositeDisposable _cd = new CompositeDisposable();
        private CompositeDisposable _listDisposables = new CompositeDisposable();
        private Subject<string> _showTalentClick = new Subject<string> ();
        public Observable<string> ShowTalentClicked => _showTalentClick;
        public Observable<bool> ToggleShowAvailableClicked => _toggleAvailable.OnValueChangedAsObservable();
        public Observable<Unit> OnButtonBuyClick => _buyButton.OnClickAsObservable();
        public Observable<Unit> OnButtonNextClick => _nextButton.OnClickAsObservable();
        public Observable<Unit> OnButtonPrevClick => _prevButton.OnClickAsObservable();
        public Observable<string> DisciplineChosen => _chooseDisciplineView.NameDisciplineChosen;

        private void Start()
        {
            Show();

            _buyButton.OnClickAsObservable().Subscribe(_ => ClearTexts()).AddTo(_cd);
        }

        public void SetTalents(List<string> names)
        {
            _listDisposables?.Clear();
            _virtualListView.SetNames(names);
            _virtualListView.ItemClicked
            .Subscribe(t => _showTalentClick.OnNext(t.name))
            .AddTo(_listDisposables);
        }

        public void ShowTalent(TalentData talent, bool isAvailable)
        {
            _textNameTalent.text = talent.name;
            _textDescriptionTalent.text = talent.description;
            if(talent.requirements != null)
            {
                _textDescriptionTalent.text += $"\n";
                foreach (var require in talent.requirements)
                {
                    _textDescriptionTalent.text += ParseRequire(require);
                    _textDescriptionTalent.text += $"\n";
                }
            }
            if (talent.isMultiple)
            {
                string multtext = $"{talent.maxMultiple}";
                if (talent.maxMultiple == 0)                
                    multtext = "бесконечно";
                
                _textDescriptionTalent.text += $"\nМожно брать несколько раз. Максимум {multtext} раз. \n";
            }
                
            if (talent.character_creation_only)
                _textDescriptionTalent.text += $"\nМожно взять только при создании персонажа";
            _buyButton.gameObject.SetActive(isAvailable);
        }

        public void ShowChooseDiscipline(List<string> disciplines)
        {
            _chooseDisciplineView.gameObject.SetActive(true);
            _chooseDisciplineView.ShowDisciplines(disciplines);
        }

        private string ParseRequire(TalentRequirement requirement)
        {
            string text = string.Empty;
            switch (requirement.type)
            {
                case "specialization_improvement":
                     return text = $"\nТребуется прокачка специализации {requirement.specialization} на {requirement.amount} пункта.";

                case "skill_improvement":
                    return text = $"\nТребуется прокачка навыка {requirement.skill} на {requirement.amount} пункта.";

                case "attribute_min":
                    return text = $"\nТребуется развитие характеристики {requirement.attribute} минимум на {requirement.value}.";

                case "no_improvement":
                    return text = $"\nНе должен быть прокачен навык {requirement.skill}";

                case "requirement_talent":
                    foreach (var item in requirement.talents)
                        text += $"\nТребуется талант {item}. ";
                    return text;

                case "requirement_any_talent":
                    return text = $"\nТребуется один из талантов: {string.Join(" или ", requirement.talents)}. ";

                case "requirement_any_specialization":
                    return text = $"\nТребуется прокачка одной из специализаций: {string.Join(" или ", requirement.specializations)} на {requirement.amount} пункта. ";

                case "requirement_any_improvement":
                    var anyImprovement = new List<string>();
                    if (requirement.skills != null)
                        anyImprovement.AddRange(requirement.skills);
                    if (requirement.specializations != null)
                        anyImprovement.AddRange(requirement.specializations);
                    return text = $"\nТребуется прокачка одного из умений: {string.Join(" или ", anyImprovement)} на {requirement.amount} пункта. ";

                case "development_requirement_talent":
                    foreach (var item in requirement.talents)
                        text += $"\nПри развитии требуется талант {item}. ";
                    return text;

                case "exclusive_with":
                    return text = $"\nНе совместим с навыком {requirement.talents[0]}";

                default:
                    return text = $"\nНе нашли такого ключа {requirement.type}";
            }
        }

        private void ClearTexts()
        {
            _textNameTalent.text = string.Empty;
            _textDescriptionTalent.text = string.Empty;
            _buyButton.gameObject.SetActive(false);
        }

        internal void SetExperience(int experiencePoints)
        {
            _textExperience.text = $"Опыт: {experiencePoints}";
        }

        private void OnDestroy()
        {
            _cd.Dispose();
        }
    }
}

