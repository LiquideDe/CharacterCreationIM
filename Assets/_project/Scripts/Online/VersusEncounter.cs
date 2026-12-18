using System;

namespace OnlineIM
{
    [Serializable]
    public sealed class VersusSide
    {
        public int tokenId;
        public string name;
        public bool npc;
        public int target;
        public int roll;
        public int advantage;
        public int modifier;
        public int successes;
        public int damageBonus;
        public bool fateUsed;
        public int fatePoints;
        public bool reactionAvailable;
    }

    [Serializable]
    public sealed class VersusEncounter
    {
        public string id;
        public string weapon;
        public string defenseWeapon;
        public int fireMode;
        public int ammoCost;
        public bool ranged;
        public int defense;
        public VersusSide attacker = new();
        public VersusSide defender = new();
        public string result;
        public bool ready;
    }
}
