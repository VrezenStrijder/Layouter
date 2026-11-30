using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Layouter.Models;
using Layouter.Utility;

namespace Layouter.Views
{
    /// <summary>
    /// 侧出栏卡片视图：真实图标网格 + 标题条 + 图钉
    /// </summary>
    /// <remarks>
    /// 侧出栏面板与「钉住」后的悬浮卡片共用同一份视觉与交互，
    /// 差别只在于是否允许拖动标题条（<see cref="Detached"/>）。
    /// </remarks>
    public partial class SideOutCardView : UserControl
    {
        public static readonly DependencyProperty ItemProperty =
            DependencyProperty.Register(nameof(Item), typeof(SideOutCardItem), typeof(SideOutCardView),
                new PropertyMetadata(null, OnItemChanged));

        /// <summary>是否已脱离侧出栏（钉住的悬浮卡片），此时标题条用于拖动</summary>
        public static readonly DependencyProperty DetachedProperty =
            DependencyProperty.Register(nameof(Detached), typeof(bool), typeof(SideOutCardView),
                new PropertyMetadata(false, OnDetachedChanged));

        public SideOutCardView()
        {
            InitializeComponent();
            UpdateHeaderToolTip();
        }

        /// <summary>卡片数据</summary>
        public SideOutCardItem? Item
        {
            get => (SideOutCardItem?)GetValue(ItemProperty);
            set => SetValue(ItemProperty, value);
        }

        /// <summary>是否已脱离侧出栏（钉住的悬浮卡片）</summary>
        public bool Detached
        {
            get => (bool)GetValue(DetachedProperty);
            set => SetValue(DetachedProperty, value);
        }

        private static void OnItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is SideOutCardView view)
            {
                view.DataContext = e.NewValue;
            }
        }

        private static void OnDetachedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is SideOutCardView view)
            {
                view.UpdateHeaderToolTip();
            }
        }

        private void UpdateHeaderToolTip()
        {
            HeaderBar.ToolTip = Detached ? "按住标题条可拖动这张卡片" : "点击把该分区置于最前";
            HeaderBar.Cursor = Detached ? Cursors.SizeAll : Cursors.Hand;
        }

        private void Card_MouseEnter(object sender, MouseEventArgs e)
        {
            if (Item != null)
            {
                Item.Hovered?.Invoke(Item);
            }
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!Detached || IsInsidePinButton(e.OriginalSource as DependencyObject))
            {
                return;
            }

            e.Handled = true;

            try
            {
                Window.GetWindow(this)?.DragMove();
            }
            catch (InvalidOperationException)
            {
                // 鼠标已经松开时 DragMove 会抛异常，忽略即可
            }
        }

        private void Header_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (Detached || IsInsidePinButton(e.OriginalSource as DependencyObject))
            {
                return;
            }

            e.Handled = true;

            if (Item != null)
            {
                Item.ActivateRequested?.Invoke(Item);
            }
        }

        /// <summary>
        /// 双击图标：与分区里的双击行为一致，直接打开
        /// </summary>
        private void Icon_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2 || sender is not FrameworkElement element)
            {
                return;
            }

            if (element.DataContext is DesktopIcon icon && Item != null)
            {
                e.Handled = true;
                Item.OpenIcon?.Invoke(icon);
            }
        }

        /// <summary>
        /// 右键图标：优先使用 Windows 系统菜单，失败时退回到简化的「打开」
        /// </summary>
        private void Icon_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement element || element.DataContext is not DesktopIcon icon)
            {
                return;
            }

            Window? owner = Window.GetWindow(this);

            if (owner == null)
            {
                return;
            }

            e.Handled = true;

            bool shown = false;

            try
            {
                shown = ShellContextMenu.ShowContextMenuForIcon(icon, e.GetPosition(owner), owner);
            }
            catch (Exception ex)
            {
                Log.Information($"侧出栏显示系统右键菜单失败: {ex.Message}");
            }

            if (!shown)
            {
                ShowFallbackIconMenu(icon, element);
            }
        }

        private void ShowFallbackIconMenu(DesktopIcon icon, FrameworkElement target)
        {
            var menu = new ContextMenu
            {
                PlacementTarget = target,
                Placement = PlacementMode.MousePoint
            };

            var openItem = new MenuItem { Header = "打开" };
            openItem.Click += (s, e) => Item?.OpenIcon?.Invoke(icon);
            menu.Items.Add(openItem);

            menu.IsOpen = true;
        }

        private void Pin_Click(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (Item != null)
            {
                Item.PinToggleRequested?.Invoke(Item);
            }
        }

        private bool IsInsidePinButton(DependencyObject? source)
        {
            while (source != null)
            {
                if (ReferenceEquals(source, PinButton))
                {
                    return true;
                }

                source = source is Visual
                    ? VisualTreeHelper.GetParent(source)
                    : LogicalTreeHelper.GetParent(source);
            }

            return false;
        }
    }
}
