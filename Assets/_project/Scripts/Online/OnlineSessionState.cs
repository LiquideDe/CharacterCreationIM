using System.IO;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using R3;
using UnityEngine;

namespace OnlineIM
{
    public sealed class OnlineSessionState : NetworkBehaviour
    {
        [SerializeField] private OnlineMapView _mapView;
        [SerializeField] private OnlineMasterView _masterView;

        private readonly SyncVar<string> _mapFileName = new();
        private readonly SyncVar<string> _artFileName = new();
        private readonly SyncVar<string> _musicFileName = new();
        private CompositeDisposable _masterSubscriptions = new();

        private void Awake()
        {
            _mapFileName.OnChange += (_, next, _) => ApplyMap(next);
            _artFileName.OnChange += (_, next, _) => ApplyArt(next);
            _musicFileName.OnChange += (_, next, _) => ApplyMusic(next);
        }

        public override void OnStartServer()
        {
            if (_masterView == null)
            {
                Debug.LogError("[OnlineSessionState.OnStartServer] Master view is not assigned.", this);
                return;
            }

            _masterSubscriptions.Dispose();
            _masterSubscriptions = new CompositeDisposable();
            _masterSubscriptions.Add(_masterView.AmbientRequested.Subscribe(_ => SelectAmbientTrack()));
            _masterSubscriptions.Add(_masterView.BattleRequested.Subscribe(_ => SelectBattleTrack()));
            _masterSubscriptions.Add(_masterView.TokenRequested.Subscribe(CreateToken));
            _masterSubscriptions.Add(_masterView.MapRequested.Subscribe(SelectMap));
            _masterSubscriptions.Add(_masterView.ArtRequested.Subscribe(SelectArt));
            Debug.Log("[OnlineSessionState.OnStartServer] Master commands subscribed.", this);
        }

        public override void OnStopServer()
        {
            _masterSubscriptions.Dispose();
        }

        public override void OnStartClient()
        {
            if (_mapView == null)
            {
                Debug.LogError("[OnlineSessionState.OnStartClient] Map view is not assigned.", this);
                return;
            }

            _mapView.EnterSession(IsServerInitialized);
            ApplyMap(_mapFileName.Value);
            ApplyArt(_artFileName.Value);
            ApplyMusic(_musicFileName.Value);
            Debug.Log($"[OnlineSessionState.OnStartClient] Board initialized. IsMaster:{IsServerInitialized}.", this);
        }

        private void SelectAmbientTrack()
        {
            SelectRandomTrack(OnlineAssetCatalog.AmbientDirectory);
        }

        private void SelectBattleTrack()
        {
            SelectRandomTrack(OnlineAssetCatalog.BattleDirectory);
        }

        private void SelectRandomTrack(string directoryName)
        {
            var tracks = OnlineAssetCatalog.GetSupportedFileNames(directoryName);
            if (tracks.Count == 0)
            {
                Debug.LogWarning($"[OnlineSessionState.SelectRandomTrack] No tracks in '{directoryName}'.", this);
                return;
            }

            var musicSubdirectory = directoryName.Substring(OnlineAssetCatalog.MusicDirectory.Length + 1);
            _musicFileName.Value = Path.Combine(musicSubdirectory, tracks[Random.Range(0, tracks.Count)]).Replace('\\', '/');
            Debug.Log($"[OnlineSessionState.SelectRandomTrack] Selected '{_musicFileName.Value}'.", this);
        }

        private void SelectMap(string fileName)
        {
            _mapFileName.Value = fileName;
            Debug.Log($"[OnlineSessionState.SelectMap] Selected '{fileName}'.", this);
        }

        private void SelectArt(string fileName)
        {
            _artFileName.Value = fileName;
            Debug.Log($"[OnlineSessionState.SelectArt] Selected '{fileName}'.", this);
        }

        private void CreateToken(string fileName)
        {
            if (_masterView == null || _masterView.TokenPrefab == null)
            {
                Debug.LogError("[OnlineSessionState.CreateToken] Token prefab is not assigned in OnlineMasterView.", this);
                return;
            }

            // Tokens must stay independent from the map transform. Otherwise a scale
            // applied to the map also scales token coordinates and sprite sizes.
            var token = Instantiate(_masterView.TokenPrefab);
            token.InitializeOnServer(fileName, Vector3.zero);
            ServerManager.Spawn(token.NetworkObject);
        }

        private void ApplyMap(string fileName)
        {
            if (_mapView != null && !string.IsNullOrWhiteSpace(fileName))
                _mapView.SetMap(fileName);
        }

        private void ApplyArt(string fileName)
        {
            if (_mapView != null && !string.IsNullOrWhiteSpace(fileName))
                _mapView.SetArt(fileName);
        }

        private void ApplyMusic(string fileName)
        {
            if (_mapView != null && !string.IsNullOrWhiteSpace(fileName))
                _mapView.PlayMusic(fileName);
        }
    }
}
