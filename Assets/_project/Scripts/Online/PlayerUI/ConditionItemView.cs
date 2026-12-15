using TMPro;
using UnityEngine;
using UnityEngine.UI;
using R3;


namespace OnlineIM
{
    public class ConditionItemView : MonoBehaviour
{
    [SerializeField] private Button _buttonInfo;
    [SerializeField] private Button _buttonRemove;
    [SerializeField] private TextMeshProUGUI _textName;
    [SerializeField] private Image _image;
    private readonly Subject<Unit> _info = new();
    private readonly Subject<Unit> _remove = new();
    public Observable<Unit> InfoRequested => _info;
    public Observable<Unit> RemoveRequested => _remove;

    private void Awake()
    {
        _buttonInfo.OnClickAsObservable().Subscribe(_ => _info.OnNext(Unit.Default)).AddTo(this);
        _buttonRemove.OnClickAsObservable().Subscribe(_ => _remove.OnNext(Unit.Default)).AddTo(this);
    }

    public void Setup(string name, Sprite icon, bool canRemove)
    {
        _textName.text = name;
        _image.sprite = icon;
        _image.enabled = icon != null;
        _buttonRemove.gameObject.SetActive(true);
        _buttonRemove.interactable = canRemove;
    }

    public void SetupChoice(string name, Sprite icon)
    {
        _textName.text = name;
        _image.sprite = icon;
        _image.enabled = icon != null;
        _buttonRemove.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        _info.Dispose();
        _remove.Dispose();
    }
}
}
