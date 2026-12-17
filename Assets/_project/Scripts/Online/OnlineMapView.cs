using System;
using System.Collections;
using System.IO;
using R3;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using System.Collections.Generic;
using System.Text;
using TMPro;

namespace OnlineIM
{
    public sealed class OnlineMapView : MonoBehaviour
    {
        [SerializeField] private Image _artMap;
        [SerializeField] private SpriteRenderer _map;
        [SerializeField] private GameObject _onlineContainer;
        [SerializeField] private GameObject _masterContainer;
        [SerializeField] private Slider _sliderVolume;
        [SerializeField] private AudioSource _musicSource;
        [SerializeField] private Toggle _toggleBattle;
        [SerializeField] private Transform _contentCharacters;
        [SerializeField] private PlayerUICharacterInList _prefabCharacter;
        [SerializeField] private GameObject _list;
        [SerializeField] private Button _nextTurn;
        [SerializeField] private OnlineMapCameraController _cameraController;
        [SerializeField] private TMP_Text _logText;
        [SerializeField] private Color _logColorA = new Color(0.95f, 0.85f, 0.6f);
        [SerializeField] private Color _logColorB = new Color(0.8f, 0.87f, 0.95f);

        private readonly CompositeDisposable _subscriptions = new();
        private Coroutine _mapLoadCoroutine;
        private Coroutine _artLoadCoroutine;
        private Coroutine _musicLoadCoroutine;
        private string _requestedMapFileName;
        private string _requestedArtFileName;
        private string _requestedMusicFileName;
        private int _requestedMusicSequence = -1;
        private readonly Subject<Unit> _musicFinished = new();
        public Observable<Unit> MusicFinished => _musicFinished;
        private readonly Subject<bool> _battleRequested = new();
        private readonly Subject<Unit> _nextTurnRequested = new();
        private readonly Subject<InitiativeChange> _initiativeRequested = new();
        private CompositeDisposable _rowSubscriptions = new();
        private readonly List<PlayerUICharacterInList> _rows = new();
        private bool _isMaster;
        public Observable<bool> BattleRequested => _battleRequested;
        public Observable<Unit> NextTurnRequested => _nextTurnRequested;
        public Observable<InitiativeChange> InitiativeRequested => _initiativeRequested;

        private void Awake()
        {
            if (_sliderVolume == null)
            {
                Debug.LogError("[OnlineMapView.Awake] Volume slider is not assigned.", this);
                return;
            }

            _subscriptions.Add(_sliderVolume.OnValueChangedAsObservable().Subscribe(ApplyLocalMusicVolume));
            _subscriptions.Add(_toggleBattle.OnValueChangedAsObservable().Subscribe(value => { if (_isMaster) _battleRequested.OnNext(value); }));
            _subscriptions.Add(_nextTurn.OnClickAsObservable().Subscribe(_ => { if (_isMaster) _nextTurnRequested.OnNext(Unit.Default); }));
        }

        private void OnDestroy()
        {
            _subscriptions.Dispose();
            _rowSubscriptions.Dispose();
            _battleRequested.Dispose();
            _nextTurnRequested.Dispose();
            _initiativeRequested.Dispose();
            _musicFinished.Dispose();
        }

        public void EnterSession(bool isMaster)
        {
            _isMaster = isMaster;
            _toggleBattle.interactable = isMaster;
            _nextTurn.gameObject.SetActive(isMaster);
            if (_onlineContainer != null)
                _onlineContainer.SetActive(false);
            else
                Debug.LogError("[OnlineMapView.EnterSession] Online container is not assigned.", this);

            if (_masterContainer != null)
                _masterContainer.SetActive(isMaster);
            else
                Debug.LogError("[OnlineMapView.EnterSession] Master container is not assigned.", this);

            Debug.Log($"[OnlineMapView.EnterSession] Board opened. IsMaster:{isMaster}.", this);
        }

