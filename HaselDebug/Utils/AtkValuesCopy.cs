using FFXIVClientStructs.FFXIV.Client.System.Memory;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace HaselDebug.Utils;

public unsafe record AtkValuesCopy : IDisposable
{
    public AtkValuesCopy
    (Span<AtkValue> values
    )
    {
        Time       = DateTime.Now;
        Ptr        = CopyAtkValues(values);
        ValueCount = values.Length;
    }

    public DateTime          Time       { get; }
    public Pointer<AtkValue> Ptr        { get; private set; }
    public int               ValueCount { get; }
    public Span<AtkValue>    Values     => Ptr.Value != null ? new(Ptr, ValueCount) : [];

    public string AdditionalText { get; set; } = string.Empty;

    public void Dispose()
    {
        FreeAtkValues(Values);
        Ptr = null;
    }

    private static AtkValue* CopyAtkValues
    (Span<AtkValue> values
    )
    {
        if (values.IsEmpty)
            return null;

        var ptr            = (AtkValue*)IMemorySpace.GetDefaultSpace()->Malloc((ulong)sizeof(AtkValue) * (ulong)values.Length, 0x8);
        var valuesCopy     = new Span<AtkValue>(ptr, values.Length);
        var valueCountCopy = 0;

        for (var i = 0; i < values.Length; i++)
        {
            var value     = values.GetPointer(i);
            var valueCopy = valuesCopy.GetPointer(i);

            if (value->Type == AtkValueType.Int && i < values.Length - 1 && values.GetPointer(i + 1)->Type == AtkValueType.AtkValues)
                valueCountCopy = value->Int;
            else if (value->Type != AtkValueType.AtkValues)
                valueCountCopy = 0;

            valueCopy->CtorCopy(value);

            switch (value->Type)
            {
                case AtkValueType.String:
                case AtkValueType.ConstString:
                {
                    var str    = new ReadOnlySeStringSpan(value->String.Value);
                    var strPtr = (byte*)IMemorySpace.GetDefaultSpace()->Malloc((ulong)str.ByteLength + 1, 0x8);
                    str.Data.CopyTo(new Span<byte>(strPtr, str.ByteLength));
                    strPtr[str.ByteLength] = 0;
                    valueCopy->String      = strPtr;
                    break;
                }
                case AtkValueType.WideString:
                {
                    var str    = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(value->WideString);
                    var strPtr = (char*)IMemorySpace.GetDefaultSpace()->Malloc((ulong)(str.Length + 1) * sizeof(char), 0x8);
                    str.CopyTo(new Span<char>(strPtr, str.Length));
                    strPtr[str.Length]    = '\0';
                    valueCopy->WideString = strPtr;
                    break;
                }
                case AtkValueType.AtkValues when valueCountCopy > 0:
                    valueCopy->ChangeType(AtkValueType.AtkValues);
                    valueCopy->AtkValues = CopyAtkValues(new Span<AtkValue>(value->AtkValues, valueCountCopy));
                    break;
            }
        }

        return ptr;
    }

    private static void FreeAtkValues
    (Span<AtkValue> values
    )
    {
        if (values.Length == 0)
            return;

        var valueCountCopy = 0;

        for (var i = 0; i < values.Length; i++)
        {
            var value = values.GetPointer(i);

            if (value->Type == AtkValueType.Int && i < values.Length - 1 && values[i + 1].Type == AtkValueType.AtkValues)
                valueCountCopy = value->Int;
            else if (value->Type != AtkValueType.AtkValues)
                valueCountCopy = 0;

            switch (value->Type)
            {
                case AtkValueType.String:
                case AtkValueType.ConstString:
                    IMemorySpace.Free(value->String, (ulong)new ReadOnlySeStringSpan(value->String.Value).ByteLength + 1);
                    value->ChangeType(AtkValueType.Undefined);
                    value->String = null;
                    break;
                case AtkValueType.WideString:
                    IMemorySpace.Free(value->WideString, (ulong)(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(value->WideString).Length + 1) * sizeof(char));
                    value->WideString = null;
                    break;
                case AtkValueType.AtkValues when valueCountCopy > 0:
                    FreeAtkValues(new Span<AtkValue>(value->AtkValues, valueCountCopy));
                    break;
            }

            value->Dtor();
        }

        IMemorySpace.Free(values.GetPointer(0), (ulong)sizeof(AtkValue) * (ulong)values.Length);
    }
}
