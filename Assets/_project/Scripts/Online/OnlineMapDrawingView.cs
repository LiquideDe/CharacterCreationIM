using System.Collections.Generic;
using R3;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OnlineIM
{
    public sealed class OnlineMapDrawingView : MonoBehaviour
    {
        [SerializeField] private Camera _boardCamera;
        [SerializeField] private Button _drawButton;
        [SerializeField] private Button _eraseButton;
        [SerializeField] private Button _navigateButton;
        [SerializeField] private Button _clearButton;
        [SerializeField] private Button _redButton;
        [SerializeField] private Button _greenButton;
        [SerializeField] private Button _cyanButton;
        [SerializeField] private Color _color = Color.red;
        [SerializeField, Range(0.0001f, 0.05f)] private float _width = 0.003f;
        [SerializeField] private int _sortingOrder = 1;

        private enum Tool { Navigate, Draw, Erase }
        private Tool _tool;
        private OnlineSessionState _session;
        private OnlineMapView _map;
        private MapDrawingSnapshot _snapshot = new();
        private readonly List<Vector2> _points = new();
        private readonly HashSet<string> _pendingErase = new();
        private readonly List<LineRenderer> _lines = new();
        private Material _material;
        private GameObject _root;
        private LineRenderer _preview;
        private bool _drawing;
        private bool _erasing;
        private string _strokeGroup;
        private string _strokeMap;
        private Bounds _lastBounds;
        private bool _hasBounds;
        public bool IsDrawingMode => _tool != Tool.Navigate;

        private void Awake()
        {
            if (_drawButton != null) _drawButton.OnClickAsObservable().Subscribe(_ => SetTool(Tool.Draw)).AddTo(this);
            if (_eraseButton != null) _eraseButton.OnClickAsObservable().Subscribe(_ => SetTool(Tool.Erase)).AddTo(this);
            if (_navigateButton != null) _navigateButton.OnClickAsObservable().Subscribe(_ => SetTool(Tool.Navigate)).AddTo(this);
            if (_clearButton != null) _clearButton.OnClickAsObservable().Subscribe(_ => _session?.RequestClearDrawing()).AddTo(this);
            if (_redButton != null) _redButton.OnClickAsObservable().Subscribe(_ => _color = Color.red).AddTo(this);
            if (_greenButton != null) _greenButton.OnClickAsObservable().Subscribe(_ => _color = Color.green).AddTo(this);
            if (_cyanButton != null) _cyanButton.OnClickAsObservable().Subscribe(_ => _color = Color.cyan).AddTo(this);
        }

        public void Initialize(OnlineSessionState session, OnlineMapView map)
        {
            _session = session;
            _map = map;
        }

        public void StopDrawing() => SetTool(Tool.Navigate);

        private void SetTool(Tool tool)
        {
            _tool = tool;
            if (tool != Tool.Navigate) _session?.PrepareDrawing();
            _drawing = false;
            _erasing = false;
            _points.Clear();
            DestroyPreview();
        }

        private void Update()
        {
            if (_map != null && _map.TryGetMapBounds(out var bounds) && (!_hasBounds || bounds != _lastBounds))
            {
                _lastBounds = bounds;
                _hasBounds = true;
                Rebuild();
            }
            if (_tool == Tool.Navigate || _session == null || !_session.IsClientInitialized || _boardCamera == null || _map == null) return;
            if (Input.GetMouseButtonDown(0) && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()) && TryGetPoint(out var point))
            {
                if (_tool == Tool.Draw) { _drawing = true; _strokeGroup = System.Guid.NewGuid().ToString("N"); _strokeMap = _session.DrawingMapName; _points.Clear(); _points.Add(point); UpdatePreview(); }
                else { _erasing = true; EraseAt(point); }
            }
            if (Input.GetMouseButton(0) && TryGetPoint(out var current))
            {
                if (_drawing && (_points[_points.Count - 1] - current).sqrMagnitude >= 0.000001f)
                {
                    _points.Add(current);
                    if (_points.Count >= 128) { SubmitStroke(); _points.Add(current); }
                    UpdatePreview();
                }
                if (_erasing) EraseAt(current);
            }
            if (Input.GetMouseButtonUp(0))
            {
                if (_drawing) SubmitStroke();
                _drawing = false;
                _erasing = false;
                DestroyPreview();
            }
        }

        private bool TryGetPoint(out Vector2 point)
        {
            point = default;
            if (!_map.TryGetMapBounds(out var bounds) || bounds.size.x <= 0 || bounds.size.y <= 0) return false;
            var screen = Input.mousePosition;
            screen.z = bounds.center.z - _boardCamera.transform.position.z;
            var world = _boardCamera.ScreenToWorldPoint(screen);
            if (world.x < bounds.min.x || world.x > bounds.max.x || world.y < bounds.min.y || world.y > bounds.max.y) return false;
            point = new Vector2((world.x - bounds.min.x) / bounds.size.x, (world.y - bounds.min.y) / bounds.size.y);
            return true;
        }

        private void SubmitStroke()
        {
            if (_points.Count == 0) return;
            if (_points.Count == 1)
            {
                var point = _points[0];
                point.x += point.x < 0.99999f ? 0.00001f : -0.00001f;
                _points.Add(point);
            }
            _session.RequestDrawingStroke(new MapDrawingStroke { id = _strokeGroup, color = _color, width = _width, points = new List<Vector2>(_points) }, _strokeMap);
            _points.Clear();
        }

        public void Show(MapDrawingSnapshot snapshot)
        {
            _snapshot = snapshot ?? new MapDrawingSnapshot();
            _pendingErase.Clear();
            Rebuild();
        }

        private void Rebuild()
        {
            foreach (var line in _lines) if (line != null) Destroy(line.gameObject);
            _lines.Clear();
            if (_map == null || !_map.TryGetMapBounds(out var bounds) || _snapshot.strokes == null) return;
            foreach (var stroke in _snapshot.strokes)
            {
                if (stroke?.points == null || stroke.points.Count < 2) continue;
                var line = CreateLine();
                if (line == null) return;
                SetLine(line, stroke.points, stroke.color, stroke.width, bounds);
                _lines.Add(line);
            }
        }

        private void UpdatePreview()
        {
            if (!_map.TryGetMapBounds(out var bounds)) return;
            if (_preview == null) _preview = CreateLine();
            if (_preview != null) SetLine(_preview, _points, _color, _width, bounds);
        }

        private LineRenderer CreateLine()
        {
            if (_root == null) _root = new GameObject("Map drawings");
            if (_material == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader == null) { Debug.LogError("[OnlineMapDrawingView] Sprites/Default shader was not found.", this); return null; }
                _material = new Material(shader);
            }
            var go = new GameObject("Drawing stroke");
            go.transform.SetParent(_root.transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = _material;
            line.useWorldSpace = true;
            line.sortingOrder = _sortingOrder;
            line.numCapVertices = 4;
            line.numCornerVertices = 2;
            return line;
        }

        private static void SetLine(LineRenderer line, List<Vector2> points, Color color, float width, Bounds bounds)
        {
            line.startColor = line.endColor = color;
            line.startWidth = line.endWidth = bounds.size.x * width;
            line.positionCount = points.Count;
            for (var i = 0; i < points.Count; i++) line.SetPosition(i, ToWorld(points[i], bounds));
        }

        private static Vector3 ToWorld(Vector2 point, Bounds bounds) =>
            new(bounds.min.x + point.x * bounds.size.x, bounds.min.y + point.y * bounds.size.y, bounds.center.z);

        private void EraseAt(Vector2 point)
        {
            if (_snapshot.strokes == null || !_map.TryGetMapBounds(out var bounds)) return;
            var world = (Vector2)ToWorld(point, bounds);
            var radius = _boardCamera.orthographicSize * 0.025f;
            foreach (var stroke in _snapshot.strokes)
            {
                if (stroke?.points == null || string.IsNullOrEmpty(stroke.id) || _pendingErase.Contains(stroke.id) || !_session.CanEraseDrawing(stroke)) continue;
                for (var i = 1; i < stroke.points.Count; i++)
                {
                    var a = (Vector2)ToWorld(stroke.points[i - 1], bounds);
                    var b = (Vector2)ToWorld(stroke.points[i], bounds);
                    var delta = b - a;
                    var fraction = delta.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(world - a, delta) / delta.sqrMagnitude) : 0;
                    var limit = radius + stroke.width * bounds.size.x * 0.5f;
                    if ((world - (a + fraction * delta)).sqrMagnitude > limit * limit) continue;
                    _pendingErase.Add(stroke.id);
                    _session.RequestEraseDrawing(stroke.id);
                    break;
                }
            }
        }

        private void DestroyPreview()
        {
            if (_preview != null) Destroy(_preview.gameObject);
            _preview = null;
        }

        private void OnDestroy()
        {
            if (_root != null) Destroy(_root);
            if (_material != null) Destroy(_material);
        }
    }
}
