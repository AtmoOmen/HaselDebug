using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Graphics;
using FFXIVClientStructs.FFXIV.Client.System.Resource.Handle;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Common.Component.Excel;
using FFXIVClientStructs.FFXIV.Component.GUI;
using FFXIVClientStructs.STD;
using HaselDebug.Utils;
using static FFXIVClientStructs.FFXIV.Component.GUI.AtkUldManager;

namespace HaselDebug.Services;

public unsafe partial class DebugRenderer
{
    private void DrawStruct
    (nint           address,
        Type        type,
        NodeOptions nodeOptions
    )
    {
        nodeOptions = nodeOptions.WithAddress(address);

        if (typeService.StructViews.TryGetValue(type, out var views))
            type = views.Original;

        var fields = typeService.GetStructFields(type);

        if (type == typeof(AtkComponentTreeListItem) && nodeOptions.SeStringTitle == null && nodeOptions.Title == null)
        {
            var item = (AtkComponentTreeListItem*)address;

            if (item->StringValues.Count > 0)
            {
                var str = HaselCommon.Extensions.CStringExtensions.AsReadOnlySeString(item->StringValues[0]);
                if (!str.IsEmpty)
                    nodeOptions = nodeOptions with { SeStringTitle = str };
            }
        }

        using var disabled = ImRaii.Disabled(fields.Length == 0);
        using var node     = DrawTreeNode(nodeOptions.WithSeStringTitleIfNull(type.FullName ?? "Unknown Type Name"));
        if (!node) return;

        DrawStructFields(address, fields, nodeOptions.ConsumeTreeNodeOptions());
    }

    private void DrawStructFields
    (nint             address,
        StructField[] fields,
        NodeOptions   nodeOptions
    )
    {
        foreach (var (i, field) in fields.Index())
        {
            DrawField(address, field, nodeOptions.WithAddress(i));
        }
    }

    private void DrawField
    (nint           address,
        StructField structField,
        NodeOptions fieldNodeOptions
    )
    {
        var fieldInfo    = structField.Field;
        var offset       = structField.Offset;
        var parentType   = structField.ParentType;
        var fieldAddress = address + offset;
        var fieldType    = fieldInfo.FieldType;

        DrawBitFields(fieldAddress, structField);

        ImGuiUtils.DrawCopyableText
            ($"[0x{offset:X}]", new() { CopyText = ImGui.IsKeyDown(ImGuiKey.LeftShift) ? $"{address + offset:X}" : $"0x{offset:X}", TextColor = Color.Text600 });

        ImGui.SameLine();

        if (fieldType == typeof(uint) && fieldInfo.Name.Contains("IconId"))
            fieldNodeOptions = fieldNodeOptions with { IsIconIdField = true };

        if ((fieldType == typeof(int) || fieldType == typeof(long)) && fieldInfo.Name.Contains("Timestamp"))
            fieldNodeOptions = fieldNodeOptions with { IsTimestampField = true };

        if ((fieldType == typeof(short) || fieldType == typeof(int) || fieldType == typeof(ushort) || fieldType == typeof(uint)) &&
            fieldInfo.Name.Contains("WorldId"))
            fieldNodeOptions = fieldNodeOptions with { IsWorldIdField = true };

        if (Attribute.IsDefined(fieldInfo, typeof(ObsoleteAttribute)) && fieldInfo.GetCustomAttribute<ObsoleteAttribute>() is ObsoleteAttribute obsoleteAttribute)
        {
            using (ImRaii.PushColor(ImGuiCol.Text, (obsoleteAttribute.IsError ? ColorObsoleteError : ColorObsolete).ToUInt()))
                ImGui.Text("[Obsolete]"u8);

            if (!string.IsNullOrEmpty(obsoleteAttribute.Message) && ImGui.IsItemHovered())
                ImGui.SetTooltip(obsoleteAttribute.Message);

            ImGui.SameLine();
        }

        if (fieldInfo.IsStatic)
        {
            ImGui.Text("static"u8);
            ImGui.SameLine();
        }

        ImGuiUtils.DrawCopyableText
            (fieldType.ReadableTypeName(), new() { CopyText = fieldType.ReadableTypeName(ImGui.IsKeyDown(ImGuiKey.LeftShift)), TextColor = ColorType });

        ImGui.SameLine();

        // delegate*
        if (fieldType.IsFunctionPointer || fieldType.IsUnmanagedFunctionPointer)
        {
            DrawFieldName(structField);
            DrawAddress(*(nint*)fieldAddress);
            return;
        }

        // private or internal FixedSizeArrays
        if ((fieldInfo.IsPrivate || fieldInfo.IsAssembly)                                          &&
            Attribute.IsDefined(fieldInfo, typeof(FixedSizeArrayAttribute))                        &&
            Attribute.IsDefined(fieldType, typeof(InlineArrayAttribute))                           &&
            fieldInfo.GetCustomAttribute<FixedSizeArrayAttribute>() is { } fixedSizeArrayAttribute &&
            fieldType.GetCustomAttribute<InlineArrayAttribute>() is not null)
        {
            DrawFieldName(structField, fieldInfo.Name[1..].FirstCharToUpper());
            DrawFixedSizeArray(fieldAddress, fieldType, fixedSizeArrayAttribute.IsString, fieldNodeOptions);
            return;
        }

        // StdVector<>
        if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(StdVector<>))
        {
            var underlyingType     = fieldType.GenericTypeArguments[0];
            var underlyingTypeSize = underlyingType.SizeOf();

            if (underlyingTypeSize == 0)
            {
                ImGui.TextColored(Color.Red, $"Can't get size of {underlyingType.Name}");
                return;
            }

            DrawFieldName(structField);
            DrawStdVector(fieldAddress, underlyingType, fieldNodeOptions);
            return;
        }

