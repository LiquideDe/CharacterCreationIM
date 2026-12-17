using System;
using System.Collections.Generic;

namespace OnlineIM
{
    [Serializable]
    public sealed class SessionLogSnapshot
    {
        public List<SessionLogEntry> entries = new();
    }

    [Serializable]
    public sealed class SessionLogEntry
    {
        public string message;
        public bool alternate;
    }
}
