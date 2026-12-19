using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;

namespace AxoLot.Mac;

/// <summary>
/// Appels au noyau et à IOKit, en lecture seule.
/// https://developer.apple.com/documentation/iokit · https://developer.apple.com/documentation/kernel/mach
/// </summary>
internal static class Native
{
    private const string System = "/usr/lib/libSystem.dylib", IoKit = "/System/Library/Frameworks/IOKit.framework/IOKit",
        CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    private static readonly uint Host = mach_host_self();

    /// <summary>Compteurs de chaque cœur logique : utilisateur, système, repos, priorité basse.</summary>
    public static uint[][] ProcessorTicks()
    {
        if (host_processor_info(Host, 2, out var count, out var info, out var size) != 0) return [];
        try { return [.. Enumerable.Range(0, (int)count).Select(i => Enumerable.Range(0, 4).Select(k => (uint)Marshal.ReadInt32(info, (i * 4 + k) * 4)).ToArray())]; }
        finally { _ = vm_deallocate((uint)Marshal.ReadInt32(NativeLibrary.GetExport(NativeLibrary.Load(System), "mach_task_self_")), info, size * 4); }
    }

    /// <summary>Octets utilisés : mémoire des programmes, du noyau et compressée, comme dans le Moniteur d'activité. Le reste sert de cache.</summary>
    public static long? MemoryUsed()
    {
        var data = new byte[256];
        var count = 38; // HOST_VM_INFO64_COUNT, en mots de 32 bits
        if (host_statistics64(Host, 4, data, ref count) != 0 || host_page_size(Host, out var page) != 0) return null;
        long Pages(int at) => BitConverter.ToUInt32(data, at);
        return (Pages(12) + Pages(128) + Math.Max(0, Pages(140) - Pages(88))) * (long)page; // wire + compressor + (internal - purgeable)
    }

    public static byte[]? Sysctl(string name)
    {
        nuint size = 0;
        if (sysctlbyname(name, null, ref size, 0, 0) != 0) return null;
        var data = new byte[size];
        return sysctlbyname(name, data, ref size, 0, 0) == 0 ? data[..(int)size] : null;
    }

    public static string? SysctlText(string name) => Sysctl(name) is { } data ? Encoding.UTF8.GetString(data).TrimEnd('\0').Trim() : null;

    public static long? SysctlNumber(string name) => Sysctl(name) switch { { Length: 8 } d => BitConverter.ToInt64(d), { Length: 4 } d => BitConverter.ToInt32(d), _ => null };

    /// <summary>Propriétés demandées de chaque objet d'une classe. Une propriété absente de l'objet est cherchée chez ses parents.</summary>
    public static List<Dictionary<string, XElement>> Registry(string service, string[] keys)
    {
        var found = new List<Dictionary<string, XElement>>();
        if (IOServiceGetMatchingServices(0, IOServiceMatching(service), out var iterator) != 0) return found;
        try
        {
            for (uint entry; (entry = IOIteratorNext(iterator)) != 0; _ = IOObjectRelease(entry))
            {
                var values = new Dictionary<string, XElement>();
                foreach (var key in keys)
                    if (Property(entry, key) is { } value) values[key] = value;
                found.Add(values);
            }
        }
        finally { _ = IOObjectRelease(iterator); }
        return found;
    }

    private static XElement? Property(uint entry, string key)
    {
        var name = CFStringCreateWithCString(0, key, 0x08000100);
        try
        {
            var value = IORegistryEntrySearchCFProperty(entry, "IOService", name, 0, 3); // dans l'objet, puis ses parents
            if (value == 0) return null;
            try { return Xml(value); }
            finally { CFRelease(value); }
        }
        finally { CFRelease(name); }
    }

    /// <summary>Plist en XML : lisible sans rien d'autre.</summary>
    private static XElement? Xml(nint value)
    {
        var data = CFPropertyListCreateData(0, value, 100, 0, 0);
        if (data == 0) return null;
        var bytes = new byte[CFDataGetLength(data)];
        Marshal.Copy(CFDataGetBytePtr(data), bytes, 0, bytes.Length);
        CFRelease(data);
        return Plist(Encoding.UTF8.GetString(bytes));
    }