        // StdDeque<>
        if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(StdDeque<>))
        {
            var underlyingType     = fieldType.GenericTypeArguments[0];
            var underlyingTypeSize = underlyingType.SizeOf();

            if (underlyingTypeSize == 0)
            {
                ImGui.TextColored(Color.Red, $"Can't get size of {underlyingType.Name}");
                return;
            }

            DrawFieldName(structField);
            DrawStdDeque(fieldAddress, underlyingType, fieldNodeOptions);
            return;
        }

        // StdList<>
        if (fieldType.IsGenericType && fieldType.GetGenericTypeDefinition() == typeof(StdList<>))
        {
            var underlyingType     = fieldType.GenericTypeArguments[0];
            var underlyingTypeSize = underlyingType.SizeOf();

            if (underlyingTypeSize == 0)
            {
                ImGui.TextColored(Color.Red, $"Can't get size of {underlyingType.Name}");
                return;
            }

            DrawFieldName(structField);
            DrawStdList(fieldAddress, underlyingType, fieldNodeOptions);
            return;
        }

        // AgentInterface.AddonId
        if (Inherits<AgentInterface>(parentType) && fieldType == typeof(uint) && fieldInfo.Name == nameof(AgentInterface.AddonId))
        {
            DrawFieldName(structField);
            DrawPointerType(fieldAddress, fieldType, fieldNodeOptions);
            var unitBase = RaptureAtkUnitManager.Instance()->GetAddonById(*(ushort*)fieldAddress);

            if (unitBase != null)
            {
                ImGui.SameLine();
                _navigationService.DrawAddonLink(unitBase->Id, unitBase->NameString);
            }

            return;
        }

        // AtkUnitBase.AtkValues
        if (Inherits<AtkUnitBase>(parentType) && fieldType == typeof(AtkValue*) && fieldInfo.Name == nameof(AtkUnitBase.AtkValues))
        {
            DrawFieldName(structField);
            DrawAtkValues(*(AtkValue**)fieldAddress, ((AtkUnitBase*)address)->AtkValuesCount, fieldNodeOptions);
            return;
        }

        // AtkUldManager.Objects
        if (Inherits<AtkUldManager>(parentType) && fieldType == typeof(AtkUldObjectInfo*) && fieldInfo.Name == nameof(AtkUldManager.Objects))
        {
            DrawFieldName(structField);
            var uldManager  = (AtkUldManager*)address;
            var objectCount = uldManager->ObjectCount;

            switch (uldManager->BaseType)
            {
                case AtkUldManagerBaseType.Component:
                    if (objectCount == 1)
                        DrawPointerType(*(AtkUldComponentInfo**)fieldAddress, fieldNodeOptions);
                    else
                        DrawArray(new Span<AtkUldComponentInfo>(*(nint**)fieldAddress, objectCount), fieldNodeOptions);
                    break;

                case AtkUldManagerBaseType.Widget:
                    if (objectCount == 1)
                        DrawPointerType(*(AtkUldWidgetInfo**)fieldAddress, fieldNodeOptions);
                    else
                        DrawArray(new Span<AtkUldWidgetInfo>(*(nint**)fieldAddress, objectCount), fieldNodeOptions);
                    break;
            }

            return;
        }

        // AtkUldWidgetInfo.NodeList
        if (parentType == typeof(AtkUldWidgetInfo) && fieldType == typeof(AtkResNode**) && fieldInfo.Name == nameof(AtkUldWidgetInfo.NodeList))
        {
            DrawFieldName(structField);
            DrawArray(new Span<Pointer<AtkResNode>>(*(nint**)fieldAddress, ((AtkUldWidgetInfo*)address)->NodeCount), fieldNodeOptions);
            return;
        }

        // DuplicateObjectList.NodeList
        if (parentType == typeof(DuplicateObjectList) && fieldType == typeof(AtkComponentNode*) && fieldInfo.Name == nameof(DuplicateObjectList.NodeList))
        {
            DrawFieldName(structField);
            DrawArray(new Span<AtkComponentNode>(*(nint**)fieldAddress, (int)((DuplicateObjectList*)address)->NodeCount), fieldNodeOptions);
            return;
        }

        // ExcelSheet.ColumnDefinitions
        if (parentType == typeof(ExcelSheet) && fieldType == typeof(ExcelSheet.ColumnInfo*) && fieldInfo.Name == nameof(ExcelSheet.ColumnDefinitions))
        {
            DrawFieldName(structField);
            DrawArray(new Span<ExcelSheet.ColumnInfo>(*(nint**)fieldAddress, ((ExcelSheet*)address)->ColumnCount), fieldNodeOptions);
            return;
        }

        // AgentShop.ItemRetainerBuyback
        if (parentType == typeof(AgentShop) && fieldType == typeof(AgentShop.ShopItem*) && fieldInfo.Name == nameof(AgentShop.ItemRetainerBuyback))
        {
            DrawFieldName(structField);
            DrawArray(((AgentShop*)address)->ItemRetainerBuybackSpan, fieldNodeOptions);
            return;
        }

        // AddonListIcon.ItemData
        if (parentType == typeof(AddonListIcon) && fieldType == typeof(AddonListIcon.ItemData*) && fieldInfo.Name == nameof(AddonListIcon.ListData))
        {
            DrawFieldName(structField);
            DrawArray(new Span<AddonListIcon.ItemData>(((AddonListIcon*)address)->ListData, ((AddonListIcon*)address)->TotalItemCount), fieldNodeOptions);
            return;
        }

        // AgentGrandCompanySupply.ItemArray
        if (parentType == typeof(AgentGrandCompanySupply) && fieldType == typeof(GrandCompanyItem*) && fieldInfo.Name == nameof(AgentGrandCompanySupply.ItemArray))
        {
            DrawFieldName(structField);
            var agent = (AgentGrandCompanySupply*)address;
            DrawArray(new Span<GrandCompanyItem>(agent->ItemArray, agent->NumItems), fieldNodeOptions);
            return;
        }

        // ByteColor.RGBA
        if (parentType == typeof(ByteColor) && fieldType == typeof(uint) && fieldInfo.Name == nameof(ByteColor.RGBA))
        {
            var color = *(ByteColor*)fieldAddress;

            DrawFieldName(structField);
            DrawPointerNumber(fieldAddress, fieldType, fieldNodeOptions);

            ImGui.SameLine();
            ImGuiUtils.DrawCopyableText($"#{color.RGBA:X8}");

            var abgr         = BinaryPrimitives.ReverseEndianness(color.RGBA);
            var currentTheme = RaptureAtkModule.Instance()->AtkUIColorHolder.ActiveColorThemeType;

            if (_excelService.TryFindRow<RawRow>("UIColor", row => row.ReadUInt32Column(currentTheme) == abgr, out var row))
            {
                ImGui.SameLine();
                ImGuiUtils.DrawCopyableText($"UIColor#{row.RowId}");
            }

            ImGui.SameLine();
            ImGui.Dummy(new Vector2(ImStyle.TextLineHeight));
            ImGui.GetWindowDrawList().AddRectFilled
            (
                ImGui.GetItemRectMin(),
                ImGui.GetItemRectMax(),
                color.RGBA,
                3
            );
            return;
        }

        // ResourceHandle.FileType
        if (Inherits<ResourceHandle>(parentType) && fieldType == typeof(uint) && fieldInfo.Name == nameof(ResourceHandle.FileType))
        {
            DrawFieldName(structField);
            DrawPointerNumber(fieldAddress, fieldType, fieldNodeOptions);
            ImGui.SameLine();
            ImGuiUtils.DrawCopyableText(((ResourceHandle*)address)->FileTypeString);
            return;
        }

        // ContentId
        if (fieldType == typeof(ulong) && fieldInfo.Name.EndsWith("ContentId"))
        {
            DrawFieldName(structField);
            DrawPointerNumber(fieldAddress, fieldType, fieldNodeOptions);
            ImGui.SameLine();
            ImGuiUtils.DrawCopyableText(NameCache.Instance()->GetNameByContentId(*(ulong*)fieldAddress).ToString());
            return;
        }

        // byte* that are strings
        if (fieldType.IsPointer && _knownStringPointers.TryGetValue(parentType, out var fieldNames) && fieldNames.Contains(fieldInfo.Name))
        {
            DrawFieldName(structField);
            DrawSeString(*(byte**)fieldAddress, fieldNodeOptions);
            return;
        }

        // Vector2
        if (fieldType == typeof(Vector2))
        {
            DrawFieldName(structField);
            DrawPointerType(fieldAddress, fieldType, fieldNodeOptions with { Title = (*(Vector2*)fieldAddress).ToString() });
            return;
        }

        if (fieldType == typeof(FFXIVClientStructs.FFXIV.Common.Math.Vector2))
        {
            DrawFieldName(structField);
            DrawPointerType(fieldAddress, fieldType, fieldNodeOptions with { Title = (*(FFXIVClientStructs.FFXIV.Common.Math.Vector2*)fieldAddress).ToString() });
            return;
        }

        // Vector3
        if (fieldType == typeof(Vector3))
        {
            DrawFieldName(structField);
            DrawPointerType(fieldAddress, fieldType, fieldNodeOptions with { Title = (*(Vector3*)fieldAddress).ToString() });
            return;
        }

        if (fieldType == typeof(FFXIVClientStructs.FFXIV.Common.Math.Vector3))
        {
            DrawFieldName(structField);
            DrawPointerType(fieldAddress, fieldType, fieldNodeOptions with { Title = (*(FFXIVClientStructs.FFXIV.Common.Math.Vector3*)fieldAddress).ToString() });
            return;
        }

        // Vector4
        if (fieldType == typeof(Vector4))
        {
            DrawFieldName(structField);
            DrawPointerType(fieldAddress, fieldType, fieldNodeOptions with { Title = (*(Vector4*)fieldAddress).ToString() });
            return;
        }

        if (fieldType == typeof(FFXIVClientStructs.FFXIV.Common.Math.Vector4))
        {
            DrawFieldName(structField);
            DrawPointerType(fieldAddress, fieldType, fieldNodeOptions with { Title = (*(FFXIVClientStructs.FFXIV.Common.Math.Vector4*)fieldAddress).ToString() });
            return;
        }

        // Math.Size
        if (fieldType == typeof(FFXIVClientStructs.FFXIV.Common.Math.Size))
        {
            DrawFieldName(structField);
            DrawPointerType(fieldAddress, fieldType, fieldNodeOptions with { Title = (*(FFXIVClientStructs.FFXIV.Common.Math.Size*)fieldAddress).ToString() });
            return;
        }

        if (fieldType == typeof(Guid))
        {
            var guidString = (*(Guid*)fieldAddress).ToString();
            DrawFieldName(structField);
            DrawPointerType
            (
                fieldAddress,
                fieldType,
                fieldNodeOptions with { Title = guidString, DrawContextMenu = (_, builder) => builder.AddCopyValueString(guidString) }
            );
            return;
        }

        // dynamic arrays
        if (TryGetDynamicArrayInfo(address, parentType, fieldType, fieldInfo, out var length))
        {
            DrawFieldName(structField);
            DrawArray(*(nint*)fieldAddress, length, fieldType.GetElementType()!, fieldNodeOptions);
            return;
        }

        // TODO: enum values table

        DrawFieldName(structField);
        DrawPointerType(fieldAddress, fieldType, fieldNodeOptions);

        if (fieldType == typeof(AtkTexture))
        {
            DrawAtkTexture(fieldAddress, fieldNodeOptions);
        }
    }

    private static bool TryGetDynamicArrayInfo
    (nint         address,
        Type      parentType,
        Type      fieldType,
        FieldInfo fieldInfo,
        out int   length
    )
    {
        length = 0;

        if (!fieldType.IsPointer)
            return false;

        string     countFieldName;
        FieldInfo? countFieldInfo;

        SetCountFieldName(fieldInfo.Name + "Count");

        if (countFieldInfo == null && fieldInfo.Name.EndsWith('s'))
            SetCountFieldName(fieldInfo.Name[..^1] + "Count");

        if (countFieldInfo == null && fieldInfo.Name.EndsWith("List")) // NodeList -> NodeCount
            SetCountFieldName(fieldInfo.Name[..^4] + "Count");

        if (countFieldInfo == null && fieldInfo.Name == "CategoryItemRendererList") // CategoryItemRendererList -> NumCategoryRenderers
            SetCountFieldName("NumCategoryRenderers");

        if (countFieldInfo == null)
            return false;

        var countOffset = Marshal.OffsetOf(parentType, countFieldName);

        if (countFieldInfo.FieldType == typeof(sbyte) || countFieldInfo.FieldType == typeof(byte))
        {
            length = *(byte*)(address + countOffset);
            return true;
        }

        if (countFieldInfo.FieldType == typeof(int) || countFieldInfo.FieldType == typeof(uint))
        {
            length = *(int*)(address + countOffset);
            return true;
        }

        if (countFieldInfo.FieldType != typeof(short) && countFieldInfo.FieldType != typeof(ushort))
            return false;

        length = *(short*)(address + countOffset);
        return true;

        void SetCountFieldName
        (string name
        )
        {
            countFieldName = name;
            countFieldInfo = parentType.GetField(countFieldName, BindingFlags.Public | BindingFlags.Instance);
        }
    }

    private void DrawFieldName
    (StructField structField,
        string?  fieldNameOverride = null
    )
    {
        var fieldInfo     = structField.Field;
        var name          = fieldNameOverride ?? fieldInfo.Name;
        var fullName      = $"{fieldInfo.DeclaringType?.FullName}.{fieldInfo.Name}";
        var expansionName = structField.Expansion is { } expansion ? $"{expansion.DeclaringType?.FullName}.{expansion.Name}" : null;
        var hasDoc        = HasDocumentation(fullName) || HasDocumentation(expansionName);
        var startPos      = ImCursor.ScreenPosition;

        ImGuiUtils.DrawCopyableText
            (name, new CopyableTextOptions() { NoTooltip = true, TextColor = fieldInfo.IsPrivate ? ColorFieldName with { A = 0.67f } : ColorFieldName });

        if (hasDoc)
        {
            var textSize = ImGui.CalcTextSize(name);
            ImGui.GetWindowDrawList().AddLine(startPos + new Vector2(0, textSize.Y), startPos + textSize, ColorFieldName.ToUInt());
        }

        if (ImGui.IsItemHovered())
        {
            using var tooltip = ImRaii.Tooltip();
            ImGui.TextColored(ColorFieldName, name);

            for (var i = 0; i < 2; i++)
            {
                var documentationName = i == 0 ? fullName : expansionName;
                if (i == 1 && documentationName == fullName)
                    continue;

                var doc = GetDocumentation(documentationName);
                if (doc == null)
                    continue;

                using var font = _pluginInterface.UiBuilder.MonoFontHandle.Push();
                ImGui.Separator();
                if (structField.Original != null && structField.Expansion != null)
                    ImGui.TextColored(Color.Text600, i == 0 ? "FFCS" : "扩展");

                if (!string.IsNullOrEmpty(doc.Sumamry))
                    ImGui.Text(doc.Sumamry);

                if (!string.IsNullOrEmpty(doc.Remarks))
                    ImGui.Text(doc.Remarks);

                foreach (var param in doc.Parameters)
                {
                    ImGui.Text($"{param.Key}: {param.Value}");
                }

                if (!string.IsNullOrEmpty(doc.Returns))
                    ImGui.Text(doc.Returns);
            }
        }

        DrawFieldSource(structField);

        ImGui.SameLine();
    }

    private static void DrawFieldSource
    (StructField field
    )
    {
        if (field.Original == null && field.Expansion == null)
            return;

        var label = "[FFCS]";
        var color = Color.Text600;

        if (field.Expansion != null)
        {
            label = field.Original != null ? "[FFCS + 扩展]" : "[扩展]";
            color = Color.Gold;
        }

        ImGui.SameLine();
        ImGui.TextColored(color, label);

        if (ImGui.IsItemHovered())
        {
            using var tooltip = ImRaii.Tooltip();
            if (field.Original is { } original)
                ImGui.Text($"FFCS: {original.DeclaringType?.FullName}.{original.Name}");
            if (field.Expansion is { } expansion)
                ImGui.Text($"扩展: {expansion.DeclaringType?.FullName}.{expansion.Name}");
        }
    }
}
