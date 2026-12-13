namespace clipper.Services
{
    public class ActiveWindowInfo
    {
        public string Title { get; init; } = "";
        public string ProcessName { get; init; } = "";
        public string ProcessPath { get; init; } = "";
        public int ProcessId { get; init; }
    }
}
