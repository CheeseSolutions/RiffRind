using System.Runtime.InteropServices;
using System.Text;

namespace RiffRind.Audio.PluginFormats;

// VST3 hosting over its C ABI (github.com/steinbergmedia/vst3_c_api, BSD-3). Interfaces are COM-style: an object
// pointer points at a vtable pointer; slots 0..2 are queryInterface/addRef/release. On Windows the calling
// convention is the platform default (x64 has one), and IDs use the COM byte order.

/// <summary>Interface ids in the platform's byte order.</summary>
internal static unsafe class Iid
{
    public static readonly byte* FUnknown = Make(0x00000000, 0x00000000, 0xC0000000, 0x00000046);
    public static readonly byte* PluginBase = Make(0x22888DDB, 0x156E45AE, 0x8358B348, 0x08190625);
    public static readonly byte* PluginFactory = Make(0x7A4D811C, 0x52114A1F, 0xAED9D2EE, 0x0B43BF9F);
    public static readonly byte* PluginFactory2 = Make(0x0007B650, 0xF24B4C0B, 0xA464EDB9, 0xF00B2ABB);
    public static readonly byte* PluginFactory3 = Make(0x4555A2AB, 0xC1234E57, 0x9B122910, 0x36878931);
    public static readonly byte* Component = Make(0xE831FF31, 0xF2D54301, 0x928EBBEE, 0x25697802);
    public static readonly byte* AudioProcessor = Make(0x42043F99, 0xB7DA453C, 0xA569E79D, 0x9AAEC33D);
    public static readonly byte* EditController = Make(0xDCD7BBE3, 0x7742448D, 0xA874AACC, 0x979C759E);
    public static readonly byte* ConnectionPoint = Make(0x70A4156F, 0x6E6E4026, 0x989148BF, 0xAA60D8D1);
    public static readonly byte* BStream = Make(0xC3BF6EA2, 0x30994752, 0x9B6BF990, 0x1EE33E9B);
    public static readonly byte* ParameterChanges = Make(0xA4779663, 0x0BB64A56, 0xB44384A8, 0x466FEB9D);
    public static readonly byte* ParamValueQueue = Make(0x01263A18, 0xED074F6F, 0x98C9D356, 0x4686F9BA);
    public static readonly byte* EventList = Make(0x3A2C4214, 0x346349FE, 0xB2C4F397, 0xB9695A44);
    public static readonly byte* HostApplication = Make(0x58E595CC, 0xDB2D4969, 0x8B6AAF8C, 0x36A664E5);
    public static readonly byte* ComponentHandler = Make(0x93A0BEA3, 0x0BD045DB, 0x8E890B0C, 0xC1E46AC6);
    public static readonly byte* PlugView = Make(0x5BC32507, 0xD06049EA, 0xA6151B52, 0x2B755B29);
    public static readonly byte* PlugFrame = Make(0x367FAF01, 0xAFA94693, 0x8D4DA2A0, 0xED0882A3);
    public static readonly byte* RunLoop = Make(0x18C35366, 0x97764F1A, 0x9C5B8385, 0x7A871389);
    public static readonly byte* Message = Make(0x936F033B, 0xC6C047DB, 0xBB0882F8, 0x13C1E613);
    public static readonly byte* AttributeList = Make(0x1E5F0AEB, 0xCC7F4533, 0xA2544011, 0x38AD5EE4);

    private static byte* Make(uint l1, uint l2, uint l3, uint l4)
    {
        var p = (byte*)NativeMemory.Alloc(16);
        Write(p, l1, l2, l3, l4);
        return p;
    }

    public static void Write(byte* p, uint l1, uint l2, uint l3, uint l4)
    {
        if (OperatingSystem.IsWindows())
        {
            p[0] = (byte)l1; p[1] = (byte)(l1 >> 8); p[2] = (byte)(l1 >> 16); p[3] = (byte)(l1 >> 24);
            p[4] = (byte)(l2 >> 16); p[5] = (byte)(l2 >> 24); p[6] = (byte)l2; p[7] = (byte)(l2 >> 8);
        }
        else
        {
            p[0] = (byte)(l1 >> 24); p[1] = (byte)(l1 >> 16); p[2] = (byte)(l1 >> 8); p[3] = (byte)l1;
            p[4] = (byte)(l2 >> 24); p[5] = (byte)(l2 >> 16); p[6] = (byte)(l2 >> 8); p[7] = (byte)l2;
        }
        p[8] = (byte)(l3 >> 24); p[9] = (byte)(l3 >> 16); p[10] = (byte)(l3 >> 8); p[11] = (byte)l3;
        p[12] = (byte)(l4 >> 24); p[13] = (byte)(l4 >> 16); p[14] = (byte)(l4 >> 8); p[15] = (byte)l4;
    }

    public static bool Equal(byte* a, byte* b) => new ReadOnlySpan<byte>(a, 16).SequenceEqual(new ReadOnlySpan<byte>(b, 16));

    /// <summary>A class id as 32 hex digits of its four words (the same text on every platform).</summary>
    public static string ToText(byte* cid)
    {
        uint l1, l2;
        if (OperatingSystem.IsWindows())
        {
            l1 = (uint)(cid[0] | cid[1] << 8 | cid[2] << 16 | cid[3] << 24);
            l2 = (uint)(cid[4] << 16 | cid[5] << 24 | cid[6] | cid[7] << 8);
        }
        else
        {
            l1 = (uint)(cid[0] << 24 | cid[1] << 16 | cid[2] << 8 | cid[3]);
            l2 = (uint)(cid[4] << 24 | cid[5] << 16 | cid[6] << 8 | cid[7]);
        }
        var l3 = (uint)(cid[8] << 24 | cid[9] << 16 | cid[10] << 8 | cid[11]);
        var l4 = (uint)(cid[12] << 24 | cid[13] << 16 | cid[14] << 8 | cid[15]);
        return $"{l1:X8}{l2:X8}{l3:X8}{l4:X8}";
    }

    public static void FromText(string text, byte* cid)
    {
        if (text.Length != 32) throw new FormatException($"\"{text}\" isn't a VST3 class id");
        uint W(int k) => Convert.ToUInt32(text.Substring(k * 8, 8), 16);
        Write(cid, W(0), W(1), W(2), W(3));
    }
}

internal static unsafe class Tr
{
    public const int Ok = 0, False = 1;
    public static readonly int NoInterface = OperatingSystem.IsWindows() ? unchecked((int)0x80004002) : -1;
    public static readonly int NotImplemented = OperatingSystem.IsWindows() ? unchecked((int)0x80004001) : 3;
}

/// <summary>Calls into plugin objects by vtable slot.</summary>
/// <summary>
/// Vtable slots of the VST3 interfaces the host calls (pluginterfaces/*), counted from FUnknown's
/// queryInterface/addRef/release (0-2). Named so a call says which method it is.
/// </summary>
internal static class Slot
{
    // IPluginFactory, IPluginFactory2, IPluginFactory3
    public const int GetFactoryInfo = 3, CountClasses = 4, GetClassInfo = 5, CreateInstance = 6, GetClassInfo2 = 7, SetHostContext = 9;
    // IPluginBase (IComponent and IEditController start with it)
    public const int Initialize = 3, Terminate = 4;
    // IComponent
    public const int GetControllerClassId = 5, GetBusCount = 7, GetBusInfo = 8, ActivateBus = 10, SetActive = 11, SetState = 12, GetState = 13;
    // IAudioProcessor
    public const int SetBusArrangements = 3, GetBusArrangement = 4, CanProcessSampleSize = 5, GetLatencySamples = 6, SetupProcessing = 7, SetProcessing = 8, Process = 9;
    // IEditController
    public const int SetComponentState = 5, SetControllerState = 6, GetControllerState = 7, GetParameterCount = 8, GetParameterInfo = 9,
        GetParamStringByValue = 10, GetParamNormalized = 14, SetParamNormalized = 15, SetComponentHandler = 16, CreateView = 17;
    // IConnectionPoint
    public const int Connect = 3, Disconnect = 4;
    // IPlugView
    public const int IsPlatformTypeSupported = 3, Attached = 4, Removed = 5, GetSize = 9, OnSize = 10, SetFrame = 12, CanResize = 13, CheckSizeConstraint = 14;
    // IEventHandler.onFDIsSet, ITimerHandler.onTimer
    public const int OnFdIsSet = 3, OnTimer = 3;
}

