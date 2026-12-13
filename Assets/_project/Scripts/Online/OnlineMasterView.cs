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
        private readonly Subject<OnlineTokenAsset> _tokenRequested = new();
        private readonly Subject<string> _mapRequested = new();
        private readonly Subject<string> _artRequested = new();

        public Observable<Unit> AmbientRequested => _ambientRequested;
        public Observable<Unit> BattleRequested => _battleRequested;
        public Observable<OnlineTokenAsset> TokenRequested => _tokenRequested;
        public Observable<string> MapRequested => _mapRequested;
        public Observable<string> ArtRequested => _artRequested;

        public PlayingToken TokenPrefab => _tokenPrefab;

        private void Awake()
        {
            SubscribeAmbientButton();
            SubscribeBattleButton();
            SubscribeAddTokenButton();
            SubscribeMapButton();
            SubscribeArtButton();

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

        private void SubscribeAmbientButton()
        {
            SubscribeButton(_playAmbient, nameof(_playAmbient), _ambientRequested);
        }

        private void SubscribeBattleButton()
        {
            SubscribeButton(_playBattle, nameof(_playBattle), _battleRequested);
        }

        private void SubscribeAddTokenButton()
        {
            if (_addToken == null)
            {
                Debug.LogError("[OnlineMasterView.SubscribeAddTokenButton] Add-token button is not assigned.", this);
                return;
            }

            _subscriptions.Add(_addToken.OnClickAsObservable().Subscribe(_ => OpenTokenList()));
        }

        private void SubscribeMapButton()
        {
            if (_chooseMap == null)
            {
                Debug.LogError("[OnlineMasterView.SubscribeMapButton] Map button is not assigned.", this);
                return;
            }

            _subscriptions.Add(_chooseMap.OnClickAsObservable().Subscribe(_ => OpenMapList()));
        }

        private void SubscribeArtButton()
        {
            if (_chooseArt == null)
            {
                Debug.LogError("[OnlineMasterView.SubscribeArtButton] Art button is not assigned.", this);
                return;
            }

            _subscriptions.Add(_chooseArt.OnClickAsObservable().Subscribe(_ => OpenArtList()));
        }

        private void OpenTokenList()
        {
            if (!PrepareList())
                return;

            CreateTokenItems(OnlineAssetCatalog.TokensDirectory);
            CreateTokenItems(OnlineAssetCatalog.TokensNpcDirectory);
            ShowList($"{OnlineAssetCatalog.TokensDirectory} + {OnlineAssetCatalog.TokensNpcDirectory}");
        }

        private void OpenMapList()
        {
            OpenAssetList(OnlineAssetCatalog.MapBacksDirectory, _mapRequested);
        }

        private void OpenArtList()
        {
            OpenAssetList(OnlineAssetCatalog.MapArtsDirectory, _artRequested);
        }

        private void OpenAssetList(string directoryName, Subject<string> selectionRequested)
        {
            if (!PrepareList())
                return;

            var files = OnlineAssetCatalog.GetSupportedFileNames(directoryName);
            foreach (var fileName in files)
                CreateAssetListItem(fileName, selectionRequested);

            ShowList(directoryName);
        }

        private bool PrepareList()
        {
            if (_listObject == null || _content == null || _itemInListPrefab == null)
            {
                Debug.LogError("[OnlineMasterView.PrepareList] List references are not assigned.", this);
                return false;
            }

            ClearList();
            return true;
        }

        private void ShowList(string listName)
        {
            _listObject.SetActive(true);
            Debug.Log($"[OnlineMasterView.ShowList] Opened '{listName}' list.", this);
        }

        private void CreateTokenItems(string directoryName)
        {
            var files = OnlineAssetCatalog.GetSupportedFileNames(directoryName);
            foreach (var fileName in files)
            {
                var prefix = directoryName == OnlineAssetCatalog.TokensNpcDirectory ? "NPC · " : string.Empty;
                var item = CreateListItem(fileName, prefix);
                _listSubscriptions.Add(item.OnClickAsObservable().Subscribe(_ =>
                {
                    _tokenRequested.OnNext(new OnlineTokenAsset(directoryName, fileName));
                    CloseList();
                }));
            }
        }

        private void CreateAssetListItem(string fileName, Subject<string> selectionRequested)
        {
            var item = CreateListItem(fileName);
            _listSubscriptions.Add(item.OnClickAsObservable().Subscribe(_ =>
            {
                selectionRequested.OnNext(fileName);
                CloseList();
            }));
        }

        private Button CreateListItem(string fileName, string labelPrefix = "")
        {
            var item = Instantiate(_itemInListPrefab, _content);
            item.gameObject.SetActive(true);
            var label = item.GetComponentInChildren<TMP_Text>();
            if (label != null)
                label.text = labelPrefix + Path.GetFileNameWithoutExtension(fileName);
            else
                Debug.LogWarning("[OnlineMasterView.CreateListItem] List-item prefab has no TMP text component.", item);

            return item;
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

        private void SubscribeButton(Button button, string buttonName, Subject<Unit> requested)
        {
            if (button == null)
            {
                Debug.LogError($"[OnlineMasterView.SubscribeButton] Button '{buttonName}' is not assigned.", this);
                return;
            }

            _subscriptions.Add(button.OnClickAsObservable().Subscribe(_ => requested.OnNext(Unit.Default)));
        }

    }
}

