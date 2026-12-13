using TMPro;
using R3;
using UnityEngine;
using UnityEngine.UI;

namespace OnlineIM
{
    public class PlayerUIInfoView : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI _text; 
        [SerializeField] private Button _buttonClose; 

        private void Awake()
        {
            _buttonClose.OnClickAsObservable()
                .Subscribe(_ => gameObject.SetActive(false))
                .AddTo(this);
        }

        public void Show(string text)
        {
            _text.text = text ?? string.Empty;
            gameObject.SetActive(true);
        }
    }

}
   
