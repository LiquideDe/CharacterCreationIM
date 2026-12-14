using TMPro;
using R3;
using UnityEngine;
using UnityEngine.UI;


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

        private readonly Subject<int> _resultAccepted = new();
        private int? _result;
        private int _target;
        private CheckModifier _modifier;
        public Observable<int> ResultAccepted => _resultAccepted;

        private void Awake()
        {
            _buttonClose.OnClickAsObservable().Subscribe(_ => Close()).AddTo(this);
            _buttonRandom.OnClickAsObservable().Subscribe(_ => SetResult(Random.Range(1, 101))).AddTo(this);
            _buttonDone.OnClickAsObservable().Subscribe(_ => AcceptOrEnter()).AddTo(this);
            _inputField.onSubmit.AsObservable().Subscribe(_ => EnterValue()).AddTo(this);
        }

        public void Show(int target, CheckModifier modifier = CheckModifier.None)
        {
            _target = target;
            _modifier = modifier;
            _result = null;
            _inputField.SetTextWithoutNotify(string.Empty);
            _inputField.gameObject.SetActive(true);
            _text.gameObject.SetActive(false);
            _buttonRandom.gameObject.SetActive(true);
            gameObject.SetActive(true);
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
            var reversed = value == 100 ? 100 : (value % 10) * 10 + value / 10;
            var finalValue = _modifier == CheckModifier.Advantage ? System.Math.Min(value, reversed) :
                _modifier == CheckModifier.Disadvantage ? System.Math.Max(value, reversed) : value;
            _result = finalValue;
            var passed = finalValue <= _target;
            var degrees = System.Math.Abs((long)_target / 10 - finalValue / 10);
            var outcome = passed ? "Успех" : "Провал";
            var label = passed ? "успехов" : "провалов";
            var color = passed ? "#36C86A" : "#E34B4B";
            _text.richText = true;
            var rollText = finalValue == value ? $"Выпало {value}." : $"Выпало {value} → {finalValue}.";
            _text.text = $"{rollText} <color={color}>{outcome}!</color> {degrees} {label}!";
            _inputField.gameObject.SetActive(false);
            _buttonRandom.gameObject.SetActive(false);
            _text.gameObject.SetActive(true);
        }

        private void Close() => gameObject.SetActive(false);

        private void OnDestroy() => _resultAccepted.Dispose();
    }
}
