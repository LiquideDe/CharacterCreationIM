using System;
using System.Collections.Generic;

namespace OnlineIM
{
    [Serializable]
    public sealed class BattleSnapshot
    {
        public bool active;
        public int activeTokenId = -1;
        public List<BattleEntry> entries = new();
    }

    [Serializable]
    public sealed class BattleEntry
    {
        public int tokenId;
        public string name;
        public int initiative;
        public int order;
    }

    public readonly struct InitiativeChange
    {
        public int TokenId { get; }
        public int Delta { get; }
        public InitiativeChange(int tokenId, int delta) { TokenId = tokenId; Delta = delta; }
    }
}