internal static unsafe class Com
{
    public static nint Slot(void* obj, int index) => (*(nint**)obj)[index];

    public static void* Query(void* obj, byte* iid)
    {
        if (obj == null) return null;
        void* result = null;
        return ((delegate* unmanaged<void*, byte*, void**, int>)Slot(obj, 0))(obj, iid, &result) == Tr.Ok ? result : null;
    }

    public static uint AddRef(void* obj) => obj == null ? 0 : ((delegate* unmanaged<void*, uint>)Slot(obj, 1))(obj);
    public static uint Release(void* obj) => obj == null ? 0 : ((delegate* unmanaged<void*, uint>)Slot(obj, 2))(obj);

    public static int Call(void* obj, int slot) => ((delegate* unmanaged<void*, int>)Slot(obj, slot))(obj);
    public static int Call(void* obj, int slot, void* a) => ((delegate* unmanaged<void*, void*, int>)Slot(obj, slot))(obj, a);
    public static int Call(void* obj, int slot, int a) => ((delegate* unmanaged<void*, int, int>)Slot(obj, slot))(obj, a);

    public static string ReadString128(char* s)
    {
        var n = 0;
        while (n < 128 && s[n] != 0) n++;
        return new string(s, 0, n);
    }

    public static void WriteString128(char* s, string text)
    {
        var n = Math.Min(text.Length, 127);
        for (var i = 0; i < n; i++) s[i] = text[i];
        s[n] = '\0';
    }
}

/// <summary>
/// An object the host implements: a vtable pointer and a handle to its C# side. Freed by its owner (or on the last
/// release for refcounted ones).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct HostObject
{
    public nint Vtbl;
    public nint Handle;

    public static HostObject* New(nint vtbl, object target)
    {
        var o = (HostObject*)NativeMemory.AllocZeroed((nuint)sizeof(HostObject));
        o->Vtbl = vtbl;
        o->Handle = GCHandle.ToIntPtr(GCHandle.Alloc(target));
        return o;
    }

    public static T? Target<T>(void* self) where T : class =>
        self == null ? null : GCHandle.FromIntPtr(((HostObject*)self)->Handle).Target as T;

    public static void Free(HostObject* o)
    {
        if (o == null) return;
        GCHandle.FromIntPtr(o->Handle).Free();
        NativeMemory.Free(o);
    }

    public static nint Table(params nint[] fns)
    {
        var t = (nint*)NativeMemory.AllocZeroed((nuint)fns.Length, (nuint)sizeof(nint));
        for (var i = 0; i < fns.Length; i++) t[i] = fns[i];
        return (nint)t;
    }
}

/// <summary>An IParamValueQueue (one parameter's points) in native memory: usable on the audio thread.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ParamQueue
{
    public const int MaxPoints = 16;
    public nint Vtbl;
    public uint Id;
    public int Count;
    public fixed int Offsets[MaxPoints];
    public fixed double Values[MaxPoints];
}

/// <summary>An IParameterChanges in native memory, with a fixed pool of queues.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ParamChangesList
{
    public const int MaxQueues = 256;
    public nint Vtbl;
    public int Count;
    public ParamQueue* Queues;

    public static ParamChangesList* New()
    {
        var l = (ParamChangesList*)NativeMemory.AllocZeroed((nuint)sizeof(ParamChangesList));
        l->Vtbl = Vst3Tables.ChangesTable;
        l->Queues = (ParamQueue*)NativeMemory.AllocZeroed(MaxQueues, (nuint)sizeof(ParamQueue));
        for (var i = 0; i < MaxQueues; i++) l->Queues[i].Vtbl = Vst3Tables.QueueTable;
        return l;
    }

    public static void Free(ParamChangesList* l)
    {
        NativeMemory.Free(l->Queues);
        NativeMemory.Free(l);
    }

    /// <summary>The queue for <paramref name="id"/> (existing or new), or null when the pool is full.</summary>
    public ParamQueue* For(uint id, out int index)
    {
        for (index = 0; index < Count; index++)
            if (Queues[index].Id == id) return &Queues[index];
        if (Count >= MaxQueues) { index = -1; return null; }
        index = Count++;
        Queues[index].Id = id;
        Queues[index].Count = 0;
        return &Queues[index];
    }
}

/// <summary>The vtables of the host objects (built once).</summary>
internal static unsafe class Vst3Tables
{
    public static readonly nint HostApp = HostObject.Table(
        (nint)(delegate* unmanaged<void*, byte*, void**, int>)&HostAppQuery, (nint)(delegate* unmanaged<void*, uint>)&One, (nint)(delegate* unmanaged<void*, uint>)&One,
        (nint)(delegate* unmanaged<void*, char*, int>)&HostAppGetName, (nint)(delegate* unmanaged<void*, byte*, byte*, void**, int>)&HostAppCreateInstance);

    public static readonly nint Handler = HostObject.Table(
        (nint)(delegate* unmanaged<void*, byte*, void**, int>)&HandlerQuery, (nint)(delegate* unmanaged<void*, uint>)&One, (nint)(delegate* unmanaged<void*, uint>)&One,
        (nint)(delegate* unmanaged<void*, uint, int>)&BeginEdit, (nint)(delegate* unmanaged<void*, uint, double, int>)&PerformEdit,
        (nint)(delegate* unmanaged<void*, uint, int>)&EndEdit, (nint)(delegate* unmanaged<void*, int, int>)&RestartComponent);

    public static readonly nint ChangesTable = HostObject.Table(
        (nint)(delegate* unmanaged<void*, byte*, void**, int>)&ChangesQuery, (nint)(delegate* unmanaged<void*, uint>)&One, (nint)(delegate* unmanaged<void*, uint>)&One,
        (nint)(delegate* unmanaged<ParamChangesList*, int>)&ChangesCount, (nint)(delegate* unmanaged<ParamChangesList*, int, ParamQueue*>)&ChangesGet,
        (nint)(delegate* unmanaged<ParamChangesList*, uint*, int*, ParamQueue*>)&ChangesAdd);

    public static readonly nint QueueTable = HostObject.Table(
        (nint)(delegate* unmanaged<void*, byte*, void**, int>)&QueueQuery, (nint)(delegate* unmanaged<void*, uint>)&One, (nint)(delegate* unmanaged<void*, uint>)&One,
        (nint)(delegate* unmanaged<ParamQueue*, uint>)&QueueId, (nint)(delegate* unmanaged<ParamQueue*, int>)&QueueCount,
        (nint)(delegate* unmanaged<ParamQueue*, int, int*, double*, int>)&QueueGet, (nint)(delegate* unmanaged<ParamQueue*, int, double, int*, int>)&QueueAdd);

    public static readonly nint EventList = HostObject.Table(
        (nint)(delegate* unmanaged<void*, byte*, void**, int>)&EventsQuery, (nint)(delegate* unmanaged<void*, uint>)&One, (nint)(delegate* unmanaged<void*, uint>)&One,
        (nint)(delegate* unmanaged<void*, int>)&EventsCount, (nint)(delegate* unmanaged<void*, int, void*, int>)&EventsGet, (nint)(delegate* unmanaged<void*, void*, int>)&EventsAdd);

    public static readonly nint Stream = HostObject.Table(
        (nint)(delegate* unmanaged<void*, byte*, void**, int>)&StreamQuery, (nint)(delegate* unmanaged<void*, uint>)&One, (nint)(delegate* unmanaged<void*, uint>)&One,
        (nint)(delegate* unmanaged<void*, byte*, int, int*, int>)&StreamRead, (nint)(delegate* unmanaged<void*, byte*, int, int*, int>)&StreamWrite,
        (nint)(delegate* unmanaged<void*, long, int, long*, int>)&StreamSeek, (nint)(delegate* unmanaged<void*, long*, int>)&StreamTell);

