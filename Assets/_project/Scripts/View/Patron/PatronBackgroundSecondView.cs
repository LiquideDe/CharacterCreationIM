using System;
using System.Collections.Generic;
using System.Linq;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CharacterCreation
{
    public class PatronBackgroundSecondView : ViewBase
    {
        [SerializeField] private TMP_InputField _inputFieldStremlenieName;
        [SerializeField] private TMP_InputField _inputFieldStremlenieDescription;
        [SerializeField] private Transform _contentStrmlenie;
        [SerializeField] private Button _buttonStremleniePrefab;

        [SerializeField] private TMP_InputField _inputFieldCharacterName;
        [SerializeField] private TMP_InputField _inputFieldCharacterDescription;
        [SerializeField] private Transform _contentCharacter;
        [SerializeField] private Button _buttonCharacterPrefab;

        [SerializeField] private Transform _contentOpportunity;
        [SerializeField] private PatronOpportunityToggle _togglePrefab;
        [SerializeField] private Transform _contentSlabost;
        [SerializeField] private GameObject _infoPanel;
        [SerializeField] private Button _closeInfoPanel;
        [SerializeField] private TMP_Text _description;
        [SerializeField] private Button _next;

        private readonly List<GameObject> _regularItems = new();
        private readonly Dictionary<Transform, CompositeDisposable> _regularSubscriptions = new();
        private readonly Subject<PatronOption> _aspirationSelected = new();
        private readonly Subject<PatronOption> _personalitySelected = new();
        private readonly Subject<PatronOption> _infoRequested = new();
        private readonly Subject<(string name, bool isOn)> _opportunityChanged = new();
        private readonly Subject<(string name, bool isOn)> _weaknessChanged = new();
        private readonly CompositeDisposable _subscriptions = new();
        private PatronVirtualToggleList _opportunityList;
        private PatronVirtualToggleList _weaknessList;

        public Observable<PatronOption> AspirationSelected => _aspirationSelected;
        public Observable<PatronOption> PersonalitySelected => _personalitySelected;
        public Observable<PatronOption> InfoRequested => _infoRequested;
        public Observable<(string name, bool isOn)> OpportunityChanged => _opportunityChanged;
        public Observable<(string name, bool isOn)> WeaknessChanged => _weaknessChanged;
        public Observable<Unit> CloseInfoClicked => _closeInfoPanel.OnClickAsObservable();
        public Observable<Unit> NextClicked => _next.OnClickAsObservable();
        public string AspirationName => _inputFieldStremlenieName.text.Trim();
        public string AspirationDescription => _inputFieldStremlenieDescription.text.Trim();
        public string PersonalityName => _inputFieldCharacterName.text.Trim();
        public string PersonalityDescription => _inputFieldCharacterDescription.text.Trim();

        protected override void Awake()
        {
            base.Awake();
            _buttonStremleniePrefab.gameObject.SetActive(false);
            _buttonCharacterPrefab.gameObject.SetActive(false);
            _infoPanel.SetActive(false);

            _opportunityList = new PatronVirtualToggleList(_contentOpportunity, _togglePrefab);
            _weaknessList = new PatronVirtualToggleList(_contentSlabost, _togglePrefab);
            _opportunityList.InfoRequested.Subscribe(_infoRequested.OnNext).AddTo(_subscriptions);
            _weaknessList.InfoRequested.Subscribe(_infoRequested.OnNext).AddTo(_subscriptions);
            _opportunityList.SelectionChanged.Where(change => change.option != null)
                .Subscribe(change => _opportunityChanged.OnNext((change.option.name, change.isOn))).AddTo(_subscriptions);
            _weaknessList.SelectionChanged.Where(change => change.option != null)
                .Subscribe(change => _weaknessChanged.OnNext((change.option.name, change.isOn))).AddTo(_subscriptions);
        }

        private void Start()
        {
            Show();
            Canvas.ForceUpdateCanvases();
            _opportunityList.RefreshLayout();
            _weaknessList.RefreshLayout();
        }

        public void SetAspirations(IEnumerable<PatronOption> aspirations)
        {
            SetButtons(_contentStrmlenie, _buttonStremleniePrefab, aspirations, _aspirationSelected);
        }

        public void SetPersonalities(IEnumerable<PatronOption> personalities)
        {
            SetButtons(_contentCharacter, _buttonCharacterPrefab, personalities, _personalitySelected);
        }

        public void SetAspiration(string name, string description)
        {
            _inputFieldStremlenieName.SetTextWithoutNotify(name ?? string.Empty);
            _inputFieldStremlenieDescription.SetTextWithoutNotify(description ?? string.Empty);
        }

        public void SetPersonality(string name, string description)
        {
            _inputFieldCharacterName.SetTextWithoutNotify(name ?? string.Empty);
            _inputFieldCharacterDescription.SetTextWithoutNotify(description ?? string.Empty);
        }

        public void SetOpportunities(IEnumerable<PatronOption> opportunities, IReadOnlyCollection<string> selected)
        {
            _opportunityList.SetItems(opportunities, selected);
        }

        public void SetWeaknesses(IEnumerable<PatronOption> weaknesses, IReadOnlyCollection<string> selected)
        {
            _weaknessList.SetItems(weaknesses, selected);
        }

        public void SetNextAvailable(bool available) => _next.interactable = available;

        public void ShowInfo(string description)
        {
            _description.text = description ?? string.Empty;
            _infoPanel.SetActive(true);
        }

        public void HideInfo() => _infoPanel.SetActive(false);

        private void SetButtons(Transform content, Button prefab, IEnumerable<PatronOption> options, Subject<PatronOption> selected)
        {
            ClearButtons(content);
            foreach (var option in options ?? Enumerable.Empty<PatronOption>())
            {
                var value = option;
                var button = Instantiate(prefab, content);
                button.gameObject.SetActive(true);
                var text = button.GetComponentInChildren<TMP_Text>(true);
                if (text != null) text.text = value.name;
                button.OnClickAsObservable().Subscribe(_ => selected.OnNext(value)).AddTo(Subscriptions(content));
                _regularItems.Add(button.gameObject);
            }
            ResizeContent(content);
        }

        private void ClearButtons(Transform content)
        {
            if (_regularSubscriptions.TryGetValue(content, out var subscriptions))
            {
                _regularSubscriptions.Remove(content);
                subscriptions.Dispose();
            }
            foreach (var item in _regularItems.Where(item => item != null && item.transform.parent == content).ToArray())
            {
                _regularItems.Remove(item);
                Destroy(item);
            }
        }

        private CompositeDisposable Subscriptions(Transform content)
        {
            if (_regularSubscriptions.TryGetValue(content, out var subscriptions)) return subscriptions;
            subscriptions = new CompositeDisposable();
            _regularSubscriptions.Add(content, subscriptions);
            return subscriptions;
        }

        private static void ResizeContent(Transform content)
        {
            if (content is not RectTransform rectTransform) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
            rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                LayoutUtility.GetPreferredHeight(rectTransform));
        }

        private void OnDestroy()
        {
            foreach (var subscriptions in _regularSubscriptions.Values) subscriptions.Dispose();
            _subscriptions.Dispose();
            _opportunityList?.Dispose();
            _weaknessList?.Dispose();
            _aspirationSelected.Dispose();
            _personalitySelected.Dispose();
            _infoRequested.Dispose();
            _opportunityChanged.Dispose();
            _weaknessChanged.Dispose();
        }
    }
}
