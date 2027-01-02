using MauiSkiaUi;
using MauiSkiaUi.Core;
using SkiaSharp;

namespace MauiSkiaUiDemo;

/// <summary>
/// Controls of an app's own that take keyboard focus and handle keys (<see cref="SkUiView.KeyDown"/>, <c>OnKeyDown</c>,
/// <c>TakesKeyboardFocus</c>), on both layers: a board whose marked cell moves with the arrow keys. The layout around them hears the keys
/// they leave, as a page's shortcuts do.
/// </summary>
public sealed class KeyboardDemoPage : ComponentDemoPage
{
    private const string TakesFocus = "TakesKeyboardFocus";
    private const double BoardWidth = BoardModel.Columns * BoardModel.CellSize + 24;
    private readonly BoardView _board = new() { HeightRequest = BoardModel.Rows * BoardModel.CellSize };
    private readonly CoreBoard _coreBoard = new();
    private bool _isHandledFirst;
    private int _keys;

    public KeyboardDemoPage() : base("Keys for own controls", new SkUiVerticalStackLayout { Spacing = 10, Padding = new Thickness(12) },
        widthRange: (BoardWidth, BoardWidth + 120, BoardWidth))
    {
        var page = (SkUiVerticalStackLayout)SkiaControl;
        SemanticProperties.SetDescription(_board, "Board");
        _board.AutomationId = "Board";
        _coreBoard.SetSemanticDescription("Core board").SetAutomationId("CoreBoard");
        page.Children.Add(_board);
        page.Children.Add(new SkUiCoreHost { HeightRequest = BoardModel.Rows * BoardModel.CellSize }.SetContent(_coreBoard));
        page.Children.Add(new SkUiEntry { Placeholder = "A text field", AutomationId = "BoardEntry" });

        // What no control inside used comes out here.
        page.KeyDown += (_, args) =>
        {
            var key = Describe(args);
            if (args is { Key: SkUiKey.Character, Character: 'r' or 'R', Modifiers: SkUiKeyModifiers.None })
            {
                ResetBoards();
                args.Handled = true;
                Feedback("R: back to the first cells");
                return;
            }
            Feedback($"{key}: left by the control");
        };
        // An app's handler comes before the control's own.
        _board.KeyDown += (_, args) =>
        {
            if (!_isHandledFirst || args.Key != SkUiKey.Down)
                return;
            args.Handled = true;
            Feedback($"{Describe(args)}: taken before the board");
        };
        _board.Model.Changed += () => Feedback($"Board: {_board.Model}");
        _coreBoard.Model.Changed += () => Feedback($"Core board: {_coreBoard.Model}");

        Toggle(TakesFocus, true, value => { _board.TakesKeys = value; _coreBoard.TakesKeys = value; }, () => _board.TakesKeys && _coreBoard.TakesKeys);
        Toggle(nameof(SkUiKeyEventArgs.Handled), false, value => _isHandledFirst = value, () => _isHandledFirst);
        Toggle("Right to left", false, value => page.FlowDirection = value ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, () => page.FlowDirection == FlowDirection.RightToLeft);
        ActionButton("Focus the board", () => _board.Focus());
        ActionButton("Focus the Core board", () => _coreBoard.Focus());
        OnReset(() =>
        {
            _keys = 0;
            ResetBoards();
        });
    }

    private void ResetBoards()
    {
        _board.Model.Reset();
        _coreBoard.Model.Reset();
        _board.InvalidatePaint();
        _coreBoard.InvalidatePaint();
    }

    /// <summary>The key, numbered, so that the same one again shows.</summary>
    private string Describe(SkUiKeyEventArgs args) => $"{++_keys}. " +
        (args.Modifiers == SkUiKeyModifiers.None ? "" : $"{args.Modifiers} + ") + (args.Key == SkUiKey.Character ? $"'{args.Character}'" : args.Key.ToString()) + (args.IsRepeat ? " (held)" : "");

    /// <summary>The board of both layers: a current cell that the arrow keys, Home and End move, and marks that Space and Enter set.</summary>
    private sealed class BoardModel
    {
        public const int Columns = 7;
        public const int Rows = 3;
        public const double CellSize = 40;
        private readonly bool[] _marks = new bool[Columns * Rows];
        private int _column;
        private int _row;

        public event Action? Changed;

        public void Reset()
        {
            (_column, _row) = (0, 0);
            Array.Clear(_marks);
        }

