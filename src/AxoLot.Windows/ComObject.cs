using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace AxoLot.Windows;

/// <summary>
/// Composant de Windows appelé par nom (IDispatch). « dynamic » et System.Management feraient la même chose, mais en fabriquant du code
/// pendant l'exécution, ce que Native AOT interdit.
/// Le premier objet créé et tous ceux qu'il a donnés sont libérés ensemble : aucun ne doit servir après « Dispose ».
/// ponytail: rien n'est libéré avant la fin ; à découper si une lecture garde un jour des dizaines de milliers d'objets.
/// </summary>
internal sealed unsafe class ComObject : IDisposable
{
    private const int Detailed = unchecked((int)0x80020009); // DISP_E_EXCEPTION : le détail est à part
    private const int PropertyPut = -3, NewEnum = -4;

    private static readonly Guid Dispatch = new("00020400-0000-0000-C000-000000000046"), EnumVariant = new("00020404-0000-0000-C000-000000000046");

    private readonly nint _pointer;
    private readonly List<nint> _owned;

    private ComObject(nint pointer, List<nint> owned)
    {
        _pointer = pointer;
        _owned = owned;
        owned.Add(pointer);
    }

    public static ComObject Create(string name)
    {
        Marshal.ThrowExceptionForHR(CLSIDFromProgID(name, out var id));
        return Create(id);
    }

