using TMPro;
using UnityEngine;
using UnityEngine.UI;
using R3;
using System.Collections.Generic;



namespace OnlineIM
{
    public class VersusView : MonoBehaviour
{
    [SerializeField] private Button _buttonClose;
        
    [SerializeField] private Button _buttonDone;
    [SerializeField] private TMP_InputField _inputFieldAttacker;        
    [SerializeField] private TMP_Dropdown _advantageDropdownAttacker;
    [SerializeField] private TMP_Dropdown _rollModifierDropdownAttacker;
    [SerializeField] private TMP_Dropdown _successModifierDropdownAttacker;
    [SerializeField] private TMP_Dropdown _damageModifierDropdownAttacker;
    [SerializeField] private Button _buttonRandomAttacker;
    [SerializeField] private TextMeshProUGUI _textNameAttacker;
    [SerializeField] private TextMeshProUGUI _textNameAttacker1;
    [SerializeField] private TextMeshProUGUI _textAttackerResult;
    [SerializeField] private Image _attackerImage;
    [SerializeField] private Button _useFateAttacker;
    [SerializeField] private GameObject _fateObjectAttacker;

    [SerializeField] private TMP_InputField _inputFieldDefender;        
    [SerializeField] private TMP_Dropdown _advantageDropdownDefender;
    [SerializeField] private TMP_Dropdown _rollModifierDropdownDefender;
    [SerializeField] private TMP_Dropdown _successModifierDropdownDefender;
    [SerializeField] private TMP_Dropdown _damageModifierDropdownDefender;
    [SerializeField] private Button _buttonRandomDefender;
    [SerializeField] private TextMeshProUGUI _textNameDefender;
    [SerializeField] private TextMeshProUGUI _textNameDefender1;
    [SerializeField] private TextMeshProUGUI _textDefenderResult;
    [SerializeField] private Image _defenderImage;
    [SerializeField] private TMP_Dropdown _defenderReflexDropDown;
    [SerializeField] private TextMeshProUGUI _textFinal;
    [SerializeField] private Button _useFateDefender;
    [SerializeField] private GameObject _fateObjectDefender;

    private OnlineSessionState _session;
    private VersusEncounter _versus;
    private bool _rendering;
    private bool _canAttacker;
    private bool _canDefender;
    private bool _isMaster;
    private PlayingToken _attackerToken;
    private PlayingToken _defenderToken;

    public void Initialize(OnlineSessionState session) => _session = session;

    private void Awake()
    {
        ConfigureDropdowns(_advantageDropdownAttacker, _rollModifierDropdownAttacker, _successModifierDropdownAttacker);
        ConfigureDropdowns(_advantageDropdownDefender, _rollModifierDropdownDefender, _successModifierDropdownDefender);
        ConfigureDamageDropdown(_damageModifierDropdownAttacker, true);
        ConfigureDamageDropdown(_damageModifierDropdownDefender, false);
        _buttonClose.OnClickAsObservable().Subscribe(_ => _session?.CloseVersus(_versus?.id, false)).AddTo(this);
        _buttonDone.OnClickAsObservable().Subscribe(_ => _session?.CloseVersus(_versus?.id, true)).AddTo(this);
        _buttonRandomAttacker.OnClickAsObservable().Subscribe(_ => SubmitRoll(true, Random.Range(1, 101))).AddTo(this);
        _buttonRandomDefender.OnClickAsObservable().Subscribe(_ => SubmitRoll(false, Random.Range(1, 101))).AddTo(this);
        _inputFieldAttacker.onSubmit.AsObservable().Subscribe(text => SubmitText(true, text)).AddTo(this);
        _inputFieldDefender.onSubmit.AsObservable().Subscribe(text => SubmitText(false, text)).AddTo(this);
        _inputFieldAttacker.onEndEdit.AsObservable().Subscribe(text => SubmitText(true, text)).AddTo(this);
        _inputFieldDefender.onEndEdit.AsObservable().Subscribe(text => SubmitText(false, text)).AddTo(this);
        _useFateAttacker.OnClickAsObservable().Subscribe(_ => SubmitFate(true)).AddTo(this);
        _useFateDefender.OnClickAsObservable().Subscribe(_ => SubmitFate(false)).AddTo(this);
        _defenderReflexDropDown.OnValueChangedAsObservable().Subscribe(value =>
        {
            if (!_rendering && _versus != null && _canDefender) _session.SelectVersusDefense(_versus.id, value);
        }).AddTo(this);
        SubscribeModifiers(true, _advantageDropdownAttacker, _rollModifierDropdownAttacker, _successModifierDropdownAttacker);
        SubscribeModifiers(false, _advantageDropdownDefender, _rollModifierDropdownDefender, _successModifierDropdownDefender);
    }

