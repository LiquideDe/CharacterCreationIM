using System.Collections.Generic;
using System.IO;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using CharacterCreation.Vtt.Networking;
using R3;
using UnityEngine;

namespace OnlineIM
{
    public sealed class OnlineSessionState : NetworkBehaviour
    {
        private const int MaxPlayerTokens = 16;

        [SerializeField] private OnlineMapView _mapView;
        [SerializeField] private OnlineMasterView _masterView;
        [SerializeField] private PlayerUIView _playerUIView;

        private readonly SyncVar<string> _mapFileName = new();
        private readonly SyncVar<string> _artFileName = new();
        private readonly SyncVar<string> _musicFileName = new();
        private readonly SyncVar<string> _battleSnapshot = new();
        private readonly BattleSnapshot _serverBattle = new();
        private readonly Dictionary<int, BattleEntry> _battleTokens = new();
        private int _nextBattleOrder;
        private CompositeDisposable _masterSubscriptions = new();
        private readonly Dictionary<int, List<PlayingToken>> _playerTokensByClientId = new();
        private readonly CharacterCatalog _characterCatalog = new();
        private readonly NpcCatalog _npcCatalog = new();
        private readonly CombatantStateController _combatants = new();

        private void Awake()
        {
            _mapFileName.OnChange += (_, next, _) => ApplyMap(next);
            _artFileName.OnChange += (_, next, _) => ApplyArt(next);
            _musicFileName.OnChange += (_, next, _) => ApplyMusic(next);
            _battleSnapshot.OnChange += (_, next, asServer) => { if (!asServer) ApplyBattle(next); };
        }

        public override void OnStartServer()
        {
            _characterCatalog.Load();
            _npcCatalog.Load();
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
            _masterSubscriptions.Add(_mapView.BattleRequested.Subscribe(SetBattle));
            _masterSubscriptions.Add(_mapView.NextTurnRequested.Subscribe(_ => NextTurn()));
            _masterSubscriptions.Add(_mapView.InitiativeRequested.Subscribe(ChangeInitiative));
            PublishBattle();
            Debug.Log("[OnlineSessionState.OnStartServer] Master commands subscribed.", this);
        }

        public override void OnStopServer()
        {
            _masterSubscriptions.Dispose();
            _combatants.Dispose();
            _battleTokens.Clear();
            _serverBattle.entries.Clear();
            _serverBattle.active = false;
            _serverBattle.activeTokenId = -1;
            _nextBattleOrder = 0;
        }

        public override void OnStartClient()
        {
            if (_mapView == null)
            {
                Debug.LogError("[OnlineSessionState.OnStartClient] Map view is not assigned.", this);
                return;
            }

            _mapView.EnterSession(IsServerInitialized);
            _characterCatalog.Load();
            if (IsServerInitialized)
                _npcCatalog.Load();
            ApplyMap(_mapFileName.Value);
            ApplyArt(_artFileName.Value);
            ApplyMusic(_musicFileName.Value);
            ApplyBattle(_battleSnapshot.Value);
            SubmitLocalPlayerProfile();
            Debug.Log($"[OnlineSessionState.OnStartClient] Board initialized. IsMaster:{IsServerInitialized}.", this);
        }

