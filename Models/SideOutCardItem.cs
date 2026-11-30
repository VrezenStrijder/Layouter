using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Layouter.Models
{
    /// <summary>
    /// 侧出栏中一张分区卡片的数据
    /// </summary>
    /// <remarks>
    /// 卡片直接引用分区里的图标集合，因此侧出栏里的图标可以双击打开、
    /// 右键呼出系统菜单，与桌面分区上的操作保持一致。
    /// </remarks>
    public class SideOutCardItem : ObservableObject
    {
        /// <summary>默认强调色（分区没有取到标题栏颜色时使用）</summary>
        private static readonly Brush FallbackAccent = CreateFrozenBrush(Color.FromRgb(0x2D, 0x6C, 0xDF));

        /// <summary>未激活时的标题条底色</summary>
        private static readonly Brush InactiveTitleBrush = CreateFrozenBrush(Color.FromArgb(0xCC, 0x00, 0x00, 0x00));

        /// <summary>未激活时的边框颜色</summary>
        private static readonly Brush InactiveBorderBrush = CreateFrozenBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

        /// <summary>未激活时的图钉颜色</summary>
        private static readonly Brush InactivePinBrush = CreateFrozenBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));

        /// <summary>深色标题条上的主文字颜色</summary>
        private static readonly Brush LightTitleBrush = CreateFrozenBrush(Colors.White);

        /// <summary>浅色标题条上的主文字颜色</summary>
        private static readonly Brush DarkTitleBrush = CreateFrozenBrush(Color.FromRgb(0x1A, 0x1A, 0x1A));

        /// <summary>深色标题条上的次要文字颜色</summary>
        private static readonly Brush LightSubtitleBrush = CreateFrozenBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF));

        /// <summary>浅色标题条上的次要文字颜色</summary>
        private static readonly Brush DarkSubtitleBrush = CreateFrozenBrush(Color.FromArgb(0xCC, 0x1A, 0x1A, 0x1A));

        /// <summary>浅色标题条上的图钉颜色</summary>
        private static readonly Brush DarkPinBrush = CreateFrozenBrush(Color.FromArgb(0x99, 0x1A, 0x1A, 0x1A));

        /// <summary>深色标题条上图钉的悬停底色</summary>
        private static readonly Brush LightPinHoverBrush = CreateFrozenBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

        /// <summary>浅色标题条上图钉的悬停底色</summary>
        private static readonly Brush DarkPinHoverBrush = CreateFrozenBrush(Color.FromArgb(0x1F, 0x00, 0x00, 0x00));

        /// <summary>分区 Id（DesktopManagerWindow.WindowId）</summary>
        public string PartitionId { get; set; } = string.Empty;

        /// <summary>分区标题</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>图标数量说明，例如「12 个图标」</summary>
        public string IconCountText { get; set; } = string.Empty;

        /// <summary>卡片顶部的强调色（取分区标题栏背景色）</summary>
        public Brush? AccentBrush
        {
            get => accentBrush;
            set
            {
                accentBrush = value;
                activeAccentBrush = null;
                preferDarkForeground = null;

                OnPropertyChanged(nameof(TitleBarBackground));
                OnPropertyChanged(nameof(CardBorderBrush));
                OnPropertyChanged(nameof(TitleForeground));
                OnPropertyChanged(nameof(SubtitleForeground));
                OnPropertyChanged(nameof(PinForeground));
                OnPropertyChanged(nameof(PinHoverBackground));
            }
        }

        /// <summary>分区中的图标（与桌面分区共用同一集合，新增/删除会即时反映）</summary>
        public ObservableCollection<DesktopIcon> Icons { get; set; } = new ObservableCollection<DesktopIcon>();

        /// <summary>对应的分区窗口，用于「把分区置于最前」</summary>
        public Window? Target { get; set; }

        /// <summary>双击图标时的打开动作</summary>
        public Action<DesktopIcon>? OpenIcon { get; set; }

        /// <summary>鼠标移入卡片：让该卡片保持最上（由宿主窗口订阅）</summary>
        public Action<SideOutCardItem>? Hovered { get; set; }

        /// <summary>点击标题条：把分区置于最前（由宿主窗口订阅）</summary>
        public Action<SideOutCardItem>? ActivateRequested { get; set; }

        /// <summary>点击图钉：钉住 / 取消钉住（由宿主窗口订阅）</summary>
        public Action<SideOutCardItem>? PinToggleRequested { get; set; }

        /// <summary>卡片宽度（DIP）</summary>
        public double CardWidth { get; set; } = 340;

        /// <summary>卡片高度（DIP）</summary>
        public double CardHeight { get; set; } = 200;

        // 以下字段由 SideOutWindow 在唤出时按可用高度计算

        private double left;
        private double top;
        private int zIndex;
        private bool isActive;
        private bool isPinned;
        private Brush? accentBrush;
        private Brush? activeAccentBrush;
        private bool? preferDarkForeground;

        /// <summary>堆叠布局下的横向偏移</summary>
        public double Left
        {
            get => left;
            set => SetProperty(ref left, value);
        }

        /// <summary>堆叠布局下的纵向偏移</summary>
        public double Top
        {
            get => top;
            set => SetProperty(ref top, value);
        }

        /// <summary>堆叠布局下的层级（激活时会被提高到最上）</summary>
        public int ZIndex
        {
            get => zIndex;
            set => SetProperty(ref zIndex, value);
        }

        /// <summary>未激活时的层级，取消激活后据此还原</summary>
        public int BaseZIndex { get; set; }

        /// <summary>是否为当前激活（最上）的卡片</summary>
        public bool IsActive
        {
            get => isActive;
            set
            {
                if (SetProperty(ref isActive, value))
                {
                    OnPropertyChanged(nameof(TitleBarBackground));
                    OnPropertyChanged(nameof(CardBorderBrush));
                    OnPropertyChanged(nameof(CardBorderThickness));
                    OnPropertyChanged(nameof(CardOpacity));
                    OnPropertyChanged(nameof(TitleForeground));
                    OnPropertyChanged(nameof(SubtitleForeground));
                    OnPropertyChanged(nameof(PinForeground));
                    OnPropertyChanged(nameof(PinHoverBackground));
                }
            }
        }

        /// <summary>是否已钉住（钉住后脱离侧出栏，独立悬浮）</summary>
        public bool IsPinned
        {
            get => isPinned;
            set
            {
                if (SetProperty(ref isPinned, value))
                {
                    OnPropertyChanged(nameof(PinForeground));
                    OnPropertyChanged(nameof(PinToolTip));
                }
            }
        }

        /// <summary>标题条底色：激活时跟随分区强调色，与桌面分区保持一致</summary>
        public Brush TitleBarBackground => IsActive ? ActiveAccentBrush : InactiveTitleBrush;

        /// <summary>边框颜色：激活时跟随分区强调色</summary>
        public Brush CardBorderBrush => IsActive ? ActiveAccentBrush : InactiveBorderBrush;

        /// <summary>边框粗细：激活时加粗，让最上面的卡片更醒目</summary>
        public Thickness CardBorderThickness => new Thickness(IsActive ? 2 : 1);

        /// <summary>卡片不透明度：未激活时半透明，激活时不透明</summary>
        public double CardOpacity => IsActive ? 1.0 : 0.86;

        /// <summary>
        /// 标题文字颜色
        /// </summary>
        /// <remarks>
        /// 标题条底色取自分区自己的标题栏颜色，分区如果配的是白色系背景，
        /// 白色文字会完全看不见，因此这里按底色亮度自动切换成深色文字。
        /// </remarks>
        public Brush TitleForeground => UseDarkForeground ? DarkTitleBrush : LightTitleBrush;

        /// <summary>图标数量文字颜色（与标题文字保持同样的明暗策略）</summary>
        public Brush SubtitleForeground => UseDarkForeground ? DarkSubtitleBrush : LightSubtitleBrush;

        /// <summary>图钉颜色</summary>
        public Brush PinForeground => UseDarkForeground
            ? DarkPinBrush
            : IsPinned ? Brushes.White : InactivePinBrush;

        /// <summary>图钉悬停时的底色（跟随标题条明暗，浅色标题条上不会被白色盖住）</summary>
        public Brush PinHoverBackground => UseDarkForeground ? DarkPinHoverBrush : LightPinHoverBrush;

        /// <summary>
        /// 标题条当前是否偏亮（需要用深色文字）
        /// </summary>
        /// <remarks>
        /// 只有处于激活态（或钉住悬浮）时才使用分区强调色作底色，
        /// 未激活的卡片是统一的深色标题条，始终用浅色文字。
        /// </remarks>
        private bool UseDarkForeground =>
            (IsActive || IsPinned) && (preferDarkForeground ??= PreferDarkForeground(ActiveAccentBrush));

        /// <summary>
        /// 判断在给定底色上应该用深色还是浅色文字
        /// </summary>
        /// <remarks>
        /// 用 WCAG 的相对亮度比较「黑字」和「白字」两种对比度，取更高的一方，
        /// 这样中等亮度的颜色（例如灰色、浅黄）也能选到更清晰的那个。
        /// </remarks>
        private static bool PreferDarkForeground(Brush brush)
        {
            if (brush is not SolidColorBrush solid)
            {
                return false;
            }

            Color color = solid.Color;
            double luminance =
                0.2126 * ToLinear(color.R) +
                0.7152 * ToLinear(color.G) +
                0.0722 * ToLinear(color.B);

            // 与纯黑的对比度 (L+0.05)/0.05 高于与纯白的对比度 1.05/(L+0.05) 时改用深色文字
            return luminance > 0.179;
        }

        private static double ToLinear(byte channel)
        {
            double value = channel / 255.0;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        /// <summary>图钉提示文字</summary>
        public string PinToolTip => IsPinned ? "取消钉住（关闭这张卡片）" : "钉住（保持最上，可拖动）";

        /// <summary>
        /// 激活态使用的强调色
        /// </summary>
        /// <remarks>
        /// 接近纯黑的分区色（例如纯黑标题栏）直接拿来用会和卡片底色糊在一起，
        /// 这里只把这种颜色向白色提亮；有一定色相的深色（深蓝、深绿等）保持原样，
        /// 让激活卡片的标题条尽量和桌面分区设置的颜色一致。
        /// </remarks>
        private Brush ActiveAccentBrush => activeAccentBrush ??= BuildActiveAccentBrush();

        private Brush BuildActiveAccentBrush()
        {
            if (AccentBrush is not SolidColorBrush solid)
            {
                return FallbackAccent;
            }

            Color color = solid.Color;
            int brightest = Math.Max(color.R, Math.Max(color.G, color.B));

            if (brightest < 64)
            {
                const double lift = 0.45;
                color = Color.FromRgb(
                    (byte)(color.R + (255 - color.R) * lift),
                    (byte)(color.G + (255 - color.G) * lift),
                    (byte)(color.B + (255 - color.B) * lift));
            }
            else
            {
                // 统一成不透明，避免和卡片背景叠加后偏暗
                color = Color.FromRgb(color.R, color.G, color.B);
            }

            return CreateFrozenBrush(color);
        }

        private static Brush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