    private static void ConfigureDropdowns(TMP_Dropdown advantage, TMP_Dropdown modifier, TMP_Dropdown successes)
    {
        advantage.ClearOptions();
        advantage.AddOptions(new List<string> { "Нет модификатора", "Преимущество", "Помеха" });
        var modifiers = new List<string>();
        for (var value = -70; value <= 70; value += 10) modifiers.Add(value > 0 ? $"+{value}" : value.ToString());
        modifier.ClearOptions();
        modifier.AddOptions(modifiers);
        var bonuses = new List<string>();
        for (var value = 0; value <= 10; value++) bonuses.Add(value == 0 ? "0" : $"+{value}");
        successes.ClearOptions();
        successes.AddOptions(bonuses);
    }

    private void SubscribeModifiers(bool attacker, TMP_Dropdown advantage, TMP_Dropdown modifier, TMP_Dropdown successes)
    {
        advantage.OnValueChangedAsObservable().Subscribe(_ => SubmitRoll(attacker, 0)).AddTo(this);
        modifier.OnValueChangedAsObservable().Subscribe(_ => SubmitRoll(attacker, 0)).AddTo(this);
        successes.OnValueChangedAsObservable().Subscribe(_ => SubmitRoll(attacker, 0)).AddTo(this);
    }

    private void ConfigureDamageDropdown(TMP_Dropdown dropdown, bool attacker)
    {
        if (dropdown == null) return;
        var options = new List<string>();
        for (var value = 0; value <= 10; value++) options.Add(value == 0 ? "0" : $"+{value}");
        dropdown.ClearOptions();
        dropdown.AddOptions(options);
        dropdown.OnValueChangedAsObservable().Subscribe(value =>
        {
            if (!_rendering && _versus != null && (attacker ? _canAttacker : _canDefender))
                _session.SetVersusDamageBonus(_versus.id, attacker, value);
        }).AddTo(this);
    }

    private void SubmitText(bool attacker, string text)
    {
        if (int.TryParse(text, out var roll) && roll >= 1 && roll <= 100) SubmitRoll(attacker, roll);
    }

    private void SubmitRoll(bool attacker, int roll)
    {
        if (_rendering || _versus == null || (attacker ? !_canAttacker : !_canDefender)) return;
        var advantage = attacker ? _advantageDropdownAttacker : _advantageDropdownDefender;
        var modifier = attacker ? _rollModifierDropdownAttacker : _rollModifierDropdownDefender;
        var successes = attacker ? _successModifierDropdownAttacker : _successModifierDropdownDefender;
        _session.UpdateVersusSide(_versus.id, attacker, roll, advantage.value, (modifier.value - 7) * 10, successes.value, false);
    }

    private void SubmitFate(bool attacker)
    {
        if (_versus == null || (attacker ? !_canAttacker : !_canDefender)) return;
        _session.UpdateVersusSide(_versus.id, attacker, 0, 0, 0, 0, true);
    }

