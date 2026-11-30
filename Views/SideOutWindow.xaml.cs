using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Layouter.Models;
using Layouter.Utility;
using static System.Windows.Win32;

namespace Layouter.Views
{
    /// <summary>
    /// 侧出栏窗口：从屏幕边缘滑出的分区卡片面板
    /// </summary>
    /// <remarks>
    /// 面板只展示分区里的图标与标题，不影响桌面上分区本身的显示；
    /// 点击卡片标题把分区临时置前，点击图钉把卡片钉成独立悬浮窗。
    /// </remarks>
    public partial class SideOutWindow : Window
    {
        /// <summary>面板宽度（DIP）</summary>
        private const double PanelWidthDip = 380;

        /// <summary>卡片高度（DIP）</summary>
        private const double CardHeightDip = 200;

        /// <summary>卡片宽度（DIP）</summary>
        private const double CardWidthDip = 340;

        /// <summary>堆叠布局上下保留的空隙（DIP）</summary>
        private const double StackVerticalMargin = 28;

        /// <summary>激活卡片的层级，保证它压在其他卡片之上</summary>
        private const int ActiveZIndex = 9000;

        /// <summary>刚显示的一小段时间内不响应「点击外部」，避免激活过程中的误判</summary>
        private const int OutsideClickGuardMilliseconds = 250;

        private SideOutSettings settings = new SideOutSettings();
        private ObservableCollection<SideOutCardItem> cards = new ObservableCollection<SideOutCardItem>();
        private SideOutPlacement placement;

        /// <summary>当前处于最上层的那张卡片</summary>
        private SideOutCardItem? activeCard;

        private bool isHiding;
        private DateTime shownAtUtc;

        /// <summary>唤出侧出栏前的活动窗口，按 Esc 收起时把焦点还回去</summary>
        private IntPtr previousForeground;

        /// <summary>点击了某张卡片</summary>
        public event EventHandler<SideOutCardItem>? CardSelected;

        /// <summary>点击了图钉：请求把卡片钉成独立悬浮窗（屏幕物理像素坐标 + DPI 比例）</summary>
        public event Action<SideOutCardItem, int, int, double>? PinRequested;

