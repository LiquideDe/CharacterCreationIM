using R3;
using UnityEngine;

namespace CharacterCreation
{
    public sealed class PatronMediator
    {
        private readonly PresenterViewFactory _factory;
        private readonly Subject<Unit> _finished = new();
        private PatronCreationDraft _draft;
        public Observable<Unit> Finished => _finished;

        public PatronMediator(PresenterViewFactory factory) => _factory = factory;

        public void Show()
        {
            _draft = new PatronCreationDraft();
            var presenter = _factory.Create<PatronBackgroundCreateView>() as PatronBackgroundCreatePresenter;
            if (presenter == null)
            {
                Debug.LogError("[PatronMediator] Не удалось открыть экран PatronBackgroundCreateView.");
                _finished.OnNext(Unit.Default);
                return;
            }

            presenter.SetDraft(_draft);
            presenter.Completed.Take(1).Subscribe(draft =>
            {
                presenter.Dispose();
                _draft = draft;
                ShowBackgroundSecond();
            });
        }

        private void ShowBackgroundSecond()
        {
            var presenter = _factory.Create<PatronBackgroundSecondView>() as PatronBackgroundSecondPresenter;
            if (presenter == null)
            {
                Debug.LogError("[PatronMediator] Не удалось открыть экран PatronBackgroundSecondView.");
                _finished.OnNext(Unit.Default);
                return;
            }

            presenter.SetDraft(_draft);
            presenter.Completed.Take(1).Subscribe(draft =>
            {
                presenter.Dispose();
                _draft = draft;
                ShowName();
            });
        }

        private void ShowName()
        {
            var presenter = _factory.Create<PatronNameView>() as PatronNamePresenter;
            if (presenter == null)
            {
                Debug.LogError("[PatronMediator] Не удалось открыть экран PatronNameView.");
                _finished.OnNext(Unit.Default);
                return;
            }

            presenter.SetDraft(_draft);
            presenter.Completed.Take(1).Subscribe(_ =>
            {
                presenter.Dispose();
                _finished.OnNext(Unit.Default);
            });
        }
    }
}