        public void ShowTokenCard(PlayingToken token)
        {
            if (_playerUIView == null)
            {
                Debug.LogError("[FIX:TokenCard] Player UI View is not assigned in OnlineSessionState.", this);
                return;
            }
            if (token == null)
                return;

            if (token.AssetDirectoryName == OnlineAssetCatalog.TokensNpcDirectory)
            {
                if (!IsServerInitialized)
                    return;
                if (_npcCatalog.TryGetByTokenFileName(token.AssetFileName, out var npc))
                {
                    _playerUIView.ShowNpc(npc, token.Portrait);
                    _playerUIView.BindToken(token, npc.Equipments, npc.PsyPowers);
                }
                else
                    Debug.LogWarning($"[OnlineSessionState] NPC data not found: {token.AssetFileName}");
            }
            else if (token.AssetDirectoryName == OnlineAssetCatalog.TokensDirectory)
            {
                if (_characterCatalog.TryGetByTokenFileName(token.AssetFileName, out var character))
                {
                    _playerUIView.ShowCharacter(character, token.Portrait);
                    _playerUIView.BindToken(token, character.Equipments, character.PsyPowers);
                }
                else
                    Debug.LogWarning($"[OnlineSessionState] Character data not found: {token.AssetFileName}");
            }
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

        private void CreateToken(OnlineTokenAsset asset)
        {
            CreateServerToken(asset, null, string.Empty);
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestPlayerTokensServerRpc(string playerName, string[] tokenFileNames, NetworkConnection sender = null)
        {
            if (sender == null || !sender.IsValid)
            {
                Debug.LogWarning("[OnlineSessionState.RequestPlayerTokensServerRpc] Received a profile request without a valid connection.", this);
                return;
            }

            if (_playerTokensByClientId.ContainsKey(sender.ClientId))
            {
                Debug.LogWarning($"[OnlineSessionState.RequestPlayerTokensServerRpc] Client {sender.ClientId} already has player tokens.", this);
                return;
            }

            if (tokenFileNames == null || tokenFileNames.Length == 0 || tokenFileNames.Length > MaxPlayerTokens)
            {
                Debug.LogWarning($"[OnlineSessionState.RequestPlayerTokensServerRpc] Client {sender.ClientId} requested an invalid number of tokens.", this);
                return;
            }

            var normalizedName = NormalizePlayerName(playerName);
            if (string.IsNullOrWhiteSpace(normalizedName))
            {
                Debug.LogWarning($"[OnlineSessionState.RequestPlayerTokensServerRpc] Client {sender.ClientId} provided an empty player name.", this);
                return;
            }

            var playerTokens = new List<PlayingToken>();
            foreach (var tokenFileName in tokenFileNames)
            {
                if (!OnlineAssetCatalog.TryGetPath(OnlineAssetCatalog.TokensDirectory, tokenFileName, out _))
                {
                    Debug.LogWarning($"[OnlineSessionState.RequestPlayerTokensServerRpc] Client {sender.ClientId} requested invalid token '{tokenFileName}'.", this);
                    continue;
                }

                var token = CreateServerToken(
                    new OnlineTokenAsset(OnlineAssetCatalog.TokensDirectory, tokenFileName),
                    sender,
                    normalizedName);
                if (token != null)
                    playerTokens.Add(token);
            }

            if (playerTokens.Count == 0)
            {
                Debug.LogWarning($"[OnlineSessionState.RequestPlayerTokensServerRpc] Client {sender.ClientId} has no valid selected tokens.", this);
                return;
            }

            _playerTokensByClientId.Add(sender.ClientId, playerTokens);
        }

        private void SubmitLocalPlayerProfile()
        {
            if (IsServerInitialized || !NetworkSandboxLocalPlayerProfile.TryGet(out var playerName, out var tokenFileNames))
                return;

            RequestPlayerTokensServerRpc(playerName, tokenFileNames);
        }

        private PlayingToken CreateServerToken(OnlineTokenAsset asset, NetworkConnection owner, string playerName)
        {
            if (_masterView == null || _masterView.TokenPrefab == null)
            {
                Debug.LogError("[OnlineSessionState.CreateServerToken] Token prefab is not assigned in OnlineMasterView.", this);
                return null;
            }

            if (!IsAllowedTokenDirectory(asset.DirectoryName) || !OnlineAssetCatalog.TryGetPath(asset.DirectoryName, asset.FileName, out _))
            {
                Debug.LogWarning($"[OnlineSessionState.CreateServerToken] Invalid token '{asset.DirectoryName}/{asset.FileName}'.", this);
                return null;
            }

            // Tokens must stay independent from the map transform. Otherwise a scale
            // applied to the map also scales token coordinates and sprite sizes.
            var token = Instantiate(_masterView.TokenPrefab);
            token.InitializeOnServer(asset.DirectoryName, asset.FileName, Vector3.zero, playerName);
            var tokenId = System.Guid.NewGuid().ToString("N");
            CombatantState state = null;
            var initiative = 0;
            var displayName = Path.GetFileNameWithoutExtension(asset.FileName);
            System.Collections.Generic.List<CharacterCreation.EquipmentData> equipment = null;
            if (asset.DirectoryName == OnlineAssetCatalog.TokensNpcDirectory && _npcCatalog.TryGetByTokenFileName(asset.FileName, out var npc))
            {
                state = _combatants.CreateForNpc(tokenId, npc);
                equipment = npc.Equipments;
                displayName = npc.Name;
                initiative = npc.Initiative ?? CalculateInitiative(npc.Characteristics);
            }
            else if (asset.DirectoryName == OnlineAssetCatalog.TokensDirectory && _characterCatalog.TryGetByTokenFileName(asset.FileName, out var character))
            {
                state = _combatants.CreateForCharacter(tokenId, character);
                equipment = character.Equipments;
                displayName = character.Name;
                initiative = CalculateInitiative(character.Characteristics);
            }
            if (state != null)
            {
                if (equipment != null)
                    foreach (var item in equipment)
                        if (item is CharacterCreation.RangedWeaponData ranged && !string.IsNullOrWhiteSpace(ranged.name) && !state.RangedWeaponAmmoByName.ContainsKey(ranged.name))
                            _combatants.SetRangedWeaponAmmo(tokenId, ranged.name, ranged.clip, ranged.clip, (int)System.Math.Min(int.MaxValue, (long)System.Math.Max(0, ranged.clip) * 2));
                token.BindCombatState(_combatants, tokenId);
            }
            else
                Debug.LogWarning($"[OnlineSessionState] Combat data not found: {asset.FileName}");
            ServerManager.Spawn(token.NetworkObject, owner);
            var battleEntry = new BattleEntry { tokenId = token.ObjectId, name = displayName, initiative = initiative, order = _nextBattleOrder++ };
            _battleTokens[token.ObjectId] = battleEntry;
            token.RegisterBattleSession(this);
            if (_serverBattle.active)
            {
                _serverBattle.entries.Add(battleEntry);
                SortBattle();
                if (_serverBattle.activeTokenId < 0) _serverBattle.activeTokenId = _serverBattle.entries[0].tokenId;
                PublishBattle();
            }
            Debug.Log($"[OnlineSessionState.CreateServerToken] Created '{asset.FileName}' for '{playerName}'.", this);
            return token;
        }

        private static int CalculateInitiative(IEnumerable<CharacterCreation.Characteristic> characteristics)
        {
            var agility = 0;
            var toughness = 0;
            if (characteristics != null)
                foreach (var characteristic in characteristics)
                {
                    if (characteristic == null) continue;
                    if (characteristic.Name == "Ловкость") agility = characteristic.Level / 10;
                    if (characteristic.Name == "Выносливость") toughness = characteristic.Level / 10;
                }
            return agility + toughness;
        }

        private void SetBattle(bool active)
        {
            _serverBattle.active = active;
            _serverBattle.entries.Clear();
            _serverBattle.activeTokenId = -1;
            if (active)
            {
                _serverBattle.entries.AddRange(_battleTokens.Values);
                SortBattle();
                if (_serverBattle.entries.Count > 0) _serverBattle.activeTokenId = _serverBattle.entries[0].tokenId;
            }
            PublishBattle();
        }

        private void NextTurn()
        {
            if (!_serverBattle.active || _serverBattle.entries.Count == 0) return;
            var index = _serverBattle.entries.FindIndex(entry => entry.tokenId == _serverBattle.activeTokenId);
            _serverBattle.activeTokenId = _serverBattle.entries[(index + 1) % _serverBattle.entries.Count].tokenId;
            PublishBattle();
        }

        private void ChangeInitiative(InitiativeChange change)
        {
            if (!_serverBattle.active || (change.Delta != 1 && change.Delta != -1) || !_battleTokens.TryGetValue(change.TokenId, out var entry)) return;
            entry.initiative = (int)System.Math.Clamp((long)entry.initiative + change.Delta, int.MinValue, int.MaxValue);
            SortBattle();
            PublishBattle();
        }

        public void RemoveBattleToken(int tokenId)
        {
            if (!_battleTokens.Remove(tokenId)) return;
            var index = _serverBattle.entries.FindIndex(entry => entry.tokenId == tokenId);
            if (index < 0) return;
            var wasActive = _serverBattle.activeTokenId == tokenId;
            _serverBattle.entries.RemoveAt(index);
            if (wasActive)
                _serverBattle.activeTokenId = _serverBattle.entries.Count == 0 ? -1 : _serverBattle.entries[index % _serverBattle.entries.Count].tokenId;
            PublishBattle();
        }

        private void SortBattle()
        {
            _serverBattle.entries.Sort((a, b) => { var result = b.initiative.CompareTo(a.initiative); return result != 0 ? result : a.order.CompareTo(b.order); });
        }

        private void PublishBattle() => _battleSnapshot.Value = JsonUtility.ToJson(_serverBattle);

        private void ApplyBattle(string json)
        {
            if (_mapView != null)
                _mapView.ShowBattle(string.IsNullOrEmpty(json) ? new BattleSnapshot() : JsonUtility.FromJson<BattleSnapshot>(json));
        }

        private static bool IsAllowedTokenDirectory(string directoryName)
        {
            return directoryName == OnlineAssetCatalog.TokensDirectory || directoryName == OnlineAssetCatalog.TokensNpcDirectory;
        }

        private static string NormalizePlayerName(string playerName)
        {
            var result = playerName?.Trim();
            return string.IsNullOrEmpty(result) ? string.Empty : result.Substring(0, Mathf.Min(result.Length, 32));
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