        public SideOutWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 显示侧出栏
        /// </summary>
        public void ShowPanel(IReadOnlyList<SideOutCardItem> items, SideOutSettings current, SideOutPlacement area)
        {
            settings = current ?? new SideOutSettings();
            placement = area;

            cards = new ObservableCollection<SideOutCardItem>(items ?? Array.Empty<SideOutCardItem>());

            foreach (SideOutCardItem card in cards)
            {
                card.Hovered = SetActiveCard;
                card.ActivateRequested = OnCardActivate;
                card.PinToggleRequested = OnCardPinToggle;
            }

            activeCard = null;

            bool stacked = settings.ResolveLayout() == SideOutLayout.Stacked;

            StackedHost.Visibility = stacked ? Visibility.Visible : Visibility.Collapsed;
            ExpandedScroll.Visibility = stacked ? Visibility.Collapsed : Visibility.Visible;

            // 先算好每张卡片的位置再挂 ItemsSource，确保首次绑定时取到的就是最终位置
            if (stacked)
            {
                ApplyStackLayout();
            }
            else
            {
                EmptyHintHost.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            StackedItems.ItemsSource = stacked ? cards : null;
            ExpandedItems.ItemsSource = stacked ? null : cards;

            // 上一次收起动画可能还没走完，先清掉动画再设置初始值
            Root.BeginAnimation(OpacityProperty, null);
            RootTransform.BeginAnimation(TranslateTransform.XProperty, null);

            Root.Opacity = 0;
            RootTransform.X = GetSlideOffset();

            isHiding = false;
            shownAtUtc = DateTime.UtcNow;

            previousForeground = GetForegroundWindow();
            if (previousForeground == new WindowInteropHelper(this).Handle)
            {
                previousForeground = IntPtr.Zero;
            }

            // 先用 DIP 估一个位置，减少首帧跳动
            Width = PanelWidthDip;
            Height = Math.Max(CardHeightDip, area.PixelHeight / area.DpiScale);
            Left = area.PixelLeft / area.DpiScale;
            Top = area.PixelTop / area.DpiScale;

            Show();

            // 再用物理像素精确贴边，抵消多显示器 / 不同缩放比例下的换算误差
            IntPtr handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                SetWindowPos(handle, HWND_TOPMOST, area.PixelLeft, area.PixelTop,
                    area.PixelWidth, area.PixelHeight, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            }

            Activate();

            // 后台进程直接 Activate 可能被前台锁拒绝，拿不到焦点就收不到 Esc / 失焦事件
            if (handle != IntPtr.Zero && GetForegroundWindow() != handle)
            {
                ForceForegroundWindow(handle);
            }

            Focus();

            // 默认让第一张卡片处于最上层，避免刚唤出时没有「当前卡片」
            if (cards.Count > 0)
            {
                SetActiveCard(cards[0]);
            }

            PlayShowAnimation();

            Log.Information($"侧出栏窗口: 显示完成 handle={handle} foreground={GetForegroundWindow()} topmost={Topmost} 尺寸={ActualWidth}x{ActualHeight}");
        }

        /// <summary>
        /// 收起侧出栏
        /// </summary>
        /// <param name="animate">是否播放收起动画</param>
        /// <param name="restoreFocus">是否把焦点还给唤出侧出栏前的窗口</param>
        public void HidePanel(bool animate, bool restoreFocus)
        {
            if (!IsVisible || isHiding)
            {
                Log.Information($"侧出栏窗口: 忽略收起请求 visible={IsVisible} hiding={isHiding}");
                return;
            }

            Log.Information($"侧出栏窗口: 开始收起 animate={animate} restoreFocus={restoreFocus}");
            isHiding = true;

            if (!animate || settings.ResolveAnimation() == SideOutAnimation.None)
            {
                CompleteHide(restoreFocus);
                return;
            }

            var duration = TimeSpan.FromMilliseconds(130);
            var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
            double offset = GetSlideOffset();

            var fade = new DoubleAnimation(Root.Opacity, 0, duration) { EasingFunction = ease };
            fade.Completed += (s, e) => CompleteHide(restoreFocus);
            Root.BeginAnimation(OpacityProperty, fade);

            if (offset != 0)
            {
                var slide = new DoubleAnimation(RootTransform.X, offset, duration) { EasingFunction = ease };
                RootTransform.BeginAnimation(TranslateTransform.XProperty, slide);
            }
        }

        /// <summary>
        /// 堆叠布局：按面板高度与卡片数量尽可能错开，同时保留上下间隙
        /// </summary>
        private void ApplyStackLayout()
        {
            double scale = placement.DpiScale <= 0 ? 1 : placement.DpiScale;
            double panelHeight = placement.PixelHeight / scale;
            double available = Math.Max(CardHeightDip + 40, panelHeight - StackVerticalMargin * 2);

            // 错开的最大间距不超过卡片高度的六成，保证看起来仍是叠放的卡片而不是普通列表
            double maxGap = CardHeightDip * 0.62;
            double gap = 0;

            if (cards.Count > 1)
            {
                double ideal = (available - CardHeightDip) / (cards.Count - 1);
                gap = Math.Max(16, Math.Min(maxGap, ideal));
            }

            for (int i = 0; i < cards.Count; i++)
            {
                cards[i].Left = 0;
                cards[i].Top = i * gap;
                cards[i].BaseZIndex = 500 - i;
                cards[i].ZIndex = cards[i].IsActive ? ActiveZIndex : 500 - i;
            }

            // Canvas 不会根据子元素算出自身尺寸，必须显式给出，居中才会正确
            StackedItems.Width = CardWidthDip;
            StackedItems.Height = CardHeightDip + Math.Max(0, cards.Count - 1) * gap;

            EmptyHintHost.Visibility = cards.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// 把某张卡片设为最上层；鼠标移开后保持不变，直到指向另一张卡片
        /// </summary>
        private void SetActiveCard(SideOutCardItem card)
        {
            if (card == null || !cards.Contains(card))
            {
                return;
            }

            activeCard = card;

            foreach (SideOutCardItem item in cards)
            {
                bool active = ReferenceEquals(item, card);
                item.IsActive = active;
                item.ZIndex = active ? ActiveZIndex : item.BaseZIndex;
            }
        }

        private void PlayShowAnimation()
        {
            if (settings.ResolveAnimation() == SideOutAnimation.None)
            {
                Root.Opacity = 1;
                RootTransform.X = 0;
                return;
            }

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var duration = TimeSpan.FromMilliseconds(190);
            double offset = settings.ResolveAnimation() == SideOutAnimation.Fade ? 0 : GetSlideOffset();

            Root.Opacity = 0;
            RootTransform.X = offset;

            Root.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, duration) { EasingFunction = ease });

            if (offset != 0)
            {
                RootTransform.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(offset, 0, duration) { EasingFunction = ease });
            }
        }

