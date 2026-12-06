using System;
using System.Collections.Generic;
using System.IO;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace OnlineIM
{
    public sealed class OnlineMasterView : MonoBehaviour
    {
        [SerializeField] private Button _playAmbient;
        [SerializeField] private Button _playBattle;
        [SerializeField] private Button _addToken;
        [SerializeField] private Button _chooseMap;
        [SerializeField] private Button _chooseArt;
        [SerializeField] private GameObject _listObject;
        [SerializeField] private Transform _content;
        [SerializeField] private Button _itemInListPrefab;
        [SerializeField] private PlayingToken _tokenPrefab;

        private readonly CompositeDisposable _subscriptions = new();
        private CompositeDisposable _listSubscriptions = new();

        private readonly Subject<Unit> _ambientRequested = new();
        private readonly Subject<Unit> _battleRequested = new();
        private readonly Subject<string> _tokenRequested = new();
        private readonly Subject<string> _mapRequested = new();
        private readonly Subject<string> _artRequested = new();

        public Observable<Unit> AmbientRequested => _ambientRequested;
        public Observable<Unit> BattleRequested => _battleRequested;
        public Observable<string> TokenRequested => _tokenRequested;
        public Observable<string> MapRequested => _mapRequested;
        public Observable<string> ArtRequested => _artRequested;

        public PlayingToken TokenPrefab => _tokenPrefab;

        private void Awake()
        {
            SubscribeButton(_playAmbient, () => _ambientRequested.OnNext(Unit.Default), nameof(_playAmbient));
            SubscribeButton(_playBattle, () => _battleRequested.OnNext(Unit.Default), nameof(_playBattle));
            SubscribeButton(_addToken, () => OpenList(OnlineAssetCatalog.TokensDirectory, _tokenRequested.OnNext), nameof(_addToken));
            SubscribeButton(_chooseMap, () => OpenList(OnlineAssetCatalog.MapBacksDirectory, _mapRequested.OnNext), nameof(_chooseMap));
            SubscribeButton(_chooseArt, () => OpenList(OnlineAssetCatalog.MapArtsDirectory, _artRequested.OnNext), nameof(_chooseArt));

            if (_itemInListPrefab != null)
            {
                _itemInListPrefab.gameObject.SetActive(false);
                Debug.Log("[FIX:OnlineMasterView.Awake] List template hidden and preserved outside generated items.", this);
            }

            CloseList();
        }

        private void OnDestroy()
        {
            _subscriptions.Dispose();
            _listSubscriptions.Dispose();
            _ambientRequested.Dispose();
            _battleRequested.Dispose();
            _tokenRequested.Dispose();
            _mapRequested.Dispose();
            _artRequested.Dispose();
        }

        private void OpenList(string directoryName, Action<string> onSelected)
        {
            if (_listObject == null || _content == null || _itemInListPrefab == null)
            {
                Debug.LogError("[OnlineMasterView.OpenList] List references are not assigned.", this);
                return;
            }

            ClearList();
            var files = OnlineAssetCatalog.GetSupportedFileNames(directoryName);
            foreach (var fileName in files)
                CreateListItem(fileName, onSelected);

            _listObject.SetActive(true);
            Debug.Log($"[OnlineMasterView.OpenList] Opened '{directoryName}' list with {files.Count} items.", this);
        }

        private void CreateListItem(string fileName, Action<string> onSelected)
        {
            var item = Instantiate(_itemInListPrefab, _content);
            item.gameObject.SetActive(true);
            var label = item.GetComponentInChildren<TMP_Text>();
            if (label != null)
                label.text = Path.GetFileNameWithoutExtension(fileName);
            else
                Debug.LogWarning("[OnlineMasterView.CreateListItem] List-item prefab has no TMP text component.", item);

            _listSubscriptions.Add(item.OnClickAsObservable().Subscribe(_ =>
            {
                onSelected(fileName);
                CloseList();
            }));
        }

        private void CloseList()
        {
            ClearList();
            if (_listObject != null)
                _listObject.SetActive(false);
        }

        private void ClearList()
        {
            _listSubscriptions.Dispose();
            _listSubscriptions = new CompositeDisposable();

            if (_content == null)
                return;

            for (var index = _content.childCount - 1; index >= 0; index--)
            {
                var child = _content.GetChild(index);
                if (child != _itemInListPrefab.transform)
                    Destroy(child.gameObject);
            }
        }

        private void SubscribeButton(Button button, Action onClick, string buttonName)
        {
            if (button == null)
            {
                Debug.LogError($"[OnlineMasterView.SubscribeButton] Button '{buttonName}' is not assigned.", this);
                return;
            }

            _subscriptions.Add(button.OnClickAsObservable().Subscribe(_ => onClick()));
        }
    }
}

