using System;
using CharacterCreation;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace OnlineIM
{
    public sealed partial class OnlineSessionState
    {
        [SerializeField] private VersusView _versusView;
        [SerializeField] private Texture2D _attackCursor;
        [SerializeField] private Vector2 _attackCursorHotspot;
        private readonly SyncVar<string> _versusSnapshot = new();
        private VersusEncounter _serverVersus;
        private PlayingToken _selectingAttacker;
        private string _selectingWeapon;
        private int _selectingFireMode;
        private Texture2D _readableAttackCursor;
        public bool IsSelectingAttackTarget => _selectingAttacker != null;

        private void InitializeVersus()
        {
            _versusSnapshot.OnChange += (_, next, asServer) => { if (!asServer) ApplyVersus(next); };
            if (_versusView != null) { _versusView.Initialize(this); _versusView.Hide(); }
        }

        public override void OnStopClient()
        {
            CancelAttackSelection();
            _drawingView?.StopDrawing();
            _drawingView?.Show(null);
            _versusView?.Hide();
            if (_readableAttackCursor != null)
            {
                Destroy(_readableAttackCursor);
                _readableAttackCursor = null;
            }
        }

        private void Update()
        {
            if (IsSelectingAttackTarget && Input.GetKeyDown(KeyCode.Escape)) CancelAttackSelection();
        }

        public void BeginAttackSelection(PlayingToken attacker, string weapon, int fireMode)
        {
            if (_versusView == null) { _playerUIView?.ShowInfo("Окно столкновения не назначено."); return; }
            if (attacker == null || !attacker.CanControl || string.IsNullOrEmpty(weapon)) return;
            _drawingView?.StopDrawing();
            _selectingAttacker = attacker;
            _selectingWeapon = weapon;
            _selectingFireMode = fireMode;
            if (_attackCursor != null)
            {
                var cursor = GetReadableAttackCursor();
                if (cursor != null) Cursor.SetCursor(cursor, _attackCursorHotspot, CursorMode.Auto);
            }
        }

        private Texture2D GetReadableAttackCursor()
        {
            if (_readableAttackCursor != null) return _readableAttackCursor;
            var previous = RenderTexture.active;
            var temporary = RenderTexture.GetTemporary(_attackCursor.width, _attackCursor.height, 0, RenderTextureFormat.ARGB32);
            try
            {
                Graphics.Blit(_attackCursor, temporary);
                RenderTexture.active = temporary;
                _readableAttackCursor = new Texture2D(_attackCursor.width, _attackCursor.height, TextureFormat.RGBA32, false);
                _readableAttackCursor.ReadPixels(new Rect(0, 0, temporary.width, temporary.height), 0, 0);
                _readableAttackCursor.Apply(false, false);
                return _readableAttackCursor;
            }
            catch (Exception exception)
            {
                if (_readableAttackCursor != null) Destroy(_readableAttackCursor);
                _readableAttackCursor = null;
                Debug.LogWarning($"[OnlineSessionState] Не удалось подготовить курсор атаки: {exception.Message}", this);
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temporary);
            }
        }

        public void SelectAttackTarget(PlayingToken target)
        {
            if (!IsSelectingAttackTarget || target == null || target == _selectingAttacker) return;
            BeginVersusServerRpc(_selectingAttacker.ObjectId, target.ObjectId, _selectingWeapon, _selectingFireMode);
            CancelAttackSelection();
        }

        private void CancelAttackSelection()
        {
            _selectingAttacker = null;
            _selectingWeapon = null;
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        }

        private static PlayingToken FindVersusToken(int id)
        {
            foreach (var token in FindObjectsByType<PlayingToken>(FindObjectsSortMode.None))
                if (token.ObjectId == id) return token;
            return null;
        }

        [ServerRpc(RequireOwnership = false)]
        private void BeginVersusServerRpc(int attackerId, int defenderId, string weaponName, int fireMode, NetworkConnection sender = null)
        {
            var attacker = FindVersusToken(attackerId);
            var defender = FindVersusToken(defenderId);
            if (_serverVersus != null) { VersusErrorTargetRpc(sender, "Другое столкновение уже открыто."); return; }
            if (attacker == null || defender == null || attacker == defender ||
                !attacker.CanBeControlledBy(sender) || attacker.ServerCombatState == null || defender.ServerCombatState == null ||
                attacker.IsDead || defender.IsDead || attacker.ServerCombatState.EquippedWeapon != weaponName) return;
            var weapon = attacker.FindWeapon(weaponName);
            if (weapon == null || !attacker.TryWeaponTarget(weapon, out var target)) { VersusErrorTargetRpc(sender, "Не найдены данные оружия или навыка."); return; }
            var cost = 0;
            if (weapon is RangedWeaponData ranged)
            {
                var longBurst = AttackCheckRules.BurstLevel(ranged, "Длинная очередь");
                var shortBurst = AttackCheckRules.BurstLevel(ranged, "Короткая очередь");
                cost = fireMode == 0 ? 1 : fireMode == 1 && (shortBurst > 0 || longBurst > 0) ? 5 :
                    fireMode == 2 && longBurst > 0 && longBurst <= int.MaxValue / 5 ? 5 * longBurst : 0;
                if (cost == 0 || !attacker.ServerCombatState.RangedWeaponAmmoByName.TryGetValue(weaponName, out var ammo) || ammo.CurrentMagazine < cost)
                { VersusErrorTargetRpc(sender, "Недоступный режим стрельбы или недостаточно патронов."); return; }
            }
            else if (fireMode != 0) return;
            _serverVersus = new VersusEncounter
            {
                id = Guid.NewGuid().ToString("N"), weapon = weaponName, ranged = weapon is RangedWeaponData,
                fireMode = fireMode, ammoCost = cost,
                attacker = CreateVersusSide(attacker, target), defender = CreateVersusSide(defender, 0)
            };
            _serverVersus.attacker.successes = Mathf.Clamp(attacker.WeaponSuccessBonus(weapon), 0, 10);
            PublishVersus();
        }

        private VersusSide CreateVersusSide(PlayingToken token, int target) => new()
        {
            tokenId = token.ObjectId, name = GetTokenLogName(token), npc = token.IsNpc,
            target = target, fatePoints = token.ServerCombatState.FatePoints,
            reactionAvailable = token.ServerCombatState.Reactions > 0
        };

        public void UpdateVersusSide(string id, bool attacker, int roll, int advantage, int modifier, int successes, bool useFate)
        {
            UpdateVersusSideServerRpc(id, attacker, roll, advantage, modifier, successes, useFate);
        }

        [ServerRpc(RequireOwnership = false)]
        private void UpdateVersusSideServerRpc(string id, bool isAttacker, int roll, int advantage, int modifier, int successes, bool useFate, NetworkConnection sender = null)
        {
            if (_serverVersus == null || _serverVersus.id != id || advantage < 0 || advantage > 2 || modifier < -70 || modifier > 70 || modifier % 10 != 0 || successes < 0 || successes > 10 || roll < 0 || roll > 100) return;
            var side = isAttacker ? _serverVersus.attacker : _serverVersus.defender;
            var token = FindVersusToken(side.tokenId);
            if (token == null || !token.CanBeControlledBy(sender) || (!isAttacker && _serverVersus.defense == 0)) return;
            if (useFate)
            {
                if (side.npc || side.roll == 0 || side.fateUsed || token.ServerCombatState == null || token.ServerCombatState.FatePoints <= 0) return;
                side.fateUsed = true;
                side.roll = 0;
            }
            else
            {
                if (side.roll != 0) return;
                side.roll = roll;
                side.advantage = advantage;
                side.modifier = modifier;
                side.successes = successes;
            }
            PublishVersus();
        }

        public void SelectVersusDefense(string id, int defense) => SelectVersusDefenseServerRpc(id, defense);

        public void SetVersusDamageBonus(string id, bool isAttacker, int bonus)
        {
            if (IsClientInitialized && bonus >= 0 && bonus <= 10)
                SetVersusDamageBonusServerRpc(id, isAttacker, bonus);
        }

        [ServerRpc(RequireOwnership = false)]
        private void SetVersusDamageBonusServerRpc(string id, bool isAttacker, int bonus, NetworkConnection sender = null)
        {
            if (_serverVersus == null || _serverVersus.id != id || bonus < 0 || bonus > 10) return;
            var side = isAttacker ? _serverVersus.attacker : _serverVersus.defender;
            var token = FindVersusToken(side.tokenId);
            if (token == null || !token.CanBeControlledBy(sender)) return;
            side.damageBonus = bonus;
            PublishVersus();
        }

        [ServerRpc(RequireOwnership = false)]
        private void SelectVersusDefenseServerRpc(string id, int defense, NetworkConnection sender = null)
        {
            if (_serverVersus == null || _serverVersus.id != id || defense < 0 || defense > (_serverVersus.ranged ? 1 : 2) || _serverVersus.defender.roll != 0 || _serverVersus.defender.fateUsed) return;
            var defender = FindVersusToken(_serverVersus.defender.tokenId);
            if (defender == null || !defender.CanBeControlledBy(sender)) return;
            if (defense == 1 && _serverVersus.ranged && (defender.ServerCombatState == null || defender.ServerCombatState.Reactions <= 0))
            {
                VersusErrorTargetRpc(sender, "Реакция уже потрачена. Она восстановится в начале хода персонажа.");
                return;
            }
            var target = 0;
            var weaponName = string.Empty;
            if (defense == 1 && !defender.TryDodgeTarget(out target)) return;
            if (defense == 2)
            {
                weaponName = defender.ServerCombatState?.EquippedWeapon;
                var weapon = defender.FindWeapon(weaponName);
                if (weapon == null || weapon is RangedWeaponData || !defender.TryWeaponTarget(weapon, out target))
                {
                    VersusErrorTargetRpc(sender, "Для парирования выбери в карточке оружие ближнего боя.");
                    PublishVersus();
                    return;
                }
            }
            _serverVersus.defense = defense;
            _serverVersus.defenseWeapon = weaponName;
            _serverVersus.defender.target = target;
            PublishVersus();
        }

        public void CloseVersus(string id, bool accept) => CloseVersusServerRpc(id, accept);

        [ServerRpc(RequireOwnership = false)]
        private void CloseVersusServerRpc(string id, bool accept, NetworkConnection sender = null)
        {
            if (_serverVersus == null || _serverVersus.id != id || sender == null || !sender.IsHost) return;
            if (accept && !CommitVersus()) { VersusErrorTargetRpc(sender, "Не удалось применить результат: проверь оружие, боеприпасы и очки судьбы."); return; }
            _serverVersus = null;
            PublishVersus();
        }

        private void StopVersus()
        {
            _serverVersus = null;
            _versusSnapshot.Value = string.Empty;
            CancelAttackSelection();
        }

        [TargetRpc]
        private void VersusErrorTargetRpc(NetworkConnection connection, string message)
        {
            ApplyVersus(_versusSnapshot.Value);
            if (_playerUIView != null) _playerUIView.ShowInfo(message);
            else Debug.LogWarning($"[Versus] {message}", this);
        }

        private void PublishVersus()
        {
            if (_serverVersus != null)
            {
                var defender = FindVersusToken(_serverVersus.defender.tokenId);
                _serverVersus.defender.reactionAvailable = defender != null && defender.ServerCombatState != null && defender.ServerCombatState.Reactions > 0;
                CalculateVersus(_serverVersus, false);
            }
            _versusSnapshot.Value = _serverVersus == null ? string.Empty : JsonUtility.ToJson(_serverVersus);
            if (IsClientInitialized) ApplyVersus(_versusSnapshot.Value);
        }

        private void ApplyVersus(string json)
        {
            if (_versusView == null) return;
            if (string.IsNullOrEmpty(json)) { _versusView.Hide(); return; }
            var versus = JsonUtility.FromJson<VersusEncounter>(json);
            _versusView.Show(versus, FindVersusToken(versus.attacker.tokenId), FindVersusToken(versus.defender.tokenId), IsServerInitialized);
        }

        private bool CommitVersus()
        {
            var versus = _serverVersus;
            var attacker = FindVersusToken(versus.attacker.tokenId);
            var defender = FindVersusToken(versus.defender.tokenId);
            if (attacker == null || defender == null || attacker.IsDead || defender.IsDead ||
                attacker.ServerCombatState == null || defender.ServerCombatState == null ||
                attacker.ServerCombatState.EquippedWeapon != versus.weapon ||
                (versus.defense == 2 && defender.ServerCombatState.EquippedWeapon != versus.defenseWeapon) ||
                (versus.attacker.fateUsed && attacker.ServerCombatState.FatePoints <= 0) ||
                (versus.defender.fateUsed && defender.ServerCombatState.FatePoints <= 0) ||
                (versus.ranged && versus.defense == 1 && defender.ServerCombatState.Reactions <= 0) ||
                !CalculateVersus(versus, true)) return false;
            if (versus.ammoCost > 0 &&
                (!attacker.ServerCombatState.RangedWeaponAmmoByName.TryGetValue(versus.weapon, out var ammo) || ammo.CurrentMagazine < versus.ammoCost)) return false;
            CalculateVersusDamage(versus, attacker, defender, out var recipient, out var damage);
            var usedCounterattack = recipient == attacker;
            if (usedCounterattack && !defender.ServerCombatState.TrySpendCounterattack()) return false;
            if (versus.ammoCost > 0) attacker.SpendVersusAmmo(versus.weapon, versus.ammoCost);
            if (versus.attacker.fateUsed) attacker.ServerCombatState.TrySpendFate();
            if (versus.defender.fateUsed) defender.ServerCombatState.TrySpendFate();
            if (versus.ranged && versus.defense == 1) defender.ServerCombatState.TrySpendReaction();
            if (recipient != null) recipient.ApplyVersusDamage(damage);
            attacker.PublishVersusCombatState();
            defender.PublishVersusCombatState();
            var resources = versus.ammoCost > 0 ? $" Потрачено патронов: {versus.ammoCost}." : string.Empty;
            if (versus.attacker.fateUsed) resources += $" {versus.attacker.name} тратит очко судьбы.";
            if (versus.defender.fateUsed) resources += $" {versus.defender.name} тратит очко судьбы.";
            if (versus.ranged && versus.defense == 1) resources += $" {versus.defender.name} тратит реакцию.";
            if (usedCounterattack) resources += $" {versus.defender.name} использует контратаку (осталось {defender.ServerCombatState.CounterattacksRemaining}/{defender.ServerCombatState.MaximumCounterattacks}).";
            AddSessionLog(versus.result + resources);
            return true;
        }

        private bool CalculateVersus(VersusEncounter versus, bool requireReady)
        {
            var attacker = FindVersusToken(versus.attacker.tokenId);
            var defender = FindVersusToken(versus.defender.tokenId);
            versus.ready = attacker != null && defender != null && versus.attacker.roll > 0 &&
                (versus.defense == 0 || versus.defender.roll > 0);
            if (!versus.ready)
            {
                versus.result = "Ожидание бросков.";
                return !requireReady;
            }
            CalculateVersusDamage(versus, attacker, defender, out _, out _);
            return versus.ready;
        }

        private static VersusRules.Check GetVersusCheck(VersusSide side) =>
            VersusRules.CalculateCheck(side.roll, side.target, side.modifier, side.successes, (CheckModifier)side.advantage);

        private void CalculateVersusDamage(VersusEncounter versus, PlayingToken attacker, PlayingToken defender, out PlayingToken recipient, out int finalDamage)
        {
            recipient = null;
            finalDamage = 0;
            var attack = GetVersusCheck(versus.attacker);
            VersusRules.Check? defense = versus.defense == 0 ? null : GetVersusCheck(versus.defender);
            var mode = versus.ranged ? versus.fireMode == 2 ? ", длинная очередь" : versus.fireMode == 1 ? ", короткая очередь" : ", одиночный выстрел" : string.Empty;
            var attackDescription = $"{versus.attacker.name} использует {versus.weapon}{mode}: {attack.Roll}/{attack.Target}, {(attack.Passed ? "успех" : "провал")} {attack.Degrees}";
            var defenseDescription = defense.HasValue ? $"; {versus.defender.name}: {defense.Value.Roll}/{defense.Value.Target}, {(defense.Value.Passed ? "успех" : "провал")} {defense.Value.Degrees}" : "; защита не выбрана";
            var bonus = 0;
            var source = attacker;
            var weapon = attacker.FindWeapon(versus.weapon);
            if (weapon == null) { versus.result = "Оружие не найдено."; versus.ready = false; return; }
            if (versus.ranged)
            {
                if (attack.Passed && (!defense.HasValue || !defense.Value.Passed || attack.Degrees > defense.Value.Degrees))
                {
                    recipient = defender;
                    bonus = VersusRules.RangedBonus(attack, defense);
                }
            }
            else if (!defense.HasValue)
            {
                if (attack.Passed) { recipient = defender; bonus = attack.Degrees; }
            }
            else
            {
                var difference = VersusRules.MeleeDifference(attack, defense.Value);
                if (difference > 0) { recipient = defender; bonus = difference; }
                else if (difference < 0 && versus.defense == 2 && defender.ServerCombatState != null && defender.ServerCombatState.CounterattacksRemaining > 0)
                {
                    recipient = attacker;
                    source = defender;
                    weapon = defender.FindWeapon(versus.defenseWeapon);
                    bonus = -difference;
                }
            }
            if (recipient == null || weapon == null)
            {
                versus.result = $"{attackDescription}{defenseDescription}. Урон не нанесён.";
                return;
            }
            var characteristicBonus = 0;
            if (!(weapon is RangedWeaponData) && !source.IsNpc)
            {
                var characteristic = string.IsNullOrWhiteSpace(weapon.damageCharacteristic) ? "Сила" : weapon.damageCharacteristic;
                characteristicBonus = source.CharacteristicBonus(characteristic);
                if (string.IsNullOrWhiteSpace(weapon.damageCharacteristic) && source.HasTalent("Проворные удары") && AttackCheckRules.WeaponPropertyLevel(weapon, "Незаметное") > 0)
                    characteristicBonus = Math.Max(characteristicBonus, source.CharacteristicBonus("Ловкость"));
            }
            var burstBonus = versus.ranged && versus.fireMode == 2 && source == attacker && weapon is RangedWeaponData rangedWeapon
                ? AttackCheckRules.BurstLevel(rangedWeapon, "Длинная очередь") : 0;
            var damageBonus = source == attacker ? versus.attacker.damageBonus : versus.defender.damageBonus;
            var totalDamage = (int)Math.Min(int.MaxValue, (long)Math.Max(0, weapon.damage) + characteristicBonus + bonus + burstBonus + damageBonus);
            var penetration = AttackCheckRules.WeaponPropertyLevel(weapon, "Бронебойное");
            var useCover = weapon is RangedWeaponData && AttackCheckRules.WeaponPropertyLevel(weapon, "Огнемет") == 0;
            var state = recipient.ServerCombatState;
            if (state == null) { versus.ready = false; versus.result = "Боевое состояние не найдено."; recipient = null; return; }
            finalDamage = VersusRules.DamageAfterArmor(totalDamage, state.BaseArmor, state.CoverArmor, useCover, penetration);
            var armor = (int)Math.Min(int.MaxValue, (long)state.BaseArmor + (useCover ? state.CoverArmor : 0));
            var burstDescription = burstBonus > 0 ? $" + {burstBonus} (длинная очередь)" : string.Empty;
            var damageBonusDescription = damageBonus > 0 ? $" + {damageBonus} (бонус урона)" : string.Empty;
            versus.result = $"{attackDescription}{defenseDescription}. {GetTokenLogName(source)} использует {weapon.name}: урон {weapon.damage} + {characteristicBonus} + {bonus}{burstDescription}{damageBonusDescription} = {totalDamage}; броня {armor}, бронепробитие {penetration}. {GetTokenLogName(recipient)} получает {finalDamage} урона.";
        }
    }
}
