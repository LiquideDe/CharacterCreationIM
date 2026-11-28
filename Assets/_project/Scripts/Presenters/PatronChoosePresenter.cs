using System;
using R3;
using UnityEngine;
using Zenject;

namespace CharacterCreation
{
    public sealed class PatronChoosePresenter : ICharacterPresenter
    {
        [Inject] private PatronStorage _storage;

        private readonly PatronChooseView _view;
        private readonly AudioManager _audio;
        private readonly Subject<Character> _nextClicked = new();
        private readonly CompositeDisposable _subscriptions = new();
        private Character _character;
        private bool _completed;

        public Observable<Character> NextClicked => _nextClicked;

        public PatronChoosePresenter(AudioManager audioManager, PatronChooseView view)
        {
            _audio = audioManager;
            _view = view;
        }

        public void Initialize()
        {
            _view.PatronSelected.Subscribe(SelectPatron).AddTo(_subscriptions);
            _view.NextClicked.Subscribe(_ => Complete()).AddTo(_subscriptions);
        }

        public void SetCharacter(Character character)
        {
            _character = character ?? throw new ArgumentNullException(nameof(character));
            _view.SetPatrons(_storage.ListNames(), _character.Patron.Value);
        }

        public void Dispose()
        {
            _subscriptions.Dispose();
            _nextClicked.Dispose();
        }

        private void SelectPatron(string patronName)
        {
            _character.Patron.Value = patronName;
            _view.SetSelectedPatron(patronName);
            Complete();
        }

        private void Complete()
        {
            if (_completed) return;
            _completed = true;
            _audio.PlayConfirm();
            _view.HideAndDestroyToLeft();
            _nextClicked.OnNext(_character);
        }
    }
}