    public void Show(VersusEncounter versus, PlayingToken attacker, PlayingToken defender, bool isMaster)
    {
        gameObject.SetActive(true);
        _rendering = true;
        _versus = versus;
        _isMaster = isMaster;
        _attackerToken = attacker;
        _defenderToken = defender;
        _canAttacker = isMaster || (attacker != null && attacker.IsOwner);
        _canDefender = isMaster || (defender != null && defender.IsOwner);
        _textNameAttacker.text = _textNameAttacker1.text = versus.attacker.name;
        _textNameDefender.text = _textNameDefender1.text = versus.defender.name;
        _attackerImage.sprite = attacker != null ? attacker.Portrait : null;
        _defenderImage.sprite = defender != null ? defender.Portrait : null;
        _fateObjectAttacker.SetActive(!versus.attacker.npc);
        _fateObjectDefender.SetActive(!versus.defender.npc);
        _defenderReflexDropDown.ClearOptions();
        var defenseOptions = new List<string> { "Ничего не делать", "Уклоняться" };
        if (!versus.ranged) defenseOptions.Add("Парировать");
        _defenderReflexDropDown.AddOptions(defenseOptions);
        _defenderReflexDropDown.SetValueWithoutNotify(versus.defense);
        _defenderReflexDropDown.RefreshShownValue();
        var noReaction = versus.ranged && !versus.defender.reactionAvailable;
        _inputFieldDefender.gameObject.SetActive(!noReaction);
        _buttonRandomDefender.gameObject.SetActive(!noReaction);
        _defenderReflexDropDown.interactable = !noReaction && _canDefender && versus.defender.roll == 0 && !versus.defender.fateUsed;
        RenderSide(versus.attacker, _canAttacker, _inputFieldAttacker, _advantageDropdownAttacker, _rollModifierDropdownAttacker, _successModifierDropdownAttacker, _buttonRandomAttacker, _useFateAttacker, _textAttackerResult);
        RenderSide(versus.defender, !noReaction && _canDefender && versus.defense != 0, _inputFieldDefender, _advantageDropdownDefender, _rollModifierDropdownDefender, _successModifierDropdownDefender, _buttonRandomDefender, _useFateDefender, _textDefenderResult);
        RenderDamageBonus(_damageModifierDropdownAttacker, versus.attacker.damageBonus, _canAttacker);
        RenderDamageBonus(_damageModifierDropdownDefender, versus.defender.damageBonus, _canDefender);
        _textFinal.text = versus.result;
        _buttonDone.interactable = isMaster && versus.ready;
        _buttonClose.interactable = isMaster;
        _rendering = false;
    }

    private static void RenderDamageBonus(TMP_Dropdown dropdown, int value, bool canControl)
    {
        if (dropdown == null) return;
        dropdown.SetValueWithoutNotify(Mathf.Clamp(value, 0, 10));
        dropdown.RefreshShownValue();
        dropdown.interactable = canControl;
    }

    private void Update()
    {
        if (_versus == null) return;
        if (_attackerToken == null || _defenderToken == null)
        {
            foreach (var token in FindObjectsByType<PlayingToken>(FindObjectsSortMode.None))
            {
                if (token.ObjectId == _versus.attacker.tokenId) _attackerToken = token;
                if (token.ObjectId == _versus.defender.tokenId) _defenderToken = token;
            }
            if (_attackerToken != null && _defenderToken != null) Show(_versus, _attackerToken, _defenderToken, _isMaster);
        }
        if (_attackerToken != null && _attackerImage.sprite != _attackerToken.Portrait) _attackerImage.sprite = _attackerToken.Portrait;
        if (_defenderToken != null && _defenderImage.sprite != _defenderToken.Portrait) _defenderImage.sprite = _defenderToken.Portrait;
    }

    private static void RenderSide(VersusSide side, bool canControl, TMP_InputField input, TMP_Dropdown advantage, TMP_Dropdown modifier, TMP_Dropdown successes, Button random, Button fate, TextMeshProUGUI result)
    {
        advantage.SetValueWithoutNotify(side.advantage);
        modifier.SetValueWithoutNotify((side.modifier + 70) / 10);
        successes.SetValueWithoutNotify(side.successes);
        advantage.RefreshShownValue(); modifier.RefreshShownValue(); successes.RefreshShownValue();
        var canRoll = canControl && side.roll == 0;
        input.interactable = random.interactable = canRoll;
        advantage.interactable = modifier.interactable = successes.interactable = canRoll;
        fate.interactable = canControl && !side.npc && side.roll != 0 && !side.fateUsed && side.fatePoints > 0;
        if (side.roll == 0)
        {
            if (!input.isFocused) input.SetTextWithoutNotify(string.Empty);
            result.text = string.Empty;
        }
        else
        {
            var check = VersusRules.CalculateCheck(side.roll, side.target, side.modifier, side.successes, (CheckModifier)side.advantage);
            input.SetTextWithoutNotify(side.roll.ToString());
            result.text = $"{check.Roll}/{check.Target} | {(check.Passed ? "<color=#36C86A>Успех" : "<color=#E34B4B>Провал")} {check.Degrees}</color>";
        }
    }

    public void Hide()
    {
        _versus = null;
        gameObject.SetActive(false);
    }
}
}

