using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using CharacterCreation.Vtt.Networking;

namespace OnlineIM
{
    public sealed partial class OnlineSessionState
    {
        private const int MaxDrawingStrokes = 128;
        private const int MaxStrokePoints = 128;
        private const int MaxDrawingJsonLength = 120000;
        [SerializeField] private OnlineMapDrawingView _drawingView;
        private readonly SyncVar<string> _drawingSnapshot = new();
        private MapDrawingSnapshot _serverDrawing = new();

        public bool IsDrawingMode => _drawingView != null && _drawingView.IsDrawingMode;
        public string DrawingMapName => _mapFileName.Value;
        public void PrepareDrawing() => CancelAttackSelection();

        public bool CanEraseDrawing(MapDrawingStroke stroke)
        {
            if (stroke == null || !IsClientInitialized) return false;
            if (IsServerInitialized) return true;
            var author = NetworkSandboxLocalPlayerProfile.TryGet(out var name, out _)
                ? "player:" + NormalizePlayerName(name) : "client:" + ClientManager.Connection.ClientId;
            return string.Equals(stroke.author, author, StringComparison.OrdinalIgnoreCase);
        }

        private void InitializeDrawing()
        {
            _drawingSnapshot.OnChange += (_, next, asServer) => { if (!asServer) ApplyDrawing(next); };
            if (_drawingView != null) _drawingView.Initialize(this, _mapView);
        }

        private void ApplyDrawing(string json)
        {
            if (_drawingView == null) return;
            _drawingView.Show(string.IsNullOrEmpty(json) ? new MapDrawingSnapshot() : JsonUtility.FromJson<MapDrawingSnapshot>(json));
        }

        private void PublishDrawing()
        {
            _drawingSnapshot.Value = JsonUtility.ToJson(_serverDrawing);
            if (IsClientInitialized) ApplyDrawing(_drawingSnapshot.Value);
        }

        public void RequestDrawingStroke(MapDrawingStroke stroke, string map)
        {
            if (!IsClientInitialized || stroke == null) return;
            AddDrawingStrokeServerRpc(map, JsonUtility.ToJson(stroke));
        }

        [ServerRpc(RequireOwnership = false)]
        private void AddDrawingStrokeServerRpc(string map, string json, NetworkConnection sender = null)
        {
            if (sender == null || !sender.IsValid || string.IsNullOrEmpty(json) || json.Length > 12000 ||
                string.IsNullOrWhiteSpace(map) || map == EmptyAsset || map != _mapFileName.Value) return;
            if (_serverDrawing.strokes.Count >= MaxDrawingStrokes)
            {
                DrawingErrorTargetRpc(sender, "Достигнут предел рисунков на карте. Сотрите ненужные линии.");
                return;
            }
            MapDrawingStroke stroke;
            try { stroke = JsonUtility.FromJson<MapDrawingStroke>(json); }
            catch (Exception) { return; }
            if (stroke?.points == null || stroke.points.Count < 2 || stroke.points.Count > MaxStrokePoints ||
                float.IsNaN(stroke.width) || float.IsInfinity(stroke.width) || stroke.width < 0.0001f || stroke.width > 0.05f ||
                !IsValidColor(stroke.color)) return;
            foreach (var point in stroke.points)
                if (float.IsNaN(point.x) || float.IsNaN(point.y) || point.x < 0 || point.x > 1 || point.y < 0 || point.y > 1) return;
            if (!Guid.TryParseExact(stroke.id, "N", out _)) return;
            stroke.author = DrawingAuthor(sender);
            if (string.IsNullOrEmpty(stroke.author))
            {
                DrawingErrorTargetRpc(sender, "Дождитесь подключения профиля игрока и попробуйте снова.");
                return;
            }
            stroke.id = $"{stroke.author}:{stroke.id}";
            _serverDrawing.map = map;
            _serverDrawing.strokes.Add(stroke);
            if (JsonUtility.ToJson(_serverDrawing).Length > MaxDrawingJsonLength)
            {
                _serverDrawing.strokes.RemoveAt(_serverDrawing.strokes.Count - 1);
                DrawingErrorTargetRpc(sender, "Достигнут предел размера рисунков на карте. Сотрите ненужные линии.");
                return;
            }
            PublishDrawing();
        }

        private static bool IsValidColor(Color color) =>
            IsColorComponent(color.r) && IsColorComponent(color.g) && IsColorComponent(color.b) && IsColorComponent(color.a);

        private static bool IsColorComponent(float value) => !float.IsNaN(value) && value >= 0f && value <= 1f;

        public void RequestEraseDrawing(string id)
        {
            if (IsClientInitialized && !string.IsNullOrEmpty(id)) EraseDrawingServerRpc(id);
        }

        [ServerRpc(RequireOwnership = false)]
        private void EraseDrawingServerRpc(string id, NetworkConnection sender = null)
        {
            if (sender == null || !sender.IsValid || string.IsNullOrEmpty(id)) return;
            var author = DrawingAuthor(sender);
            if (_serverDrawing.strokes.RemoveAll(stroke => stroke != null && stroke.id == id && (sender.IsHost || (!string.IsNullOrEmpty(author) && string.Equals(stroke.author, author, StringComparison.OrdinalIgnoreCase)))) > 0)
                PublishDrawing();
        }

        public void RequestClearDrawing()
        {
            if (IsClientInitialized) ClearDrawingServerRpc();
        }

        [ServerRpc(RequireOwnership = false)]
        private void ClearDrawingServerRpc(NetworkConnection sender = null)
        {
            if (sender == null || !sender.IsValid) return;
            var author = DrawingAuthor(sender);
            var removed = sender.IsHost ? _serverDrawing.strokes.Count : string.IsNullOrEmpty(author) ? 0 :
                _serverDrawing.strokes.RemoveAll(stroke => stroke != null && string.Equals(stroke.author, author, StringComparison.OrdinalIgnoreCase));
            if (sender.IsHost) _serverDrawing.strokes.Clear();
            if (removed > 0) PublishDrawing();
        }

        private string DrawingAuthor(NetworkConnection sender) => sender.IsHost ? "master" :
            _playerNamesByClientId.TryGetValue(sender.ClientId, out var name) ? "player:" + name : null;

        [TargetRpc]
        private void DrawingErrorTargetRpc(NetworkConnection connection, string message)
        {
            Debug.LogWarning($"[OnlineMapDrawing] {message}", this);
            if (_playerUIView != null) _playerUIView.ShowInfo(message);
        }

        private void ResetDrawingForMap(string map)
        {
            _serverDrawing = new MapDrawingSnapshot { map = map };
            PublishDrawing();
        }
    }
}
