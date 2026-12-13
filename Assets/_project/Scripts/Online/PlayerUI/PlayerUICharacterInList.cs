using TMPro;
using UnityEngine;
using UnityEngine.UI;
using R3;


namespace OnlineIM
{
    public class PlayerUICharacterInList : MonoBehaviour
    {
        [SerializeField] private TextMeshProUGUI _nameText;
        [SerializeField] private Button _showCharacter;
        [SerializeField] private Button _addInitiative;
        [SerializeField] private Button _removeInitiative;

        private readonly Subject<int> _focusRequested = new();
        private readonly Subject<int> _initiativeChangeRequested = new();
        private int _tokenId;
        public Observable<int> FocusRequested => _focusRequested;
        public Observable<int> InitiativeChangeRequested => _initiativeChangeRequested;
        public int TokenId => _tokenId;

        private void Awake()
        {
            _showCharacter.OnClickAsObservable().Subscribe(_ => _focusRequested.OnNext(_tokenId)).AddTo(this);
            _addInitiative.OnClickAsObservable().Subscribe(_ => _initiativeChangeRequested.OnNext(1)).AddTo(this);
            _removeInitiative.OnClickAsObservable().Subscribe(_ => _initiativeChangeRequested.OnNext(-1)).AddTo(this);
        }

        public void Setup(int tokenId, string name, int initiative, bool active, bool isMaster)
        {
            _tokenId = tokenId;
            _nameText.text = $"{name} {initiative}";
            _showCharacter.interactable = active;
            _addInitiative.interactable = isMaster;
            _removeInitiative.interactable = isMaster;
        }

        private void OnDestroy()
        {
            _focusRequested.Dispose();
            _initiativeChangeRequested.Dispose();
        }
    }
}
