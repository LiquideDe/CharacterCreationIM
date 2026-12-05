using System.Collections.Generic;
using System.Linq;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;



namespace CharacterCreation
{
    public class PatronChooseView : ViewBase
    {
        [SerializeField] private Transform _content;
        [SerializeField] private Button _buttonPatronPrefab;
        [SerializeField] private Button _next;

        private readonly List<Button> _buttons = new();
        private readonly Dictionary<Button, string> _buttonNames = new();
        private readonly CompositeDisposable _subscriptions = new();
        private readonly Subject<string> _patronSelected = new();

        public Observable<string> PatronSelected => _patronSelected;
        public Observable<Unit> NextClicked => _next.OnClickAsObservable();

        protected override void Awake()
        {
            base.Awake();
            _buttonPatronPrefab.gameObject.SetActive(false);
        }

        private void Start()
        {
            Show();
        }

        public void SetPatrons(IEnumerable<string> patronNames, string selectedPatronName)
        {
            _subscriptions.Clear();
            foreach (var button in _buttons.Where(button => button != null)) Destroy(button.gameObject);
            _buttons.Clear();
            _buttonNames.Clear();

            foreach (var patronName in patronNames ?? Enumerable.Empty<string>())
            {
                var name = patronName;
                var button = Instantiate(_buttonPatronPrefab, _content);
                button.gameObject.SetActive(true);
                var text = button.GetComponentInChildren<TMP_Text>(true);
                if (text != null) text.text = name;
                button.OnClickAsObservable().Subscribe(_ => _patronSelected.OnNext(name)).AddTo(_subscriptions);
                _buttons.Add(button);
                _buttonNames.Add(button, name);
            }

            SetSelectedPatron(selectedPatronName);
        }

        public void SetSelectedPatron(string patronName)
        {
            foreach (var pair in _buttonNames)
            {
                var text = pair.Key.GetComponentInChildren<TMP_Text>(true);
                if (text != null)
                    text.text = pair.Value == patronName ? $"✓ {pair.Value}" : pair.Value;
            }
        }

        private void OnDestroy()
        {
            _subscriptions.Dispose();
            _patronSelected.Dispose();
        }
    }
}
