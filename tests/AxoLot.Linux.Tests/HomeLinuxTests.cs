using System.Text.Json;
using AxoLot.Core;
using AxoLot.Home;
using AxoLot.Linux;
using AxoLot.UI;
using Xunit;

namespace AxoLot.Linux.Tests;

/// <summary>Accueil et chronologie Linux, sur des extraits de journaux et une racine factice.</summary>
public sealed class HomeLinuxTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("axolot-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Write(string relative, string content)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    [Fact]
    public void Historique_apt()
    {
        var events = LinuxEvents.AptHistory("""

            Start-Date: 2026-12-18  20:59:24
            Commandline: apt-get install -y vlc
            Install: libvlc5:amd64 (3.0.20-3build6, automatic), vlc:amd64 (3.0.20-3build6)
            Upgrade: linux-image-generic:amd64 (6.8.0-50.51, 6.8.0-51.52), a:amd64 (1, 2), b:amd64 (1, 2), c:amd64 (1, 2), d:amd64 (1, 2)
            Remove: nano:amd64 (7.2-2)
            End-Date: 2026-12-18  20:59:30

            Start-Date: 2026-12-19  08:00:00
            Upgrade: curl:amd64 (8.5.0-2ubuntu10.5, 8.5.0-2ubuntu10.6)
            Error: Sub-process /usr/bin/dpkg returned an error code (1)
            End-Date: 2026-12-19  08:00:02

            """).ToList();
        Assert.Equal([(EventKind.Program, "vlc", "3.0.20-3build6"), (EventKind.Driver, "linux-image-generic", "6.8.0-50.51 > 6.8.0-51.52"), (EventKind.ProgramUpdated, "a, b, c +1", ""),
            (EventKind.ProgramRemoved, "nano", "7.2-2"), (EventKind.ProgramUpdated, "curl", "8.5.0-2ubuntu10.5 > 8.5.0-2ubuntu10.6"),
            (EventKind.UpdateFailed, "apt", "Sub-process /usr/bin/dpkg returned an error code (1)")], events.Select(e => (e.Kind, e.Title, e.Detail)));
        Assert.Equal(new DateTime(2026, 12, 18, 20, 59, 24), events[0].Time.LocalDateTime);
        Assert.Equal("a b c d", events[2].Subject);
    }

    [Fact]
    public void Historique_dnf()
    {
        using var json = JsonDocument.Parse("""
            [{"id":3,"start_time":1766000000,"status":"Ok","packages":[
              {"nevra":"curl-0:8.18.0-4.fc44.x86_64","action":"Upgrade","reason":"User"},{"nevra":"curl-0:8.17.0-1.fc44.x86_64","action":"Replaced","reason":"User"},
              {"nevra":"vim-enhanced-2:9.1-1.fc44.x86_64","action":"Install","reason":"User"},{"nevra":"gpm-libs-0:1.20-1.fc44.x86_64","action":"Install","reason":"Dependency"},
              {"nevra":"kernel-core-0:6.17-1.fc44.x86_64","action":"Install","reason":"Dependency"}]},
             {"id":4,"start_time":1766000100,"status":"Error","packages":[]}]
            """);
        Assert.Equal([(EventKind.ProgramUpdated, "curl", "8.17.0-1.fc44 > 8.18.0-4.fc44"), (EventKind.Program, "vim-enhanced", "2:9.1-1.fc44"), (EventKind.Driver, "kernel-core", "6.17-1.fc44"),
            (EventKind.UpdateFailed, "dnf", "")], LinuxEvents.DnfHistory(json.RootElement).Select(e => (e.Kind, e.Title, e.Detail)));
    }

    private static string Line(long seconds, string boot, string fields) => $$"""{"__REALTIME_TIMESTAMP":"{{seconds}}000000","_BOOT_ID":"{{boot}}",{{fields}}}""";

    [Fact]
    public void Coupure_sans_arret_normal()
    {
        static DateTimeOffset T(long s) => DateTimeOffset.FromUnixTimeSeconds(s);
        var marks = LinuxEvents.Lines(string.Join('\n',
            Line(190, "propre", "\"MESSAGE_ID\":\"39f53479d3a045ac8e11786248231fbf\""),
            Line(340, "veille", "\"MESSAGE_ID\":\"6bbd95ee977941e497c48be27c254128\""),
            Line(410, "coupe", "\"MESSAGE_ID\":\"6bbd95ee977941e497c48be27c254128\""),
            Line(420, "coupe", "\"MESSAGE_ID\":\"8811e6df2a8e40f58a94cea26f8ebf14\"")));
        LinuxEvents.Boot[] boots = [new("courant", T(500), T(600)), new("ancien", T(10), T(50)), new("propre", T(100), T(200)), new("veille", T(300), T(350)), new("coupe", T(400), T(450))];
        var crashes = LinuxEvents.Crashes(boots, marks, T(60)).ToList();
        Assert.Equal([("veille", true, T(400)), ("coupe", false, T(500))], crashes.Select(c => (c.Key, c.Crash!.Asleep, c.Crash.BootedAt)));
    }

    [Fact]
    public void Messages_du_journal_et_du_noyau()
    {
        var marks = LinuxEvents.Lines(string.Join('\n',
            Line(1000, "b", "\"MESSAGE_ID\":\"b07a249cd024414a82dd00cd181378ff\",\"_PID\":\"1\",\"KERNEL_USEC\":\"2000000\",\"USERSPACE_USEC\":\"3500000\""),
            Line(1005, "b", "\"MESSAGE_ID\":\"b07a249cd024414a82dd00cd181378ff\",\"_PID\":\"900\",\"USERSPACE_USEC\":\"100\""),
            Line(2000, "b", "\"MESSAGE_ID\":\"fc2e22bc6ee647b6b90729ab34a250b1\",\"COREDUMP_COMM\":\"vlc\",\"COREDUMP_EXE\":\"/usr/bin/vlc\",\"COREDUMP_SIGNAL_NAME\":\"SIGSEGV\"")));
        string[] kernel =
        [
            "vlc[12]: segfault at 0 ip 0000 sp 0000 error 4 in libvlc.so", // déjà raconté par systemd-coredump
            "Web Content[44]: segfault at 10 ip 0000 sp 0000 error 4 in libxul.so",
            "Out of memory: Killed process 77 (java) total-vm:1kB, anon-rss:1kB",
            "NVRM: Xid (PCI:0000:01:00): 79, pid=1, GPU has fallen off the bus.",
            "i915 0000:00:02.0: [drm] GPU HANG: ecode 12:1:85dffffb",
            "I/O error, dev sda, sector 2048 op 0x0:(READ) flags 0x0 phys_seg 1 prio class 2",
            "blk_update_request: I/O error, dev sda, sector 4096",
            "EXT4-fs error (device dm-0): ext4_lookup:1855: inode #2",
            "nvme nvme0: I/O tag 3 QID 1 timeout, aborting",
            "pcieport 0000:00:1c.0: PCIe Bus Error: severity=Corrected, type=Physical Layer",
            "mce: [Hardware Error]: Machine check events logged",
        ];
        var lines = LinuxEvents.Lines(string.Join('\n', kernel.Select((m, i) => Line(2001 + i, "b", $"\"MESSAGE\":{JsonSerializer.Serialize(m)}")).Append(Line(2100, "b", "\"MESSAGE\":[1,2]"))));
        var events = LinuxEvents.Messages(marks, lines);
        Assert.Equal(5500, Assert.Single(events, e => e.Kind == EventKind.Boot).Value);
        Assert.Equal([("vlc", "SIGSEGV"), ("Web Content", "SIGSEGV"), ("java", "OOM")], events.Where(e => e.Kind == EventKind.AppCrash).Select(e => (e.Title, e.Subject!)));
        Assert.Equal(["NVIDIA", "i915"], events.Where(e => e.Kind == EventKind.Display).Select(e => e.Title));
        Assert.Equal([("sda", 2.0), ("dm-0", 1.0), ("nvme0", 1.0)], events.Where(e => e.Kind == EventKind.Disk).Select(e => (e.Title, e.Value!.Value)));
        Assert.Equal([("0000:00:1c.0", "corrected"), ("MCE", "error")], events.Where(e => e.Kind == EventKind.Hardware).Select(e => (e.Title, e.Detail)));
    }

    [Fact]
    public void Disques_batterie_et_support_sur_une_racine_factice()
    {
        Write("proc/mounts", """
            /dev/nvme0n1p2 / btrfs rw,relatime 0 0
            /dev/nvme0n1p2 /home btrfs rw,relatime 0 0
            /dev/nvme0n1p1 /boot/efi vfat rw 0 0
            /dev/loop3 /snap/core/1 squashfs ro 0 0
            /dev/sdb1 /media/moi/CLE vfat rw 0 0
            /dev/sdc1 /mnt/Mes\040donnees ext4 rw 0 0
            tmpfs /run tmpfs rw 0 0
            """);
        var system = new LinuxSystem(_root);
        Assert.Equal(["/", "/mnt/Mes donnees"], system.Mounts());

        Write("sys/class/power_supply/AC/type", "Mains\n");
        foreach (var (file, value) in new[] { ("type", "Battery"), ("model_name", "XYZ"), ("manufacturer", "ACME"), ("energy_full", "40000000"), ("energy_full_design", "50000000"), ("cycle_count", "120") })
            Write("sys/class/power_supply/BAT0/" + file, value + "\n");
        foreach (var (file, value) in new[] { ("type", "Battery"), ("charge_full", "3000000"), ("charge_full_design", "4000000"), ("voltage_min_design", "11000000"), ("cycle_count", "0") })
            Write("sys/class/power_supply/BAT1/" + file, value + "\n");
        Write("sys/class/power_supply/hidpp_battery_0/type", "Battery\n");
        Write("sys/class/power_supply/hidpp_battery_0/scope", "Device\n");
        Assert.Equal([("ACME XYZ", 50000, 40000, 120), ("BAT1", 44000, 33000, null)], system.Batteries().Select(b => (b.Name, b.Design, b.Full, b.Cycles)));

        Assert.Null(system.Support().End);
        Write("etc/os-release", "PRETTY_NAME=\"Ubuntu 24.04.3 LTS\"\nID=ubuntu\nVERSION_CODENAME=noble\n");
        Write("usr/share/distro-info/ubuntu.csv", "version,codename,series,created,release,eol,eol-server\n24.04 LTS,Noble Numbat,noble,2023-10-26,2024-04-25,2029-05-31,2029-05-31\n");
        Assert.Equal(new DateOnly(2029, 5, 31), system.Support().End);
        Write("etc/os-release", "PRETTY_NAME=\"Fedora Linux 44\"\nID=fedora\nSUPPORT_END=2027-05-19\n");
        Assert.Equal(new DateOnly(2027, 5, 19), system.Support().End);
        Assert.Equal([CheckState.Ok, CheckState.Advice, CheckState.Warning], new[] { new DateOnly(2027, 1, 1), new DateOnly(2027, 5, 1), new DateOnly(2027, 5, 20) }.Select(d => LinuxHome.Support(system.Support(), d).State));
    }

    [Fact]
    public void Lecture_reelle_sans_erreur()
    {
        var unread = new List<string>();
        var events = LinuxEvents.Read(DateTimeOffset.Now.AddDays(-30), unread);
        // Les distributions d'essai ont un historique de paquets ; sans groupe « adm » ni processus admin, le journal est annoncé non lu.
        Assert.DoesNotContain(PackageManager.Current!, unread);
        Assert.Contains(events, e => e.Kind is EventKind.Program or EventKind.ProgramUpdated);
        Assert.NotEmpty(LinuxSystem.Drives());
        LinuxSystem.FailedServices();
    }
}
