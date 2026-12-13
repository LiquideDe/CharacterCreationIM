namespace OnlineIM
{
    public readonly struct OnlineTokenAsset
    {
        public OnlineTokenAsset(string directoryName, string fileName)
        {
            DirectoryName = directoryName;
            FileName = fileName;
        }

        public string DirectoryName { get; }

        public string FileName { get; }
    }
}
