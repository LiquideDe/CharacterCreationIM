using TMPro;
using R3;
using UnityEngine;
using UnityEngine.UI;


namespace OnlineIM 
{
    public class PlayerUIInputD100View : MonoBehaviour
    {
        [SerializeField] private Button _buttonClose;
        [SerializeField] private Button _buttonRandom;
        [SerializeField] private Button _buttonDone;
        [SerializeField] private TMP_InputField _inputField;
        [SerializeField] private TextMeshProUGUI _text;

        private readonly Subject<int> _resultAccepted = new();
        private int? _result;
        public Observable<int> ResultAccepted => _resultAccepted;

        private void Awake()
        {
            _buttonClose.OnClickAsObservable().Subscribe(_ => Close()).AddTo(this);
            _buttonRandom.OnClickAsObservable().Subscribe(_ => SetResult(Random.Range(1, 101))).AddTo(this);
            _buttonDone.OnClickAsObservable().Subscribe(_ => AcceptOrEnter()).AddTo(this);
            _inputField.onSubmit.AsObservable().Subscribe(_ => EnterValue()).AddTo(this);
        }

        public void Show()
        {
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
            _result = value;
            _text.text = value.ToString();
            _inputField.gameObject.SetActive(false);
            _buttonRandom.gameObject.SetActive(false);
            _text.gameObject.SetActive(true);
        }

        private void Close() => gameObject.SetActive(false);

        private void OnDestroy() => _resultAccepted.Dispose();
    }
}