        /// <summary>
        /// 滑入/滑出的起始偏移：左侧面板从左边滑入，右侧面板从右边滑入
        /// </summary>
        private double GetSlideOffset()
        {
            return settings.ResolvePosition() == SideOutPosition.Left ? -56 : 56;
        }

        /// <summary>
        /// 真正隐藏窗口并释放卡片
        /// </summary>
        private void CompleteHide(bool restoreFocus)
        {
            try
            {
                Root.BeginAnimation(OpacityProperty, null);
                RootTransform.BeginAnimation(TranslateTransform.XProperty, null);
                Root.Opacity = 0;

                StackedItems.ItemsSource = null;
                ExpandedItems.ItemsSource = null;
                cards.Clear();
                activeCard = null;

                Hide();

                if (restoreFocus)
                {
                    RestorePreviousForeground();
                }
            }
            finally
            {
                isHiding = false;
            }
        }

        private void RestorePreviousForeground()
        {
            IntPtr target = previousForeground;
            previousForeground = IntPtr.Zero;

            if (target != IntPtr.Zero
                && target != new WindowInteropHelper(this).Handle
                && IsWindow(target))
            {
                ForceForegroundWindow(target);
            }
        }

        /// <summary>
        /// 点击卡片标题：收起侧出栏，由服务把对应分区提到最前
        /// </summary>
        private void OnCardActivate(SideOutCardItem card)
        {
            if (isHiding || !IsVisible)
            {
                return;
            }

            Log.Information($"侧出栏窗口: 置前分区 {card.Title}");

            isHiding = true;
            CompleteHide(false);

            CardSelected?.Invoke(this, card);
        }

        /// <summary>
        /// 点击图钉：把卡片从面板里摘出来，交给服务钉成独立悬浮窗
        /// </summary>
        private void OnCardPinToggle(SideOutCardItem card)
        {
            if (isHiding || !IsVisible)
            {
                return;
            }

            Point? position = GetCardScreenPoint(card);

            if (position == null)
            {
                Log.Information($"侧出栏窗口: 未取到卡片位置，取消钉住 {card.Title}");
                return;
            }

            double scale = placement.DpiScale <= 0 ? 1 : placement.DpiScale;

            cards.Remove(card);
            card.Hovered = null;
            card.ActivateRequested = null;
            activeCard = null;

            ApplyStackLayout();

            if (cards.Count > 0)
            {
                SetActiveCard(cards[0]);
            }

            Log.Information($"侧出栏窗口: 钉住 {card.Title}");

            PinRequested?.Invoke(card,
                (int)Math.Round(position.Value.X),
                (int)Math.Round(position.Value.Y),
                scale);
        }

        /// <summary>
        /// 取卡片左上角的屏幕坐标（物理像素）
        /// </summary>
        private Point? GetCardScreenPoint(SideOutCardItem card)
        {
            FrameworkElement? container = null;

            if (StackedItems.Visibility == Visibility.Visible)
            {
                container = StackedItems.ItemContainerGenerator.ContainerFromItem(card) as FrameworkElement;
            }

            if (container == null)
            {
                container = ExpandedItems.ItemContainerGenerator.ContainerFromItem(card) as FrameworkElement;
            }

            if (container == null || !container.IsVisible)
            {
                return null;
            }

            return container.PointToScreen(new Point(0, 0));
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape)
            {
                return;
            }

            e.Handled = true;

            if (AllowsCloseByEsc())
            {
                HidePanel(true, true);
            }
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            if (isHiding || !IsVisible || !AllowsCloseByOutside())
            {
                return;
            }

            double elapsed = (DateTime.UtcNow - shownAtUtc).TotalMilliseconds;

            if (elapsed < OutsideClickGuardMilliseconds)
            {
                return;
            }

            Log.Information($"侧出栏窗口: 失焦 {elapsed:F0}ms，按配置收起");
            HidePanel(true, false);
        }

        private bool AllowsCloseByOutside()
        {
            SideOutCloseMode mode = settings.ResolveCloseMode();
            return mode == SideOutCloseMode.Outside || mode == SideOutCloseMode.Both;
        }

        private bool AllowsCloseByEsc()
        {
            SideOutCloseMode mode = settings.ResolveCloseMode();
            return mode == SideOutCloseMode.Esc || mode == SideOutCloseMode.Both;
        }
    }
}
