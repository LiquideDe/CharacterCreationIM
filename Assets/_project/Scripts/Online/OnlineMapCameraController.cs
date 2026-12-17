using UnityEngine;
using UnityEngine.EventSystems;

namespace OnlineIM
{
    public sealed class OnlineMapCameraController : MonoBehaviour
    {
        [SerializeField] private Camera _boardCamera;
        [SerializeField] private OnlineMapView _mapView;
        [SerializeField] private float _minimumZoom = 1f;
        [SerializeField] private float _maximumZoom = 50f;
        [SerializeField, Min(0.01f)] private float _zoomStep = 0.35f;
        [SerializeField, Min(0.01f)] private float _zoomSmoothTime = 0.18f;
        [SerializeField] private float _panSpeed = 1f;
        [SerializeField, Min(0.01f)] private float _keyboardPanSpeed = 6f;

        private Vector3 _lastMousePosition;
        private bool _isPanning;
        private float _targetZoom;
        private float _zoomVelocity;

        private void Awake()
        {
            if (_boardCamera == null)
                Debug.LogError("[OnlineMapCameraController.Awake] Board camera is not assigned.", this);
            if (_mapView == null)
                Debug.LogError("[OnlineMapCameraController.Awake] Map view is not assigned.", this);

            if (_boardCamera != null)
                _targetZoom = _boardCamera.orthographicSize;
        }

        private void Update()
        {
            if (_boardCamera == null || _mapView == null)
                return;

            UpdateZoom();
            UpdatePan();
            UpdateKeyboardPan();
            ClampCameraToMap();
        }

        public void FocusOn(Vector3 target)
        {
            if (_boardCamera == null) return;
            var position = _boardCamera.transform.position;
            position.x = target.x;
            position.y = target.y;
            _boardCamera.transform.position = position;
            ClampCameraToMap();
        }

        private void UpdateZoom()
        {
            var scroll = Input.mouseScrollDelta.y;
            if (!Mathf.Approximately(scroll, 0f) &&
                (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
            {
                _targetZoom = Mathf.Clamp(
                    _targetZoom - scroll * _zoomStep,
                    _minimumZoom,
                    _maximumZoom);
            }

            _boardCamera.orthographicSize = Mathf.SmoothDamp(
                _boardCamera.orthographicSize,
                _targetZoom,
                ref _zoomVelocity,
                _zoomSmoothTime);
        }

        private void UpdatePan()
        {
            if (Input.GetMouseButtonDown(0) && CanStartMapPan())
            {
                _isPanning = true;
                _lastMousePosition = Input.mousePosition;
            }

            if (Input.GetMouseButtonUp(0))
                _isPanning = false;

            if (!_isPanning)
                return;

            var currentMousePosition = Input.mousePosition;
            var screenDelta = currentMousePosition - _lastMousePosition;
            var worldDelta = _boardCamera.ScreenToWorldPoint(Vector3.zero) - _boardCamera.ScreenToWorldPoint(screenDelta);
            _boardCamera.transform.position += worldDelta * _panSpeed;
            _lastMousePosition = currentMousePosition;
        }

        private void UpdateKeyboardPan()
        {
            var direction = new Vector2(
                Input.GetAxisRaw("Horizontal"),
                Input.GetAxisRaw("Vertical"));
            if (direction.sqrMagnitude <= 0f)
                return;

            var distance = _keyboardPanSpeed * _boardCamera.orthographicSize * Time.deltaTime;
            _boardCamera.transform.position += (Vector3)direction.normalized * distance;
        }

        private bool CanStartMapPan()
        {
            var session = FindFirstObjectByType<OnlineSessionState>();
            if (session != null && session.IsDrawingMode) return false;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return false;

            var worldPosition = _boardCamera.ScreenToWorldPoint(Input.mousePosition);
            var hit = Physics2D.OverlapPoint(worldPosition);
            return hit == null || hit.GetComponentInParent<PlayingToken>() == null;
        }

        private void ClampCameraToMap()
        {
            if (!_mapView.TryGetMapBounds(out var bounds))
                return;

            var maximumFitZoom = Mathf.Min(bounds.extents.y, bounds.extents.x / _boardCamera.aspect);
            if (maximumFitZoom <= 0f)
                return;

            var minimumZoom = Mathf.Min(_minimumZoom, maximumFitZoom);
            _targetZoom = Mathf.Clamp(_targetZoom, minimumZoom, maximumFitZoom);
            _boardCamera.orthographicSize = Mathf.Clamp(_boardCamera.orthographicSize, minimumZoom, maximumFitZoom);

            var halfHeight = _boardCamera.orthographicSize;
            var halfWidth = halfHeight * _boardCamera.aspect;
            var position = _boardCamera.transform.position;
            position.x = ClampAxis(position.x, bounds.min.x, bounds.max.x, halfWidth);
            position.y = ClampAxis(position.y, bounds.min.y, bounds.max.y, halfHeight);
            _boardCamera.transform.position = position;
        }

        private static float ClampAxis(float value, float minimum, float maximum, float halfViewportSize)
        {
            var center = (minimum + maximum) * 0.5f;
            if (maximum - minimum <= halfViewportSize * 2f)
                return center;

            return Mathf.Clamp(value, minimum + halfViewportSize, maximum - halfViewportSize);
        }
    }
}
