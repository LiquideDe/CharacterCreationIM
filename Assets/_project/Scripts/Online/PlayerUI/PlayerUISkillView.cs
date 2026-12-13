using TMPro;
using UnityEngine;
using UnityEngine.UI;
using R3;

namespace OnlineIM
{
    public class PlayerUISkillView : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI _textName;
        [SerializeField] private TextMeshProUGUI _textAmount;
        [SerializeField] private Button _buttonSkill;

        private readonly Subject<Unit> _clicked = new();
        public Observable<Unit> Clicked => _clicked;

        private void Awake()
        {
            _buttonSkill.OnClickAsObservable().Subscribe(_ => _clicked.OnNext(Unit.Default)).AddTo(this);
        }

        public void SetSkill(string name, int? value)
        {
            _textName.text = name;
            _textAmount.text = value?.ToString() ?? "—";
        }

        private void OnDestroy() => _clicked.Dispose();
    }
}