    public static ComObject Create(Guid id)
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(id, 0, 5, Dispatch, out var pointer)); // dans ce processus ou dans un autre du PC
        return new(pointer, []);
    }

    /// <summary>WMI, par son interface pour les scripts. Un entier de 64 bits y arrive en texte.</summary>
    public static ComObject Wmi(string scope = @"root\cimv2")
    {
        var services = Create("WbemScripting.SWbemLocator").Child("ConnectServer", ".", scope);
        services.Child("Security_")["ImpersonationLevel"] = 3; // WMI agit avec nos droits, pas avec les siens
        return services;
    }

    /// <summary>Résultat d'une question posée à WMI, à lire une seule fois.</summary>
    public List<ComObject> Query(string query) => Child("ExecQuery", query, "WQL", 48).Items();

    public object? this[string name]
    {
        get => Invoke(Id(name), 2, []);
        set => Invoke(Id(name), 4, [value]);
    }

    public object? Call(string name, params object?[] arguments) => Invoke(Id(name), 3, arguments);

    /// <summary>Propriété ou méthode qui donne un autre objet.</summary>
    public ComObject Child(string name, params object?[] arguments) => Call(name, arguments) as ComObject ?? throw new COMException(name, unchecked((int)0x80004003));

    /// <summary>Contenu d'une collection.</summary>
    public List<ComObject> Items()
    {
        var found = new List<ComObject>();
        if (Invoke(NewEnum, 3, [], EnumVariant) is not nint list) return found;
        try
        {
            while (true)
            {
                ComVariant item = default;
                uint read = 0;
                var code = ((delegate* unmanaged<nint, uint, ComVariant*, uint*, int>)(*(nint**)list)[3])(list, 1, &item, &read);
                if (code < 0) throw Error(code, null);
                if (read == 0) return found;
                try { if (Value(item, Dispatch) is ComObject o) found.Add(o); }
                finally { _ = VariantClear(&item); }
            }
        }
        finally { Marshal.Release(list); }
    }

    public void Dispose()
    {
        for (var i = _owned.Count - 1; i >= 0; i--) Marshal.Release(_owned[i]);
        _owned.Clear();
    }

    private int Id(string name)
    {
        ObjectDisposedException.ThrowIf(_owned.Count == 0, this);
        int id;
        Guid none = default;
        fixed (char* text = name)
        {
            var code = ((delegate* unmanaged<nint, Guid*, char**, uint, uint, int*, int>)(*(nint**)_pointer)[5])(_pointer, &none, &text, 1, 0, &id);
            return code < 0 ? throw new COMException(name, code) : id;
        }
    }

    private object? Invoke(int id, ushort kind, object?[] values, Guid? wanted = null)
    {
        ObjectDisposedException.ThrowIf(_owned.Count == 0, this);
        Guid none = default;
        ComVariant result = default;
        Failure failure = default;
        uint wrong = 0;
        var put = PropertyPut;
        var arguments = new ComVariant[values.Length];
        try
        {
            for (var i = 0; i < values.Length; i++) arguments[^(i + 1)] = Variant(values[i]); // COM les veut à l'envers
            fixed (ComVariant* first = arguments)
            {
                var all = new Arguments { Values = first, Count = (uint)values.Length, Names = kind == 4 ? &put : null, Named = kind == 4 ? 1u : 0 };
                var code = ((delegate* unmanaged<nint, int, Guid*, uint, ushort, Arguments*, ComVariant*, Failure*, uint*, int>)(*(nint**)_pointer)[6])(
                    _pointer, id, &none, 0, kind, &all, kind == 4 ? null : &result, &failure, &wrong);
                if (code == Detailed) throw Error(failure.Status != 0 ? failure.Status : code, Text(failure.Description));
                if (code < 0) throw Error(code, null);
            }
            return Value(result, wanted ?? Dispatch);
        }
        finally
        {
            fixed (ComVariant* first = arguments)
                for (var i = 0; i < arguments.Length; i++) _ = VariantClear(first + i);
            _ = VariantClear(&result);
            Marshal.FreeBSTR(failure.Source);
            Marshal.FreeBSTR(failure.Description);
            Marshal.FreeBSTR(failure.Help);
        }
    }

    /// <summary>Les codes que .NET connaît gardent leur exception habituelle : fichier absent, accès refusé.</summary>
    private static Exception Error(int code, string? text) =>
        Marshal.GetExceptionForHR(code, -1) is { } known and not COMException ? known : new COMException(string.IsNullOrWhiteSpace(text) ? Marshal.GetExceptionForHR(code, -1)?.Message : text.Trim(), code);

    /// <summary>COM écrit souvent « aucun texte » par un pointeur nul.</summary>
    private static string? Text(nint text) => text == 0 ? null : Marshal.PtrToStringBSTR(text);

    private static ComVariant Variant(object? value)
    {
        switch (value)
        {
            case null: return ComVariant.Null;
            case string text: return ComVariant.Create(text);
            case bool flag: return ComVariant.Create(flag);
            case int number: return ComVariant.Create(number);
            case ComObject other: Marshal.AddRef(other._pointer); return ComVariant.CreateRaw(VarEnum.VT_DISPATCH, other._pointer);
            case nint unknown: Marshal.AddRef(unknown); return ComVariant.CreateRaw(VarEnum.VT_UNKNOWN, unknown);
            default: throw new ArgumentException(value.GetType().Name);
        }
    }

    /// <summary>Entier de 32 bits au plus : « int ». Objet : <see cref="ComObject"/>, ou pointeur si une autre interface est demandée.</summary>
    private object? Value(in ComVariant value, Guid wanted)
    {
        var type = value.VarType;
        if (type.HasFlag(VarEnum.VT_ARRAY)) return Values(value.GetRawDataRef<nint>());
        switch (type)
        {
            case VarEnum.VT_EMPTY or VarEnum.VT_NULL: return null;
            case VarEnum.VT_BSTR: return Text(value.GetRawDataRef<nint>());
            case VarEnum.VT_BOOL: return value.GetRawDataRef<short>() != 0;
            case VarEnum.VT_I1: return (int)value.GetRawDataRef<sbyte>();
            case VarEnum.VT_UI1: return (int)value.GetRawDataRef<byte>();
            case VarEnum.VT_I2: return (int)value.GetRawDataRef<short>();
            case VarEnum.VT_UI2: return (int)value.GetRawDataRef<ushort>();
            case VarEnum.VT_I4 or VarEnum.VT_INT or VarEnum.VT_UI4 or VarEnum.VT_UINT: return value.GetRawDataRef<int>();
            case VarEnum.VT_I8 or VarEnum.VT_UI8: return value.GetRawDataRef<long>();
            case VarEnum.VT_DATE: return DateTime.FromOADate(value.GetRawDataRef<double>());
            case VarEnum.VT_DECIMAL: return value.As<decimal>();
            case VarEnum.VT_DISPATCH or VarEnum.VT_UNKNOWN:
                var pointer = value.GetRawDataRef<nint>();
                if (pointer == 0) return null;
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(pointer, wanted, out var found));
                return wanted == Dispatch ? new ComObject(found, _owned) : found;
            default: throw new NotSupportedException($"VARIANT {type}");
        }
    }

    /// <summary>WMI ne donne que des tableaux de VARIANT.</summary>
    private object?[] Values(nint array)
    {
        if (array == 0) return [];
        Marshal.ThrowExceptionForHR(SafeArrayGetVartype(array, out var type));
        if (type != (ushort)VarEnum.VT_VARIANT) throw new NotSupportedException($"Tableau {type}");
        Marshal.ThrowExceptionForHR(SafeArrayGetLBound(array, 1, out var first));
        Marshal.ThrowExceptionForHR(SafeArrayGetUBound(array, 1, out var last));
        var values = new object?[last - first + 1];
        for (var i = first; i <= last; i++)
        {
            ComVariant item = default;
            Marshal.ThrowExceptionForHR(SafeArrayGetElement(array, i, &item));
            try { values[i - first] = Value(item, Dispatch); }
            finally { _ = VariantClear(&item); }
        }
        return values;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Arguments
    {
        public ComVariant* Values;
        public int* Names;
        public uint Count, Named;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Failure
    {
        public ushort Code, Reserved;
        public nint Source, Description, Help;
        public uint Context;
        public nint Unused, Fill;
        public int Status;
    }

    [DllImport("ole32", CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CLSIDFromProgID(string name, out Guid id);

    [DllImport("ole32"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CoCreateInstance(in Guid id, nint outer, uint context, in Guid wanted, out nint pointer);

    [DllImport("oleaut32"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int VariantClear(ComVariant* value);

    [DllImport("oleaut32"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SafeArrayGetVartype(nint array, out ushort type);

    [DllImport("oleaut32"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SafeArrayGetLBound(nint array, uint dimension, out int bound);

    [DllImport("oleaut32"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SafeArrayGetUBound(nint array, uint dimension, out int bound);

    [DllImport("oleaut32"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SafeArrayGetElement(nint array, in int index, void* value);
}
