using Avalonia.Input;
using Blast.Core.Results;

namespace RegistryManager.Fluent.Plugin;

internal sealed class RegistrySearchOperation : SearchOperationBase
{
    public RegistryOperationKind RegistryOperationKind { get; }

    public RegistrySearchOperation(
        RegistryOperationKind operationKind,
        string operationName,
        string description,
        string iconGlyph,
        KeyGesture? keyGesture = null,
        bool requiresConfirmation = false,
        bool hideMainWindow = true) : base(operationName, description, iconGlyph)
    {
        RegistryOperationKind = operationKind;
        RequiresUserConfirmation = requiresConfirmation;
        HideMainWindow = hideMainWindow;
        if (keyGesture != null)
            KeyGesture = keyGesture;
    }
}
