namespace clipper.Models
{
    public sealed record AppReaction
    {
        public string Name { get; init; } = "";

        // Имя процесса без .exe
        // Например: devenv, Unity, qbittorrent
        public string[] ProcessNames { get; init; } = Array.Empty<string>();

        // Дополнительные слова в заголовке окна
        public string[] TitleKeywords { get; init; } = Array.Empty<string>();

        // Дополнительные слова в полном пути процесса
        // Особенно полезно для Tor Browser
        public string[] PathKeywords { get; init; } = Array.Empty<string>();

        public string[] Phrases { get; init; } = Array.Empty<string>();

        public double Probability { get; init; } = 0.35;
    }
}
