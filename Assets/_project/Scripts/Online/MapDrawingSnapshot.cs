using System;
using System.Collections.Generic;
using UnityEngine;

namespace OnlineIM
{
    [Serializable]
    public sealed class MapDrawingSnapshot
    {
        public string map;
        public List<MapDrawingStroke> strokes = new();
    }

    [Serializable]
    public sealed class MapDrawingStroke
    {
        public string id;
        public string author;
        public Color color;
        public float width;
        public List<Vector2> points = new();
    }
}
