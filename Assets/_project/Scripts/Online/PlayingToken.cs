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
using CharacterCreation;

namespace OnlineIM
{
    public sealed class PlayingToken : NetworkBehaviour
    {
        [SerializeField] private SpriteRenderer _spriteRenderer;
        [SerializeField] private SpriteRenderer _deathMarker;
        [SerializeField, Min(0.1f)] private float _diameterWorldUnits = 1.25f;
        [SerializeField] private ConditionIconCatalog _conditionIcons;
        [SerializeField] private Transform _conditionIconRoot;
        [SerializeField] private SpriteRenderer _conditionIconPrefab;
        [SerializeField, Min(0.01f)] private float _conditionIconSpacing = 0.3f;
        private readonly List<SpriteRenderer> _conditionIconInstances = new();

        private readonly SyncVar<string> _assetFileName = new();
        private readonly SyncVar<string> _assetDirectoryName = new();
        private readonly SyncVar<string> _playerName = new();
        private readonly SyncVar<int> _npcNumber = new();
        private readonly SyncVar<bool> _isDead = new();
        private readonly SyncVar<Vector3> _position = new();
        private readonly SyncVar<string> _combatSnapshot = new();
        private readonly Subject<CombatSnapshot> _combatChanged = new();
        private readonly Subject<Unit> _removed = new();
        private readonly Subject<bool> _deathMarkerChanged = new();
        private readonly Subject<AttackConfirmation> _attackConfirmed = new();
        private List<Characteristic> _attackCharacteristics;
        private List<SkillData> _attackSkills;
        private List<SpecializationData> _attackSpecializations;
        private List<EquipmentData> _attackEquipment;
        private List<PsyData> _attackPowers;
        private readonly Dictionary<string, PendingPsychicCheck> _pendingPsychicChecks = new();
        public Observable<AttackConfirmation> AttackConfirmed => _attackConfirmed;
        private CombatantStateController _combatants;
        private string _combatId;
        private OnlineSessionState _battleSession;
        public void RegisterBattleSession(OnlineSessionState session) => _battleSession = session;
        public Observable<CombatSnapshot> CombatChanged => _combatChanged;
        public Observable<Unit> Removed => _removed;
        public Observable<bool> DeathMarkerChanged => _deathMarkerChanged;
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
        public bool IsDead => _isDead.Value;
        public string AssetFileName => _assetFileName.Value;
        public string AssetDirectoryName => _assetDirectoryName.Value;
        public Sprite Portrait => _spriteRenderer != null ? _spriteRenderer.sprite : null;

        public void BindAttackData(List<Characteristic> characteristics, List<SkillData> skills, List<SpecializationData> specializations, List<EquipmentData> equipment, List<PsyData> powers)
        {
            _attackCharacteristics = characteristics;
            _attackSkills = skills;
            _attackSpecializations = specializations;
            _attackEquipment = equipment;
            _attackPowers = powers;
        }

        public void RequestAttack(string actionId, string name, bool isPsychic, int fireMode)
        {
            if (IsClientInitialized && CanControl) AttackServerRpc(actionId, name, isPsychic, fireMode);
        }

