using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Mira.Desktop.Audio;

internal enum InputKind { Discord, SystemAudio, Microphone }

internal sealed record AudioInput(InputKind Kind, int? ProcessId = null)
{
    public static AudioInput System() => new(InputKind.SystemAudio);

    public static AudioInput Discord()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
            throw new InvalidOperationException("التقاط صوت ديسكورد مباشرة محتاج إصدار أحدث من ويندوز.");

        var processes = Snapshot();
        foreach (var name in new[] { "Discord.exe", "DiscordPTB.exe", "DiscordCanary.exe" })
        {
            var matching = processes.Where(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matching.Length == 0) continue;
            var identifiers = matching.Select(x => x.Id).ToHashSet();
            var root = matching.FirstOrDefault(x => !identifiers.Contains(x.ParentId)) ?? matching[0];
            return new AudioInput(InputKind.Discord, root.Id);
        }
        throw new InvalidOperationException("افتحي تطبيق ديسكورد على الكمبيوتر وجرّبي تبدأي الكتابة تاني.");
    }

    private static List<ProcessInfo> Snapshot()
    {
        const uint snapProcesses = 2;
        var handle = CreateToolhelp32Snapshot(snapProcesses, 0);
        if (handle == new nint(-1)) throw new Win32Exception();
        try
        {
            var processes = new List<ProcessInfo>();
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>(), FileName = "" };
            if (!Process32First(handle, ref entry)) throw new Win32Exception();
            do
            {
                processes.Add(new ProcessInfo((int)entry.ProcessId, (int)entry.ParentProcessId, entry.FileName));
            } while (Process32Next(handle, ref entry));
            return processes;
        }
        finally { CloseHandle(handle); }
    }

    private sealed record ProcessInfo(int Id, int ParentId, string Name);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, ProcessId;
        public nuint DefaultHeapId;
        public uint ModuleId, ThreadCount, ParentProcessId;
        public int BasePriority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string FileName;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", EntryPoint = "Process32FirstW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32First(nint snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", EntryPoint = "Process32NextW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32Next(nint snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);
}
