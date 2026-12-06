using System;
using System.Collections;
using System.IO;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using UnityEngine.Networking;

namespace OnlineIM
{
    public sealed class PlayingToken : NetworkBehaviour
    {
        [SerializeField] private SpriteRenderer _spriteRenderer;
        [SerializeField, Min(0.1f)] private float _diameterWorldUnits = 1.25f;

        private readonly SyncVar<string> _assetFileName = new();
        private readonly SyncVar<Vector3> _position = new();
        private CircleCollider2D _selectionCollider;
        private Coroutine _spriteLoadCoroutine;
        private string _requestedAssetFileName;

        private void Awake()
        {
            _selectionCollider = GetComponent<CircleCollider2D>();
            if (_selectionCollider == null)
            {
                _selectionCollider = gameObject.AddComponent<CircleCollider2D>();
                Debug.Log("[FIX:PlayingToken.Awake] Added CircleCollider2D for token selection.", this);
            }

            ConfigureSelectionCollider();
            _assetFileName.OnChange += HandleAssetChanged;
            _position.OnChange += (_, next, _) => transform.position = next;
        }

        public override void OnStartClient()
        {
            transform.position = _position.Value;
            if (!string.IsNullOrWhiteSpace(_assetFileName.Value))
                RequestSpriteLoad(_assetFileName.Value);
        }

        public void InitializeOnServer(string assetFileName, Vector3 position)
        {
            _assetFileName.Value = assetFileName;
            _position.Value = position;
            transform.position = position;
            Debug.Log($"[PlayingToken.InitializeOnServer] Created token with '{assetFileName}'.", this);
        }

        private void OnMouseDrag()
        {
            var boardCamera = Camera.main;
            if (!IsClientInitialized || boardCamera == null)
                return;

            var screenPosition = Input.mousePosition;
            screenPosition.z = -boardCamera.transform.position.z;
            var targetPosition = boardCamera.ScreenToWorldPoint(screenPosition);
            targetPosition.z = transform.position.z;
            RequestMoveServerRpc(targetPosition);
        }

        [ServerRpc(RequireOwnership = false)]
        private void RequestMoveServerRpc(Vector3 targetPosition)
        {
            _position.Value = targetPosition;
        }

        private void HandleAssetChanged(string _, string next, bool __)
        {
            if (!string.IsNullOrWhiteSpace(next))
                RequestSpriteLoad(next);
        }

        private void RequestSpriteLoad(string fileName)
        {
            if (string.Equals(_requestedAssetFileName, fileName, StringComparison.Ordinal))
                return;

            _requestedAssetFileName = fileName;
            if (_spriteLoadCoroutine != null)
                StopCoroutine(_spriteLoadCoroutine);

            _spriteLoadCoroutine = StartCoroutine(LoadSprite(fileName));
        }

        private IEnumerator LoadSprite(string fileName)
        {
            if (_spriteRenderer == null)
            {
                Debug.LogError("[PlayingToken.LoadSprite] Sprite renderer is not assigned.", this);
                yield break;
            }

            if (!OnlineAssetCatalog.TryGetPath(OnlineAssetCatalog.TokensDirectory, fileName, out var path))
            {
                Debug.LogWarning($"[PlayingToken.LoadSprite] Invalid token asset '{fileName}'.", this);
                yield break;
            }

            using var request = UnityWebRequestTexture.GetTexture(new Uri(path).AbsoluteUri);
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"[PlayingToken.LoadSprite] Failed to load '{fileName}': {request.error}.", this);
                yield break;
            }

            var texture = DownloadHandlerTexture.GetContent(request);
            var pixelsPerUnit = Mathf.Max(texture.width, texture.height) / _diameterWorldUnits;
            _spriteRenderer.sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                pixelsPerUnit);
            ConfigureSelectionCollider();
            Debug.Log($"[PlayingToken.LoadSprite] Loaded '{fileName}'.", this);
        }

        private void ConfigureSelectionCollider()
        {
            if (_selectionCollider == null)
                return;

            _selectionCollider.offset = Vector2.zero;
            _selectionCollider.radius = _diameterWorldUnits * 0.5f;
        }
    }
}

