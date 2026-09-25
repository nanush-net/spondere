using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Spondere.Client.UI.Layout;
using System;
using System.ComponentModel;

namespace Spondere.Client.UI.Views;

public partial class SplitNodeView : UserControl
{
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

        var hairline = (Avalonia.Media.IBrush?)Application.Current?.FindResource("HairlineBrush");

        // Splitter: transparent hit area for easy dragging, with a 1px hairline visual overlaid
        double hitSize = (double)(Application.Current?.FindResource("SplitterHitSize") ?? 8.0);
        GridSplitter splitter = new()
        {
            Background = Avalonia.Media.Brushes.Transparent,
            ResizeDirection = isVertical ? GridResizeDirection.Rows : GridResizeDirection.Columns
        };
        Border splitterLine = new()
        {
            Background = hairline,
            IsHitTestVisible = false
        };

        if (isVertical)
        {
            splitter.Height = hitSize;
            splitter.MinHeight = hitSize;
            splitterLine.Height = 1;
            splitterLine.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            splitterLine.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        }
        else
        {
            splitter.Width = hitSize;
            splitter.MinWidth = hitSize;
            splitterLine.Width = 1;
            splitterLine.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
            splitterLine.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
        }

        Border firstBorder = new() { Child = firstControl };
        Border secondBorder = new() { Child = secondControl };

        Grid grid = new();

        if (isVertical)
        {
            grid.ColumnDefinitions = new ColumnDefinitions("*");
            grid.RowDefinitions = new RowDefinitions("*,Auto,*");
            Grid.SetRow(firstBorder, 0);
            Grid.SetRow(splitter, 1);
            Grid.SetRow(secondBorder, 2);
        }
        else
        {
            grid.ColumnDefinitions = new ColumnDefinitions("*,Auto,*");
            grid.RowDefinitions = new RowDefinitions("*");
            Grid.SetColumn(firstBorder, 0);
            Grid.SetColumn(splitter, 1);
            Grid.SetColumn(secondBorder, 2);
        }

        grid.Children.Add(firstBorder);
        grid.Children.Add(splitter);
        grid.Children.Add(secondBorder);

        // Overlay the 1px hairline in the same cell as the splitter (on top, non-interactive)
        if (isVertical)
            Grid.SetRow(splitterLine, 1);
        else
            Grid.SetColumn(splitterLine, 1);
        grid.Children.Add(splitterLine);

        Content = grid;
    }

    protected override void OnDetachedFromLogicalTree(Avalonia.LogicalTree.LogicalTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromLogicalTree(e);
        if (DataContext is INotifyPropertyChanged npc)
            npc.PropertyChanged -= OnSplitNodePropertyChanged;
    }
}