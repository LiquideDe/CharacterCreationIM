using System;
using System.Collections.Generic;
using System.Linq;
using R3;
using UnityEngine;
using UnityEngine.UI;



namespace CharacterCreation
{
    public class PatronBackgroundCreateView : ViewBase
    {
        public readonly struct ToggleChange
        {
            public readonly string Name;
            public readonly bool IsOn;

            public ToggleChange(string name, bool isOn)
            {
                Name = name;
                IsOn = isOn;
            }
        }
        [Header("Contents")]
        [SerializeField] private Transform _contentBackground;
        [SerializeField] private Transform _contentDoljnost;
        [SerializeField] private Transform _contentOpportunity;
        [SerializeField] private Transform _contentSlabost;
        [Header("prefabs")]
        [SerializeField] private BackgroundPatronButton _backgroundButtonPrefab;
        [SerializeField] private PatronBackgroundToggle _doljnostTogglePrefab;
        [SerializeField] private PatronBackgroundToggle _opportunityTogglePrefab;
        [SerializeField] private PatronBackgroundToggle _slabostTogglePrefab;
        [Header("ToggleGroup")]
        [SerializeField] private ToggleGroup _toggleGroupDoljnost;
        [SerializeField] private ToggleGroup _toggleGroupOpportunity;
        [SerializeField] private ToggleGroup _toggleGroupSlabost;

        [Header("Buttons")]
        [SerializeField] private Button _buttonNext;

        private readonly List<GameObject> _spawnedItems = new();
        private readonly Dictionary<Transform, CompositeDisposable> _itemSubscriptions = new();
        private readonly Subject<string> _backgroundSelected = new();
        private readonly Subject<PatronTemplate> _responsibilitySelected = new();
        private readonly Subject<ToggleChange> _opportunityChanged = new();
        private readonly Subject<ToggleChange> _weaknessChanged = new();

        public Observable<string> BackgroundSelected => _backgroundSelected;
        public Observable<PatronTemplate> ResponsibilitySelected => _responsibilitySelected;
        public Observable<ToggleChange> OpportunityChanged => _opportunityChanged;
        public Observable<ToggleChange> WeaknessChanged => _weaknessChanged;
        public Observable<Unit> NextClicked => _buttonNext.OnClickAsObservable();

        protected override void Awake()
        {
            base.Awake();
            _backgroundButtonPrefab.gameObject.SetActive(false);
            _doljnostTogglePrefab.gameObject.SetActive(false);
            _opportunityTogglePrefab.gameObject.SetActive(false);
            _slabostTogglePrefab.gameObject.SetActive(false);
        }

        private void Start()
        {
            Show();
        }

        public void SetBackgrounds(IEnumerable<string> backgrounds)
        {
            ClearItems(_contentBackground);
            foreach (var background in backgrounds ?? Enumerable.Empty<string>())
            {
                var value = background;
                var button = Create(_backgroundButtonPrefab, _contentBackground);
                button.SetData(value);
                button.Clicked.Subscribe(_ => _backgroundSelected.OnNext(value)).AddTo(Subscriptions(_contentBackground));
            }
            ResizeContent(_contentBackground);
        }

        public void SetResponsibilities(IEnumerable<PatronTemplate> templates, PatronTemplate selected)
        {
            ClearItems(_contentDoljnost);
            foreach (var template in templates ?? Enumerable.Empty<PatronTemplate>())
            {
                var value = template;
                var toggle = Create(_doljnostTogglePrefab, _contentDoljnost);
                toggle.SetData(value.responsibilities, value.description, _toggleGroupDoljnost, value == selected);
                toggle.ValueChanged.Skip(1).Where(isOn => isOn).Subscribe(_ => _responsibilitySelected.OnNext(value))
                    .AddTo(Subscriptions(_contentDoljnost));
            }
            ResizeContent(_contentDoljnost);
        }

        public void SetOpportunities(IEnumerable<PatronOption> opportunities, IReadOnlyCollection<string> selected)
        {
            SetSingleChoiceItems(_contentOpportunity, _opportunityTogglePrefab, opportunities, selected,
                _toggleGroupOpportunity, _opportunityChanged);
        }

        public void SetWeaknesses(IEnumerable<PatronOption> weaknesses, IReadOnlyCollection<string> selected)
        {
            SetSingleChoiceItems(_contentSlabost, _slabostTogglePrefab, weaknesses, selected,
                _toggleGroupSlabost, _weaknessChanged);
        }

        public void SetNextAvailable(bool available) => _buttonNext.interactable = available;

        private void SetSingleChoiceItems(Transform content, PatronBackgroundToggle prefab, IEnumerable<PatronOption> options,
            IReadOnlyCollection<string> selected, ToggleGroup group, Subject<ToggleChange> changed)
        {
            ClearItems(content);
            foreach (var option in options ?? Enumerable.Empty<PatronOption>())
            {
                var value = option;
                var toggle = Create(prefab, content);
                toggle.SetData(value.name, value.description, group, selected?.Contains(value.name) == true);
                // The group sends "off" for the previous item before it sends "on" for the new one.
                // The presenter only needs the new active choice, otherwise it would render an empty state in between.
                toggle.ValueChanged.Skip(1).Where(isOn => isOn)
                    .Subscribe(_ => changed.OnNext(new ToggleChange(value.name, true)))
                    .AddTo(Subscriptions(content));
            }
            ResizeContent(content);
        }

        private T Create<T>(T prefab, Transform parent) where T : Component
        {
            var item = Instantiate(prefab, parent);
            item.gameObject.SetActive(true);
            _spawnedItems.Add(item.gameObject);
            return item;
        }

        private void ClearItems(Transform content)
        {
            if (_itemSubscriptions.TryGetValue(content, out var subscriptions))
            {
                _itemSubscriptions.Remove(content);
                subscriptions.Dispose();
            }
            foreach (var item in _spawnedItems.Where(item => item != null && item.transform.parent == content).ToArray())
            {
                _spawnedItems.Remove(item);
                Destroy(item);
            }
        }

        private CompositeDisposable Subscriptions(Transform content)
        {
            if (_itemSubscriptions.TryGetValue(content, out var subscriptions)) return subscriptions;
            subscriptions = new CompositeDisposable();
            _itemSubscriptions.Add(content, subscriptions);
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
            foreach (var subscriptions in _itemSubscriptions.Values) subscriptions.Dispose();
            _backgroundSelected.Dispose();
            _responsibilitySelected.Dispose();
            _opportunityChanged.Dispose();
            _weaknessChanged.Dispose();
        }
    }

}