        [ServerRpc(RequireOwnership = false)]
        private void AttackServerRpc(string actionId, string name, bool isPsychic, int fireMode, NetworkConnection sender = null)
        {
            if (sender == null || !sender.IsValid || (!sender.IsHost && Owner != sender) || _combatants == null ||
                !_combatants.TryGet(_combatId, out _) || string.IsNullOrEmpty(actionId) || actionId.Length > 40 || string.IsNullOrWhiteSpace(name)) return;
            var target = 0;
            var bonusSuccesses = 0;
            var targetModifier = 0;
            var error = string.Empty;
            if (isPsychic)
            {
                var power = _attackPowers?.Find(item => item != null && item.name == name);
                if (power == null || !AttackCheckRules.TryTarget(_attackCharacteristics, _attackSkills, _attackSpecializations,
                        "Психическое мастерство", power.specialization, "Сила воли", out target))
                    error = "Не найдены данные психосилы или Сила воли.";
                else
                {
                    targetModifier = power.testDifficulty;
                    bonusSuccesses = EquipmentCheckBonusResolver.GetSuccessBonus(_attackEquipment, "Психическое мастерство", power.specialization);
                    _pendingPsychicChecks[actionId] = new PendingPsychicCheck { ClientId = sender.ClientId, Target = target, WarpCharge = Math.Max(0, power.warpCharge) };
                }
            }
            else
            {
                var weapon = _attackEquipment?.Find(item => item is MeleeWeaponData && item.name == name) as MeleeWeaponData;
                var fallback = weapon is RangedWeaponData ? "Дальний бой" : "Ближний бой";
                if (weapon == null || !AttackCheckRules.TryTarget(_attackCharacteristics, _attackSkills, _attackSpecializations,
                        weapon.specialization?.skill, weapon.specialization?.specialization, fallback, out target))
                    error = "Не найдены данные оружия или характеристика для проверки.";
                else if (weapon is RangedWeaponData ranged)
                {
                    var longLevel = AttackCheckRules.BurstLevel(ranged, "Длинная очередь");
                    var shortLevel = AttackCheckRules.BurstLevel(ranged, "Короткая очередь");
                    var cost = fireMode == 0 ? 1 : fireMode == 1 && (shortLevel > 0 || longLevel > 0) ? 5 :
                        fireMode == 2 && longLevel > 0 && longLevel <= int.MaxValue / 5 ? 5 * longLevel : 0;
                    if (cost == 0) error = "Выбранный режим стрельбы недоступен.";
                    else if (!_combatants.TrySpendAmmo(_combatId, weapon.name, cost)) error = "Недостаточно патронов в магазине.";
                    else PublishCombatState();
                }
                if (weapon != null && string.IsNullOrEmpty(error))
                    bonusSuccesses = EquipmentCheckBonusResolver.GetSuccessBonus(_attackEquipment, weapon.specialization?.skill, weapon.specialization?.specialization);
            }
            ConfirmAttackTargetRpc(sender, actionId, string.IsNullOrEmpty(error), target, isPsychic, error, bonusSuccesses, targetModifier);
        }

        [TargetRpc]
        private void ConfirmAttackTargetRpc(NetworkConnection connection, string actionId, bool accepted, int target, bool isPsychic, string error, int bonusSuccesses, int targetModifier)
        {
            _attackConfirmed.OnNext(new AttackConfirmation(actionId, accepted, target, isPsychic, error, bonusSuccesses, targetModifier));
        }

        public void CompletePsychicCheck(string actionId, int roll, int targetModifier, int bonusSuccesses)
        {
            if (IsClientInitialized && CanControl && roll >= 1 && roll <= 100 && targetModifier >= -70 && targetModifier <= 70 && targetModifier % 10 == 0 && bonusSuccesses >= 0 && bonusSuccesses <= 10)
                CompletePsychicServerRpc(actionId, roll, targetModifier, bonusSuccesses);
        }

        [ServerRpc(RequireOwnership = false)]
        private void CompletePsychicServerRpc(string actionId, int roll, int targetModifier, int bonusSuccesses, NetworkConnection sender = null)
        {
            if (sender == null || !sender.IsValid || (!sender.IsHost && Owner != sender) || roll < 1 || roll > 100 || targetModifier < -70 || targetModifier > 70 || targetModifier % 10 != 0 || bonusSuccesses < 0 || bonusSuccesses > 10 ||
                string.IsNullOrEmpty(actionId) || !_pendingPsychicChecks.TryGetValue(actionId, out var pending) || pending.ClientId != sender.ClientId ||
                _combatants == null || !_combatants.TryGet(_combatId, out _)) return;
            _pendingPsychicChecks.Remove(actionId);
            var target = (long)pending.Target + targetModifier;
            var failedDegrees = Math.Abs(target / 10 - roll / 10);
            var passed = roll <= target || bonusSuccesses > failedDegrees;
            var remainingFailures = Math.Max(0, failedDegrees - bonusSuccesses);
            var gained = passed ? pending.WarpCharge : (int)Math.Min(remainingFailures, pending.WarpCharge);
            _combatants.ChangeWarpCharges(_combatId, gained);
            PublishCombatState();
        }

