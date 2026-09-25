using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Lucide.Avalonia;
using Spondere.Client.UI.Layout;
using System;
using System.ComponentModel;

namespace Spondere.Client.UI.Views;

public partial class SplitNodeView : UserControl
{
    // The visible separator line is a single hairline.
    private const double LineThickness = 1;

    public SplitNodeView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (DataContext is INotifyPropertyChanged npc)
        {
            npc.PropertyChanged += OnSplitNodePropertyChanged;
        }

        RebuildGrid();
    }

    private void OnSplitNodePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SplitNode.First) or nameof(SplitNode.Second))
        {
            Dispatcher.UIThread.Post(RebuildGrid);
        }
    }

    private void RebuildGrid()
    {
        if (DataContext is not SplitNode split)
            return;

        bool isVertical = split.Orientation == SplitOrientation.Vertical;

        ContentControl firstControl = new() { Content = split.First };
        ContentControl secondControl = new() { Content = split.Second };
        Border firstBorder = new() { Child = firstControl };
        Border secondBorder = new() { Child = secondControl };

        var hairline = (IBrush?)Application.Current?.FindResource("HairlineBrush");
        double handleSize = (double)(Application.Current?.FindResource("SplitterHandleSize") ?? 14.0);

        // The drag handle: The splitter is sized to the handle band and centered in a 1px track,
        // so the panes stay visually flush (with no gap) while the handle overflows onto them. The
        // splitter is the topmost child, so the whole band is the hit area.
        // then a hair line is drawn to indicate the split, so the visual is a 1 px line while the handle is wider
        GridSplitter splitter = new()
        {
            Background = Brushes.Transparent,
            ResizeDirection = isVertical ? GridResizeDirection.Rows : GridResizeDirection.Columns
        };

        Border line = new()
        {
            Background = hairline,
            IsHitTestVisible = false
        };

        SetHandle(isVertical, splitter, handleSize);
        SetHandle(isVertical, line, LineThickness);

        Grid grid = SetGrid(isVertical, firstBorder, secondBorder, line, splitter);

        grid.Children.Add(firstBorder);
        grid.Children.Add(secondBorder);
        grid.Children.Add(line);
        grid.Children.Add(splitter); // topmost - owns the (overflowing) hit band

        Content = grid;
    }

    private static Grid SetGrid(bool isVertical, Border firstBorder, Border secondBorder, Border line, GridSplitter splitter)
    {
        Grid grid = new();

        Action<Control, int> setFunction = isVertical ? Grid.SetRow :  Grid.SetColumn;

        grid.ColumnDefinitions = new ColumnDefinitions(isVertical ? "*" : "*,1,*");
        grid.RowDefinitions = new RowDefinitions(isVertical ? "*,1,*" : "*");
        setFunction.Invoke(firstBorder, 0);
        setFunction.Invoke(secondBorder, 2);
        setFunction.Invoke(line, 1);
        setFunction.Invoke(splitter, 1);

        return grid;
    }

    // Sizes the handle along the split axis and centers it across the other,
    // so the splitter and the hairline stay flush with the 1px track.
    private static void SetHandle(bool isVertical, Control control, double size)
    {
        Action<Control, double> setSize = isVertical
            ? (c, v) => c.Height = v
            : (c, v) => c.Width = v;
        setSize.Invoke(control, size);

        control.HorizontalAlignment = isVertical
            ? Avalonia.Layout.HorizontalAlignment.Stretch
            : Avalonia.Layout.HorizontalAlignment.Center;
        control.VerticalAlignment = isVertical
            ? Avalonia.Layout.VerticalAlignment.Center
            : Avalonia.Layout.VerticalAlignment.Stretch;
    }

    protected override void OnDetachedFromLogicalTree(Avalonia.LogicalTree.LogicalTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromLogicalTree(e);
        if (DataContext is INotifyPropertyChanged npc)
            npc.PropertyChanged -= OnSplitNodePropertyChanged;
    }
}
