using System;
using System.Collections.Generic;
using System.Linq;
using R3;
using UnityEngine;
using Zenject;

namespace CharacterCreation
{
    public sealed class PatronBackgroundCreatePresenter : IPresenter
    {
        [Inject] private PatronCreator _creator;
        private readonly PatronBackgroundCreateView _view;
        private readonly AudioManager _audio;
        private readonly Subject<PatronCreationDraft> _completed = new();
        private readonly CompositeDisposable _subscriptions = new();
        private PatronCreationDraft _draft;

        public Observable<PatronCreationDraft> Completed => _completed;

        public PatronBackgroundCreatePresenter(AudioManager audioManager, PatronBackgroundCreateView view)
        {
            _audio = audioManager;
            _view = view;
        }

        public void Initialize()
        {
            _view.BackgroundSelected.Subscribe(SelectFaction).AddTo(_subscriptions);
            _view.ResponsibilitySelected.Subscribe(SelectResponsibility).AddTo(_subscriptions);
            _view.OpportunityChanged.Subscribe(change => ChangePossibility(change.Name, change.IsOn)).AddTo(_subscriptions);
            _view.WeaknessChanged.Subscribe(change => ChangeWeakness(change.Name, change.IsOn)).AddTo(_subscriptions);
            _view.NextClicked.Subscribe(_ => Complete()).AddTo(_subscriptions);
        }

        public void SetDraft(PatronCreationDraft draft)
        {
            _draft = draft ?? throw new ArgumentNullException(nameof(draft));
            Render();
        }

        public void Dispose()
        {
            _subscriptions.Dispose();
            _completed.Dispose();
        }

        private void SelectFaction(string faction)
        {
            _draft.Faction = faction;
            _draft.Template = _creator.Templates.FirstOrDefault(template => template.faction == faction);
            _draft.Possibilities.Clear();
            _draft.Weaknesses.Clear();
            _audio.PlayClick();
            Render();
        }

        private void SelectResponsibility(PatronTemplate template)
        {
            if (template == null || _draft.Template == template) return;
            _draft.Template = template;
            _draft.Possibilities.Clear();
            _draft.Weaknesses.Clear();
            _audio.PlayClick();
            Render();
        }

        private void ChangePossibility(string name, bool isOn)
        {
            ChangeSelection(_draft.Possibilities, name, isOn);
        }

        private void ChangeWeakness(string name, bool isOn)
        {
            ChangeSelection(_draft.Weaknesses, name, isOn);
        }

        private void ChangeSelection(List<string> selected, string name, bool isOn)
        {
            if (isOn)
            {
                if (selected.Contains(name)) return;
                // On the first screen the lists are radio groups: a new click replaces the previous choice.
                if (selected.Count >= 1) selected.Clear();
                selected.Add(name);
            }
            else selected.Remove(name);

            _audio.PlayClick();
            Render();
        }

        private void Complete()
        {
            if (!IsComplete())
            {
                Debug.LogWarning("[PatronBackgroundCreate] Выберите одну возможность и одну слабость.");
                _audio.PlayError();
                Render();
                return;
            }
            _audio.PlayConfirm();
            _view.HideAndDestroyToLeft();
            _completed.OnNext(_draft);
        }

        private bool IsComplete()
        {
            return _draft?.Template != null && _draft.Possibilities.Count == 1 && _draft.Weaknesses.Count == 1;
        }

        private void Render()
        {
            var factions = _creator.Templates.Select(template => template.faction)
                .Where(faction => !string.IsNullOrWhiteSpace(faction)).Distinct();
            _view.SetBackgrounds(factions);

            var templates = _creator.Templates.Where(template => template.faction == _draft.Faction).ToArray();
            _view.SetResponsibilities(templates, _draft.Template);

            var possibilities = ResolveOptions(_draft.Template?.possibilities, _creator.Possibility);
            var weaknesses = ResolveOptions(_draft.Template?.weakness, _creator.Weakness);
            _view.SetOpportunities(possibilities, _draft.Possibilities);
            _view.SetWeaknesses(weaknesses, _draft.Weaknesses);
            _view.SetNextAvailable(IsComplete());
        }

        private static IEnumerable<PatronOption> ResolveOptions(IEnumerable<string> names, Func<string, PatronOption> lookup)
        {
            return (names ?? Enumerable.Empty<string>()).Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(lookup).Where(option => option != null).Distinct();
        }
    }
}