        private sealed class PendingPsychicCheck
        {
            public int ClientId;
            public int Target;
            public int WarpCharge;
        }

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
            if (_deathMarker != null) _deathMarker.gameObject.SetActive(false);
            _isDead.OnChange += (_, next, _) => ApplyDeathMarker(next);
            _assetFileName.OnChange += HandleAssetChanged;
            _assetDirectoryName.OnChange += HandleAssetDirectoryChanged;
            _position.OnChange += (_, next, _) => transform.position = next;
            _combatSnapshot.OnChange += (_, next, asServer) =>
            {
                if (!asServer && !string.IsNullOrEmpty(next))
                {
                    var snapshot = JsonUtility.FromJson<CombatSnapshot>(next);
                    RefreshConditionIcons(snapshot);
                    _combatChanged.OnNext(snapshot);
                }
            };
        }

        public void BindCombatState(CombatantStateController controller, string tokenId)
        {
            _combatants = controller;
            _combatId = tokenId;
            PublishCombatState();
        }

        public void RequestCondition(string id, bool remove)
        {
            if (IsClientInitialized && CanRemove && !string.IsNullOrWhiteSpace(id))
                SetConditionServerRpc(id, remove);
        }

        [ServerRpc(RequireOwnership = false)]
        private void SetConditionServerRpc(string id, bool remove, NetworkConnection sender = null)
        {
            if (sender == null || !sender.IsValid || !sender.IsHost || _combatants == null ||
                !_combatants.TryGet(_combatId, out var state) || string.IsNullOrWhiteSpace(id)) return;
            var definition = ConditionCatalog.Find(id);
            if (definition == null) return;
            if (remove) _combatants.RemoveCondition(_combatId, id);
            else
            {
                state.Conditions.TryGetValue(id, out var previousSeverity);
                var duration = id == ConditionCatalog.Blindness || id == ConditionCatalog.Deafness ? UnityEngine.Random.Range(1, 11) :
                    id == ConditionCatalog.Stunned ? UnityEngine.Random.Range(1, 6) : 0;
                _combatants.AddCondition(_combatId, definition, duration);
                var becomesUnconscious = id == ConditionCatalog.Unconscious && previousSeverity == 0;
                var becomesSevere = (id == ConditionCatalog.Poisoned || id == ConditionCatalog.Restrained) && previousSeverity < 2 &&
                    state.Conditions.TryGetValue(id, out var severity) && severity >= 2;
                if (becomesUnconscious || becomesSevere)
                {
                    var needsProne = id == ConditionCatalog.Poisoned || becomesUnconscious;
                    var prone = needsProne ? ConditionCatalog.Find(ConditionCatalog.Prone) : null;
                    var helpless = ConditionCatalog.Find(ConditionCatalog.Helplessness);
                    if (prone != null) _combatants.AddCondition(_combatId, prone);
                    else if (needsProne) Debug.LogError("[PlayingToken] Condition 'prone' is missing from the catalog.", this);
                    if (helpless != null) _combatants.AddCondition(_combatId, helpless);
                    else Debug.LogError("[PlayingToken] Condition 'helplessness' is missing from the catalog.", this);
                }
            }
            PublishCombatState();
        }

        public void ApplyStartOfTurnConditions()
        {
            if (!IsServerInitialized || _combatants == null || !_combatants.TryGet(_combatId, out var state)) return;
            if (!state.Conditions.TryGetValue(ConditionCatalog.Burning, out var severity)) return;
            var damage = UnityEngine.Random.Range(1, severity >= 2 ? 11 : 6);
            _combatants.ApplyDamage(_combatId, damage);
            PublishCombatState();
            Debug.Log($"[PlayingToken] Burning: {AssetFileName}, severity {severity}, damage {damage} (ignores armor).", this);
        }

