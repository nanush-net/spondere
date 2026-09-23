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

        GridSplitter splitter = new()
        {
            Background = (Avalonia.Media.IBrush?)Application.Current?.FindResource("HairlineBrush"),
            ResizeDirection = isVertical ? GridResizeDirection.Rows : GridResizeDirection.Columns
        };
        if (isVertical)
            splitter.Height = 4;
        else
            splitter.Width = 4;

        Border firstBorder = new()
        {
            Background = (Avalonia.Media.IBrush?)Application.Current?.FindResource("Bg1Brush"),
            Margin = new Avalonia.Thickness(2),
            Child = firstControl
        };
        Border secondBorder = new()
        {
            Background = (Avalonia.Media.IBrush?)Application.Current?.FindResource("Bg1Brush"),
            Margin = new Avalonia.Thickness(2),
            Child = secondControl
        };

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

        Content = grid;
    }

    protected override void OnDetachedFromLogicalTree(Avalonia.LogicalTree.LogicalTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromLogicalTree(e);
        if (DataContext is INotifyPropertyChanged npc)
            npc.PropertyChanged -= OnSplitNodePropertyChanged;
    }
}