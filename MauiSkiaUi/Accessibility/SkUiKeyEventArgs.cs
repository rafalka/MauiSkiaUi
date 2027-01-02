namespace MauiSkiaUi;

/// <summary>A key of a hardware keyboard, as <see cref="SkUiView.KeyDown"/> reports it. More may be added.</summary>
public enum SkUiKey
{
    /// <summary>None: never reported.</summary>
    None,
    /// <summary>Tab.</summary>
    Tab,
    /// <summary>Enter (Return), also the number pad's.</summary>
    Enter,
    /// <summary>The space bar.</summary>
    Space,
    /// <summary>Escape.</summary>
    Escape,
    /// <summary>The left arrow.</summary>
    Left,
    /// <summary>The up arrow.</summary>
    Up,
    /// <summary>The right arrow.</summary>
    Right,
    /// <summary>The down arrow.</summary>
    Down,
    /// <summary>Page Up.</summary>
    PageUp,
    /// <summary>Page Down.</summary>
    PageDown,
    /// <summary>Home.</summary>
    Home,
    /// <summary>End.</summary>
    End,
    /// <summary>Backspace (Delete on Mac keyboards).</summary>
    Backspace,
    /// <summary>The forward Delete key.</summary>
    Delete,
    /// <summary>Insert (not on Mac keyboards).</summary>
    Insert,
    /// <summary>A character key, such as a letter or a digit: see <see cref="SkUiKeyEventArgs.Character"/>.</summary>
    Character
}

/// <summary>A key went down while a drawn element had keyboard focus.</summary>
/// <param name="key">The key.</param>
/// <param name="modifiers">The modifier keys held.</param>
/// <param name="isRepeat">Whether the key is held down and repeats.</param>
/// <param name="character">The character of a <see cref="SkUiKey.Character"/> key.</param>
public sealed class SkUiKeyEventArgs(SkUiKey key, SkUiKeyModifiers modifiers = SkUiKeyModifiers.None, bool isRepeat = false, char character = '\0') : EventArgs
{
    /// <summary>The key.</summary>
    public SkUiKey Key { get; } = key;

    /// <summary>The modifier keys held.</summary>
    public SkUiKeyModifiers Modifiers { get; } = modifiers;

    /// <summary>Whether the key is held down and repeats. Apple platforms report a held key once, so <c>false</c> there.</summary>
    public bool IsRepeat { get; } = isRepeat;

    /// <summary>
    /// The character of a <see cref="SkUiKey.Character"/> key, otherwise 0. Compare letters ignoring case: Windows reports them in upper
    /// case whatever Shift says, and with Control or Command they are in lower case. Windows reports letters and digits only.
    /// </summary>
    public char Character { get; } = character;

    /// <summary>
    /// Set it when the key was used: no element further out gets it, and it does nothing else (move the focus, activate, scroll).
    /// </summary>
    public bool Handled { get; set; }
}
