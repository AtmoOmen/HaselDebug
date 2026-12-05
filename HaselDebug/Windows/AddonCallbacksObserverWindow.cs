using FFXIVClientStructs.FFXIV.Component.GUI;

namespace HaselDebug.Windows;

public unsafe class AddonCallbacksObserverWindow
(
    WindowManager                         windowManager,
    TextService                           textService,
    DebugRenderer                         debugRenderer,
    ILogger<AddonCallbacksObserverWindow> logger,
    IGameInteropProvider                  gameInteropProvider,
    string                                addonName
) : AtkValueEventsObserverWindow(windowManager, textService, debugRenderer, logger, addonName + " - Callbacks Observer")
{
    private Hook<AtkUnitBase.Delegates.FireCallback>? CallbackHook { get; set; }

    public override void OnOpen()
    {
        base.OnOpen();
        CallbackHook ??= gameInteropProvider.HookFromAddress<AtkUnitBase.Delegates.FireCallback>
            (AtkUnitBase.MemberFunctionPointers.FireCallback, FireCallbackDetour);
        CallbackHook.Enable();
    }

    private bool FireCallbackDetour
    (AtkUnitBase* addon,
        uint      valueCount,
        AtkValue* values,
        bool      close
    )
    {
        if (addon->NameString == addonName)
            Capture(values, valueCount, $"Addon #{addon->Id}, Close: {close}");

        return CallbackHook!.Original(addon, valueCount, values, close);
    }

    public override void OnClose()
    {
        CallbackHook?.Dispose();
        CallbackHook = null;
        base.OnClose();
    }

    public override void Dispose()
    {
        CallbackHook?.Dispose();
        CallbackHook = null;
        base.Dispose();
    }
}
