using System;
using System.Collections.Generic;
using System.Linq;
using R3;
using UnityEngine;
using Zenject;

namespace CharacterCreation
{
    public sealed class PatronBackgroundSecondPresenter : IPresenter
    {
        [Inject] private PatronCreator _creator;
        private readonly PatronBackgroundSecondView _view;
        private readonly AudioManager _audio;
        private readonly Subject<PatronCreationDraft> _completed = new();
        private readonly CompositeDisposable _subscriptions = new();
        private PatronCreationDraft _draft;

        public Observable<PatronCreationDraft> Completed => _completed;

        public PatronBackgroundSecondPresenter(AudioManager audioManager, PatronBackgroundSecondView view)
        {
            _audio = audioManager;
            _view = view;
        }

        public void Initialize()
        {
            _view.AspirationSelected.Subscribe(SelectAspiration).AddTo(_subscriptions);
            _view.PersonalitySelected.Subscribe(SelectPersonality).AddTo(_subscriptions);
            _view.InfoRequested.Subscribe(option => _view.ShowInfo(option?.description)).AddTo(_subscriptions);
            _view.OpportunityChanged.Subscribe(change => ChangeAdditional(_draft.AdditionalPossibilities, change.name, change.isOn, true)).AddTo(_subscriptions);
            _view.WeaknessChanged.Subscribe(change => ChangeAdditional(_draft.AdditionalWeaknesses, change.name, change.isOn, false)).AddTo(_subscriptions);
            _view.CloseInfoClicked.Subscribe(_ => _view.HideInfo()).AddTo(_subscriptions);
            _view.NextClicked.Subscribe(_ => Complete()).AddTo(_subscriptions);
        }

        public void SetDraft(PatronCreationDraft draft)
        {
            _draft = draft ?? throw new ArgumentNullException(nameof(draft));
            _view.SetAspirations(_creator.Aspirations);
            _view.SetPersonalities(_creator.Personalities);
            _view.SetAspiration(_draft.Aspiration, _draft.AspirationDescription);
            _view.SetPersonality(_draft.Personality, _draft.PersonalityDescription);
            _view.SetOpportunities(_creator.Possibilities.Where(option => !_draft.Possibilities.Contains(option.name)), _draft.AdditionalPossibilities);
            _view.SetWeaknesses(_creator.Weaknesses.Where(option => !_draft.Weaknesses.Contains(option.name)), _draft.AdditionalWeaknesses);
            _view.SetNextAvailable(HasValidPairs());
        }

        public void Dispose()
        {
            _subscriptions.Dispose();
            _completed.Dispose();
        }

        private void SelectAspiration(PatronOption option)
        {
            _view.SetAspiration(option.name, option.description);
            _audio.PlayClick();
        }

        private void SelectPersonality(PatronOption option)
        {
            _view.SetPersonality(option.name, option.description);
            _audio.PlayClick();
        }

        private void ChangeAdditional(List<string> selected, string name, bool isOn, bool opportunity)
        {
            if (isOn)
            {
                if (selected.Contains(name)) return;
                if (selected.Count >= 3)
                {
                    Debug.LogWarning("[PatronBackgroundSecond] Можно выбрать не больше трёх дополнительных возможностей и трёх дополнительных слабостей.");
                    _audio.PlayError();
                    if (opportunity)
                        _view.SetOpportunities(_creator.Possibilities.Where(option => !_draft.Possibilities.Contains(option.name)), selected);
                    else
                        _view.SetWeaknesses(_creator.Weaknesses.Where(option => !_draft.Weaknesses.Contains(option.name)), selected);
                    return;
                }
                selected.Add(name);
            }
            else selected.Remove(name);

            _audio.PlayClick();
            _view.SetNextAvailable(HasValidPairs());
        }

        private void Complete()
        {
            if (!HasValidPairs())
            {
                Debug.LogWarning("[PatronBackgroundSecond] Нужны от одной до четырёх пар: количество возможностей и слабостей должно совпадать.");
                _audio.PlayError();
                _view.SetNextAvailable(false);
                return;
            }

            if (string.IsNullOrWhiteSpace(_view.AspirationName) || string.IsNullOrWhiteSpace(_view.PersonalityName))
            {
                Debug.LogWarning("[PatronBackgroundSecond] Укажите название стремления и характера либо выберите их из списка.");
                _audio.PlayError();
                return;
            }

            _draft.Aspiration = _view.AspirationName;
            _draft.AspirationDescription = _view.AspirationDescription;
            _draft.Personality = _view.PersonalityName;
            _draft.PersonalityDescription = _view.PersonalityDescription;
            _audio.PlayConfirm();
            _view.HideAndDestroyToLeft();
            _completed.OnNext(_draft);
        }

        private bool HasValidPairs()
        {
            var baseOpportunities = _draft?.Possibilities?.Count ?? 0;
            var baseWeaknesses = _draft?.Weaknesses?.Count ?? 0;
            var additionalOpportunities = _draft?.AdditionalPossibilities?.Count ?? 0;
            var additionalWeaknesses = _draft?.AdditionalWeaknesses?.Count ?? 0;
            return baseOpportunities == 1 && baseWeaknesses == 1 &&
                   additionalOpportunities is >= 0 and <= 3 && additionalOpportunities == additionalWeaknesses;
        }

        private static IEnumerable<PatronOption> ResolveOptions(IEnumerable<string> names, Func<string, PatronOption> lookup)
        {
            return (names ?? Enumerable.Empty<string>()).Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(lookup).Where(option => option != null).Distinct();
        }
    }
}
