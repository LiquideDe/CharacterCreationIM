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
        private GameObject _hatredPrompt;
        private Button _hatredMissingButton;
        private Button _talentedMissingButton;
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
            if (string.Equals(talent.name, "Психический ранг Эпсилон", StringComparison.OrdinalIgnoreCase))
                _textDescriptionTalent.text += "\n\nСтоимость: 250 опыта (0 в свободном редактировании).";
            if (string.Equals(talent.name, "Психический ранг Дельта", StringComparison.OrdinalIgnoreCase))
                _textDescriptionTalent.text += "\n\nСтоимость: 400 опыта (0 в свободном редактировании).";
            if (string.Equals(talent.name, "Психический ранг Гамма", StringComparison.OrdinalIgnoreCase))
                _textDescriptionTalent.text += "\n\nСтоимость: 500 опыта (0 в свободном редактировании).";
            if (string.Equals(talent.name, "Психический ранг Бета", StringComparison.OrdinalIgnoreCase))
                _textDescriptionTalent.text += "\n\nСтоимость: 600 опыта (0 в свободном редактировании).";
            if (string.Equals(talent.name, "Психический ранг Альфа", StringComparison.OrdinalIgnoreCase))
                _textDescriptionTalent.text += "\n\nСтоимость: 1000 опыта (0 в свободном редактировании).";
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

        public void SetHatredMissing(bool visible, Action onClick)
        {
            if (_hatredMissingButton == null)
            {
                _hatredMissingButton = MakeHatredButton(transform, "Ненависть (не указано) — выбрать", new Vector2(0, -35), new Vector2(380, 40));
                var rect = (RectTransform)_hatredMissingButton.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1);
            }
            _hatredMissingButton.gameObject.SetActive(visible);
            _hatredMissingButton.onClick.RemoveAllListeners();
            if (visible) _hatredMissingButton.onClick.AddListener(() => onClick());
        }

        public void ShowHatredChoice(Action<string> onChoose)
        {
            ShowTargetChoice("Кого ненавидит персонаж?", new[] { "Ксеносы", "Еретики", "Бандиты" }, null, onChoose);
        }

        public void SetTalentedMissing(bool visible, Action onClick)
        {
            if (_talentedMissingButton == null)
            {
                _talentedMissingButton = MakeHatredButton(transform, "Одарённый (не указано) — выбрать", new Vector2(0, -80), new Vector2(380, 40));
                var rect = (RectTransform)_talentedMissingButton.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1);
            }
            _talentedMissingButton.gameObject.SetActive(visible);
            _talentedMissingButton.onClick.RemoveAllListeners();
            if (visible) _talentedMissingButton.onClick.AddListener(() => onClick());
        }

        public void ShowTalentedChoice(List<string> skills, Action<string> onChoose)
        {
            ShowTargetChoice("Выберите навык «Одарённого»", new string[0], skills, onChoose);
        }

        public void ShowFaithChoice(List<string> faiths, Action<string> onChoose)
        {
            ShowTargetChoice("Выберите веру", faiths.Count <= 3 ? faiths.ToArray() : new string[0], faiths, onChoose);
        }

        private void ShowTargetChoice(string titleText, string[] options, List<string> allowed, Action<string> onChoose)
        {
            if (_hatredPrompt != null) return;
            var overlay = new GameObject("HatredChoice", typeof(RectTransform), typeof(Image));
            _hatredPrompt = overlay;
            overlay.transform.SetParent(transform, false);
            overlay.transform.SetAsLastSibling();
            var overlayRect = (RectTransform)overlay.transform;
            overlayRect.anchorMin = Vector2.zero; overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = overlayRect.offsetMax = Vector2.zero;
            overlay.GetComponent<Image>().color = new Color(0, 0, 0, 0.8f);

            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(overlay.transform, false);
            var panelRect = (RectTransform)panel.transform;
            panelRect.sizeDelta = new Vector2(600, 500);
            panel.GetComponent<Image>().color = new Color(0.12f, 0.12f, 0.12f, 1);
            var title = MakeHatredText(panel.transform, titleText, new Vector2(0, 205), new Vector2(560, 45));
            title.fontSize = 26;

            if (allowed != null)
            {
                var info = MakeHatredText(panel.transform, allowed.Count == 0 ? "Нет доступных вариантов" : "Доступные варианты: " + string.Join(", ", allowed), new Vector2(0, 85), new Vector2(540, 180));
                info.fontSize = 18;
            }

            var inputObject = new GameObject("Target", typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            inputObject.transform.SetParent(panel.transform, false);
            var inputRect = (RectTransform)inputObject.transform;
            inputRect.sizeDelta = new Vector2(480, 45); inputRect.anchoredPosition = new Vector2(0, -45);
            inputObject.GetComponent<Image>().color = Color.white;
            var input = inputObject.GetComponent<TMP_InputField>();
            var text = MakeHatredText(inputObject.transform, "", Vector2.zero, new Vector2(460, 40));
            text.color = Color.black; text.alignment = TextAlignmentOptions.MidlineLeft; text.fontSize = 22;
            input.textViewport = inputRect; input.textComponent = text;
            var placeholder = MakeHatredText(inputObject.transform, "Выберите вариант или введите свой", Vector2.zero, new Vector2(460, 40));
            placeholder.color = Color.gray; placeholder.alignment = TextAlignmentOptions.MidlineLeft; placeholder.fontSize = 19;
            input.placeholder = placeholder;

            for (int i = 0; i < options.Length; i++)
            {
                string option = options[i];
                MakeHatredButton(panel.transform, option, new Vector2((i - 1) * 175, 60), new Vector2(165, 45))
                    .onClick.AddListener(() => input.text = option);
            }
            MakeHatredButton(panel.transform, "Подтвердить", new Vector2(-110, -135), new Vector2(200, 45)).onClick.AddListener(() =>
            {
                string target = input.text.Trim();
                if (target.Length == 0) return;
                if (allowed != null)
                {
                    string match = allowed.Find(value => string.Equals(value, target, StringComparison.OrdinalIgnoreCase));
                    if (match == null) return;
                    target = match;
                }
                Destroy(overlay); _hatredPrompt = null; onChoose(target);
            });
            MakeHatredButton(panel.transform, "Отмена", new Vector2(110, -135), new Vector2(200, 45)).onClick.AddListener(() =>
            { Destroy(overlay); _hatredPrompt = null; });
        }

        private TextMeshProUGUI MakeHatredText(Transform parent, string value, Vector2 position, Vector2 size)
        {
            var label = Instantiate(_textNameTalent, parent);
            label.gameObject.SetActive(true);
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f); rect.sizeDelta = size; rect.anchoredPosition = position;
            label.text = value; label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false;
            return label;
        }

        private Button MakeHatredButton(Transform parent, string label, Vector2 position, Vector2 size)
        {
            var obj = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            obj.transform.SetParent(parent, false);
            var rect = (RectTransform)obj.transform;
            rect.sizeDelta = size; rect.anchoredPosition = position;
            obj.GetComponent<Image>().color = new Color(0.3f, 0.3f, 0.3f, 1);
            var text = MakeHatredText(obj.transform, label, Vector2.zero, size - new Vector2(8, 4));
            text.fontSize = 20; text.color = Color.white;
            return obj.GetComponent<Button>();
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

                case "attribute_max":
                    return text = $"\nХарактеристика {requirement.attribute} должна быть не выше {requirement.value}.";

                case "any_faction_influence_min":
                    return text = $"\nТребуется Влияние не ниже +{requirement.value} в какой-либо фракции.";

                case "faction_or_influence":
                    return text = $"\nТребуется принадлежность к фракции {requirement.attribute} или Влияние в ней не ниже +{requirement.value}.";

                case "faction_required":
                    return text = $"\nТребуется принадлежность к фракции {requirement.attribute}.";

                case "faction_influence_or_specialization":
                    return text = $"\nТребуется принадлежность к фракции {requirement.attribute}, Влияние в ней не ниже +{requirement.value} или специализация {requirement.specialization} на {requirement.amount} пункта.";

                case "cybernetic_limb":
                    return text = "\nТребуется хотя бы одна кибернетическая конечность.";

                case "requirement_any_augmetic":
                    return text = $"\nТребуется один из имплантатов: {string.Join(" или ", requirement.augmetics ?? new List<string>())}.";


                case "no_skill_or_specialization_improvement":
                    return text = $"\nНе должно быть улучшений навыка {requirement.skill} и его специализаций.";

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

                case "requirement_talent_or_specialization":
                    var alternatives = new List<string>();
                    if (requirement.talents != null)
                        alternatives.AddRange(requirement.talents.ConvertAll(talent => $"талант {talent}"));
                    if (requirement.specializations != null)
                        alternatives.AddRange(requirement.specializations.ConvertAll(specialization => $"специализация {specialization} на {requirement.amount} пункта"));
                    return text = $"\nТребуется {string.Join(" или ", alternatives)}. ";

                case "multi_specialization_improvement":
                    return text = $"\nТребуется прокачка {requirement.count} разных специализаций навыка {requirement.skill} на {requirement.amount} пункта. ";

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

