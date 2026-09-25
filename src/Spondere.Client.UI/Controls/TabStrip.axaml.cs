using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.VisualTree;
using System;
using System.Collections;

namespace Spondere.Client.UI.Controls;

// Reusable horizontal tab strip with drag-to-reorder. Shared by the pane tab
// stripes (TabNodeView) and the viewport tab strip (MainWindow); consumers
// supply their own ItemTemplate (the tab "face"), so each styles its own tabs.
//
// Selection is owned here as an object reference (SelectedItem), never by
// index - so reordering never disturbs the active tab.
//
// The active state is applied as a class on each item's *container*
// (ContentPresenter), which is always realized - the consumer styles it with a
// descendant selector (e.g. "ContentPresenter.active Border.pane-tab"). This
// avoids depending on the template root being realized, which is not the case
// when the container is first prepared.
public partial class TabStrip : UserControl
{
    // Pointer travel (px) before a press becomes a reorder drag, so a plain
    // click still selects without starting a drag.
    private const double DragThreshold = 4;

    private const string ActiveClass = "active";

    public static readonly StyledProperty<IEnumerable?> ItemsSourceProperty =
        AvaloniaProperty.Register<TabStrip, IEnumerable?>(nameof(ItemsSource));

    public static readonly StyledProperty<object?> SelectedItemProperty =
        AvaloniaProperty.Register<TabStrip, object?>(nameof(SelectedItem), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<IDataTemplate?> ItemTemplateProperty =
        AvaloniaProperty.Register<TabStrip, IDataTemplate?>(nameof(ItemTemplate));

    // Typed, per-consumer reorder (e.g. (f, t) => vm.Viewports.Move(f, t)).
    // Keeps ObservableCollection<T>.Move's single-notify semantics without
    // reflection or duplicating the drag logic.
    public static readonly StyledProperty<Action<int, int>?> ReorderActionProperty =
        AvaloniaProperty.Register<TabStrip, Action<int, int>?>(nameof(ReorderAction));

    public IEnumerable? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public object? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public IDataTemplate? ItemTemplate
    {
        get => GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    public Action<int, int>? ReorderAction
    {
        get => GetValue(ReorderActionProperty);
        set => SetValue(ReorderActionProperty, value);
    }

    private object? _dragItem;
    private Point _start;
    private Point _grabOffset;
    private bool _dragging;
    private Control? _ghost;

    public TabStrip()
    {
        InitializeComponent();
    }

    private IList? Items => ItemsSource as IList;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ItemsSourceProperty || change.Property == ItemTemplateProperty)
            SyncItems();
        else if (change.Property == SelectedItemProperty)
            RefreshActive();
    }

    // ItemsControl is fed from code to avoid any namescope ambiguity between
    // this file and the consumer that owns the template.
    private void SyncItems()
    {
        if (TabItems is null)
            return;

        TabItems.ItemsSource = ItemsSource;
        TabItems.ItemTemplate = ItemTemplate;
    }

    private void OnContainerPrepared(object? sender, ContainerPreparedEventArgs e) => RefreshActive();

    // Pressing a tab selects it and arms a possible reorder drag.
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        object? item = ItemFromSource(e.Source as Visual);
        if (item is null)
            return;

        _dragItem = item;
        _start = e.GetPosition(this);
        _dragging = false;
        SelectedItem = item;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (_dragItem is null || Items is null)
            return;

        Point p = e.GetPosition(this);
        if (!_dragging)
        {
            if (Math.Abs(p.X - _start.X) < DragThreshold && Math.Abs(p.Y - _start.Y) < DragThreshold)
                return;

            _dragging = true;
            e.Pointer.Capture(this);
            StartGhost(e);
        }

        MoveGhost(e);

        int from = Items.IndexOf(_dragItem);
        if (from < 0)
            return;

        int to = Math.Clamp(IndexAt(p.X), 0, Items.Count - 1);
        if (to != from)
            ReorderAction?.Invoke(from, to);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        if (_dragItem is null)
            return;

