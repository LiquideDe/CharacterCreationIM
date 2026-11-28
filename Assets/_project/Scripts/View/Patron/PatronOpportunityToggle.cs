using TMPro;
using R3;
using UnityEngine;
using UnityEngine.UI;



namespace CharacterCreation
{
    public class PatronOpportunityToggle : MonoBehaviour
    {
        [SerializeField] private Button _buttonInfo;
        [SerializeField] private TMP_Text _textName;
        [SerializeField] private Toggle _toggle;

        private PatronOption _option;

        public PatronOption Option => _option;

        public Observable<PatronOption> InfoClicked => _buttonInfo.OnClickAsObservable().Select(_ => _option);
        public Observable<bool> SelectionChanged => _toggle.OnValueChangedAsObservable();

        public void Bind(PatronOption option, bool selected)
        {
            _option = option;
            _textName.text = option?.name ?? string.Empty;
            _toggle.SetIsOnWithoutNotify(selected);
            _toggle.interactable = option != null;
        }
    }
}
