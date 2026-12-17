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
    public sealed partial class OnlineSessionState : NetworkBehaviour
    {
        private const int MaxPlayerTokens = 16;
        private const string EmptyAsset = "\u0001";

        [SerializeField] private OnlineMapView _mapView;
        [SerializeField] private OnlineMasterView _masterView;
        [SerializeField] private PlayerUIView _playerUIView;

        private readonly SyncVar<string> _mapFileName = new();
        private readonly SyncVar<string> _artFileName = new();
        private readonly SyncVar<bool> _artVisible = new();
        private readonly SyncVar<string> _musicFileName = new();
        private readonly List<string> _playlist = new();
        private int _playlistIndex;
        private int _musicSequence;
        private readonly SyncVar<string> _battleSnapshot = new();
        private readonly SyncVar<string> _sessionLogSnapshot = new();
        private readonly SessionLogSnapshot _sessionLog = new();
        private bool _nextLogAlternate;
        private readonly BattleSnapshot _serverBattle = new();
        private readonly Dictionary<int, BattleEntry> _battleTokens = new();
        private int _nextBattleOrder;
        private CompositeDisposable _masterSubscriptions = new();
        private readonly Dictionary<int, List<PlayingToken>> _playerTokensByClientId = new();
        private readonly Dictionary<int, string> _playerNamesByClientId = new();
        private readonly CharacterCatalog _characterCatalog = new();
        private readonly NpcCatalog _npcCatalog = new();
        private readonly CombatantStateController _combatants = new();
        private readonly OnlineSaveStorage _saveStorage = new();

        private void Awake()
        {
            InitializeVersus();
            InitializeDrawing();
            _mapFileName.OnChange += (_, next, _) => ApplyMap(next);
            _artFileName.OnChange += (_, next, _) => ApplyArt(next);
            _artVisible.OnChange += (_, next, _) => ApplyArtVisibility(next);
            _musicFileName.OnChange += (_, next, _) => ApplyMusic(next);
            _battleSnapshot.OnChange += (_, next, asServer) => { if (!asServer) ApplyBattle(next); };
            _sessionLogSnapshot.OnChange += (_, next, asServer) => { if (!asServer) ApplySessionLog(next); };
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
            _masterSubscriptions.Add(_masterView.MusicFolderRequested.Subscribe(SelectMusicFolder));
            _masterSubscriptions.Add(_mapView.MusicFinished.Subscribe(_ => PlayNextTrack()));
            _masterSubscriptions.Add(_masterView.TokenRequested.Subscribe(CreateToken));
            _masterSubscriptions.Add(_masterView.MapRequested.Subscribe(SelectMap));
            _masterSubscriptions.Add(_masterView.ArtRequested.Subscribe(SelectArt));
            _masterSubscriptions.Add(_masterView.ArtVisibilityRequested.Subscribe(SetArtVisibility));
            _masterSubscriptions.Add(_masterView.SaveRequested.Subscribe(SaveSession));
            _masterSubscriptions.Add(_masterView.LoadRequested.Subscribe(LoadSession));
            _masterSubscriptions.Add(_mapView.BattleRequested.Subscribe(SetBattle));
            _masterSubscriptions.Add(_mapView.NextTurnRequested.Subscribe(_ => NextTurn()));
            _masterSubscriptions.Add(_mapView.InitiativeRequested.Subscribe(ChangeInitiative));
            SetArtVisibility(_masterView.IsArtVisible);
            PublishBattle();
            Debug.Log("[OnlineSessionState.OnStartServer] Master commands subscribed.", this);
        }

        public override void OnStopServer()
        {
            StopVersus();
            _serverDrawing = new MapDrawingSnapshot();
            _drawingSnapshot.Value = string.Empty;
            _masterSubscriptions.Dispose();
            _combatants.Dispose();
            _battleTokens.Clear();
            _serverBattle.entries.Clear();
            _serverBattle.active = false;
            _serverBattle.activeTokenId = -1;
            _nextBattleOrder = 0;
            _playlist.Clear();
            _playlistIndex = 0;
            _playerTokensByClientId.Clear();
            _playerNamesByClientId.Clear();
            _sessionLog.entries.Clear();
            _nextLogAlternate = false;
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
            ApplyArtVisibility(_artVisible.Value);
            ApplyMusic(_musicFileName.Value);
            ApplyBattle(_battleSnapshot.Value);
            ApplySessionLog(_sessionLogSnapshot.Value);
            ApplyVersus(_versusSnapshot.Value);
            ApplyDrawing(_drawingSnapshot.Value);
            SubmitLocalPlayerProfile();
            Debug.Log($"[OnlineSessionState.OnStartClient] Board initialized. IsMaster:{IsServerInitialized}.", this);
        }

        public void AddSessionLog(string message)
        {
            if (!IsServerInitialized || string.IsNullOrWhiteSpace(message)) return;
            _sessionLog.entries.Add(new SessionLogEntry { message = message, alternate = _nextLogAlternate });
            _nextLogAlternate = !_nextLogAlternate;
            if (_sessionLog.entries.Count > 10) _sessionLog.entries.RemoveAt(0);
            _sessionLogSnapshot.Value = JsonUtility.ToJson(_sessionLog);
            if (IsClientInitialized) _mapView?.ShowSessionLog(_sessionLog);
        }

        public string GetTokenLogName(PlayingToken token)
        {
            if (token != null && _battleTokens.TryGetValue(token.ObjectId, out var entry)) return entry.name;
            return token != null ? Path.GetFileNameWithoutExtension(token.AssetFileName) : "Токен";
        }

        private void ApplySessionLog(string json)
        {
            if (_mapView != null)
                _mapView.ShowSessionLog(string.IsNullOrEmpty(json) ? new SessionLogSnapshot() : JsonUtility.FromJson<SessionLogSnapshot>(json));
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
                    _playerUIView.ShowNpc(npc, token.Portrait, token.NpcNumber);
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

        private void SelectMusicFolder(string folderName)
        {
            if (!OnlineAssetCatalog.GetMusicFolderNames().Contains(folderName))
            {
                Debug.LogWarning($"[OnlineSessionState] Unknown music folder '{folderName}'.", this);
                return;
            }
            var tracks = OnlineAssetCatalog.GetSupportedFileNames(Path.Combine(OnlineAssetCatalog.MusicDirectory, folderName));
            if (tracks.Count == 0)
            {
                Debug.LogWarning($"[OnlineSessionState] No MP3 tracks in '{folderName}'.", this);
                return;
            }
            _playlist.Clear();
            foreach (var track in tracks)
                _playlist.Add(Path.Combine(folderName, track).Replace('\\', '/'));
            for (var i = _playlist.Count - 1; i > 0; i--)
            {
                var swapIndex = Random.Range(0, i + 1);
                var track = _playlist[i];
                _playlist[i] = _playlist[swapIndex];
                _playlist[swapIndex] = track;
            }
            _playlistIndex = 0;
            AddSessionLog($"Мастер выбрал музыкальный плейлист: {folderName}.");
            PlayNextTrack();
        }

        private void PlayNextTrack()
        {
            if (_playlist.Count == 0) return;
            var track = _playlist[_playlistIndex];
            _playlistIndex = (_playlistIndex + 1) % _playlist.Count;
            _musicFileName.Value = JsonUtility.ToJson(new MusicSelection { path = track, sequence = ++_musicSequence });
        }

        private void SelectMap(string fileName)
        {
            if (_mapFileName.Value != fileName) ResetDrawingForMap(fileName);
            _mapFileName.Value = fileName;
            AddSessionLog($"Мастер выбрал карту: {Path.GetFileNameWithoutExtension(fileName)}.");
            Debug.Log($"[OnlineSessionState.SelectMap] Selected '{fileName}'.", this);
        }

        private void SaveSession(string saveName)
        {
            try
            {
                var save = new OnlineSaveData
                {
                    name = saveName,
                    map = _mapFileName.Value,
                    art = _artFileName.Value,
                    artVisible = _artVisible.Value,
                    battleActive = _serverBattle.active,
                    playlist = new List<string>(_playlist),
                    playlistIndex = _playlistIndex
                };
                var tokens = FindObjectsByType<PlayingToken>(FindObjectsSortMode.None);
                foreach (var token in tokens)
                {
                    if (!token.IsServerInitialized || !_battleTokens.TryGetValue(token.ObjectId, out var entry)) continue;
                    token.TryCaptureCombat(out var combat, out var baseArmor, out var coverArmor);
                    if (entry.tokenId == _serverBattle.activeTokenId) save.activeTokenIndex = save.tokens.Count;
                    save.tokens.Add(new OnlineSavedToken
                    {
                        directory = token.AssetDirectoryName,
                        fileName = token.AssetFileName,
                        playerName = token.PlayerName,
                        npcNumber = token.NpcNumber,
                        isDead = token.IsDead,
                        position = token.transform.position,
                        initiative = entry.initiative,
                        order = entry.order,
                        combat = combat,
                        baseArmor = baseArmor,
                        coverArmor = coverArmor
                    });
                }
                if (!_saveStorage.TryAdd(save))
                    Debug.LogWarning($"[OnlineSessionState] Save '{saveName}' already exists or has an invalid name.", this);
                else
                {
                    Debug.Log($"[OnlineSessionState] Saved '{saveName}' ({save.tokens.Count} tokens).", this);
                    AddSessionLog($"Мастер сохранил сессию: {saveName}.");
                }
            }
            catch (System.Exception exception)
            {
                Debug.LogError($"[OnlineSessionState] Could not save '{saveName}': {exception}", this);
            }
        }

        private void LoadSession(string saveName)
        {
            try
            {
                if (!_saveStorage.TryGet(saveName, out var save))
                {
                    Debug.LogWarning($"[OnlineSessionState] Save '{saveName}' was not found.", this);
                    return;
                }
                if (!ValidateSave(save, out var error))
                {
                    Debug.LogError($"[OnlineSessionState] Cannot load '{saveName}': {error}", this);
                    return;
                }

                if (_serverVersus != null) { _serverVersus = null; PublishVersus(); }
                _serverBattle.active = false;
                foreach (var token in FindObjectsByType<PlayingToken>(FindObjectsSortMode.None))
                    if (token.IsServerInitialized) ServerManager.Despawn(token.NetworkObject);
                _battleTokens.Clear();
                _serverBattle.entries.Clear();
                _serverBattle.activeTokenId = -1;
                _nextBattleOrder = 0;
                foreach (var tokens in _playerTokensByClientId.Values) tokens.Clear();

                var restored = new List<PlayingToken>();
                foreach (var savedToken in save.tokens)
                {
                    NetworkConnection owner = null;
                    if (!string.IsNullOrEmpty(savedToken.playerName))
                        foreach (var pair in _playerNamesByClientId)
                            if (string.Equals(pair.Value, savedToken.playerName, System.StringComparison.OrdinalIgnoreCase) &&
                                ServerManager.Clients.TryGetValue(pair.Key, out var connection) && connection.IsValid)
                            {
                                owner = connection;
                                break;
                            }
                    var token = CreateServerToken(new OnlineTokenAsset(savedToken.directory, savedToken.fileName), owner, savedToken.playerName, savedToken);
                    restored.Add(token);
                    if (owner != null && _playerTokensByClientId.TryGetValue(owner.ClientId, out var playerTokens)) playerTokens.Add(token);
                }

                var previousDrawingMap = _mapFileName.Value;
                _mapFileName.Value = string.IsNullOrEmpty(save.map) || save.map == EmptyAsset ? EmptyAsset : save.map;
                if (previousDrawingMap != _mapFileName.Value) ResetDrawingForMap(_mapFileName.Value);
                _artFileName.Value = string.IsNullOrEmpty(save.art) || save.art == EmptyAsset ? EmptyAsset : save.art;
                ApplyMap(_mapFileName.Value);
                ApplyArt(_artFileName.Value);
                SetArtVisibility(save.artVisible);
                _masterView.SetArtToggle(save.artVisible);
                _playlist.Clear();
                if (save.playlist != null) _playlist.AddRange(save.playlist);
                _playlistIndex = _playlist.Count > 0 ? save.playlistIndex % _playlist.Count : 0;
                _serverBattle.active = save.battleActive;
                if (_serverBattle.active)
                {
                    _serverBattle.entries.AddRange(_battleTokens.Values);
                    SortBattle();
                    if (save.activeTokenIndex >= 0 && save.activeTokenIndex < restored.Count)
                        _serverBattle.activeTokenId = restored[save.activeTokenIndex].ObjectId;
                    else if (_serverBattle.entries.Count > 0)
                        _serverBattle.activeTokenId = _serverBattle.entries[0].tokenId;
                }
                PublishBattle();
                AddSessionLog($"Мастер загрузил сессию: {saveName}.");
                Debug.Log($"[OnlineSessionState] Loaded '{saveName}' ({restored.Count} tokens).", this);
            }
            catch (System.Exception exception)
            {
                Debug.LogError($"[OnlineSessionState] Could not load '{saveName}': {exception}", this);
            }
        }

        private bool ValidateSave(OnlineSaveData save, out string error)
        {
            error = null;
            if (save == null || save.version != 1 || save.tokens == null || _masterView.TokenPrefab == null)
                error = "Invalid save, unsupported version, or missing token prefab.";
            else if ((!string.IsNullOrEmpty(save.map) && save.map != EmptyAsset && !OnlineAssetCatalog.TryGetPath(OnlineAssetCatalog.MapBacksDirectory, save.map, out _)) ||
                     (!string.IsNullOrEmpty(save.art) && save.art != EmptyAsset && !OnlineAssetCatalog.TryGetPath(OnlineAssetCatalog.MapArtsDirectory, save.art, out _)))
                error = "Saved map or art file is missing.";
            else if (save.playlistIndex < 0 || (save.playlist != null && save.playlist.Exists(path => !OnlineAssetCatalog.TryGetPath(OnlineAssetCatalog.MusicDirectory, path, out _))))
                error = "Saved playlist is invalid or a music file is missing.";
            else
                foreach (var token in save.tokens)
                {
                    if (token == null || !IsAllowedTokenDirectory(token.directory) || !OnlineAssetCatalog.TryGetPath(token.directory, token.fileName, out _))
                    { error = "A saved token image is missing or invalid."; break; }
                    if (token.combat != null && ((token.directory == OnlineAssetCatalog.TokensDirectory && !_characterCatalog.TryGetByTokenFileName(token.fileName, out _)) ||
                        (token.directory == OnlineAssetCatalog.TokensNpcDirectory && !_npcCatalog.TryGetByTokenFileName(token.fileName, out _))))
                    { error = $"Character data for '{token.fileName}' is missing."; break; }
                }
            return error == null;
        }

        private void SelectArt(string fileName)
        {
            _artFileName.Value = fileName;
            AddSessionLog($"Мастер выбрал арт: {Path.GetFileNameWithoutExtension(fileName)}.");
            Debug.Log($"[OnlineSessionState.SelectArt] Selected '{fileName}'.", this);
        }

        private void SetArtVisibility(bool visible)
        {
            var changed = _artVisible.Value != visible;
            _artVisible.Value = visible;
            ApplyArtVisibility(visible);
            if (changed) AddSessionLog(visible ? "Мастер показал арт." : "Мастер скрыл арт.");
        }

        private void ApplyArtVisibility(bool visible)
        {
            if (_mapView != null) _mapView.SetArtVisible(visible);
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

            foreach (var pair in _playerNamesByClientId)
                if (pair.Key != sender.ClientId && ServerManager.Clients.ContainsKey(pair.Key) && string.Equals(pair.Value, normalizedName, System.StringComparison.OrdinalIgnoreCase))
                {
                    Debug.LogWarning($"[OnlineSessionState] Player name '{normalizedName}' is already in use.", this);
                    return;
                }

            var restoredTokens = new List<PlayingToken>();
            foreach (var token in FindObjectsByType<PlayingToken>(FindObjectsSortMode.None))
                if (token.IsServerInitialized && !string.IsNullOrEmpty(token.PlayerName) &&
                    string.Equals(token.PlayerName, normalizedName, System.StringComparison.OrdinalIgnoreCase) &&
                    (token.Owner == null || !token.Owner.IsValid))
                {
                    token.GiveOwnership(sender);
                    restoredTokens.Add(token);
                }
            if (restoredTokens.Count > 0)
            {
                _playerNamesByClientId[sender.ClientId] = normalizedName;
                _playerTokensByClientId[sender.ClientId] = restoredTokens;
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
            _playerNamesByClientId[sender.ClientId] = normalizedName;
        }

        private void SubmitLocalPlayerProfile()
        {
            if (IsServerInitialized || !NetworkSandboxLocalPlayerProfile.TryGet(out var playerName, out var tokenFileNames))
                return;

            RequestPlayerTokensServerRpc(playerName, tokenFileNames);
        }

        private PlayingToken CreateServerToken(OnlineTokenAsset asset, NetworkConnection owner, string playerName, OnlineSavedToken saved = null)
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
            var npcNumber = asset.DirectoryName == OnlineAssetCatalog.TokensNpcDirectory
                ? (saved != null && saved.npcNumber > 0 ? saved.npcNumber : GetNextNpcNumber(asset.FileName))
                : 0;
            token.InitializeOnServer(asset.DirectoryName, asset.FileName, saved != null ? saved.position : Vector3.zero, playerName, npcNumber, saved != null && saved.isDead);
            var tokenId = System.Guid.NewGuid().ToString("N");
            CombatantState state = null;
            var initiative = 0;
            var displayName = Path.GetFileNameWithoutExtension(asset.FileName);
            System.Collections.Generic.List<CharacterCreation.EquipmentData> equipment = null;
            System.Collections.Generic.List<CharacterCreation.Characteristic> characteristics = null;
            System.Collections.Generic.List<CharacterCreation.SkillData> skills = null;
            System.Collections.Generic.List<CharacterCreation.SpecializationData> specializations = null;
            System.Collections.Generic.List<CharacterCreation.PsyData> powers = null;
            if (asset.DirectoryName == OnlineAssetCatalog.TokensNpcDirectory && _npcCatalog.TryGetByTokenFileName(asset.FileName, out var npc))
            {
                state = _combatants.CreateForNpc(tokenId, npc);
                equipment = npc.Equipments;
                characteristics = npc.Characteristics; skills = npc.Skills; specializations = npc.Specializations; powers = npc.PsyPowers;
                displayName = $"{npc.Name} {npcNumber}";
                initiative = npc.Initiative ?? CalculateInitiative(npc.Characteristics);
            }
            else if (asset.DirectoryName == OnlineAssetCatalog.TokensDirectory && _characterCatalog.TryGetByTokenFileName(asset.FileName, out var character))
            {
                state = _combatants.CreateForCharacter(tokenId, character);
                equipment = character.Equipments;
                characteristics = character.Characteristics; skills = character.Skills; specializations = character.Specializations; powers = character.PsyPowers;
                displayName = character.Name;
                initiative = CalculateInitiative(character.Characteristics);
            }
            if (state != null)
            {
                token.BindAttackData(characteristics, skills, specializations, equipment, powers,
                    asset.DirectoryName == OnlineAssetCatalog.TokensNpcDirectory && _npcCatalog.TryGetByTokenFileName(asset.FileName, out var attackNpc)
                        ? attackNpc.Talents : _characterCatalog.TryGetByTokenFileName(asset.FileName, out var attackCharacter) ? attackCharacter.Talents : null);
                if (equipment != null)
                    foreach (var item in equipment)
                        if (item is CharacterCreation.MeleeWeaponData weapon)
                        {
                            state.SetEquippedWeapon(weapon.name);
                            break;
                        }
                if (equipment != null)
                    foreach (var item in equipment)
                        if (item is CharacterCreation.RangedWeaponData ranged && !string.IsNullOrWhiteSpace(ranged.name) && !state.RangedWeaponAmmoByName.ContainsKey(ranged.name))
                            _combatants.SetRangedWeaponAmmo(tokenId, ranged.name, ranged.clip, ranged.clip, (int)System.Math.Min(int.MaxValue, (long)System.Math.Max(0, ranged.clip) * 2));
                token.BindCombatState(_combatants, tokenId);
                if (saved?.combat != null) token.RestoreCombat(saved.combat, saved.baseArmor, saved.coverArmor);
            }
            else
                Debug.LogWarning($"[OnlineSessionState] Combat data not found: {asset.FileName}");
            if (npcNumber > 0 && displayName == Path.GetFileNameWithoutExtension(asset.FileName))
                displayName = $"{displayName} {npcNumber}";
            ServerManager.Spawn(token.NetworkObject, owner);
            var battleEntry = new BattleEntry { tokenId = token.ObjectId, name = displayName, initiative = initiative, order = _nextBattleOrder++ };
            if (saved != null)
            {
                battleEntry.initiative = saved.initiative;
                battleEntry.order = saved.order;
                _nextBattleOrder = System.Math.Max(_nextBattleOrder, saved.order + 1);
            }
            _battleTokens[token.ObjectId] = battleEntry;
            token.RegisterBattleSession(this);
            if (saved == null) AddSessionLog($"На карту добавлен токен {displayName}.");
            if (_serverBattle.active)
            {
                _serverBattle.entries.Add(battleEntry);
                SortBattle();
                if (_serverBattle.activeTokenId < 0) _serverBattle.activeTokenId = _serverBattle.entries[0].tokenId;
                if (_serverBattle.entries.Count == 1) ApplyCurrentTurnConditions();
                PublishBattle();
            }
            Debug.Log($"[OnlineSessionState.CreateServerToken] Created '{asset.FileName}' for '{playerName}'.", this);
            return token;
        }

        private int GetNextNpcNumber(string fileName)
        {
            var used = new HashSet<int>();
            foreach (var token in FindObjectsByType<PlayingToken>(FindObjectsSortMode.None))
                if (token.IsServerInitialized && token.AssetDirectoryName == OnlineAssetCatalog.TokensNpcDirectory &&
                    string.Equals(token.AssetFileName, fileName, System.StringComparison.Ordinal) && token.NpcNumber > 0)
                    used.Add(token.NpcNumber);
            var number = 1;
            while (used.Contains(number)) number++;
            return number;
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
            AddSessionLog(active ? "Мастер начал бой." : "Мастер завершил бой.");
            _serverBattle.active = active;
            _serverBattle.entries.Clear();
            _serverBattle.activeTokenId = -1;
            if (active)
            {
                foreach (var token in FindObjectsByType<PlayingToken>(FindObjectsSortMode.None))
                    if (token.IsServerInitialized) token.RestoreTurnResources();
                _serverBattle.entries.AddRange(_battleTokens.Values);
                SortBattle();
                if (_serverBattle.entries.Count > 0) _serverBattle.activeTokenId = _serverBattle.entries[0].tokenId;
                if (_serverBattle.entries.Count > 0)
                {
                    AddSessionLog($"Ход: {_serverBattle.entries[0].name}.");
                    ApplyCurrentTurnConditions();
                }
            }
            PublishBattle();
        }

        private void NextTurn()
        {
            if (!_serverBattle.active || _serverBattle.entries.Count == 0) return;
            ApplyEndOfCurrentTurnConditions();
            var index = _serverBattle.entries.FindIndex(entry => entry.tokenId == _serverBattle.activeTokenId);
            _serverBattle.activeTokenId = _serverBattle.entries[(index + 1) % _serverBattle.entries.Count].tokenId;
            AddSessionLog($"Ход: {_serverBattle.entries[(index + 1) % _serverBattle.entries.Count].name}.");
            ApplyCurrentTurnConditions();
            PublishBattle();
        }

        private void ApplyEndOfCurrentTurnConditions()
        {
            foreach (var token in FindObjectsByType<PlayingToken>(FindObjectsSortMode.None))
                if (token.IsServerInitialized && token.ObjectId == _serverBattle.activeTokenId)
                {
                    token.ApplyEndOfTurnConditions();
                    return;
                }
        }

        private void ChangeInitiative(InitiativeChange change)
        {
            if (!_serverBattle.active || (change.Delta != 1 && change.Delta != -1) || !_battleTokens.TryGetValue(change.TokenId, out var entry)) return;
            entry.initiative = (int)System.Math.Clamp((long)entry.initiative + change.Delta, int.MinValue, int.MaxValue);
            AddSessionLog($"{entry.name}: инициатива изменена до {entry.initiative}.");
            SortBattle();
            PublishBattle();
        }

        public void RemoveBattleToken(int tokenId)
        {
            if (_serverVersus != null && (_serverVersus.attacker.tokenId == tokenId || _serverVersus.defender.tokenId == tokenId))
            {
                _serverVersus = null;
                PublishVersus();
            }
            if (!_battleTokens.Remove(tokenId)) return;
            var index = _serverBattle.entries.FindIndex(entry => entry.tokenId == tokenId);
            if (index < 0) return;
            var wasActive = _serverBattle.activeTokenId == tokenId;
            _serverBattle.entries.RemoveAt(index);
            if (wasActive)
            {
                _serverBattle.activeTokenId = _serverBattle.entries.Count == 0 ? -1 : _serverBattle.entries[index % _serverBattle.entries.Count].tokenId;
                if (_serverBattle.active && _serverBattle.entries.Count > 0) ApplyCurrentTurnConditions();
            }
            PublishBattle();
        }

        private void ApplyCurrentTurnConditions()
        {
            foreach (var token in FindObjectsByType<PlayingToken>(FindObjectsSortMode.None))
                if (token.IsServerInitialized && token.ObjectId == _serverBattle.activeTokenId)
                {
                    token.RestoreTurnResources();
                    if (_serverVersus != null && _serverVersus.defender.tokenId == token.ObjectId) PublishVersus();
                    token.ApplyStartOfTurnConditions();
                    return;
                }
        }

        public void UnregisterToken(PlayingToken token)
        {
            if (token == null) return;
            var tokenName = GetTokenLogName(token);
            RemoveBattleToken(token.ObjectId);
            AddSessionLog($"Токен {tokenName} убран с карты.");
            foreach (var tokens in _playerTokensByClientId.Values)
                tokens.Remove(token);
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
            if (_mapView == null) return;
            if (fileName == EmptyAsset) _mapView.ClearMap();
            else if (!string.IsNullOrWhiteSpace(fileName)) _mapView.SetMap(fileName);
        }

        private void ApplyArt(string fileName)
        {
            if (_mapView == null) return;
            if (fileName == EmptyAsset) _mapView.ClearArt();
            else if (!string.IsNullOrWhiteSpace(fileName)) _mapView.SetArt(fileName);
        }

        private void ApplyMusic(string selectionJson)
        {
            if (_mapView == null) return;
            if (string.IsNullOrWhiteSpace(selectionJson)) { _mapView.StopMusic(); return; }
            var selection = JsonUtility.FromJson<MusicSelection>(selectionJson);
            if (selection != null && !string.IsNullOrWhiteSpace(selection.path))
                _mapView.PlayMusic(selection.path, selection.sequence);
        }

        [System.Serializable]
        private sealed class MusicSelection
        {
            public string path;
            public int sequence;
        }
    }
}
