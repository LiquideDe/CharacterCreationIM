using System;
using System.Collections;
using System.IO;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.EventSystems;
using R3;
using System.Collections.Generic;

namespace OnlineIM
{
    public sealed class PlayingToken : NetworkBehaviour
    {
        [SerializeField] private SpriteRenderer _spriteRenderer;
        [SerializeField, Min(0.1f)] private float _diameterWorldUnits = 1.25f;

        private readonly SyncVar<string> _assetFileName = new();
        private readonly SyncVar<string> _assetDirectoryName = new();
        private readonly SyncVar<string> _playerName = new();
        private readonly SyncVar<int> _npcNumber = new();
        private readonly SyncVar<Vector3> _position = new();
        private readonly SyncVar<string> _combatSnapshot = new();
        private readonly Subject<CombatSnapshot> _combatChanged = new();
        private readonly Subject<Unit> _removed = new();
        private CombatantStateController _combatants;
        private string _combatId;
        private OnlineSessionState _battleSession;
        public void RegisterBattleSession(OnlineSessionState session) => _battleSession = session;
        public Observable<CombatSnapshot> CombatChanged => _combatChanged;
        public Observable<Unit> Removed => _removed;
        public CombatSnapshot Combat => string.IsNullOrEmpty(_combatSnapshot.Value) ? null : JsonUtility.FromJson<CombatSnapshot>(_combatSnapshot.Value);
        public bool CanControl => IsServerInitialized || IsOwner;
        public bool CanRemove => IsServerInitialized;
        private CircleCollider2D _selectionCollider;
        private Coroutine _spriteLoadCoroutine;
        private string _requestedAssetKey;
        private Vector3 _pointerDownPosition;
        private Vector3 _dragOffset;
        private bool _isDragging;
        private bool _pointerStartedOverUi;
        private const float DragThresholdPixels = 5f;

        private void OnMouseDown()
        {
            _pointerDownPosition = Input.mousePosition;
            _isDragging = false;
            _pointerStartedOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            var boardCamera = Camera.main;
            if (boardCamera == null) return;
            var screenPosition = _pointerDownPosition;
            screenPosition.z = transform.position.z - boardCamera.transform.position.z;
            _dragOffset = transform.position - boardCamera.ScreenToWorldPoint(screenPosition);
        }

        public string PlayerName => _playerName.Value;
        public int NpcNumber => _npcNumber.Value;
        public string AssetFileName => _assetFileName.Value;
        public string AssetDirectoryName => _assetDirectoryName.Value;
        public Sprite Portrait => _spriteRenderer != null ? _spriteRenderer.sprite : null;

        public bool TryCaptureCombat(out CombatSnapshot snapshot, out int baseArmor, out int coverArmor)
        {
            snapshot = Combat;
            baseArmor = 0;
            coverArmor = 0;
            if (_combatants == null || !_combatants.TryGet(_combatId, out var state)) return false;
            baseArmor = state.BaseArmor;
            coverArmor = state.CoverArmor;
            return snapshot != null;
        }

        public void RestoreCombat(CombatSnapshot snapshot, int baseArmor, int coverArmor)
        {
            if (_combatants == null || snapshot == null) return;
            _combatants.Restore(_combatId, snapshot, baseArmor, coverArmor);
            PublishCombatState();
        }

        private void Awake()
        {
            _selectionCollider = GetComponent<CircleCollider2D>();
            if (_selectionCollider == null)
            {
                _selectionCollider = gameObject.AddComponent<CircleCollider2D>();
                Debug.Log("[FIX:PlayingToken.Awake] Added CircleCollider2D for token selection.", this);
            }

            ConfigureSelectionCollider();
            _assetFileName.OnChange += HandleAssetChanged;
            _assetDirectoryName.OnChange += HandleAssetDirectoryChanged;
            _position.OnChange += (_, next, _) => transform.position = next;
            _combatSnapshot.OnChange += (_, next, asServer) =>
            {
                if (!asServer && !string.IsNullOrEmpty(next))
                    _combatChanged.OnNext(JsonUtility.FromJson<CombatSnapshot>(next));
            };
        }

        public void BindCombatState(CombatantStateController controller, string tokenId)
        {
            _combatants = controller;
            _combatId = tokenId;
            PublishCombatState();
        }

        public override void OnStopServer()
        {
            if (_battleSession != null) _battleSession.UnregisterToken(this);
            _battleSession = null;
            if (_combatants != null && _combatId != null)
                _combatants.Remove(_combatId);
            _combatants = null;
        }

