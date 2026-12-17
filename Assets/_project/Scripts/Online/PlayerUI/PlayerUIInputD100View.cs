using TMPro;
using R3;
using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;


namespace OnlineIM 
{
    public enum CheckModifier
    {
        None,
        Advantage,
        Disadvantage
    }

    public class PlayerUIInputD100View : MonoBehaviour
    {
        [SerializeField] private Button _buttonClose;
        [SerializeField] private Button _buttonRandom;
        [SerializeField] private Button _buttonDone;
        [SerializeField] private TMP_InputField _inputField;
        [SerializeField] private TextMeshProUGUI _text;
        [SerializeField] private TMP_Dropdown _advantageDropdown;
        [SerializeField] private TMP_Dropdown _rollModifierDropdown;
        [SerializeField] private TMP_Dropdown _successModifierDropdown;

        private readonly Subject<int> _resultAccepted = new();
        private readonly Subject<CheckRollResult> _resultRolled = new();
        private int? _result;
        private int _target;
        private CheckModifier _modifier;
        private int _bonusSuccesses;
        private string _contextId;
        public Observable<int> ResultAccepted => _resultAccepted;
        public Observable<CheckRollResult> ResultRolled => _resultRolled;

        private void Awake()
        {
            if (_advantageDropdown != null)
            {
                _advantageDropdown.ClearOptions();
                _advantageDropdown.AddOptions(new List<string> { "Нет модификатора", "Преимущество", "Помеха" });
            }
            if (_rollModifierDropdown != null)
            {
                var options = new List<string>();
                for (var value = -70; value <= 70; value += 10) options.Add(value > 0 ? $"+{value}" : value.ToString());
                _rollModifierDropdown.ClearOptions();
                _rollModifierDropdown.AddOptions(options);
            }
            if (_successModifierDropdown != null)
            {
                var options = new List<string>();
                for (var value = 0; value <= 10; value++) options.Add(value == 0 ? "0" : $"+{value}");
                _successModifierDropdown.ClearOptions();
                _successModifierDropdown.AddOptions(options);
            }
            _buttonClose.OnClickAsObservable().Subscribe(_ => Close()).AddTo(this);
            _buttonRandom.OnClickAsObservable().Subscribe(_ => SetResult(Random.Range(1, 101))).AddTo(this);
            _buttonDone.OnClickAsObservable().Subscribe(_ => AcceptOrEnter()).AddTo(this);
            _inputField.onSubmit.AsObservable().Subscribe(_ => EnterValue()).AddTo(this);
        }

        public void Show(int target, int rollModifier = 0, int bonusSuccesses = 0, string contextId = null)
        {
            gameObject.SetActive(true);
            _target = target;
            _modifier = CheckModifier.None;
            _contextId = contextId;
            _bonusSuccesses = System.Math.Max(0, bonusSuccesses);
            if (_advantageDropdown != null) { _advantageDropdown.SetValueWithoutNotify(0); _advantageDropdown.RefreshShownValue(); }
            if (_rollModifierDropdown != null) { _rollModifierDropdown.SetValueWithoutNotify((Mathf.Clamp(rollModifier, -70, 70) + 70) / 10); _rollModifierDropdown.RefreshShownValue(); }
            if (_successModifierDropdown != null) { _successModifierDropdown.SetValueWithoutNotify(Mathf.Clamp(_bonusSuccesses, 0, 10)); _successModifierDropdown.RefreshShownValue(); }
            _result = null;
            _inputField.SetTextWithoutNotify(string.Empty);
            _inputField.gameObject.SetActive(true);
            _text.gameObject.SetActive(false);
            _buttonRandom.gameObject.SetActive(true);
        }

        private void AcceptOrEnter()
        {
            if (!_result.HasValue)
            {
                EnterValue();
                return;
            }

            var value = _result.Value;
            Close();
            _resultAccepted.OnNext(value);
        }

        private void EnterValue()
        {
            if (int.TryParse(_inputField.text, out var value) && value >= 1 && value <= 100)
                SetResult(value);
        }

        private void SetResult(int value)
        {
            if (_advantageDropdown != null) _modifier = (CheckModifier)_advantageDropdown.value;
            if (_successModifierDropdown != null) _bonusSuccesses = _successModifierDropdown.value;
            var reversed = value == 100 ? 100 : (value % 10) * 10 + value / 10;
            var finalValue = _modifier == CheckModifier.Advantage ? System.Math.Min(value, reversed) :
                _modifier == CheckModifier.Disadvantage ? System.Math.Max(value, reversed) : value;
            var rollModifier = _rollModifierDropdown != null ? (_rollModifierDropdown.value - 7) * 10 : 0;
            _result = finalValue;
            var effectiveTarget = (long)_target + rollModifier;
            var rawPassed = finalValue <= effectiveTarget;
            var rawDegrees = System.Math.Abs(effectiveTarget / 10 - finalValue / 10);
            var adjustedDegrees = (rawPassed ? rawDegrees : -rawDegrees) + _bonusSuccesses;
            var passed = rawPassed || adjustedDegrees > 0;
            var degrees = System.Math.Abs(adjustedDegrees);
            var outcome = passed ? "Успех" : "Провал";
            var label = passed ? "успехов" : "провалов";
            var color = passed ? "#36C86A" : "#E34B4B";
            _text.richText = true;
            var rollText = finalValue == value ? $"Выпало {value}." : $"Выпало {value} → {finalValue}.";
            _text.text = $"{rollText} <color={color}>{outcome}!</color> {degrees} {label}!";
            _inputField.gameObject.SetActive(false);
            _buttonRandom.gameObject.SetActive(false);
            _text.gameObject.SetActive(true);
            _resultRolled.OnNext(new CheckRollResult(_contextId, finalValue, rollModifier, _bonusSuccesses, effectiveTarget, passed, degrees));
        }

        private void Close() => gameObject.SetActive(false);

        private void OnDestroy()
        {
            _resultAccepted.Dispose();
            _resultRolled.Dispose();
        }
    }

    public readonly struct CheckRollResult
    {
        public string ContextId { get; }
        public int Roll { get; }
        public int TargetModifier { get; }
        public int BonusSuccesses { get; }
        public long EffectiveTarget { get; }
        public bool Passed { get; }
        public long Degrees { get; }
        public CheckRollResult(string contextId, int roll, int targetModifier, int bonusSuccesses, long effectiveTarget, bool passed, long degrees)
        {
            ContextId = contextId;
            Roll = roll;
            TargetModifier = targetModifier;
            BonusSuccesses = bonusSuccesses;
            EffectiveTarget = effectiveTarget;
            Passed = passed;
            Degrees = degrees;
        }
    }
}
