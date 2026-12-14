using System;
using System.Collections.Generic;

namespace OnlineIM
{
    [Serializable]
    public sealed class CombatSnapshot
    {
        public int wounds;
        public int maximumWounds;
        public int armor;
        public int baseArmor;
        public int coverSettingsVersion;
        public int coverValue;
        public bool coverEnabled;
        public int additionalSuccesses;
        public int warp;
        public int maximumWarp;
        public List<CombatAmmoSnapshot> ammo = new();
    }

    [Serializable]
    public sealed class CombatAmmoSnapshot
    {
        public string name;
        public int current;
        public int capacity;
        public int reserve;
    }
}