        public override void OnStopClient()
        {
            _removed.OnNext(Unit.Default);
        }

        public void RequestRemoval()
        {
            if (IsClientInitialized && CanRemove)
                RemoveTokenServerRpc();
        }

        [ServerRpc(RequireOwnership = false)]
        private void RemoveTokenServerRpc(NetworkConnection sender = null)
        {
            if (sender == null || !sender.IsValid || !sender.IsHost)
                return;

            ServerManager.Despawn(NetworkObject);
        }

        public void RequestWarpChange(int delta)
        {
            if (IsClientInitialized && (delta == -1 || delta == 1))
                ChangeCombatServerRpc(0, null, delta);
        }

        public void RequestReload(string weaponName) => ChangeCombatServerRpc(1, weaponName, 0);
        public void RequestAddMagazine(string weaponName) => ChangeCombatServerRpc(2, weaponName, 0);

        public void RequestHealthChange(bool isDamage, int amount, bool ignoreArmor)
        {
            if (IsClientInitialized && amount > 0)
                ChangeHealthServerRpc(isDamage, amount, ignoreArmor);
        }

        public void RequestCoverSettings(int amount, bool enabled)
        {
            if (IsClientInitialized && CanControl && amount >= 0)
                SetCoverServerRpc(amount, enabled);
        }

        [ServerRpc(RequireOwnership = false)]
        private void SetCoverServerRpc(int amount, bool enabled, NetworkConnection sender = null)
        {
            if (sender == null || !sender.IsValid || (!sender.IsHost && Owner != sender) || amount < 0 ||
                _combatants == null || !_combatants.TryGet(_combatId, out _)) return;
            _combatants.SetCoverSettings(_combatId, amount, enabled);
            PublishCombatState();
        }

        [ServerRpc(RequireOwnership = false)]
        private void ChangeHealthServerRpc(bool isDamage, int amount, bool ignoreArmor, NetworkConnection sender = null)
        {
            if (sender == null || (!sender.IsHost && Owner != sender) || amount <= 0 ||
                _combatants == null || !_combatants.TryGet(_combatId, out var state))
                return;

            if (isDamage)
                _combatants.ApplyDamage(_combatId, ignoreArmor ? amount : Math.Max(0, amount - state.EffectiveArmor));
            else
                _combatants.Heal(_combatId, amount);
            PublishCombatState();
        }

        [ServerRpc(RequireOwnership = false)]
        private void ChangeCombatServerRpc(int command, string weaponName, int delta, NetworkConnection sender = null)
        {
            if (sender == null || (!sender.IsHost && Owner != sender) || _combatants == null || !_combatants.TryGet(_combatId, out _))
                return;
            switch (command)
            {
                case 0:
                    if (delta != -1 && delta != 1) return;
                    _combatants.ChangeWarpCharges(_combatId, delta);
                    break;
                case 1:
                    if (string.IsNullOrEmpty(weaponName)) return;
                    _combatants.Reload(_combatId, weaponName);
                    break;
                case 2:
                    if (string.IsNullOrEmpty(weaponName)) return;
                    _combatants.AddMagazine(_combatId, weaponName);
                    break;
                default: return;
            }
            PublishCombatState();
        }

        private void PublishCombatState()
        {
            if (_combatants == null || !_combatants.TryGet(_combatId, out var state)) return;
            var snapshot = new CombatSnapshot { wounds = state.CurrentWounds, maximumWounds = state.MaximumWounds, armor = state.EffectiveArmor, baseArmor = state.BaseArmor, coverSettingsVersion = 1, coverValue = state.CoverValue, coverEnabled = state.CoverEnabled, additionalSuccesses = state.AdditionalSuccesses, warp = state.WarpCharges, maximumWarp = state.MaximumWarpCharges };
            foreach (var pair in state.RangedWeaponAmmoByName)
                snapshot.ammo.Add(new CombatAmmoSnapshot { name = pair.Key, current = pair.Value.CurrentMagazine, capacity = pair.Value.MagazineCapacity, reserve = pair.Value.ReserveAmmo });
            _combatSnapshot.Value = JsonUtility.ToJson(snapshot);
        }

        public override void OnStartClient()
        {
            transform.position = _position.Value;
            if (!string.IsNullOrWhiteSpace(_assetFileName.Value))
                RequestSpriteLoad(_assetDirectoryName.Value, _assetFileName.Value);
        }

