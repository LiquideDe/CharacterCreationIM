namespace CharacterCreation.Vtt.Networking
{
    public static class NetworkSandboxLocalPlayerProfile
    {
        private static string _playerName;
        private static string[] _tokenFileNames;

        public static void Configure(string playerName, string[] tokenFileNames)
        {
            _playerName = playerName;
            _tokenFileNames = tokenFileNames ?? System.Array.Empty<string>();
        }

        public static bool TryGet(out string playerName, out string[] tokenFileNames)
        {
            playerName = _playerName;
            tokenFileNames = _tokenFileNames;
            return !string.IsNullOrWhiteSpace(playerName) && tokenFileNames != null && tokenFileNames.Length > 0;
        }
    }
}
