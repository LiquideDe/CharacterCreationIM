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
        }

        public void Show(bool isDamage)
        {
            _isDamage = isDamage;
            _inputField.SetTextWithoutNotify(string.Empty);
            _ignoreArmor.SetIsOnWithoutNotify(false);
            _ignoreArmor.gameObject.SetActive(isDamage);
            gameObject.SetActive(true);
        }

        public void Close() => gameObject.SetActive(false);

        private void Submit()
        {
            if (!gameObject.activeInHierarchy || !int.TryParse(_inputField.text, out var amount) || amount <= 0)
                return;
            var input = new HealthInput(_isDamage, amount, _isDamage && _ignoreArmor.isOn);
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

        public HealthInput(bool isDamage, int amount, bool ignoreArmor)
        {
            IsDamage = isDamage;
            Amount = amount;
            IgnoreArmor = ignoreArmor;
        }
    }
}
