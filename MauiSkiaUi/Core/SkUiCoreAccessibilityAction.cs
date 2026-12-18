using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace MauiSkiaUi.Core;

/// <summary>
/// A named action a screen reader offers on a Core node besides its tap (the Core form of <see cref="SkUiAccessibilityAction"/>;
/// <see cref="SkUiCoreNode.AccessibilityActions"/>). A plain object with change notification: without a <see cref="Text"/>, or
/// while its <see cref="Command"/> cannot execute, it is not offered, and changes of either follow at once.
/// </summary>
public sealed class SkUiCoreAccessibilityAction : INotifyPropertyChanged, ISkUiAccessibilityAction
{
    private static readonly PropertyChangedEventArgs CanExecuteChanged = new(SkUiAccessibilityActionSet.CanExecuteName);

    private SkUiWeakListener<SkUiCoreAccessibilityAction>? _commandListener;
    private string? _text;
    private ICommand? _command;
    private object? _commandParameter;

    /// <summary>Creates an action.</summary>
    public SkUiCoreAccessibilityAction() { }

    /// <summary>Creates an action read as <paramref name="text"/> that runs <paramref name="invoked"/>.</summary>
    public SkUiCoreAccessibilityAction(string text, Action invoked)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(invoked);
        _text = text;
        Invoked += (_, _) => invoked();
    }

    /// <summary>What the action is read as; without one it is not offered.</summary>
    public string? Text { get => _text; set => SetText(value); }

    /// <summary>Runs when the user chooses the action, before <see cref="Invoked"/>; while it cannot execute, the action is not offered.</summary>
    public ICommand? Command { get => _command; set => SetCommand(value); }

    /// <summary>Parameter passed to <see cref="Command"/>.</summary>
    public object? CommandParameter { get => _commandParameter; set => SetCommandParameter(value); }

    /// <summary>Raised when the user chooses the action, after <see cref="Command"/> ran.</summary>
    public event EventHandler<SkUiAccessibilityActionInvokedEventArgs>? Invoked;

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Sets <see cref="Text"/>.</summary>
    public SkUiCoreAccessibilityAction SetText(string? value) => Set(ref _text, value);

    /// <summary>Sets <see cref="Command"/>.</summary>
    public SkUiCoreAccessibilityAction SetCommand(ICommand? value)
    {
        // Weakly: a long-lived command must not keep the action alive.
        (_commandListener ??= new(this, static (action, change) =>
        {
            if (change.Kind == SkUiChangeKind.CanExecute)
                action.PropertyChanged?.Invoke(action, CanExecuteChanged);
        })).Listen(value);
        return Set(ref _command, value);
    }

    /// <summary>Sets <see cref="CommandParameter"/>.</summary>
    public SkUiCoreAccessibilityAction SetCommandParameter(object? value) => Set(ref _commandParameter, value);

    void ISkUiAccessibilityAction.RaiseInvoked(object element) => Invoked?.Invoke(this, new SkUiAccessibilityActionInvokedEventArgs(element));

    private SkUiCoreAccessibilityAction Set<T>(ref T field, T value, [CallerMemberName] string? setter = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return this;
        field = value;
        // Set<Name> → Name.
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(setter![3..]));
        return this;
    }
}
