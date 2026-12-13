using System.Runtime.InteropServices;

namespace clipper.Services
{
    public static class IdleTime
    {
        public static TimeSpan Read()
        {
            LASTINPUTINFO info = new()
            {
                cbSize =
                    (uint)Marshal.SizeOf<LASTINPUTINFO>()
            };

            if (!GetLastInputInfo(ref info))
                return TimeSpan.Zero;

            uint idleMilliseconds =
                unchecked(
                    (uint)Environment.TickCount -
                    info.dwTime
                );

            return TimeSpan.FromMilliseconds(
                idleMilliseconds
            );
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(
            ref LASTINPUTINFO plii
        );
    }
}
