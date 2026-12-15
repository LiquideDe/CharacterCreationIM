using System;
using System.Collections.Generic;
using UnityEngine;

namespace OnlineIM
{
    [CreateAssetMenu(menuName = "Online IM/Condition Icons", fileName = "ConditionIcons")]
    public sealed class ConditionIconCatalog : ScriptableObject
    {
        [Serializable]
        private sealed class Entry
        {
            public string id;
            public Sprite icon;
            public Sprite seriousIcon;
        }

        [SerializeField] private List<Entry> _icons = new();

        public Sprite Find(string id, int severity)
        {
            foreach (var entry in _icons)
                if (entry != null && entry.id == id)
                {
                    var definition = ConditionCatalog.Find(id);
                    return definition != null && definition.hasSeverityLevels && severity >= 2 ? entry.seriousIcon : entry.icon;
                }
            return null;
        }
    }
}