    public static readonly nint Frame = HostObject.Table(
        (nint)(delegate* unmanaged<void*, byte*, void**, int>)&FrameQuery, (nint)(delegate* unmanaged<void*, uint>)&One, (nint)(delegate* unmanaged<void*, uint>)&One,
        (nint)(delegate* unmanaged<void*, void*, ViewRect*, int>)&FrameResize);

    public static readonly nint RunLoop = HostObject.Table(
        (nint)(delegate* unmanaged<void*, byte*, void**, int>)&RunLoopQuery, (nint)(delegate* unmanaged<void*, uint>)&One, (nint)(delegate* unmanaged<void*, uint>)&One,
        (nint)(delegate* unmanaged<void*, void*, int, int>)&RegisterEventHandler, (nint)(delegate* unmanaged<void*, void*, int>)&UnregisterEventHandler,
        (nint)(delegate* unmanaged<void*, void*, ulong, int>)&RegisterTimer, (nint)(delegate* unmanaged<void*, void*, int>)&UnregisterTimer);

    public static readonly nint Message = HostObject.Table(
        (nint)(delegate* unmanaged<void*, byte*, void**, int>)&MessageQuery, (nint)(delegate* unmanaged<void*, uint>)&RefAdd, (nint)(delegate* unmanaged<void*, uint>)&RefRelease,
        (nint)(delegate* unmanaged<void*, byte*>)&MessageGetId, (nint)(delegate* unmanaged<void*, byte*, void>)&MessageSetId,
        (nint)(delegate* unmanaged<void*, void*>)&MessageAttributes);

    public static readonly nint Attributes = HostObject.Table(
        (nint)(delegate* unmanaged<void*, byte*, void**, int>)&AttributesQuery, (nint)(delegate* unmanaged<void*, uint>)&RefAdd, (nint)(delegate* unmanaged<void*, uint>)&RefRelease,
        (nint)(delegate* unmanaged<void*, byte*, long, int>)&SetInt, (nint)(delegate* unmanaged<void*, byte*, long*, int>)&GetInt,
        (nint)(delegate* unmanaged<void*, byte*, double, int>)&SetFloat, (nint)(delegate* unmanaged<void*, byte*, double*, int>)&GetFloat,
        (nint)(delegate* unmanaged<void*, byte*, char*, int>)&SetString, (nint)(delegate* unmanaged<void*, byte*, char*, uint, int>)&GetString,
        (nint)(delegate* unmanaged<void*, byte*, void*, uint, int>)&SetBinary, (nint)(delegate* unmanaged<void*, byte*, void**, uint*, int>)&GetBinary);

    [UnmanagedCallersOnly] private static uint One(void* self) => 1;

    private static int Answer(void* self, byte* iid, void** obj, byte* a, byte* b = null)
    {
        if (Iid.Equal(iid, Iid.FUnknown) || Iid.Equal(iid, a) || b != null && Iid.Equal(iid, b)) { *obj = self; return Tr.Ok; }
        *obj = null;
        return Tr.NoInterface;
    }

    // ---- host application (shared) ----
    [UnmanagedCallersOnly]
    private static int HostAppQuery(void* self, byte* iid, void** obj)
    {
        if (Iid.Equal(iid, Iid.RunLoop) && Vst3Host.RunLoopObject != null) { *obj = Vst3Host.RunLoopObject; return Tr.Ok; }
        return Answer(self, iid, obj, Iid.HostApplication);
    }

    [UnmanagedCallersOnly]
    private static int HostAppGetName(void* self, char* name)
    {
        Com.WriteString128(name, "RiffRind");
        return Tr.Ok;
    }

    [UnmanagedCallersOnly]
    private static int HostAppCreateInstance(void* self, byte* cid, byte* iid, void** obj)
    {
        try
        {
            if (Iid.Equal(cid, Iid.Message) && Iid.Equal(iid, Iid.Message)) { *obj = new Vst3Message().Object; return Tr.Ok; }
            if (Iid.Equal(cid, Iid.AttributeList) && Iid.Equal(iid, Iid.AttributeList)) { *obj = new Vst3Attributes().Object; return Tr.Ok; }
        }
        catch { /* fall through */ }
        *obj = null;
        return Tr.NoInterface;
    }

    // ---- component handler (per plugin) ----
    [UnmanagedCallersOnly] private static int HandlerQuery(void* self, byte* iid, void** obj) => Answer(self, iid, obj, Iid.ComponentHandler);
    [UnmanagedCallersOnly] private static int BeginEdit(void* self, uint id) => Tr.Ok;
    [UnmanagedCallersOnly] private static int EndEdit(void* self, uint id) => Tr.Ok;

    [UnmanagedCallersOnly]
    private static int PerformEdit(void* self, uint id, double value)
    {
        try { HostObject.Target<Vst3Plugin>(self)?.OnPerformEdit(id, value); } catch { }
        return Tr.Ok;
    }

    [UnmanagedCallersOnly]
    private static int RestartComponent(void* self, int flags)
    {
        HostObject.Target<Vst3Plugin>(self)?.OnRestart(flags);
        return Tr.Ok;
    }

    // ---- parameter changes and queues (native, audio thread safe) ----
    [UnmanagedCallersOnly] private static int ChangesQuery(void* self, byte* iid, void** obj) => Answer(self, iid, obj, Iid.ParameterChanges);
    [UnmanagedCallersOnly] private static int ChangesCount(ParamChangesList* l) => l->Count;
    [UnmanagedCallersOnly] private static ParamQueue* ChangesGet(ParamChangesList* l, int index) => (uint)index < (uint)l->Count ? &l->Queues[index] : null;

    [UnmanagedCallersOnly]
    private static ParamQueue* ChangesAdd(ParamChangesList* l, uint* id, int* index)
    {
        var q = l->For(*id, out var i);
        if (index != null) *index = i;
        return q;
    }

    [UnmanagedCallersOnly] private static int QueueQuery(void* self, byte* iid, void** obj) => Answer(self, iid, obj, Iid.ParamValueQueue);
    [UnmanagedCallersOnly] private static uint QueueId(ParamQueue* q) => q->Id;
    [UnmanagedCallersOnly] private static int QueueCount(ParamQueue* q) => q->Count;

    [UnmanagedCallersOnly]
    private static int QueueGet(ParamQueue* q, int index, int* offset, double* value)
    {
        if ((uint)index >= (uint)q->Count) return Tr.False;
        *offset = q->Offsets[index];
        *value = q->Values[index];
        return Tr.Ok;
    }

    [UnmanagedCallersOnly]
    private static int QueueAdd(ParamQueue* q, int offset, double value, int* index)
    {
        // Keep points ordered by offset; one point per offset (the newest wins).
        var n = q->Count;
        var i = 0;
        while (i < n && q->Offsets[i] < offset) i++;
        if (i < n && q->Offsets[i] == offset) { q->Values[i] = value; if (index != null) *index = i; return Tr.Ok; }
        if (n >= ParamQueue_MaxPoints) { q->Values[n - 1] = value; if (index != null) *index = n - 1; return Tr.Ok; }
        for (var k = n; k > i; k--) { q->Offsets[k] = q->Offsets[k - 1]; q->Values[k] = q->Values[k - 1]; }
        q->Offsets[i] = offset;
        q->Values[i] = value;
        q->Count = n + 1;
        if (index != null) *index = i;
        return Tr.Ok;
    }

    private const int ParamQueue_MaxPoints = RiffRind.Audio.PluginFormats.ParamQueue.MaxPoints;

    // ---- event list (empty in, dropped out) ----
    [UnmanagedCallersOnly] private static int EventsQuery(void* self, byte* iid, void** obj) => Answer(self, iid, obj, Iid.EventList);
    [UnmanagedCallersOnly] private static int EventsCount(void* self) => 0;
    [UnmanagedCallersOnly] private static int EventsGet(void* self, int index, void* e) => Tr.False;
    [UnmanagedCallersOnly] private static int EventsAdd(void* self, void* e) => Tr.Ok;

