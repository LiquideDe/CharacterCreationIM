using TMPro;
using R3;
using UnityEngine;
using UnityEngine.UI;



namespace CharacterCreation
{
    public class PatronBackgroundToggle : MonoBehaviour
    {
        [SerializeField] private TMP_Text _nameText;
        [SerializeField] private TMP_Text _descriptionText;
        [SerializeField] private Toggle _toggle;

        public Observable<bool> ValueChanged => _toggle.OnValueChangedAsObservable();

        public void SetData(string title, string description, ToggleGroup group, bool isOn)
        {
            _nameText.text = title ?? string.Empty;
            _descriptionText.text = description ?? string.Empty;
            _toggle.group = group;
            _toggle.SetIsOnWithoutNotify(isOn);
        }
    }
}

