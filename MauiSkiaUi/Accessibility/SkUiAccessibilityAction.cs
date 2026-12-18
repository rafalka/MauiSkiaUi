using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;

namespace MauiSkiaUi;

/// <summary>
/// A named action a screen reader offers on a drawn element besides its tap ("Archive", "Add to cart"): in TalkBack's actions
/// menu and VoiceOver's actions rotor. UI Automation has no such actions, so Windows offers none: keep another way to each of
/// them there. Set a list on a drawn view (<see cref="SkUiAccessibility.CustomActionsProperty"/>); Core nodes take
/// <see cref="Core.SkUiCoreAccessibilityAction"/>s.
/// </summary>
/// <remarks>
/// An action without a <see cref="Text"/>, or whose <see cref="Command"/> cannot execute, is not offered; changes of either
/// follow at once. Bindings resolve against the view's binding context.
/// </remarks>
public class SkUiAccessibilityAction : BindableObject, ISkUiAccessibilityAction
{
    /// <summary>The declaring type of this class's bindable properties (see <see cref="SkUiBindable.DeclaringTypeMembers"/>).</summary>
    [DynamicallyAccessedMembers(SkUiBindable.DeclaringTypeMembers)]
    private static Type BindableDeclaringType => typeof(SkUiAccessibilityAction);

    private SkUiWeakListener<SkUiAccessibilityAction>? _commandListener;

    /// <summary>Bindable <see cref="Text"/>.</summary>
    public static readonly BindableProperty TextProperty = BindableProperty.Create(nameof(Text), typeof(string), BindableDeclaringType, null);

    /// <summary>Bindable <see cref="Command"/>.</summary>
    public static readonly BindableProperty CommandProperty = BindableProperty.Create(nameof(Command), typeof(ICommand), BindableDeclaringType, null,
        propertyChanged: (action, _, value) => ((SkUiAccessibilityAction)action).OnCommandChanged((ICommand?)value));

    /// <summary>Bindable <see cref="CommandParameter"/>.</summary>
    public static readonly BindableProperty CommandParameterProperty = BindableProperty.Create(nameof(CommandParameter), typeof(object), BindableDeclaringType, null);

    /// <summary>Creates an action.</summary>
    public SkUiAccessibilityAction() { }

    /// <summary>Creates an action read as <paramref name="text"/> that runs <paramref name="invoked"/>.</summary>
    public SkUiAccessibilityAction(string text, Action invoked)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(invoked);
        Text = text;
        Invoked += (_, _) => invoked();
    }

    /// <summary>What the action is read as; without one it is not offered.</summary>
    public string? Text { get => (string?)GetValue(TextProperty); set => SetValue(TextProperty, value); }

    /// <summary>Runs when the user chooses the action, before <see cref="Invoked"/>; while it cannot execute, the action is not offered.</summary>
    public ICommand? Command { get => (ICommand?)GetValue(CommandProperty); set => SetValue(CommandProperty, value); }

    /// <summary>Parameter passed to <see cref="Command"/>.</summary>
    public object? CommandParameter { get => GetValue(CommandParameterProperty); set => SetValue(CommandParameterProperty, value); }

    /// <summary>Sets <see cref="Text"/>.</summary>
    public SkUiAccessibilityAction SetText(string? value) { Text = value; return this; }

    /// <summary>Sets <see cref="Command"/>.</summary>
    public SkUiAccessibilityAction SetCommand(ICommand? value) { Command = value; return this; }

    /// <summary>Sets <see cref="CommandParameter"/>.</summary>
    public SkUiAccessibilityAction SetCommandParameter(object? value) { CommandParameter = value; return this; }

    /// <summary>Raised when the user chooses the action, after <see cref="Command"/> ran.</summary>
    public event EventHandler<SkUiAccessibilityActionInvokedEventArgs>? Invoked;

    void ISkUiAccessibilityAction.RaiseInvoked(object element) => Invoked?.Invoke(this, new SkUiAccessibilityActionInvokedEventArgs(element));

    // Weakly: a long-lived command must not keep the action (and what it is bound to) alive.
    private void OnCommandChanged(ICommand? command) => (_commandListener ??= new(this, static (action, change) =>
    {
        if (change.Kind == SkUiChangeKind.CanExecute)
            action.OnPropertyChanged(SkUiAccessibilityActionSet.CanExecuteName);
    })).Listen(command);
}

/// <summary>Which element a <see cref="SkUiAccessibilityAction"/> was chosen on.</summary>
/// <param name="element">The drawn view or Core node.</param>
public sealed class SkUiAccessibilityActionInvokedEventArgs(object element) : EventArgs
{
    /// <summary>
    /// The drawn view (<see cref="SkUiView"/>) or Core node (<see cref="Core.SkUiCoreNode"/>) that has the action: which one,
    /// when several share a list (a style).
    /// </summary>
    public object Element { get; } = element;
}

/// <summary>A list of <see cref="SkUiAccessibilityAction"/>s whose changes are followed; the type to write in a XAML resource or style.</summary>
public sealed class SkUiAccessibilityActions : ObservableCollection<SkUiAccessibilityAction>;
