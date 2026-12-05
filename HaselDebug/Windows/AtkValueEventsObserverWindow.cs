using FFXIVClientStructs.FFXIV.Component.GUI;
using HaselDebug.Utils;

namespace HaselDebug.Windows;

public abstract class AtkValueEventsObserverWindow
(
    WindowManager windowManager,
    TextService   textService,
    DebugRenderer debugRenderer,
    ILogger       logger,
    string        windowName
) : SimpleWindow(windowManager, textService)
{
    private List<AtkValuesCopy> Entries { get; } = [];

    private bool Paused { get; set; }

    public override void OnOpen()
    {
        base.OnOpen();
        WindowName          =  windowName;
        Size                =  new Vector2(900, 600);
        SizeCondition       =  ImGuiCond.Appearing;
        Flags               |= ImGuiWindowFlags.NoSavedSettings;
        RespectCloseHotkey  =  true;
        DisableWindowSounds =  true;
    }

    protected unsafe void Capture
    (AtkValue* values,
        uint   valueCount,
        string details
    )
    {
        if (Paused)
            return;

        try
        {
            Entries.Add(new AtkValuesCopy(new Span<AtkValue>(values, checked((int)valueCount))) { AdditionalText = details });
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Failed to capture {WindowName}", windowName);
        }
    }

    public override void Draw()
    {
        var paused = Paused;
        if (ImGui.Checkbox("Pause"u8, ref paused))
            Paused = paused;
        ImGui.SameLine();

        if (ImGui.Button("Clear"u8))
            Clear();

        ImGui.SameLine();
        ImGui.Text($"{Entries.Count} events");

        using var table = ImRaii.Table("Events"u8, 3, ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable);
        if (!table)
            return;

        ImGui.TableSetupColumn("Time"u8,   ImGuiTableColumnFlags.WidthFixed, 100);
        ImGui.TableSetupColumn("Event"u8,  ImGuiTableColumnFlags.WidthFixed, 220);
        ImGui.TableSetupColumn("Values"u8, ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableHeadersRow();

        for (var index = Entries.Count - 1; index >= 0; index--)
        {
            var       entry   = Entries[index];
            using var entryId = ImRaii.PushId(index);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.Text(entry.Time.ToString("HH:mm:ss.fff"));
            ImGui.TableNextColumn();
            ImGui.Text(entry.AdditionalText);
            ImGui.TableNextColumn();

            unsafe
            {
                if (entry.ValueCount == 0)
                    ImGui.Text("No values"u8);
                else
                    debugRenderer.DrawAtkValues(entry.Ptr, checked((ushort)entry.ValueCount), new NodeOptions { AddressPath = new(index) });
            }
        }
    }

    public override void OnClose()
    {
        Clear();
        base.OnClose();
    }

    public override void Dispose()
    {
        Clear();
        base.Dispose();
    }

    public override void OnLanguageChanged()
    {
        WindowName = windowName;
    }

    private void Clear()
    {
        foreach (var entry in Entries)
            entry.Dispose();

        Entries.Clear();
    }
}
