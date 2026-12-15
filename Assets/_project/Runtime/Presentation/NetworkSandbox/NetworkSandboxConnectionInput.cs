namespace CharacterCreation.Vtt.Presentation.NetworkSandbox
{
    public readonly struct NetworkSandboxConnectionInput
    {
        public NetworkSandboxConnectionInput(string host, string port, string playerName, string[] tokenFileNames)
        {
            Host = host;
            Port = port;
            PlayerName = playerName;
            TokenFileNames = tokenFileNames ?? System.Array.Empty<string>();
        }

        public string Host { get; }

        public string Port { get; }

        public string PlayerName { get; }

        public string[] TokenFileNames { get; }
    }
}