    /// <summary>Contenu d'un fichier plist, en XML ou en binaire. null s'il est illisible.</summary>
    public static XElement? ReadPlist(byte[] content)
    {
        var data = CFDataCreate(0, content, content.Length);
        try
        {
            var value = CFPropertyListCreateWithData(0, data, 0, 0, 0);
            if (value == 0) return null;
            try { return Xml(value); }
            finally { CFRelease(value); }
        }
        finally { CFRelease(data); }
    }

    internal static XElement? Plist(string xml) => XDocument.Parse(xml).Root?.Elements().FirstOrDefault();

    /// <summary>Valeur d'une clé dans un dictionnaire plist.</summary>
    public static XElement? Item(this XElement? dictionary, string key) =>
        dictionary?.Elements("key").FirstOrDefault(k => k.Value == key)?.ElementsAfterSelf().FirstOrDefault();

    /// <summary>Un nombre négatif est parfois écrit sans signe, sur 64 bits.</summary>
    public static double? Number(this XElement? value) => value?.Name.LocalName switch
    {
        "integer" when long.TryParse(value.Value, CultureInfo.InvariantCulture, out var n) => n,
        "integer" when ulong.TryParse(value.Value, CultureInfo.InvariantCulture, out var n) => unchecked((long)n),
        "real" when double.TryParse(value.Value, CultureInfo.InvariantCulture, out var n) => n,
        _ => null,
    };

    /// <summary>Texte, ou texte rangé en octets comme le fait un pilote Intel.</summary>
    public static string? Text(this XElement? value) => value?.Name.LocalName switch
    {
        "string" => value.Value.Trim(),
        "data" => Encoding.UTF8.GetString(Convert.FromBase64String(value.Value)).TrimEnd('\0').Trim(),
        _ => null,
    } is { Length: > 0 } text ? text : null;

    [DllImport(System)] private static extern uint mach_host_self();
    [DllImport(System)] private static extern int host_processor_info(uint host, int flavor, out uint count, out nint info, out uint size);
    [DllImport(System)] private static extern int vm_deallocate(uint task, nint address, nuint size);
    [DllImport(System)] private static extern int host_statistics64(uint host, int flavor, byte[] data, ref int count);
    [DllImport(System)] private static extern int host_page_size(uint host, out nuint size);
    [DllImport(System)] private static extern int sysctlbyname([MarshalAs(UnmanagedType.LPUTF8Str)] string name, byte[]? data, ref nuint size, nint value, nuint length);

    [DllImport(IoKit)] private static extern nint IOServiceMatching([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(IoKit)] private static extern int IOServiceGetMatchingServices(uint port, nint matching, out uint iterator); // libère matching
    [DllImport(IoKit)] private static extern uint IOIteratorNext(uint iterator);
    [DllImport(IoKit)] private static extern int IOObjectRelease(uint entry);
    [DllImport(IoKit)] private static extern nint IORegistryEntrySearchCFProperty(uint entry, [MarshalAs(UnmanagedType.LPUTF8Str)] string plane, nint key, nint allocator, uint options);

    [DllImport(CoreFoundation)] private static extern nint CFStringCreateWithCString(nint allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, uint encoding);
    [DllImport(CoreFoundation)] private static extern nint CFPropertyListCreateData(nint allocator, nint value, nint format, nuint options, nint error);
    [DllImport(CoreFoundation)] private static extern nint CFPropertyListCreateWithData(nint allocator, nint data, nuint options, nint format, nint error);
    [DllImport(CoreFoundation)] private static extern nint CFDataCreate(nint allocator, byte[] bytes, nint length);
    [DllImport(CoreFoundation)] private static extern nint CFDataGetLength(nint data);
    [DllImport(CoreFoundation)] private static extern nint CFDataGetBytePtr(nint data);
    [DllImport(CoreFoundation)] private static extern void CFRelease(nint value);
}