        EndGhost();
        _dragItem = null;
        _dragging = false;
        e.Pointer.Capture(null);
    }

    // Mark the active item's container. The container is always realized, so
    // this is reliable at startup and after splits - unlike the template root.
    private void RefreshActive()
    {
        if (TabItems is null)
            return;

        IList? items = Items;
        for (int i = 0; i < TabItems.ItemCount; i++)
        {
            if (TabItems.ContainerFromIndex(i) is not { } container)
                continue;

            object? item = items is not null && i < items.Count ? items[i] : null;
            SetClass(container, ActiveClass, item is not null && ReferenceEquals(item, SelectedItem));
        }
    }

    private static void SetClass(Control control, string name, bool on)
    {
        if (on)
        {
            if (!control.Classes.Contains(name))
                control.Classes.Add(name);
        }
        else
        {
            control.Classes.Remove(name);
        }
    }

    // Insertion index for a pointer x: the first tab whose horizontal center
    // is past the pointer.
    private int IndexAt(double x)
    {
        int count = TabItems.ItemCount;
        for (int i = 0; i < count; i++)
        {
            if (TabItems.ContainerFromIndex(i) is not Control container)
                continue;

            Point? topLeft = container.TranslatePoint(new Point(0, 0), this);
            if (topLeft is null)
                continue;

            if (x < topLeft.Value.X + container.Bounds.Width / 2)
                return i;
        }

        return count;
    }

    // The item whose container contains the pressed visual.
    private object? ItemFromSource(Visual? source)
    {
        IList? items = Items;
        if (items is null)
            return null;

        while (source is not null)
        {
            if (source is ContentPresenter presenter && presenter.DataContext is not null && items.Contains(presenter.DataContext))
                return presenter.DataContext;

            source = source.GetVisualParent();
        }

        return null;
    }

    private Control? ContainerOf(object item)
    {
        IList? items = Items;
        if (items is null)
            return null;

        int index = items.IndexOf(item);
        return index >= 0 ? TabItems.ContainerFromIndex(index) : null;
    }

    // The ghost floats on the window's overlay layer, so it renders above all
    // panes and is never clipped by the stripe. Its appearance is a global
    // style (Border.tab-ghost) because the overlay layer is outside every
    // control's style scope; the face content still comes from ItemTemplate.
    private void StartGhost(PointerEventArgs e)
    {
        if (_dragItem is null || ItemTemplate is null)
            return;

        OverlayLayer? layer = OverlayLayer.GetOverlayLayer(this);
        if (layer is null)
            return;

        var face = new ContentPresenter
        {
            Content = _dragItem,
            ContentTemplate = ItemTemplate,
            IsHitTestVisible = false
        };

        var border = new Border { Child = face, IsHitTestVisible = false };
        border.Classes.Add("tab-ghost");
        _ghost = border;
        layer.Children.Add(border);

        Point pointerInLayer = e.GetPosition(layer);
        Point? origin = ContainerOf(_dragItem)?.TranslatePoint(new Point(0, 0), layer);
        _grabOffset = origin is not null
            ? new Point(pointerInLayer.X - origin.Value.X, pointerInLayer.Y - origin.Value.Y)
            : new Point(0, 0);

        Canvas.SetLeft(border, pointerInLayer.X - _grabOffset.X);
        Canvas.SetTop(border, pointerInLayer.Y - _grabOffset.Y);
    }

    private void MoveGhost(PointerEventArgs e)
    {
        if (_ghost is null)
            return;

        if (OverlayLayer.GetOverlayLayer(this) is not { } layer)
            return;

        Point p = e.GetPosition(layer);
        Canvas.SetLeft(_ghost, p.X - _grabOffset.X);
        Canvas.SetTop(_ghost, p.Y - _grabOffset.Y);
    }

    private void EndGhost()
    {
        if (_ghost is null)
            return;

        if (OverlayLayer.GetOverlayLayer(this) is { } layer)
            layer.Children.Remove(_ghost);

        _ghost = null;
    }
}