    // ---- stream (MemoryStream, main thread) ----
    [UnmanagedCallersOnly] private static int StreamQuery(void* self, byte* iid, void** obj) => Answer(self, iid, obj, Iid.BStream);

    [UnmanagedCallersOnly]
    private static int StreamRead(void* self, byte* buffer, int count, int* read)
    {
        if (HostObject.Target<MemoryStream>(self) is not { } m || count < 0) return Tr.False;
        var n = m.Read(new Span<byte>(buffer, count));
        if (read != null) *read = n;
        return Tr.Ok;
    }

    [UnmanagedCallersOnly]
    private static int StreamWrite(void* self, byte* buffer, int count, int* written)
    {
        if (HostObject.Target<MemoryStream>(self) is not { CanWrite: true } m || count < 0) return Tr.False;
        m.Write(new ReadOnlySpan<byte>(buffer, count));
        if (written != null) *written = count;
        return Tr.Ok;
    }

    [UnmanagedCallersOnly]
    private static int StreamSeek(void* self, long pos, int mode, long* result)
    {
        if (HostObject.Target<MemoryStream>(self) is not { } m) return Tr.False;
        var target = mode switch { 0 => pos, 1 => m.Position + pos, 2 => m.Length + pos, _ => -1 };
        if (target < 0) return Tr.False;
        m.Position = target;
        if (result != null) *result = target;
        return Tr.Ok;
    }

    [UnmanagedCallersOnly]
    private static int StreamTell(void* self, long* pos)
    {
        if (HostObject.Target<MemoryStream>(self) is not { } m || pos == null) return Tr.False;
        *pos = m.Position;
        return Tr.Ok;
    }

    // ---- plug frame (per plugin) and run loop (shared) ----
    [UnmanagedCallersOnly]
    private static int FrameQuery(void* self, byte* iid, void** obj)
    {
        if (Iid.Equal(iid, Iid.RunLoop) && Vst3Host.RunLoopObject != null) { *obj = Vst3Host.RunLoopObject; return Tr.Ok; }
        return Answer(self, iid, obj, Iid.PlugFrame);
    }

    [UnmanagedCallersOnly]
    private static int FrameResize(void* self, void* view, ViewRect* rect)
    {
        try { return HostObject.Target<Vst3Plugin>(self)?.OnResizeView(view, rect) ?? Tr.False; }
        catch { return Tr.False; }
    }

    [UnmanagedCallersOnly] private static int RunLoopQuery(void* self, byte* iid, void** obj) => Answer(self, iid, obj, Iid.RunLoop);

    [UnmanagedCallersOnly]
    private static int RegisterEventHandler(void* self, void* handler, int fd)
    {
        try { return Vst3Host.AddFd(handler, fd) ? Tr.Ok : Tr.False; } catch { return Tr.False; }
    }

    [UnmanagedCallersOnly]
    private static int UnregisterEventHandler(void* self, void* handler)
    {
        try { return Vst3Host.RemoveHandler(handler) ? Tr.Ok : Tr.False; } catch { return Tr.False; }
    }

    [UnmanagedCallersOnly]
    private static int RegisterTimer(void* self, void* handler, ulong ms)
    {
        try { return Vst3Host.AddTimer(handler, ms) ? Tr.Ok : Tr.False; } catch { return Tr.False; }
    }

    [UnmanagedCallersOnly]
    private static int UnregisterTimer(void* self, void* handler)
    {
        try { return Vst3Host.RemoveHandler(handler) ? Tr.Ok : Tr.False; } catch { return Tr.False; }
    }

    // ---- messages and attribute lists (refcounted) ----
    [UnmanagedCallersOnly] private static int MessageQuery(void* self, byte* iid, void** obj) { var r = Answer(self, iid, obj, Iid.Message); if (r == Tr.Ok) HostObject.Target<Vst3Refcounted>(self)?.AddRef(); return r; }
    [UnmanagedCallersOnly] private static int AttributesQuery(void* self, byte* iid, void** obj) { var r = Answer(self, iid, obj, Iid.AttributeList); if (r == Tr.Ok) HostObject.Target<Vst3Refcounted>(self)?.AddRef(); return r; }
    [UnmanagedCallersOnly] private static uint RefAdd(void* self) => HostObject.Target<Vst3Refcounted>(self)?.AddRef() ?? 0;
    [UnmanagedCallersOnly] private static uint RefRelease(void* self) => HostObject.Target<Vst3Refcounted>(self)?.Release() ?? 0;
    [UnmanagedCallersOnly] private static byte* MessageGetId(void* self) => HostObject.Target<Vst3Message>(self) is { } m ? m.Id : null;
    [UnmanagedCallersOnly] private static void MessageSetId(void* self, byte* id) => HostObject.Target<Vst3Message>(self)?.SetId(id);
    [UnmanagedCallersOnly] private static void* MessageAttributes(void* self) => HostObject.Target<Vst3Message>(self) is { } m ? m.Attributes.Object : null;

    private static Vst3Attributes? A(void* self) => HostObject.Target<Vst3Attributes>(self);
    private static string Key(byte* id) => Utf8.Read(id);
    [UnmanagedCallersOnly] private static int SetInt(void* self, byte* id, long v) { A(self)!.Values[Key(id)] = v; return Tr.Ok; }
    [UnmanagedCallersOnly] private static int GetInt(void* self, byte* id, long* v) => A(self)!.Values.TryGetValue(Key(id), out var o) && o is long l ? Set(v, l) : Tr.False;
    [UnmanagedCallersOnly] private static int SetFloat(void* self, byte* id, double v) { A(self)!.Values[Key(id)] = v; return Tr.Ok; }
    [UnmanagedCallersOnly] private static int GetFloat(void* self, byte* id, double* v) => A(self)!.Values.TryGetValue(Key(id), out var o) && o is double d ? Set(v, d) : Tr.False;

    [UnmanagedCallersOnly]
    private static int SetString(void* self, byte* id, char* s)
    {
        var n = 0;
        while (s[n] != 0) n++;
        A(self)!.Values[Key(id)] = new string(s, 0, n);
        return Tr.Ok;
    }

    [UnmanagedCallersOnly]
    private static int GetString(void* self, byte* id, char* s, uint bytes)
    {
        if (!A(self)!.Values.TryGetValue(Key(id), out var o) || o is not string text || bytes < 2) return Tr.False;
        var n = Math.Min(text.Length, (int)(bytes / 2) - 1);
        for (var i = 0; i < n; i++) s[i] = text[i];
        s[n] = '\0';
        return Tr.Ok;
    }

    [UnmanagedCallersOnly]
    private static int SetBinary(void* self, byte* id, void* data, uint size)
    {
        A(self)!.SetBinary(Key(id), new ReadOnlySpan<byte>(data, (int)size));
        return Tr.Ok;
    }

    [UnmanagedCallersOnly]
    private static int GetBinary(void* self, byte* id, void** data, uint* size)
    {
        if (!A(self)!.Binaries.TryGetValue(Key(id), out var b)) return Tr.False;
        *data = (void*)b.Pointer;
        *size = (uint)b.Size;
        return Tr.Ok;
    }

