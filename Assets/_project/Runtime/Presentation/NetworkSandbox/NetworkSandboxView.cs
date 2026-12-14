using System.IO;
using System.Collections.Generic;
using System.Linq;
using CharacterCreation.Vtt.Networking;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CharacterCreation.Vtt.Presentation.NetworkSandbox
{
    public sealed class NetworkSandboxView : MonoBehaviour
    {
        private const string ConnectionPreferencesKey = "OnlineIM.ConnectionPreferences.v1";
        [Header("Actions")]
        [SerializeField] private Button createRoomButton;
        [SerializeField] private Button connectButton;
        [SerializeField] private Button backButton;

        [Header("Connection input")]
        [SerializeField] private TMP_InputField masterAddressInput;
        [SerializeField] private TMP_InputField portInput;
        [SerializeField] private TMP_InputField inviteCodeInput;

        [Header("Player profile")]
        [SerializeField] private TMP_InputField playerNameInput;
        [SerializeField] private Button chooseTokenButton;
        [SerializeField] private GameObject tokenListObject;
        [SerializeField] private Transform tokenListContent;
        [SerializeField] private Button tokenListItemPrefab;
        [SerializeField] private Button confirmTokenSelectionButton;
        [SerializeField] private TMP_Text selectedTokenText;

        [Header("Output")]
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private TMP_Text participantsText;

        private readonly CompositeDisposable _subscriptions = new();
        private CompositeDisposable _tokenListSubscriptions = new();
        private readonly Subject<Unit> _createRoomRequested = new();
        private readonly Subject<NetworkSandboxConnectionInput> _connectionRequested = new();
        private readonly Subject<Unit> _backRequested = new();
        private readonly List<string> _selectedTokenFileNames = new();

        public Observable<Unit> CreateRoomRequested => _createRoomRequested;

        public Observable<NetworkSandboxConnectionInput> ConnectionRequested => _connectionRequested;

        public Observable<Unit> BackRequested => _backRequested;

        private void Awake()
        {
            SubscribeCreateRoomButton();
            SubscribeConnectButton();
            SubscribeBackButton();
            SubscribeChooseTokenButton();
            SubscribeConfirmTokenSelectionButton();

            if (tokenListItemPrefab != null)
                tokenListItemPrefab.gameObject.SetActive(false);

            CloseTokenList();
            RestoreConnectionPreferences();
            SubscribePreferenceChanges();
            UpdateSelectedTokensText();
        }

        private void OnDestroy()
        {
            _subscriptions.Dispose();
            _tokenListSubscriptions.Dispose();
            _createRoomRequested.Dispose();
            _connectionRequested.Dispose();
            _backRequested.Dispose();
        }

        public void SetStatus(string message)
        {
            if (statusText == null)
            {
                Debug.LogError("[NetworkSandboxView.SetStatus] Status text is not assigned.", this);
                return;
            }

            statusText.text = message ?? string.Empty;
        }

        public void SetParticipants(string message)
        {
            if (participantsText == null)
            {
                Debug.LogWarning("[NetworkSandboxView.SetParticipants] Participants text is not assigned.", this);
                return;
            }

            participantsText.text = message ?? string.Empty;
        }

        private void RequestRoomCreation()
        {
            Debug.Log("[NetworkSandboxView.RequestRoomCreation] Room creation requested.", this);
            _createRoomRequested.OnNext(Unit.Default);
        }

        private void RequestConnection()
        {
            var input = new NetworkSandboxConnectionInput(
                ReadInput(masterAddressInput, nameof(masterAddressInput)),
                ReadInput(portInput, nameof(portInput)),
                ReadInput(inviteCodeInput, nameof(inviteCodeInput)),
                ReadInput(playerNameInput, nameof(playerNameInput)),
                _selectedTokenFileNames.ToArray());

            Debug.Log("[NetworkSandboxView.RequestConnection] Connection requested.", this);
            _connectionRequested.OnNext(input);
        }

        private void RequestBackNavigation()
        {
            Debug.Log("[NetworkSandboxView.RequestBackNavigation] Back navigation requested.", this);
            _backRequested.OnNext(Unit.Default);
        }

        private void SubscribeCreateRoomButton()
        {
            if (createRoomButton == null)
            {
                Debug.LogError("[NetworkSandboxView.SubscribeCreateRoomButton] Create-room button is not assigned.", this);
                return;
            }

            _subscriptions.Add(createRoomButton.OnClickAsObservable().Subscribe(_ => RequestRoomCreation()));
        }

        private void SubscribeConnectButton()
        {
            if (connectButton == null)
            {
                Debug.LogError("[NetworkSandboxView.SubscribeConnectButton] Connect button is not assigned.", this);
                return;
            }

            _subscriptions.Add(connectButton.OnClickAsObservable().Subscribe(_ => RequestConnection()));
        }

        private void SubscribeBackButton()
        {
            if (backButton == null)
            {
                Debug.LogError("[NetworkSandboxView.SubscribeBackButton] Back button is not assigned.", this);
                return;
            }

            _subscriptions.Add(backButton.OnClickAsObservable().Subscribe(_ => RequestBackNavigation()));
        }

        private void SubscribeChooseTokenButton()
        {
            if (chooseTokenButton == null)
            {
                Debug.LogError("[NetworkSandboxView.SubscribeChooseTokenButton] Choose-token button is not assigned.", this);
                return;
            }

            _subscriptions.Add(chooseTokenButton.OnClickAsObservable().Subscribe(_ => OpenTokenList()));
        }

        private void SubscribeConfirmTokenSelectionButton()
        {
            if (confirmTokenSelectionButton == null)
            {
                Debug.LogError("[NetworkSandboxView.SubscribeConfirmTokenSelectionButton] Confirm-selection button is not assigned.", this);
                return;
            }

            _subscriptions.Add(confirmTokenSelectionButton.OnClickAsObservable().Subscribe(_ => CloseTokenList()));
        }

        private void OpenTokenList()
        {
            if (tokenListObject == null || tokenListContent == null || tokenListItemPrefab == null)
            {
                Debug.LogError("[NetworkSandboxView.OpenTokenList] Token-list references are not assigned.", this);
                return;
            }

            ClearTokenList();
            var files = NetworkSandboxTokenCatalog.GetPlayerTokenFileNames();
            foreach (var fileName in files)
            {
                var item = Instantiate(tokenListItemPrefab, tokenListContent);
                item.gameObject.SetActive(true);
                var label = item.GetComponentInChildren<TMP_Text>();
                UpdateTokenListItemLabel(label, fileName);

                _tokenListSubscriptions.Add(item.OnClickAsObservable().Subscribe(_ => ToggleToken(fileName, label)));
            }

            tokenListObject.SetActive(true);
            Debug.Log($"[NetworkSandboxView.OpenTokenList] Opened player-token list with {files.Count} items.", this);
        }

        private void ToggleToken(string fileName, TMP_Text label)
        {
            if (_selectedTokenFileNames.Contains(fileName))
                _selectedTokenFileNames.Remove(fileName);
            else
                _selectedTokenFileNames.Add(fileName);

            UpdateTokenListItemLabel(label, fileName);
            UpdateSelectedTokensText();
            SaveConnectionPreferences();
        }

        private void SubscribePreferenceChanges()
        {
            if (masterAddressInput != null) _subscriptions.Add(masterAddressInput.onValueChanged.AsObservable().Subscribe(_ => SaveConnectionPreferences()));
            if (portInput != null) _subscriptions.Add(portInput.onValueChanged.AsObservable().Subscribe(_ => SaveConnectionPreferences()));
            if (inviteCodeInput != null) _subscriptions.Add(inviteCodeInput.onValueChanged.AsObservable().Subscribe(_ => SaveConnectionPreferences()));
            if (playerNameInput != null) _subscriptions.Add(playerNameInput.onValueChanged.AsObservable().Subscribe(_ => SaveConnectionPreferences()));
        }

        private void SaveConnectionPreferences()
        {
            var data = new SavedConnectionPreferences
            {
                host = masterAddressInput != null ? masterAddressInput.text : string.Empty,
                port = portInput != null ? portInput.text : string.Empty,
                inviteCode = inviteCodeInput != null ? inviteCodeInput.text : string.Empty,
                playerName = playerNameInput != null ? playerNameInput.text : string.Empty,
                tokenFileNames = _selectedTokenFileNames.ToArray()
            };
            try
            {
                PlayerPrefs.SetString(ConnectionPreferencesKey, JsonUtility.ToJson(data));
                PlayerPrefs.Save();
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning($"[NetworkSandboxView] Could not save connection preferences: {exception.Message}", this);
            }
        }

        private void RestoreConnectionPreferences()
        {
            if (!PlayerPrefs.HasKey(ConnectionPreferencesKey)) return;
            try
            {
                var data = JsonUtility.FromJson<SavedConnectionPreferences>(PlayerPrefs.GetString(ConnectionPreferencesKey));
                if (data == null) return;
                if (masterAddressInput != null) masterAddressInput.SetTextWithoutNotify(data.host ?? string.Empty);
                if (portInput != null) portInput.SetTextWithoutNotify(data.port ?? string.Empty);
                if (inviteCodeInput != null) inviteCodeInput.SetTextWithoutNotify(data.inviteCode ?? string.Empty);
                if (playerNameInput != null) playerNameInput.SetTextWithoutNotify(data.playerName ?? string.Empty);
                var available = new HashSet<string>(NetworkSandboxTokenCatalog.GetPlayerTokenFileNames(), System.StringComparer.Ordinal);
                if (data.tokenFileNames != null)
                    foreach (var fileName in data.tokenFileNames)
                        if (!string.IsNullOrEmpty(fileName) && available.Contains(fileName) && !_selectedTokenFileNames.Contains(fileName))
                            _selectedTokenFileNames.Add(fileName);
                        else if (!string.IsNullOrEmpty(fileName) && !available.Contains(fileName))
                            Debug.LogWarning($"[NetworkSandboxView] Saved token '{fileName}' is missing; select it again when available.", this);
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning($"[NetworkSandboxView] Could not restore connection preferences: {exception.Message}", this);
            }
        }

        [System.Serializable]
        private sealed class SavedConnectionPreferences
        {
            public string host;
            public string port;
            public string inviteCode;
            public string playerName;
            public string[] tokenFileNames;
        }

        private void UpdateTokenListItemLabel(TMP_Text label, string fileName)
        {
            if (label == null)
                return;

            var marker = _selectedTokenFileNames.Contains(fileName) ? "✓ " : string.Empty;
            label.text = marker + Path.GetFileNameWithoutExtension(fileName);
        }

        private void UpdateSelectedTokensText()
        {
            if (selectedTokenText == null)
                return;

            selectedTokenText.text = _selectedTokenFileNames.Count == 0
                ? "Токены не выбраны"
                : $"Выбрано токенов: {_selectedTokenFileNames.Count}";
        }

        private void CloseTokenList()
        {
            ClearTokenList();
            if (tokenListObject != null)
                tokenListObject.SetActive(false);
        }

        private void ClearTokenList()
        {
            _tokenListSubscriptions.Dispose();
            _tokenListSubscriptions = new CompositeDisposable();

            if (tokenListContent == null || tokenListItemPrefab == null)
                return;

            for (var index = tokenListContent.childCount - 1; index >= 0; index--)
            {
                var child = tokenListContent.GetChild(index);
                if (child != tokenListItemPrefab.transform)
                    Destroy(child.gameObject);
            }
        }

        private string ReadInput(TMP_InputField input, string inputName)
        {
            if (input != null)
            {
                return input.text.Trim();
            }

            Debug.LogError($"[NetworkSandboxView.ReadInput] Input '{inputName}' is not assigned.", this);
            return string.Empty;
        }
    }
}