        public void ShowBattle(BattleSnapshot battle)
        {
            _rowSubscriptions.Dispose();
            _rowSubscriptions = new CompositeDisposable();
            foreach (var row in _rows)
                if (row != null) Destroy(row.gameObject);
            _rows.Clear();
            var active = battle != null && battle.active;
            _toggleBattle.SetIsOnWithoutNotify(active);
            _list.SetActive(active);
            _nextTurn.interactable = _isMaster && active && battle.entries.Count > 0;
            if (!active) return;
            foreach (var entry in battle.entries)
            {
                var row = Instantiate(_prefabCharacter, _contentCharacters);
                row.gameObject.SetActive(true);
                row.Setup(entry.tokenId, entry.name, entry.initiative, entry.tokenId == battle.activeTokenId, _isMaster);
                _rows.Add(row);
                _rowSubscriptions.Add(row.FocusRequested.Subscribe(FocusToken));
                _rowSubscriptions.Add(row.InitiativeChangeRequested.Subscribe(delta => _initiativeRequested.OnNext(new InitiativeChange(row.TokenId, delta))));
            }
        }

        public void ShowSessionLog(SessionLogSnapshot snapshot)
        {
            if (_logText == null) return;
            var builder = new StringBuilder();
            if (snapshot?.entries != null)
                foreach (var entry in snapshot.entries)
                {
                    if (entry == null) continue;
                    if (builder.Length > 0) builder.Append('\n');
                    var color = ColorUtility.ToHtmlStringRGB(entry.alternate ? _logColorB : _logColorA);
                    var message = (entry.message ?? string.Empty).Replace("<", "＜").Replace(">", "＞").Replace('\n', ' ').Replace('\r', ' ');
                    builder.Append("<color=#").Append(color).Append('>').Append(message).Append("</color>");
                }
            _logText.richText = true;
            _logText.text = builder.ToString();
        }

        private void FocusToken(int tokenId)
        {
            foreach (var token in FindObjectsByType<PlayingToken>(FindObjectsSortMode.None))
                if (token.ObjectId == tokenId)
                {
                    if (_cameraController != null) _cameraController.FocusOn(token.transform.position);
                    else Debug.LogWarning("[OnlineMapView] Camera controller is not assigned.", this);
                    return;
                }
        }

        public void SetMap(string fileName)
        {
            if (string.Equals(_requestedMapFileName, fileName, System.StringComparison.Ordinal))
                return;

            _requestedMapFileName = fileName;
            RestartCoroutine(ref _mapLoadCoroutine, LoadSprite(fileName, OnlineAssetCatalog.MapBacksDirectory, true));
        }

        public void SetArt(string fileName)
        {
            if (string.Equals(_requestedArtFileName, fileName, System.StringComparison.Ordinal))
                return;

            _requestedArtFileName = fileName;
            RestartCoroutine(ref _artLoadCoroutine, LoadSprite(fileName, OnlineAssetCatalog.MapArtsDirectory, false));
        }

        public void SetArtVisible(bool visible)
        {
            if (_artMap != null)
                _artMap.gameObject.SetActive(visible);
            else
                Debug.LogError("[OnlineMapView] Art map image is not assigned.", this);
        }

        public void ClearMap()
        {
            if (_mapLoadCoroutine != null) StopCoroutine(_mapLoadCoroutine);
            _mapLoadCoroutine = null;
            _requestedMapFileName = null;
            if (_map != null) _map.sprite = null;
        }

        public void ClearArt()
        {
            if (_artLoadCoroutine != null) StopCoroutine(_artLoadCoroutine);
            _artLoadCoroutine = null;
            _requestedArtFileName = null;
            if (_artMap != null) _artMap.sprite = null;
        }