    private static int Set<T>(T* target, T value) where T : unmanaged
    {
        *target = value;
        return Tr.Ok;
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct ViewRect { public int Left, Top, Right, Bottom; }

internal abstract unsafe class Vst3Refcounted
{
    private int _refs = 1;
    public HostObject* Object { get; protected set; }
    public uint AddRef() => (uint)Interlocked.Increment(ref _refs);

    public uint Release()
    {
        var r = Interlocked.Decrement(ref _refs);
        if (r == 0) Free();
        return (uint)Math.Max(r, 0);
    }

    protected virtual void Free() => HostObject.Free(Object);
}

internal sealed unsafe class Vst3Attributes : Vst3Refcounted
{
    public readonly Dictionary<string, object> Values = [];
    public readonly Dictionary<string, (nint Pointer, int Size)> Binaries = [];

    public Vst3Attributes() => Object = HostObject.New(Vst3Tables.Attributes, this);

    public void SetBinary(string key, ReadOnlySpan<byte> data)
    {
        if (Binaries.Remove(key, out var old)) NativeMemory.Free((void*)old.Pointer);
        var p = NativeMemory.Alloc((nuint)Math.Max(1, data.Length));
        data.CopyTo(new Span<byte>(p, data.Length));
        Binaries[key] = ((nint)p, data.Length);
    }

    protected override void Free()
    {
        foreach (var b in Binaries.Values) NativeMemory.Free((void*)b.Pointer);
        Binaries.Clear();
        base.Free();
    }
}

internal sealed unsafe class Vst3Message : Vst3Refcounted
{
    public byte* Id { get; private set; }
    public Vst3Attributes Attributes { get; } = new();

    public Vst3Message() => Object = HostObject.New(Vst3Tables.Message, this);

    public void SetId(byte* id)
    {
        if (Id != null) NativeMemory.Free(Id);
        Id = id == null ? null : Utf8.Alloc(Utf8.Read(id));
    }

    protected override void Free()
    {
        if (Id != null) NativeMemory.Free(Id);
        Attributes.Release();
        base.Free();
    }
}

/// <summary>The shared host objects and the run loop's registrations.</summary>
internal static unsafe class Vst3Host
{
    private static HostObject* _app, _runLoop;
    private static readonly object Owner = new();
    private static readonly Dictionary<nint, (List<int> Fds, uint Timer)> Handlers = [];

    public static HostObject* App => _app != null ? _app : _app = HostObject.New(Vst3Tables.HostApp, Owner);

    /// <summary>The IRunLoop object (Linux only: other platforms have their own event loops).</summary>
    public static void* RunLoopObject => OperatingSystem.IsLinux() ? (_runLoop != null ? _runLoop : _runLoop = HostObject.New(Vst3Tables.RunLoop, Owner)) : null;

    public static bool AddFd(void* handler, int fd)
    {
        var key = (nint)handler;
        if (!Handlers.TryGetValue(key, out var h)) { Com.AddRef(handler); h = ([], 0); }
        h.Fds.Add(fd);
        Handlers[key] = h;
        return MainLoop.AddFd(Key(key), fd, 1, (f, _) => ((delegate* unmanaged<void*, int, void>)Com.Slot((void*)key, Slot.OnFdIsSet))((void*)key, f));
    }

    public static bool AddTimer(void* handler, ulong ms)
    {
        var key = (nint)handler;
        if (!Handlers.TryGetValue(key, out var h)) { Com.AddRef(handler); h = ([], 0); }
        var id = MainLoop.AddTimer(Key(key), (uint)Math.Clamp(ms, 1, 60_000), _ => ((delegate* unmanaged<void*, void>)Com.Slot((void*)key, Slot.OnTimer))((void*)key));
        Handlers[key] = (h.Fds, id);
        return true;
    }

    public static bool RemoveHandler(void* handler)
    {
        var key = (nint)handler;
        if (!Handlers.Remove(key)) return false;
        MainLoop.RemoveAll(Key(key));
        Keys.Remove(key);
        Com.Release(handler);
        return true;
    }

    private static readonly Dictionary<nint, object> Keys = [];
    private static object Key(nint handler) => Keys.TryGetValue(handler, out var k) ? k : Keys[handler] = new object();
}

/// <summary>A loaded .vst3 bundle (never unloaded).</summary>
internal sealed unsafe class Vst3Module
{
    private static readonly Dictionary<string, Vst3Module> Loaded = new(StringComparer.Ordinal);

    private Vst3Module(void* factory) => Factory = factory;

    public void* Factory { get; }

    /// <summary>The binary inside a bundle (or the file itself, for single-file Windows plugins).</summary>
    public static string Binary(string bundle)
    {
        if (File.Exists(bundle)) return bundle;
        var name = Path.GetFileNameWithoutExtension(bundle.TrimEnd('/', '\\'));
        var arch = RuntimeInformation.ProcessArchitecture switch { Architecture.Arm64 => "aarch64", _ => "x86_64" };
        string folder;
        if (OperatingSystem.IsWindows()) folder = Path.Combine(bundle, "Contents", arch == "aarch64" ? "arm64-win" : "x86_64-win");
        else if (OperatingSystem.IsMacOS()) folder = Path.Combine(bundle, "Contents", "MacOS");
        else folder = Path.Combine(bundle, "Contents", $"{arch}-linux");
        var ext = OperatingSystem.IsWindows() ? ".vst3" : OperatingSystem.IsMacOS() ? "" : ".so";
        var preferred = Path.Combine(folder, name + ext);
        if (File.Exists(preferred)) return preferred;
        var any = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*" + ext).FirstOrDefault() : null;
        return any ?? throw new FileNotFoundException($"no {arch} binary in {Path.GetFileName(bundle)}");
    }

    public static Vst3Module Load(string bundle)
    {
        bundle = Path.GetFullPath(bundle);
        if (Loaded.TryGetValue(bundle, out var module)) return module;
        var lib = NativeLibrary.Load(Binary(bundle));
        if (OperatingSystem.IsLinux())
        {
            if (!NativeLibrary.TryGetExport(lib, "ModuleEntry", out var entry)) throw new EntryPointNotFoundException("no ModuleEntry");
            if (((delegate* unmanaged<nint, byte>)entry)(lib) == 0) throw new IOException("the plugin's ModuleEntry failed");
        }
        else if (OperatingSystem.IsWindows() && NativeLibrary.TryGetExport(lib, "InitDll", out var init))
        {
            ((delegate* unmanaged<byte>)init)();
        }

        if (!NativeLibrary.TryGetExport(lib, "GetPluginFactory", out var get)) throw new EntryPointNotFoundException("no GetPluginFactory");
        var factory = ((delegate* unmanaged<void*>)get)();
        if (factory == null) throw new IOException("GetPluginFactory returned nothing");
        var f3 = Com.Query(factory, Iid.PluginFactory3);
        if (f3 != null)
        {
            ((delegate* unmanaged<void*, void*, int>)Com.Slot(f3, Slot.SetHostContext))(f3, Vst3Host.App);
            Com.Release(f3);
        }
        module = new Vst3Module(factory);
        Loaded[bundle] = module;
        return module;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ClassInfo2
    {
        public fixed byte Cid[16];
        public int Cardinality;
        public fixed byte Category[32];
        public fixed byte Name[64];
        public uint ClassFlags;
        public fixed byte SubCategories[128];
        public fixed byte Vendor[64];
        public fixed byte Version[64];
        public fixed byte SdkVersion[64];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FactoryInfo
    {
        public fixed byte Vendor[64];
        public fixed byte Url[256];
        public fixed byte Email[128];
        public int Flags;
    }

    public List<NativePluginDescription> Describe(string bundle)
    {
        var result = new List<NativePluginDescription>();
        FactoryInfo fi;
        var vendor = ((delegate* unmanaged<void*, FactoryInfo*, int>)Com.Slot(Factory, Slot.GetFactoryInfo))(Factory, &fi) == Tr.Ok ? Utf8.Read(fi.Vendor, 64) : "";
        var f2 = Com.Query(Factory, Iid.PluginFactory2);
        var count = Com.Call(Factory, Slot.CountClasses);
        for (var i = 0; i < count; i++)
        {
            ClassInfo2 info = default;
            var ok = f2 != null
                ? ((delegate* unmanaged<void*, int, ClassInfo2*, int>)Com.Slot(f2, Slot.GetClassInfo2))(f2, i, &info) == Tr.Ok
                : ((delegate* unmanaged<void*, int, ClassInfo2*, int>)Com.Slot(Factory, Slot.GetClassInfo))(Factory, i, &info) == Tr.Ok; // PClassInfo is a prefix
            if (!ok || Utf8.Read(info.Category, 32) != "Audio Module Class") continue;
            var subs = f2 != null ? Utf8.Read(info.SubCategories, 128) : "";
            var features = subs.Split('|', StringSplitOptions.RemoveEmptyEntries);
            var effect = features.Contains("Fx") || !features.Contains("Instrument");
            var classVendor = f2 != null ? Utf8.Read(info.Vendor, 64) : "";
            result.Add(new NativePluginDescription(PluginFormat.Vst3, bundle, Iid.ToText(info.Cid), Utf8.Read(info.Name, 64),
                classVendor.Length > 0 ? classVendor : vendor, f2 != null ? Utf8.Read(info.Version, 64) : "", features, effect));
        }
        if (f2 != null) Com.Release(f2);
        return result;
    }
}

/// <summary>A VST3 plugin instance: component (+ audio processor) and edit controller.</summary>
internal sealed unsafe class Vst3Plugin : NativePlugin
{
    private const string Magic = "FBV3";
    private void* _component, _processor, _controller;
    private void* _componentPoint, _controllerPoint;
    private bool _separateController;
    private readonly HostObject* _handler, _frame;
    private readonly ParamChangesList* _inChanges, _outChanges;
    private readonly HostObject* _events;
    private readonly ProcessData* _data;
    private readonly AudioBusBuffers* _buses;
    private readonly float** _channels;
    private readonly byte* _context;
    private int _restartFlags;
    private int _inputBuses, _outputBuses;
    private void* _view;
    private PluginWindow? _window;
    private string[] _units = [];

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessSetup { public int ProcessMode, SymbolicSampleSize, MaxSamplesPerBlock; public double SampleRate; }

    [StructLayout(LayoutKind.Sequential)]
    private struct AudioBusBuffers { public int NumChannels; public ulong SilenceFlags; public float** Channels; }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessData
    {
        public int ProcessMode, SymbolicSampleSize, NumSamples, NumInputs, NumOutputs;
        public AudioBusBuffers* Inputs, Outputs;
        public ParamChangesList* InputParameterChanges, OutputParameterChanges;
        public void* InputEvents, OutputEvents;
        public void* ProcessContext;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BusInfo
    {
        public int MediaType, Direction, ChannelCount;
        public fixed char Name[128];
        public int BusType;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ParameterInfo
    {
        public uint Id;
        public fixed char Title[128];
        public fixed char ShortTitle[128];
        public fixed char Units[128];
        public int StepCount;
        public double DefaultNormalizedValue;
        public int UnitId;
        public int Flags;
    }

    private Vst3Plugin(string path, string id) : base(PluginFormat.Vst3, path, id)
    {
        _handler = HostObject.New(Vst3Tables.Handler, this);
        _frame = HostObject.New(Vst3Tables.Frame, this);
        _inChanges = ParamChangesList.New();
        _outChanges = ParamChangesList.New();
        _events = HostObject.New(Vst3Tables.EventList, this);
        _data = (ProcessData*)NativeMemory.AllocZeroed((nuint)sizeof(ProcessData));
        _buses = (AudioBusBuffers*)NativeMemory.AllocZeroed(2, (nuint)sizeof(AudioBusBuffers));
        _channels = (float**)NativeMemory.AllocZeroed(4, (nuint)sizeof(float*));
        _context = (byte*)NativeMemory.AllocZeroed(512);
    }

    public static Vst3Plugin? Create(string path, string classId, out string? error)
    {
        error = null;
        var module = Vst3Module.Load(path);
        var p = new Vst3Plugin(path, classId);
        var cid = stackalloc byte[16];
        Iid.FromText(classId, cid);
        void* component = null;
        var r = ((delegate* unmanaged<void*, byte*, byte*, void**, int>)Com.Slot(module.Factory, Slot.CreateInstance))(module.Factory, cid, Iid.Component, &component);
        if (r != Tr.Ok || component == null)
        {
            error = $"{System.IO.Path.GetFileName(path)} has no plugin {classId}";
            p.FreeHostObjects();
            return null;
        }
        p._component = component;
        if (Com.Call(component, Slot.Initialize, Vst3Host.App) != Tr.Ok) { error = "the plugin's initialize failed"; p.DoDestroy(); return null; }
        p._processor = Com.Query(component, Iid.AudioProcessor);
        if (p._processor == null) { error = "the plugin isn't an audio processor"; p.DoDestroy(); return null; }

        // The controller: the component itself, or a separate class.
        p._controller = Com.Query(component, Iid.EditController);
        if (p._controller == null)
        {
            var controllerCid = stackalloc byte[16];
            if (((delegate* unmanaged<void*, byte*, int>)Com.Slot(component, Slot.GetControllerClassId))(component, controllerCid) == Tr.Ok)
            {
                void* controller = null;
                if (((delegate* unmanaged<void*, byte*, byte*, void**, int>)Com.Slot(module.Factory, Slot.CreateInstance))(module.Factory, controllerCid, Iid.EditController, &controller) == Tr.Ok
                    && controller != null)
                {
                    if (Com.Call(controller, Slot.Initialize, Vst3Host.App) == Tr.Ok)
                    {
                        p._controller = controller;
                        p._separateController = true;
                    }
                    else
                    {
                        Com.Release(controller);
                    }
                }
            }
        }
        if (p._controller != null)
        {
            if (p._separateController)
            {
                p._componentPoint = Com.Query(component, Iid.ConnectionPoint);
                p._controllerPoint = Com.Query(p._controller, Iid.ConnectionPoint);
                if (p._componentPoint != null && p._controllerPoint != null)
                {
                    Com.Call(p._componentPoint, Slot.Connect, p._controllerPoint);
                    Com.Call(p._controllerPoint, Slot.Connect, p._componentPoint);
                }
            }
            Com.Call(p._controller, Slot.SetComponentHandler, p._handler);
            p.SyncControllerFromComponent();
        }
        var name = "VST3 plugin";
        foreach (var d in module.Describe(path)) if (d.Id == classId) { name = d.Name; p.Vendor = d.Vendor; }
        p.Name = name;
        p.ScanBuses();
        p.ScanParams();
        return p;
    }

    /// <summary>Gives the controller the component's state (what hosts do after creating both).</summary>
    private void SyncControllerFromComponent()
    {
        if (!_separateController) return;
        var state = new MemoryStream();
        if (StreamCall(_component, Slot.GetState, state) != Tr.Ok) return;
        state.Position = 0;
        StreamCall(_controller, Slot.SetComponentState, new MemoryStream(state.ToArray(), writable: false));
    }

    private static int StreamCall(void* obj, int slot, MemoryStream stream)
    {
        var s = HostObject.New(Vst3Tables.Stream, stream);
        try { return Com.Call(obj, slot, s); }
        finally { HostObject.Free(s); }
    }

    private void ScanBuses()
    {
        _inputBuses = ((delegate* unmanaged<void*, int, int, int>)Com.Slot(_component, Slot.GetBusCount))(_component, 0, 0);
        _outputBuses = ((delegate* unmanaged<void*, int, int, int>)Com.Slot(_component, Slot.GetBusCount))(_component, 0, 1);
        InChannels = _inputBuses > 0 ? Math.Clamp(BusChannels(0), 1, 2) : 0;
        OutChannels = _outputBuses > 0 ? Math.Clamp(BusChannels(1), 1, 2) : 2;
    }

    private int BusChannels(int direction)
    {
        BusInfo info;
        return ((delegate* unmanaged<void*, int, int, int, BusInfo*, int>)Com.Slot(_component, Slot.GetBusInfo))(_component, 0, direction, 0, &info) == Tr.Ok ? info.ChannelCount : 2;
    }

    private void ScanParams()
    {
        if (_controller == null) { Params = []; Values = []; IndexById = []; MarkParamsChanged(); return; }
        var n = Com.Call(_controller, Slot.GetParameterCount);
        var ps = new List<NativeParam>();
        var values = new List<double>();
        var units = new List<string>();
        var index = new Dictionary<uint, int>();
        ParameterInfo info;
        for (var i = 0; i < n; i++)
        {
            if (((delegate* unmanaged<void*, int, ParameterInfo*, int>)Com.Slot(_controller, Slot.GetParameterInfo))(_controller, i, &info) != Tr.Ok) continue;
            var f = info.Flags;
            var unit = Com.ReadString128(info.Units);
            ps.Add(new NativeParam(info.Id, Com.ReadString128(info.Title), "", 0, 1, info.DefaultNormalizedValue,
                Stepped: false, Hidden: (f & 16) != 0, ReadOnly: (f & 2) != 0, Bypass: (f & 0x10000) != 0,
                Steps: Math.Max(0, info.StepCount), Unit: unit));
            units.Add(unit);
            values.Add(((delegate* unmanaged<void*, uint, double>)Com.Slot(_controller, Slot.GetParamNormalized))(_controller, info.Id));
            index[info.Id] = ps.Count - 1;
        }
        IndexById = index;
        Values = [.. values];
        _units = [.. units];
        Params = [.. ps];
        MarkParamsChanged();
    }

    private void RefreshValues()
    {
        if (_controller == null) return;
        var ps = Params;
        var values = Values;
        for (var i = 0; i < ps.Length && i < values.Length; i++)
            Volatile.Write(ref values[i], ((delegate* unmanaged<void*, uint, double>)Com.Slot(_controller, Slot.GetParamNormalized))(_controller, ps[i].Id));
    }

    public override bool HasGui => _controller != null && PluginWindow.Api is not null;

    public override string ParamText(int index, double value)
    {
        var ps = Params;
        if ((uint)index >= (uint)ps.Length) return "";
        var text = "";
        if (_controller != null)
        {
            var buffer = stackalloc char[128];
            buffer[0] = '\0';
            if (((delegate* unmanaged<void*, uint, double, char*, int>)Com.Slot(_controller, Slot.GetParamStringByValue))(_controller, ps[index].Id, value, buffer) == Tr.Ok)
                text = Com.ReadString128(buffer);
        }
        if (text.Length == 0) text = value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        var unit = ps[index].Unit;
        return unit.Length > 0 && !text.EndsWith(unit, StringComparison.Ordinal) ? $"{text} {unit}" : text;
    }

    protected override void OnControlParam(int index, double value)
    {
        if (_controller != null) ((delegate* unmanaged<void*, uint, double, int>)Com.Slot(_controller, Slot.SetParamNormalized))(_controller, Params[index].Id, value);
    }

    // ---------------- lifecycle ----------------

    protected override string? DoActivate(double sampleRate, int maxFrames)
    {
        // Ask for stereo where the plugin has two channels (mono where it has one), then take what it settles on.
        var arrangements = stackalloc ulong[2];
        const ulong stereo = 3, mono = 1UL << 19;
        arrangements[0] = InChannels >= 2 ? stereo : mono;
        arrangements[1] = OutChannels >= 2 ? stereo : mono;
        if (((delegate* unmanaged<void*, ulong*, int, ulong*, int, int>)Com.Slot(_processor, Slot.SetBusArrangements))(_processor,
                _inputBuses > 0 ? arrangements : null, _inputBuses > 0 ? 1 : 0, arrangements + 1, _outputBuses > 0 ? 1 : 0) != Tr.Ok)
        {
            ulong arr;
            if (_inputBuses > 0 && ((delegate* unmanaged<void*, int, int, ulong*, int>)Com.Slot(_processor, Slot.GetBusArrangement))(_processor, 0, 0, &arr) == Tr.Ok)
                InChannels = Math.Clamp(System.Numerics.BitOperations.PopCount(arr), 1, 2);
            if (_outputBuses > 0 && ((delegate* unmanaged<void*, int, int, ulong*, int>)Com.Slot(_processor, Slot.GetBusArrangement))(_processor, 1, 0, &arr) == Tr.Ok)
                OutChannels = Math.Clamp(System.Numerics.BitOperations.PopCount(arr), 1, 2);
        }
        if (_inputBuses > 0) ((delegate* unmanaged<void*, int, int, int, byte, int>)Com.Slot(_component, Slot.ActivateBus))(_component, 0, 0, 0, 1);
        if (_outputBuses > 0) ((delegate* unmanaged<void*, int, int, int, byte, int>)Com.Slot(_component, Slot.ActivateBus))(_component, 0, 1, 0, 1);
        if (Com.Call(_processor, Slot.CanProcessSampleSize, 0) != Tr.Ok) return $"{Name} can't process 32-bit float audio";
        var setup = new ProcessSetup { ProcessMode = 0, SymbolicSampleSize = 0, MaxSamplesPerBlock = maxFrames, SampleRate = sampleRate };
        if (Com.Call(_processor, Slot.SetupProcessing, &setup) != Tr.Ok) return $"{Name} refused {sampleRate} Hz";
        if (((delegate* unmanaged<void*, byte, int>)Com.Slot(_component, Slot.SetActive))(_component, 1) != Tr.Ok) return $"{Name} refused to activate";
        Latency = (int)((delegate* unmanaged<void*, uint>)Com.Slot(_processor, Slot.GetLatencySamples))(_processor);
        *(uint*)_context = (1u << 10) | (1u << 13); // tempo and time signature valid
        *(double*)(_context + 8) = sampleRate;
        *(double*)(_context + 72) = 120;
        *(int*)(_context + 80) = 4;
        *(int*)(_context + 84) = 4;
        return null;
    }

    protected override void DoDeactivate() => ((delegate* unmanaged<void*, byte, int>)Com.Slot(_component, Slot.SetActive))(_component, 0);
    protected override bool DoStartProcessing() { ((delegate* unmanaged<void*, byte, int>)Com.Slot(_processor, Slot.SetProcessing))(_processor, 1); return true; }
    protected override void DoStopProcessing() => ((delegate* unmanaged<void*, byte, int>)Com.Slot(_processor, Slot.SetProcessing))(_processor, 0);
    protected override void DoReset()
    {
        // VST3 has no reset: restarting processing clears tails in most plugins.
        DoStopProcessing();
        DoStartProcessing();
    }

    private void LoadChanges(ParamChange* changes, int count)
    {
        _inChanges->Count = 0;
        for (var i = 0; i < count; i++)
        {
            var q = _inChanges->For(changes[i].Id, out _);
            if (q == null) break;
            q->Count = 1; // the newest value wins
            q->Offsets[0] = 0;
            q->Values[0] = changes[i].Value;
        }
        _outChanges->Count = 0;
    }

    private void Run(int frames)
    {
        *_data = new ProcessData
        {
            ProcessMode = 0,
            SymbolicSampleSize = 0,
            NumSamples = frames,
            NumInputs = _inputBuses > 0 ? 1 : 0,
            NumOutputs = _outputBuses > 0 ? 1 : 0,
            Inputs = _buses,
            Outputs = _buses + 1,
            InputParameterChanges = _inChanges,
            OutputParameterChanges = _outChanges,
            InputEvents = _events,
            OutputEvents = _events,
            ProcessContext = _context,
        };
        var status = Com.Call(_processor, Slot.Process, _data);
        if (status != Tr.Ok && frames > 0) FailProcessing(status);
        // Values the plugin reports (meters, its own automation).
        for (var i = 0; i < _outChanges->Count; i++)
        {
            ref var q = ref _outChanges->Queues[i];
            if (q.Count > 0) PluginChangedParam(q.Id, q.Values[q.Count - 1]);
        }
    }

    protected override void DoProcess(float* left, float* right, int frames, ParamChange* changes, int count)
    {
        LoadChanges(changes, count);
        var inCh = InChannels;
        var outCh = OutChannels;
        if (inCh == 1 && right != null)
        {
            for (var i = 0; i < frames; i++) Mono[i] = 0.5f * (left[i] + right[i]);
            _channels[0] = Mono;
        }
        else
        {
            _channels[0] = left;
        }

        _channels[1] = right != null ? right : left;
        _channels[2] = OutL;
        _channels[3] = OutR;
        _buses[0] = new AudioBusBuffers { NumChannels = inCh, Channels = _channels };
        _buses[1] = new AudioBusBuffers { NumChannels = outCh, Channels = _channels + 2 };
        Run(frames);
        if (!Failed) CopyOut(left, right, frames, outCh);
    }

    protected override void DoFlush(ParamChange* changes, int count)
    {
        // VST3's way to hand parameters over without audio: a process call with zero samples.
        if (!Active) return;
        LoadChanges(changes, count);
        _buses[0] = new AudioBusBuffers { NumChannels = InChannels, Channels = _channels };
        _buses[1] = new AudioBusBuffers { NumChannels = OutChannels, Channels = _channels + 2 };
        AsAudioThread(() => Run(0));
    }

    // ---------------- callbacks ----------------

    internal void OnPerformEdit(uint id, double value) => EditFromPlugin(id, value);

    internal void OnRestart(int flags)
    {
        int current, next;
        do { current = Volatile.Read(ref _restartFlags); next = current | flags; }
        while (Interlocked.CompareExchange(ref _restartFlags, next, current) != current);
    }

    public override void Idle()
    {
        if (IsDisposed) return;
        var flags = Interlocked.Exchange(ref _restartFlags, 0);
        if ((flags & 16) != 0)
        {
            ScanParams();                 // titles changed
        }
        else if ((flags & 4) != 0) { RefreshValues(); MarkDirty(); } // values changed
        if ((flags & (1 | 2 | 8)) != 0 && Active)              // reload, I/O or latency: restart processing
        {
            var rate = SampleRate;
            Deactivate();
            ScanBuses();
            Activate(rate);
        }
        if (_window is not null && _view != null)
        {
            var e = _window.Poll();
            if (e.Closed)
            {
                CloseGui();
            }
            else if (e.Resized)
            {
                var rect = new ViewRect { Right = e.Width, Bottom = e.Height };
                if (Com.Call(_view, Slot.CanResize) == Tr.Ok)
                {
                    Com.Call(_view, Slot.CheckSizeConstraint, &rect);
                    Com.Call(_view, Slot.OnSize, &rect);
                    if (rect.Right - rect.Left != e.Width || rect.Bottom - rect.Top != e.Height)
                        _window.Resize(rect.Right - rect.Left, rect.Bottom - rect.Top);
                }
            }
        }
        base.Idle();
    }

    internal int OnResizeView(void* view, ViewRect* rect)
    {
        if (_window is null || view != _view) return Tr.False;
        _window.Resize(rect->Right - rect->Left, rect->Bottom - rect->Top);
        Com.Call(_view, Slot.OnSize, rect);
        return Tr.Ok;
    }

    // ---------------- state ----------------

    public override byte[]? SaveState(out string? error)
    {
        error = null;
        var component = new MemoryStream();
        if (StreamCall(_component, Slot.GetState, component) != Tr.Ok) { error = "the plugin failed to save its state"; return null; }
        var controller = new MemoryStream();
        if (_controller != null) StreamCall(_controller, Slot.GetControllerState, controller);
        var all = new MemoryStream();
        var w = new BinaryWriter(all);
        w.Write(Encoding.ASCII.GetBytes(Magic));
        w.Write((int)component.Length);
        w.Write(component.GetBuffer(), 0, (int)component.Length);
        w.Write((int)controller.Length);
        w.Write(controller.GetBuffer(), 0, (int)controller.Length);
        return all.ToArray();
    }

    public override string? LoadState(byte[] state)
    {
        byte[] component, controller;
        try
        {
            var r = new BinaryReader(new MemoryStream(state));
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != Magic) return "not a VST3 state saved by RiffRind";
            component = r.ReadBytes(r.ReadInt32());
            controller = r.ReadBytes(r.ReadInt32());
        }
        catch (EndOfStreamException) { return "the saved state is truncated"; }
        if (StreamCall(_component, Slot.SetState, new MemoryStream(component, writable: false)) != Tr.Ok) return "the plugin rejected the saved state";
        if (_controller != null)
        {
            StreamCall(_controller, Slot.SetComponentState, new MemoryStream(component, writable: false));
            if (controller.Length > 0) StreamCall(_controller, Slot.SetControllerState, new MemoryStream(controller, writable: false));
        }
        RefreshValues();
        return null;
    }

    // ---------------- editor ----------------

    private static string? PlatformType => OperatingSystem.IsWindows() ? "HWND" : OperatingSystem.IsLinux() ? "X11EmbedWindowID" : null;

    public override string? OpenGui()
    {
        if (GuiOpen) { _window?.Raise(); return null; }
        if (_controller == null) return "this plugin has no editor";
        if (PluginWindow.Api is null || PlatformType is not { } type) return "plugin editors aren't supported on this system yet";
        var editor = Utf8.Alloc("editor");
        var view = (void*)((delegate* unmanaged<void*, byte*, void*>)Com.Slot(_controller, Slot.CreateView))(_controller, editor);
        NativeMemory.Free(editor);
        if (view == null) return "this plugin has no editor";
        var typeUtf8 = Utf8.Alloc(type);
        try
        {
            if (Com.Call(view, Slot.IsPlatformTypeSupported, typeUtf8) != Tr.Ok) { Com.Release(view); return $"the editor doesn't support {type}"; }
            Com.Call(view, Slot.SetFrame, _frame);
            var rect = new ViewRect { Right = 640, Bottom = 480 };
            Com.Call(view, Slot.GetSize, &rect);
            var window = PluginWindow.Create(Name, Math.Max(1, rect.Right - rect.Left), Math.Max(1, rect.Bottom - rect.Top), Com.Call(view, Slot.CanResize) == Tr.Ok, out var error);
            if (window is null) { Com.Call(view, Slot.SetFrame, null); Com.Release(view); return error; }
            _view = view;
            _window = window;
            window.Show();
            if (((delegate* unmanaged<void*, nint, byte*, int>)Com.Slot(view, Slot.Attached))(view, window.Handle, typeUtf8) != Tr.Ok)
            {
                CloseGui();
                return "the editor didn't attach to its window";
            }
        }
        finally { NativeMemory.Free(typeUtf8); }
        GuiOpen = true;
        return null;
    }

    public override void CloseGui()
    {
        if (_view != null)
        {
            Com.Call(_view, Slot.Removed);
            Com.Call(_view, Slot.SetFrame, null);
            Com.Release(_view);
            _view = null;
        }
        _window?.Dispose();
        _window = null;
        GuiOpen = false;
    }

    // ---------------- teardown ----------------

    protected override void DoDestroy()
    {
        if (_componentPoint != null && _controllerPoint != null)
        {
            Com.Call(_componentPoint, Slot.Disconnect, _controllerPoint);
            Com.Call(_controllerPoint, Slot.Disconnect, _componentPoint);
        }
        if (_componentPoint != null) Com.Release(_componentPoint);
        if (_controllerPoint != null) Com.Release(_controllerPoint);
        if (_controller != null)
        {
            Com.Call(_controller, Slot.SetComponentHandler, null);
            if (_separateController) Com.Call(_controller, Slot.Terminate);
            Com.Release(_controller);
        }
        if (_processor != null) Com.Release(_processor);
        if (_component != null)
        {
            Com.Call(_component, Slot.Terminate);
            Com.Release(_component);
        }
        _component = _processor = _controller = _componentPoint = _controllerPoint = null;
        FreeHostObjects();
    }

    private void FreeHostObjects()
    {
        HostObject.Free(_handler);
        HostObject.Free(_frame);
        HostObject.Free(_events);
        ParamChangesList.Free(_inChanges);
        ParamChangesList.Free(_outChanges);
        NativeMemory.Free(_data);
        NativeMemory.Free(_buses);
        NativeMemory.Free(_channels);
        NativeMemory.Free(_context);
    }

    // Test hook: the raw component pointer.
    internal nint RawComponent => (nint)_component;
}
