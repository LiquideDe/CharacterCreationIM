using System;
using System.Collections;
using System.IO;
using R3;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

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

        private readonly CompositeDisposable _subscriptions = new();
        private Coroutine _mapLoadCoroutine;
        private Coroutine _artLoadCoroutine;
        private Coroutine _musicLoadCoroutine;
        private string _requestedMapFileName;
        private string _requestedArtFileName;
        private string _requestedMusicFileName;

        private void Awake()
        {
            if (_sliderVolume == null)
            {
                Debug.LogError("[OnlineMapView.Awake] Volume slider is not assigned.", this);
                return;
            }

            _subscriptions.Add(_sliderVolume.OnValueChangedAsObservable().Subscribe(ApplyLocalMusicVolume));
        }

        private void OnDestroy()
        {
            _subscriptions.Dispose();
        }

        public void EnterSession(bool isMaster)
        {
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

        public void PlayMusic(string fileName)
        {
            if (string.Equals(_requestedMusicFileName, fileName, System.StringComparison.Ordinal))
                return;

            _requestedMusicFileName = fileName;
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
            _musicSource.Play();
            Debug.Log($"[OnlineMapView.LoadMusic] Playing '{fileName}'.", this);
        }
    }
}

