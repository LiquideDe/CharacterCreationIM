using TMPro;
using R3;
using UnityEngine;
using UnityEngine.UI;



namespace CharacterCreation
{
    public class PatronNameView : ViewBase
    {
        [SerializeField] private TMP_InputField _inputName;
        [SerializeField] private Button _nextButton;

        public Observable<Unit> NextClicked => _nextButton.OnClickAsObservable();
        public string PatronName => _inputName.text.Trim();

        public void SetName(string name) => _inputName.SetTextWithoutNotify(name ?? string.Empty);

        private void Start()
        {
            Show();
        }
    }
}