        public void StopMusic()
        {
            if (_musicLoadCoroutine != null) StopCoroutine(_musicLoadCoroutine);
            _musicLoadCoroutine = null;
            _requestedMusicFileName = null;
            _requestedMusicSequence = -1;
            if (_musicSource != null) { _musicSource.Stop(); _musicSource.clip = null; }
        }

        public void PlayMusic(string fileName, int sequence)
        {
            if (_requestedMusicSequence == sequence && string.Equals(_requestedMusicFileName, fileName, System.StringComparison.Ordinal))
                return;

            _requestedMusicFileName = fileName;
            _requestedMusicSequence = sequence;
            if (_musicSource != null)
                _musicSource.Stop();

            RestartCoroutine(ref _musicLoadCoroutine, LoadMusic(fileName));
        }

        public bool TryGetMapBounds(out Bounds bounds)
        {
            if (_map == null || _map.sprite == null)
            {
                bounds = default;
                return false;
            }

            bounds = _map.bounds;
            return true;
        }

        private void ApplyLocalMusicVolume(float value)
        {
            if (_musicSource == null)
            {
                Debug.LogError("[OnlineMapView.ApplyLocalMusicVolume] Music source is not assigned.", this);
                return;
            }

            _musicSource.volume = Mathf.Clamp01(value);
        }

        private void ApplyMapSprite(Sprite sprite)
        {
            if (_map == null)
            {
                Debug.LogError("[OnlineMapView.ApplyMapSprite] Map renderer is not assigned.", this);
                return;
            }

            _map.sprite = sprite;
        }

        private void ApplyArtSprite(Sprite sprite)
        {
            if (_artMap == null)
            {
                Debug.LogError("[OnlineMapView.ApplyArtSprite] Art image is not assigned.", this);
                return;
            }

            _artMap.sprite = sprite;
        }

        private void RestartCoroutine(ref Coroutine runningCoroutine, IEnumerator routine)
        {
            if (runningCoroutine != null)
                StopCoroutine(runningCoroutine);

            runningCoroutine = StartCoroutine(routine);
        }

        private IEnumerator LoadSprite(string fileName, string directoryName, bool isMap)
        {
            if (!OnlineAssetCatalog.TryGetPath(directoryName, fileName, out var path))
            {
                Debug.LogWarning($"[OnlineMapView.LoadSprite] Invalid asset name '{fileName}'.", this);
                yield break;
            }

            using var request = UnityWebRequestTexture.GetTexture(new Uri(path).AbsoluteUri);
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"[OnlineMapView.LoadSprite] Failed to load '{fileName}': {request.error}.", this);
                yield break;
            }

            var texture = DownloadHandlerTexture.GetContent(request);
            var sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
            if (isMap)
                ApplyMapSprite(sprite);
            else
                ApplyArtSprite(sprite);

            Debug.Log($"[OnlineMapView.LoadSprite] Loaded '{fileName}'.", this);
        }

        private IEnumerator LoadMusic(string fileName)
        {
            if (_musicSource == null)
            {
                Debug.LogError("[OnlineMapView.LoadMusic] Music source is not assigned.", this);
                yield break;
            }

            if (!OnlineAssetCatalog.TryGetPath(OnlineAssetCatalog.MusicDirectory, fileName, out var path))
            {
                Debug.LogWarning($"[OnlineMapView.LoadMusic] Invalid track name '{fileName}'.", this);
                yield break;
            }

            using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.MPEG);
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"[OnlineMapView.LoadMusic] Failed to load '{fileName}': {request.error}.", this);
                yield break;
            }

            _musicSource.clip = DownloadHandlerAudioClip.GetContent(request);
            _musicSource.loop = false;
            _musicSource.Play();
            Debug.Log($"[OnlineMapView.LoadMusic] Playing '{fileName}'.", this);
            yield return null;
            while (_musicSource != null && _musicSource.isPlaying)
                yield return null;
            if (_isMaster && _musicSource != null && _musicSource.clip != null)
                _musicFinished.OnNext(Unit.Default);
        }
    }
}

