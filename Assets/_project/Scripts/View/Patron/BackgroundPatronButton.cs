using TMPro;
using R3;
using UnityEngine;
using UnityEngine.UI;


namespace CharacterCreation
{
    public class BackgroundPatronButton : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private TMP_Text _text;

        public Observable<Unit> Clicked => _button.OnClickAsObservable();

        public void SetData(string title)
        {
            _text.text = title ?? string.Empty;
        }
    }
}
    
