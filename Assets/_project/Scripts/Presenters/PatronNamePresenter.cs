using System;
using System.Collections.Generic;
using R3;
using UnityEngine;
using Zenject;

namespace CharacterCreation
{
    public sealed class PatronNamePresenter : IPresenter
    {
        [Inject] private PatronStorage _storage;
        [Inject] private PatronEffects _effects;
        private readonly PatronNameView _view;
        private readonly AudioManager _audio;
        private readonly Subject<Unit> _completed = new();
        private readonly CompositeDisposable _subscriptions = new();
        private PatronCreationDraft _draft;

        public Observable<Unit> Completed => _completed;

        public PatronNamePresenter(AudioManager audioManager, PatronNameView view)
        {
            _audio = audioManager;
            _view = view;
        }

        public void Initialize()
        {
            _view.NextClicked.Subscribe(_ => Save()).AddTo(_subscriptions);
        }

        public void SetDraft(PatronCreationDraft draft)
        {
            _draft = draft ?? throw new ArgumentNullException(nameof(draft));
            _view.SetName(string.Empty);
        }

        public void Dispose()
        {
            _subscriptions.Dispose();
            _completed.Dispose();
        }

        private void Save()
        {
            if (_draft?.Template == null || _draft.Possibilities?.Count != 1 || _draft.Weaknesses?.Count != 1 ||
                string.IsNullOrWhiteSpace(_view.PatronName))
            {
                Debug.LogWarning("[PatronName] Укажите имя покровителя; черновик должен содержать одну базовую возможность и одну базовую слабость.");
                _audio.PlayError();
                return;
            }

            var patron = new Patron
            {
                Name = _view.PatronName,
                Faction = _draft.Faction,
                Responsibility = _draft.Template.responsibilities,
                Opportunity = _draft.Template.opportunity,
                Possibility = _draft.Possibilities[0],
                Weakness = _draft.Weaknesses[0],
                AdditionalPossibilities = new List<string>(_draft.AdditionalPossibilities),
                AdditionalWeaknesses = new List<string>(_draft.AdditionalWeaknesses),
                Aspiration = _draft.Aspiration,
                AspirationDescription = _draft.AspirationDescription,
                Personality = _draft.Personality,
                PersonalityDescription = _draft.PersonalityDescription,
                Influence = _effects.CalculateInfluence(_draft.Template, _draft.Weaknesses[0], _draft.Possibilities[0])
            };

            if (!_storage.TrySave(patron, out var error))
            {
                Debug.LogWarning($"[PatronName] {error}");
                _audio.PlayError();
                return;
            }

            _audio.PlayConfirm();
            _view.HideAndDestroyToLeft();
            _completed.OnNext(Unit.Default);
        }
    }
}
