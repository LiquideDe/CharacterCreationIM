using TMPro;
using UnityEngine;
using UnityEngine.UI;
using R3;

namespace OnlineIM
{
    public class PlayerUIWeaponPropertyView : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI _nameText;
        [SerializeField] private Button _pripertyInfoButton;

        private PlayerUIView _ownerView;
        private string _description;

        private void Awake()
        {
            if (_pripertyInfoButton != null)
                _pripertyInfoButton.OnClickAsObservable()
                    .Subscribe(_ => _ownerView?.ShowInfo(_description))
                    .AddTo(this);
        }

        public void Setup(string name, string description, PlayerUIView ownerView)
        {
            if (_nameText != null) _nameText.text = name;
            _description = string.IsNullOrWhiteSpace(description) ? $"Описание особенности «{name}» не найдено." : description;
            _ownerView = ownerView;
        }
    }
}

