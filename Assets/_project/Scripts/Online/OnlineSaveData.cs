using System;
using System.Collections.Generic;
using UnityEngine;

namespace OnlineIM
{
    [Serializable]
    public sealed class OnlineSaveData
    {
        public int version = 1;
        public string name;
        public string map;
        public string art;
        public bool artVisible;
        public List<OnlineSavedToken> tokens = new();
        public bool battleActive;
        public int activeTokenIndex = -1;
        public List<string> playlist = new();
        public int playlistIndex;
    }

    [Serializable]
    public sealed class OnlineSavedToken
    {
        public string directory;
        public string fileName;
        public string playerName;
        public int npcNumber;
        public bool isDead;
        public Vector3 position;
        public int initiative;
        public int order;
        public CombatSnapshot combat;
        public int baseArmor;
        public int coverArmor;
    }

    [Serializable]
    internal sealed class OnlineSaveCollection
    {
        public List<OnlineSaveData> saves = new();
    }
}