        public void InitializeOnServer(string assetDirectoryName, string assetFileName, Vector3 position, string playerName, int npcNumber = 0)
        {
            _assetDirectoryName.Value = assetDirectoryName;
            _assetFileName.Value = assetFileName;
            _playerName.Value = playerName;
            _npcNumber.Value = npcNumber;
            _position.Value = position;
            transform.position = position;
            Debug.Log($"[PlayingToken.InitializeOnServer] Created token with '{assetDirectoryName}/{assetFileName}' for '{playerName}'.", this);
        }

        private void OnMouseDrag()
        {
            var boardCamera = Camera.main;
            if (!IsClientInitialized || boardCamera == null || _pointerStartedOverUi || !CanControl)
                return;

            if (!_isDragging)
            {
                if ((Input.mousePosition - _pointerDownPosition).sqrMagnitude <= DragThresholdPixels * DragThresholdPixels)
                    return;
                _isDragging = true;
            }

            var screenPosition = Input.mousePosition;
            screenPosition.z = transform.position.z - boardCamera.transform.position.z;
            var targetPosition = boardCamera.ScreenToWorldPoint(screenPosition) + _dragOffset;
            targetPosition.z = transform.position.z;
            RequestMoveServerRpc(targetPosition);
        }

        private void OnMouseUpAsButton()
        {
            if (!IsClientInitialized || _isDragging || _pointerStartedOverUi || (Input.mousePosition - _pointerDownPosition).sqrMagnitude > DragThresholdPixels * DragThresholdPixels ||
                (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()))
                return;

            var session = FindFirstObjectByType<OnlineSessionState>();
            if (session != null)
                session.ShowTokenCard(this);
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestMoveServerRpc(Vector3 targetPosition, NetworkConnection sender = null)
        {
            if (sender == null || (!sender.IsHost && Owner != sender))
            {
                Debug.LogWarning($"[PlayingToken.RequestMoveServerRpc] Client {sender?.ClientId} cannot move token '{_assetFileName.Value}'.", this);
                return;
            }

            _position.Value = targetPosition;
        }

        private void HandleAssetChanged(string _, string next, bool __)
        {
            if (!string.IsNullOrWhiteSpace(next))
                RequestSpriteLoad(_assetDirectoryName.Value, next);
        }

        private void HandleAssetDirectoryChanged(string _, string next, bool __)
        {
            if (!string.IsNullOrWhiteSpace(_assetFileName.Value))
                RequestSpriteLoad(next, _assetFileName.Value);
        }

        private void RequestSpriteLoad(string directoryName, string fileName)
        {
            var assetKey = $"{directoryName}/{fileName}";
            if (string.Equals(_requestedAssetKey, assetKey, StringComparison.Ordinal))
                return;

            _requestedAssetKey = assetKey;
            if (_spriteLoadCoroutine != null)
                StopCoroutine(_spriteLoadCoroutine);

            _spriteLoadCoroutine = StartCoroutine(LoadSprite(directoryName, fileName));
        }

        private IEnumerator LoadSprite(string directoryName, string fileName)
        {
            if (_spriteRenderer == null)
            {
                Debug.LogError("[PlayingToken.LoadSprite] Sprite renderer is not assigned.", this);
                yield break;
            }

            if (!OnlineAssetCatalog.TryGetPath(directoryName, fileName, out var path))
            {
                Debug.LogWarning($"[PlayingToken.LoadSprite] Invalid token asset '{directoryName}/{fileName}'.", this);
                yield break;
            }

            using var request = UnityWebRequestTexture.GetTexture(new Uri(path).AbsoluteUri);
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"[PlayingToken.LoadSprite] Failed to load '{fileName}': {request.error}.", this);
                yield break;
            }

            var texture = DownloadHandlerTexture.GetContent(request);
            var pixelsPerUnit = Mathf.Max(texture.width, texture.height) / _diameterWorldUnits;
            _spriteRenderer.sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                pixelsPerUnit);
            ConfigureSelectionCollider();
            Debug.Log($"[PlayingToken.LoadSprite] Loaded '{fileName}'.", this);
        }

        private void ConfigureSelectionCollider()
        {
            if (_selectionCollider == null)
                return;

            _selectionCollider.offset = Vector2.zero;
            _selectionCollider.radius = _diameterWorldUnits * 0.5f;
        }
    }
}

