using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using MauiSkiaUi.Rendering;
using Microsoft.Maui.Dispatching;

namespace MauiSkiaUi;

/// <summary>A named screen reader action of either layer, as <see cref="SkUiAccessibilityActionSet{TAction}"/> uses it.</summary>
internal interface ISkUiAccessibilityAction : INotifyPropertyChanged
{
    string? Text { get; }

    ICommand? Command { get; }

    object? CommandParameter { get; }

    /// <summary>Raises the action's <c>Invoked</c> for <paramref name="element"/>.</summary>
    void RaiseInvoked(object element);
}

/// <summary>What the action types and their set share.</summary>
internal static class SkUiAccessibilityActionSet
{
    /// <summary>Raised as a property change when an action's command reports that it can or cannot execute any more.</summary>
    public const string CanExecuteName = "CanExecute";
}

/// <summary>
/// The app's named actions on one drawn view or Core node: offers them after the control's own, runs the one chosen, and tells
/// the surface's semantics when they change. Created with the first list, so nodes without actions hold nothing.
/// </summary>
/// <param name="owner">The view or node; it holds this object.</param>
/// <typeparam name="TAction">The layer's action type.</typeparam>
internal sealed class SkUiAccessibilityActionSet<TAction>(ISkUiRenderable owner) where TAction : class, ISkUiAccessibilityAction
{
    // Weak: a list in a resource dictionary, or an action in one, must not keep the owner alive.
    private SkUiWeakListener<SkUiAccessibilityActionSet<TAction>>? _listListener;
    private readonly List<SkUiWeakListener<SkUiAccessibilityActionSet<TAction>>> _actionListeners = [];
    /// <summary>The actions of the last populated info, in its order.</summary>
    private readonly List<TAction> _offered = [];
    /// <summary>How many actions of the control itself came before them.</summary>
    private int _ownCount;
    /// <summary>
    /// The owner's UI thread: lists, actions and commands may report changes from any thread. <c>null</c>: headless, or
    /// the owner was built off the UI thread and has not been read yet.
    /// </summary>
    private IDispatcher? _dispatcher;

    /// <summary>The app's list; <c>null</c>: none.</summary>
    public IList<TAction>? Actions { get; private set; }

    /// <summary>Uses <paramref name="actions"/> from now on.</summary>
    public void SetActions(IList<TAction>? actions)
    {
        if (ReferenceEquals(Actions, actions))
            return;
        Actions = actions;
        _dispatcher ??= Dispatcher.GetForCurrentThread();
        (_listListener ??= new(this, static (set, change) =>
        {
            if (change.Kind == SkUiChangeKind.Collection)
                set.OnUiThread(set.OnListChanged);
        })).Listen(actions as INotifyCollectionChanged);
        OnListChanged();
    }

    private void OnListChanged()
    {
        _offered.Clear(); // what left the list is not kept; the next read of the tree fills it again
        var count = 0;
        if (Actions is { } actions)
            for (var index = 0; index < actions.Count; index++) // no enumerator
            {
                if (actions[index] is not { } action)
                    continue;
                if (count == _actionListeners.Count)
                    _actionListeners.Add(new SkUiWeakListener<SkUiAccessibilityActionSet<TAction>>(this, static (set, change) => set.OnActionChanged(change)));
                var listener = _actionListeners[count++];
                if (!ReferenceEquals(listener.Source, action))
                    Release(listener.Source);
                listener.Listen(action);
            }
        for (var index = count; index < _actionListeners.Count; index++)
        {
            Release(_actionListeners[index].Source);
            _actionListeners[index].Listen(null);
        }
        InheritBindingContext(); // after the releases: an action that only moved has it back
        InvalidateSemantics();
    }

    private void OnActionChanged(in SkUiChange change)
    {
        if (change.PropertyName is nameof(ISkUiAccessibilityAction.Text) or nameof(ISkUiAccessibilityAction.Command)
            or nameof(ISkUiAccessibilityAction.CommandParameter) or SkUiAccessibilityActionSet.CanExecuteName)
            OnUiThread(InvalidateSemantics);
    }

    private void InvalidateSemantics() => SkUiSemantics.Invalidate(owner);

    private void OnUiThread(Action action)
    {
        if (_dispatcher is { IsDispatchRequired: true } dispatcher)
            dispatcher.Dispatch(action);
        else
            action();
    }

    /// <summary>The actions bind against the view's context (Core nodes have none).</summary>
    public void InheritBindingContext()
    {
        if (owner is not SkUiView view || Actions is not { } actions)
            return;
        for (var index = 0; index < actions.Count; index++)
            if (actions[index] is BindableObject action)
                BindableObject.SetInheritedBindingContext(action, view.BindingContext);
    }

    private void Release(object? action)
    {
        if (owner is SkUiView && action is BindableObject released)
            BindableObject.SetInheritedBindingContext(released, null);
    }

    /// <summary>Offers the actions after those the control itself put into <paramref name="info"/>.</summary>
    public void Populate(SkUiSemanticsInfo info)
    {
        _dispatcher ??= Dispatcher.GetForCurrentThread(); // the tree is read on the UI thread
        _offered.Clear();
        _ownCount = info.CustomActions?.Count ?? 0;
        if (Actions is not { } actions)
            return;
        for (var index = 0; index < actions.Count; index++)
            if (actions[index] is { } action && IsOffered(action))
            {
                _offered.Add(action);
                info.AddCustomAction(action.Text!);
            }
    }

    /// <summary>Whether the action at <paramref name="index"/> of the last populated info is the app's.</summary>
    public bool Contains(int index) => index >= _ownCount && index - _ownCount < _offered.Count;

    /// <summary>Runs the app's action at <paramref name="index"/> (<see cref="Contains"/>); <c>false</c> when it cannot run any more.</summary>
    public bool Perform(int index)
    {
        var action = _offered[index - _ownCount];
        // Views that share the list (a style) give its actions their context in turn: the one acted on counts now.
        if (owner is SkUiView view && action is BindableObject bindable)
            BindableObject.SetInheritedBindingContext(bindable, view.BindingContext);
        if (!IsOffered(action))
            return false;
        action.Command?.Execute(action.CommandParameter);
        action.RaiseInvoked(owner);
        return true;
    }

    /// <summary>Whether <paramref name="action"/> has a text and can run now.</summary>
    private static bool IsOffered(TAction action) =>
        !string.IsNullOrWhiteSpace(action.Text) && (action.Command is not { } command || command.CanExecute(action.CommandParameter));
}
