using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using AtkEventInterface = FFXIVClientStructs.FFXIV.Component.GUI.AtkModuleInterface.AtkEventInterface;

namespace HaselDebug.Windows;

public unsafe class AgentEventsObserverWindow
(
    WindowManager                      windowManager,
    TextService                        textService,
    DebugRenderer                      debugRenderer,
    ILogger<AgentEventsObserverWindow> logger,
    IGameInteropProvider               gameInteropProvider,
    AgentId                            agentId
) : AtkValueEventsObserverWindow(windowManager, textService, debugRenderer, logger, agentId + " - ReceiveEvent Observer")
{
    private Hook<AtkEventInterface.Delegates.ReceiveEvent>? ReceiveEventHook { get; set; }

    public override void OnOpen()
    {
        base.OnOpen();
        var agent = AgentModule.Instance()->GetAgentByInternalId(agentId);

        if (agent == null)
        {
            Close();
            return;
        }

        ReceiveEventHook ??= gameInteropProvider.HookFromAddress<AtkEventInterface.Delegates.ReceiveEvent>
        (
            (nint)agent->AtkEventInterface.VirtualTable->ReceiveEvent,
            ReceiveEventDetour
        );
        ReceiveEventHook.Enable();
    }

    private AtkValue* ReceiveEventDetour
    (AtkEventInterface* eventInterface,
        AtkValue*       returnValue,
        AtkValue*       values,
        uint            valueCount,
        ulong           eventKind
    )
    {
        if (eventInterface == (AtkEventInterface*)AgentModule.Instance()->GetAgentByInternalId(agentId))
            Capture(values, valueCount, $"EventKind: {eventKind}, Return: {(nint)returnValue:X}");

        return ReceiveEventHook!.Original(eventInterface, returnValue, values, valueCount, eventKind);
    }

    public override void OnClose()
    {
        ReceiveEventHook?.Dispose();
        ReceiveEventHook = null;
        base.OnClose();
    }

    public override void Dispose()
    {
        ReceiveEventHook?.Dispose();
        ReceiveEventHook = null;
        base.Dispose();
    }
}