        public void ApplyEndOfTurnConditions()
        {
            if (!IsServerInitialized || _combatants == null || !_combatants.TryGet(_combatId, out var state)) return;
            var changed = false;
            if (state.Conditions.TryGetValue(ConditionCatalog.Bleeding, out var severity))
            {
                var damage = severity >= 2 ? 3 : 1;
                _combatants.ApplyDamage(_combatId, damage);
                changed = true;
                Debug.Log($"[PlayingToken] Bleeding: {AssetFileName}, severity {severity}, damage {damage} (ignores armor).", this);
            }
            if (_combatants.AdvanceConditionTurns(_combatId)) changed = true;
            if (changed) PublishCombatState();
        }

        private void RefreshConditionIcons(CombatSnapshot snapshot)
        {
            foreach (var icon in _conditionIconInstances)
                if (icon != null) Destroy(icon.gameObject);
            _conditionIconInstances.Clear();
            if (snapshot?.conditions == null || snapshot.conditions.Count == 0) return;
            if (_conditionIcons == null || _conditionIconRoot == null || _conditionIconPrefab == null) return;
            foreach (var condition in snapshot.conditions)
            {
                if (condition == null) continue;
                var sprite = _conditionIcons.Find(condition.id, condition.severity);
                if (sprite == null) { Debug.LogWarning($"[PlayingToken] Missing icon for condition '{condition.id}', severity {condition.severity}.", this); continue; }
                var icon = Instantiate(_conditionIconPrefab, _conditionIconRoot);
                icon.sprite = sprite;
                icon.sortingOrder = 3;
                icon.gameObject.SetActive(true);
                _conditionIconInstances.Add(icon);
            }
            for (var i = 0; i < _conditionIconInstances.Count; i++)
                _conditionIconInstances[i].transform.localPosition = new Vector3((i - (_conditionIconInstances.Count - 1) * 0.5f) * _conditionIconSpacing, 0f, 0f);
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
            _isDead.Value = state.IsDead;
            ApplyDeathMarker(state.IsDead);
            var snapshot = new CombatSnapshot { wounds = state.CurrentWounds, maximumWounds = state.MaximumWounds, criticalWoundsVersion = 1, criticalWounds = state.CriticalWounds, maximumCriticalWounds = state.MaximumCriticalWounds, armor = state.EffectiveArmor, baseArmor = state.BaseArmor, coverSettingsVersion = 1, coverValue = state.CoverValue, coverEnabled = state.CoverEnabled, additionalSuccesses = state.AdditionalSuccesses, warp = state.WarpCharges, maximumWarp = state.MaximumWarpCharges };
            foreach (var pair in state.RangedWeaponAmmoByName)
                snapshot.ammo.Add(new CombatAmmoSnapshot { name = pair.Key, current = pair.Value.CurrentMagazine, capacity = pair.Value.MagazineCapacity, reserve = pair.Value.ReserveAmmo });
            foreach (var pair in state.Conditions)
                snapshot.conditions.Add(new ConditionEntry { id = pair.Key, severity = pair.Value, remainingTurns = state.GetConditionTurns(pair.Key) });
            _combatSnapshot.Value = JsonUtility.ToJson(snapshot);
        }

        public override void OnStartClient()
        {
            ApplyDeathMarker(_isDead.Value);
            RefreshConditionIcons(Combat);
            transform.position = _position.Value;
            if (!string.IsNullOrWhiteSpace(_assetFileName.Value))
                RequestSpriteLoad(_assetDirectoryName.Value, _assetFileName.Value);
        }

        public void InitializeOnServer(string assetDirectoryName, string assetFileName, Vector3 position, string playerName, int npcNumber = 0, bool isDead = false)
        {
            _assetDirectoryName.Value = assetDirectoryName;
            _assetFileName.Value = assetFileName;
            _playerName.Value = playerName;
            _npcNumber.Value = npcNumber;
            _isDead.Value = isDead;
            ApplyDeathMarker(isDead);
            _position.Value = position;
            transform.position = position;
            Debug.Log($"[PlayingToken.InitializeOnServer] Created token with '{assetDirectoryName}/{assetFileName}' for '{playerName}'.", this);
        }

        private void ApplyDeathMarker(bool isDead)
        {
            if (_deathMarker != null) _deathMarker.gameObject.SetActive(isDead);
            _deathMarkerChanged.OnNext(isDead);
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

