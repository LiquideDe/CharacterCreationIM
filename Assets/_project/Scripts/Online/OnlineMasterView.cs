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
        [SerializeField] private Button _chooseMusic;
        [SerializeField] private Button _addToken;
        [SerializeField] private Button _chooseMap;
        [SerializeField] private Button _chooseArt;
        [SerializeField] private Toggle _toggleArt;
        [SerializeField] private Toggle _toggleMasterRules;
        [SerializeField] private GameObject _masterRuleContainer;
        [SerializeField] private Button _saveButton;
        [SerializeField] private Button _loadButton;
        [SerializeField] private GameObject _saveNameWindow;
        [SerializeField] private TMP_InputField _saveNameInput;
        [SerializeField] private Button _confirmSaveButton;
        [SerializeField] private Button _cancelSaveButton;
        [SerializeField] private GameObject _listObject;
        [SerializeField] private Transform _content;
        [SerializeField] private Button _itemInListPrefab;
        [SerializeField] private PlayingToken _tokenPrefab;

        private readonly CompositeDisposable _subscriptions = new();
        private CompositeDisposable _listSubscriptions = new();

        private readonly Subject<string> _musicFolderRequested = new();
        private readonly Subject<OnlineTokenAsset> _tokenRequested = new();
        private readonly Subject<string> _mapRequested = new();
        private readonly Subject<string> _artRequested = new();
        private readonly Subject<bool> _artVisibilityRequested = new();
        private readonly Subject<string> _saveRequested = new();
        private readonly Subject<string> _loadRequested = new();
        private readonly OnlineSaveStorage _saveStorage = new();

        public Observable<string> MusicFolderRequested => _musicFolderRequested;
        public Observable<OnlineTokenAsset> TokenRequested => _tokenRequested;
        public Observable<string> MapRequested => _mapRequested;
        public Observable<string> ArtRequested => _artRequested;
        public Observable<bool> ArtVisibilityRequested => _artVisibilityRequested;
        public Observable<string> SaveRequested => _saveRequested;
        public Observable<string> LoadRequested => _loadRequested;
        public bool IsArtVisible => _toggleArt != null && _toggleArt.isOn;
        public void SetArtToggle(bool visible)
        {
            if (_toggleArt != null) _toggleArt.SetIsOnWithoutNotify(visible);
        }

        public PlayingToken TokenPrefab => _tokenPrefab;

        private void Awake()
        {
            if (_chooseMusic != null)
                _subscriptions.Add(_chooseMusic.OnClickAsObservable().Subscribe(_ => OpenMusicList()));
            else
                Debug.LogError("[OnlineMasterView] Choose music button is not assigned.", this);
            SubscribeAddTokenButton();
            SubscribeMapButton();
            SubscribeArtButton();
            if (_toggleMasterRules != null && _masterRuleContainer != null)
            {
                _masterRuleContainer.SetActive(_toggleMasterRules.isOn);
                _subscriptions.Add(_toggleMasterRules.OnValueChangedAsObservable().Subscribe(value => _masterRuleContainer.SetActive(value)));
            }
            if (_saveButton != null && _loadButton != null && _saveNameWindow != null && _saveNameInput != null && _confirmSaveButton != null)
            {
                _subscriptions.Add(_saveButton.OnClickAsObservable().Subscribe(_ => { _saveNameInput.SetTextWithoutNotify(string.Empty); _saveNameWindow.SetActive(true); }));
                _subscriptions.Add(_confirmSaveButton.OnClickAsObservable().Subscribe(_ => ConfirmSave()));
                _subscriptions.Add(_loadButton.OnClickAsObservable().Subscribe(_ => OpenSaveList()));
                if (_cancelSaveButton != null)
                    _subscriptions.Add(_cancelSaveButton.OnClickAsObservable().Subscribe(_ => _saveNameWindow.SetActive(false)));
                _saveNameWindow.SetActive(false);
            }
            else Debug.LogWarning("[OnlineMasterView] Save/load UI references are not assigned.", this);
            if (_toggleArt != null)
                _subscriptions.Add(_toggleArt.OnValueChangedAsObservable().Subscribe(value => _artVisibilityRequested.OnNext(value)));
            else
                Debug.LogWarning("[OnlineMasterView] Art visibility toggle is not assigned.", this);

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
            _musicFolderRequested.Dispose();
            _tokenRequested.Dispose();
            _mapRequested.Dispose();
            _artRequested.Dispose();
            _artVisibilityRequested.Dispose();
            _saveRequested.Dispose();
            _loadRequested.Dispose();
        }

        private void ConfirmSave()
        {
            var name = _saveNameInput.text?.Trim();
            if (string.IsNullOrWhiteSpace(name)) return;
            _saveRequested.OnNext(name);
            _saveNameWindow.SetActive(false);
        }

        private void OpenSaveList()
        {
            if (!PrepareList()) return;
            try
            {
                foreach (var name in _saveStorage.GetNames())
                {
                    var item = CreateListItem(name, useFullName: true);
                    _listSubscriptions.Add(item.OnClickAsObservable().Subscribe(_ => { _loadRequested.OnNext(name); CloseList(); }));
                }
                ShowList("Сохранения");
            }
            catch (System.Exception exception)
            {
                Debug.LogError($"[OnlineMasterView] Cannot read saves: {exception.Message}", this);
            }
        }

        private void OpenMusicList()
        {
            if (!PrepareList()) return;
            foreach (var folderName in OnlineAssetCatalog.GetMusicFolderNames())
            {
                var item = CreateListItem(folderName, useFullName: true);
                _listSubscriptions.Add(item.OnClickAsObservable().Subscribe(_ =>
                {
                    _musicFolderRequested.OnNext(folderName);
                    CloseList();
                }));
            }
            ShowList(OnlineAssetCatalog.MusicDirectory);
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

        private Button CreateListItem(string fileName, string labelPrefix = "", bool useFullName = false)
        {
            var item = Instantiate(_itemInListPrefab, _content);
            item.gameObject.SetActive(true);
            var label = item.GetComponentInChildren<TMP_Text>();
            if (label != null)
                label.text = labelPrefix + (useFullName ? fileName : Path.GetFileNameWithoutExtension(fileName));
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

    }
}