        /// <summary>Returns whether the key was used: at an edge it goes on, and scrolls the page.</summary>
        public bool OnKeyDown(SkUiKeyEventArgs args, bool rightToLeft)
        {
            if (args.Modifiers != SkUiKeyModifiers.None)
                return false;
            var (column, row) = (_column, _row);
            var forward = rightToLeft ? -1 : 1;
            switch (args.Key)
            {
                case SkUiKey.Left: column -= forward; break;
                case SkUiKey.Right: column += forward; break;
                case SkUiKey.Up: row--; break;
                case SkUiKey.Down: row++; break;
                case SkUiKey.Home: column = 0; break;
                case SkUiKey.End: column = Columns - 1; break;
                case SkUiKey.Space or SkUiKey.Enter: // else they tap the board, as it takes taps
                    _marks[_row * Columns + _column] ^= !args.IsRepeat;
                    Changed?.Invoke();
                    return true;
                default: return false;
            }
            return MoveTo(column, row);
        }

        public bool MoveTo(double x, double y, double width, bool rightToLeft) =>
            MoveTo((int)Math.Floor((rightToLeft ? width - x : x) / CellSize), (int)Math.Floor(y / CellSize));

        private bool MoveTo(int column, int row)
        {
            if (column is < 0 or >= Columns || row is < 0 or >= Rows)
                return false;
            (_column, _row) = (column, row);
            Changed?.Invoke();
            return true;
        }

        public void Paint(SKCanvas canvas, double width, bool isFocused, bool rightToLeft)
        {
            using var paint = new SKPaint { IsAntialias = true };
            for (var row = 0; row < Rows; row++)
                for (var column = 0; column < Columns; column++)
                {
                    var left = (float)(rightToLeft ? width - (column + 1) * CellSize : column * CellSize);
                    var cell = SKRect.Create(left + 2, (float)(row * CellSize) + 2, (float)CellSize - 4, (float)CellSize - 4);
                    var isCurrent = column == _column && row == _row;
                    paint.Color = !isCurrent ? new SKColor(0xFFDCE3E3) : isFocused ? new SKColor(0xFF0B7A75) : new SKColor(0xFF8FA6A5);
                    canvas.DrawRoundRect(cell, 6, 6, paint);
                    if (!_marks[row * Columns + column])
                        continue;
                    paint.Color = new SKColor(0xFFE0A030);
                    canvas.DrawCircle(cell.MidX, cell.MidY, 7, paint);
                }
        }

        public override string ToString() => $"column {_column + 1}, row {_row + 1}{(_marks[_row * Columns + _column] ? ", marked" : "")}";
    }

    private sealed class BoardView : SkUiView
    {
        public BoardModel Model { get; } = new();

        public bool TakesKeys { get; set { field = value; RevalidateFocus(); } } = true;

        protected internal override bool TakesKeyboardFocus => TakesKeys;

        protected override void OnKeyDown(SkUiKeyEventArgs args)
        {
            base.OnKeyDown(args); // the app's handlers first
            if (args.Handled || !Model.OnKeyDown(args, IsRightToLeft))
                return;
            args.Handled = true;
            InvalidatePaint();
        }

        protected override void OnKeyboardFocusChanged(bool focused, bool ringVisible)
        {
            base.OnKeyboardFocusChanged(focused, ringVisible);
            InvalidatePaint(); // the current cell has another color
        }

        protected override void OnTapped(SkUiTappedEventArgs args)
        {
            base.OnTapped(args);
            Focus();
            Model.MoveTo(args.Position.X, args.Position.Y, Width, IsRightToLeft);
            InvalidatePaint();
        }

        public BoardView() => Tapped += static (_, _) => { }; // takes taps

        protected override void OnPaintContent(SKCanvas canvas)
        {
            base.OnPaintContent(canvas);
            Model.Paint(canvas, Width, IsFocused, IsRightToLeft);
        }
    }

    private sealed class CoreBoard : SkUiCoreNode
    {
        public BoardModel Model { get; } = new();

        public bool TakesKeys { get; set { field = value; RevalidateFocus(); } } = true;

        public CoreBoard() => Tapped += (_, args) =>
        {
            Focus();
            Model.MoveTo(args.Position.X, args.Position.Y, Frame.Width, IsRightToLeft);
            InvalidatePaint();
        };

        protected internal override bool TakesKeyboardFocus => TakesKeys;

        protected override void OnKeyDown(SkUiKeyEventArgs args)
        {
            base.OnKeyDown(args);
            if (args.Handled || !Model.OnKeyDown(args, IsRightToLeft))
                return;
            args.Handled = true;
            InvalidatePaint();
        }

        protected override void OnKeyboardFocusChanged(bool focused, bool ringVisible)
        {
            base.OnKeyboardFocusChanged(focused, ringVisible);
            InvalidatePaint();
        }

        protected override void OnPaintContent(SKCanvas canvas)
        {
            base.OnPaintContent(canvas);
            Model.Paint(canvas, Frame.Width, IsFocused, IsRightToLeft);
        }
    }
}
