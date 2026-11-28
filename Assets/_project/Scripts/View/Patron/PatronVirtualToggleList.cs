using System;
using System.Collections.Generic;
using R3;
using UnityEngine;
using UnityEngine.UI;

namespace CharacterCreation
{
    /// <summary>Виртуализированный вертикальный список возможностей или слабостей.</summary>
    public sealed class PatronVirtualToggleList : IDisposable
    {
        private const int ExtraCells = 3;

        private readonly RectTransform _content;
        private readonly PatronOpportunityToggle _prefab;
        private readonly ScrollRect _scrollRect;
        private readonly RectTransform _viewport;
        private readonly Subject<PatronOption> _infoRequested = new();
        private readonly Subject<(PatronOption option, bool isOn)> _selectionChanged = new();
        private readonly CompositeDisposable _subscriptions = new();
        private readonly List<PatronOpportunityToggle> _cells = new();
        private readonly List<PatronOption> _items = new();
        private IReadOnlyCollection<string> _selected = Array.Empty<string>();

        private float _itemHeight;
        private int _firstVisible = -1;

        public Observable<PatronOption> InfoRequested => _infoRequested;
        public Observable<(PatronOption option, bool isOn)> SelectionChanged => _selectionChanged;

        public PatronVirtualToggleList(Transform content, PatronOpportunityToggle prefab)
        {
            _content = content as RectTransform;
            _prefab = prefab;
            _scrollRect = content != null ? content.GetComponentInParent<ScrollRect>() : null;
            _viewport = _scrollRect != null ? _scrollRect.viewport : null;

            if (_content == null || _prefab == null || _scrollRect == null || _viewport == null)
            {
                Debug.LogError("[PatronVirtualToggleList] Для виртуального списка нужны Content, Toggle prefab и родительский ScrollRect с Viewport.");
                return;
            }

            var layout = _content.GetComponent<VerticalLayoutGroup>();
            if (layout != null) layout.enabled = false;
            _scrollRect.horizontal = false;
            _scrollRect.vertical = true;
            _prefab.gameObject.SetActive(false);
            _itemHeight = Mathf.Max(1f, ((RectTransform)_prefab.transform).rect.height);

            _scrollRect.OnValueChangedAsObservable().Subscribe(_ => RefreshVisible()).AddTo(_subscriptions);
        }

        public void SetItems(IEnumerable<PatronOption> items, IReadOnlyCollection<string> selected)
        {
            _items.Clear();
            if (items != null) _items.AddRange(items);
            _selected = selected ?? Array.Empty<string>();
            _firstVisible = -1;
            _content.anchoredPosition = Vector2.zero;
            SetContentHeight();
            EnsurePool();
            RefreshVisible();
        }

        /// <summary>Обновляет пул после того, как Unity рассчитала размеры ScrollRect.</summary>
        public void RefreshLayout()
        {
            _firstVisible = -1;
            EnsurePool();
            RefreshVisible();
        }

        public void Dispose()
        {
            _subscriptions.Dispose();
            foreach (var cell in _cells)
                if (cell != null) UnityEngine.Object.Destroy(cell.gameObject);
            _cells.Clear();
            _infoRequested.Dispose();
            _selectionChanged.Dispose();
        }

        private bool EnsurePool()
        {
            if (_content == null || _viewport == null) return false;
            var poolChanged = false;
            var required = Mathf.Max(1, Mathf.CeilToInt(_viewport.rect.height / _itemHeight) + ExtraCells);
            while (_cells.Count < required)
            {
                var cell = UnityEngine.Object.Instantiate(_prefab, _content);
                cell.gameObject.SetActive(false);
                var rect = (RectTransform)cell.transform;
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(1f, 1f);
                rect.pivot = new Vector2(0.5f, 1f);
                rect.sizeDelta = new Vector2(0f, _itemHeight);
                cell.InfoClicked.Subscribe(_infoRequested.OnNext).AddTo(_subscriptions);
                cell.SelectionChanged.Subscribe(isOn => _selectionChanged.OnNext((cell.Option, isOn))).AddTo(_subscriptions);
                _cells.Add(cell);
                poolChanged = true;
            }
            return poolChanged;
        }

        private void SetContentHeight()
        {
            if (_content == null) return;
            _content.anchorMin = new Vector2(0f, 1f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0.5f, 1f);
            _content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _items.Count * _itemHeight);
        }

        private void RefreshVisible()
        {
            if (_content == null || _cells.Count == 0) return;
            var first = Mathf.Clamp(Mathf.FloorToInt(_content.anchoredPosition.y / _itemHeight), 0,
                Mathf.Max(0, _items.Count - 1));
            if (first == _firstVisible) return;
            _firstVisible = first;

            for (var index = 0; index < _cells.Count; index++)
            {
                var dataIndex = first + index;
                var cell = _cells[index];
                if (dataIndex >= _items.Count)
                {
                    cell.gameObject.SetActive(false);
                    continue;
                }

                var rect = (RectTransform)cell.transform;
                rect.anchoredPosition = new Vector2(0f, -dataIndex * _itemHeight);
                cell.Bind(_items[dataIndex], IsSelected(_items[dataIndex].name));
                cell.gameObject.SetActive(true);
            }
        }

        private bool IsSelected(string name)
        {
            foreach (var selected in _selected)
                if (selected == name) return true;
            return false;
        }
    }
}
