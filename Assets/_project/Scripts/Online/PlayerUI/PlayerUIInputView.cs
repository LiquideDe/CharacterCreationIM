using UnityEngine;
using UnityEngine.UI;
using R3;
using TMPro;



namespace OnlineIM
{
    public class PlayerUIInputView : MonoBehaviour
    {
        [SerializeField] private Button _buttonClose;
        [SerializeField] private Button _buttonDone;
        [SerializeField] private TMP_InputField _inputField;
        [SerializeField] private TMP_InputField _penetrationInput;
        [SerializeField] private Toggle _ignoreArmor;

        private readonly Subject<HealthInput> _submitted = new();
        private bool _isDamage;
        public Observable<HealthInput> Submitted => _submitted;

        private void Awake()
        {
            _buttonClose.OnClickAsObservable().Subscribe(_ => Close()).AddTo(this);
            _buttonDone.OnClickAsObservable().Subscribe(_ => Submit()).AddTo(this);
            _inputField.onEndEdit.AsObservable().Subscribe(_ =>
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Submit();
            }).AddTo(this);
            if (_penetrationInput != null)
                _penetrationInput.onEndEdit.AsObservable().Subscribe(_ =>
                {
                    if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Submit();
                }).AddTo(this);
        }

        public void Show(bool isDamage)
        {
            _isDamage = isDamage;
            _inputField.SetTextWithoutNotify(string.Empty);
            if (_penetrationInput != null)
            {
                _penetrationInput.SetTextWithoutNotify(string.Empty);
                _penetrationInput.gameObject.SetActive(isDamage);
            }
            if (_ignoreArmor != null)
            {
                _ignoreArmor.SetIsOnWithoutNotify(false);
                _ignoreArmor.gameObject.SetActive(isDamage);
            }
            gameObject.SetActive(true);
        }

        public void Close() => gameObject.SetActive(false);

        private void Submit()
        {
            if (!gameObject.activeInHierarchy || !int.TryParse(_inputField.text, out var amount) || amount <= 0)
                return;
            var penetration = 0;
            if (_isDamage && _penetrationInput != null && !string.IsNullOrWhiteSpace(_penetrationInput.text) &&
                (!int.TryParse(_penetrationInput.text, out penetration) || penetration < 0))
                return;
            var input = new HealthInput(_isDamage, amount, _isDamage && _ignoreArmor != null && _ignoreArmor.isOn, penetration);
            Close();
            _submitted.OnNext(input);
        }

        private void OnDestroy() => _submitted.Dispose();
    }

    public readonly struct HealthInput
    {
        public bool IsDamage { get; }
        public int Amount { get; }
        public bool IgnoreArmor { get; }
        public int Penetration { get; }

        public HealthInput(bool isDamage, int amount, bool ignoreArmor, int penetration)
        {
            IsDamage = isDamage;
            Amount = amount;
            IgnoreArmor = ignoreArmor;
            Penetration = penetration;
        }
    }
}
