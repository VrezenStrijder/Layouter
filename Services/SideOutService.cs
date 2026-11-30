using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using Layouter.Models;
using Layouter.ViewModels;
using Layouter.Views;
using static System.Windows.Win32;

namespace Layouter.Services
{
    /// <summary>
    /// 侧出栏服务：按快捷键把桌面上的分区以卡片形式从屏幕边缘唤出
    /// </summary>
    /// <remarks>
    /// <para>
    /// 侧出栏只读取分区里的图标与标题，不移动、不隐藏任何分区，
    /// 因此唤出/收起侧出栏不会影响桌面上原有的分区。
    /// </para>
    /// <para>
    /// 点击卡片标题会把对应分区临时提升到最前；点击图钉则把卡片钉成
    /// 独立的置顶悬浮窗，不随侧出栏一起消失。
    /// </para>
    /// </remarks>
    public class SideOutService
    {
        private static readonly Lazy<SideOutService> instance =
            new Lazy<SideOutService>(() => new SideOutService());

        public static SideOutService Instance => instance.Value;

        /// <summary>侧出栏窗口宽度（DIP）</summary>
        private const double PanelWidth = 380;

        /// <summary>卡片宽度（DIP）</summary>
        private const double CardWidth = 340;

        /// <summary>卡片高度（DIP）</summary>
        private const double CardHeight = 200;

        private SideOutWindow? window;

        /// <summary>已钉住的卡片窗口，按分区 Id 索引</summary>
        private readonly Dictionary<string, SideOutPinnedWindow> pinnedWindows = new Dictionary<string, SideOutPinnedWindow>();

        /// <summary>已钉住的分区 Id：这些分区不再出现在侧出栏列表里，避免重复</summary>
        private readonly HashSet<string> pinnedIds = new HashSet<string>();

        /// <summary>最近一次使用的分区顺序：点过的分区下次排在更靠前的位置</summary>
        private readonly List<string> recentOrder = new List<string>();

        private SideOutService()
        {
        }

        /// <summary>
        /// 切换侧出栏的显示/隐藏（快捷键入口）
        /// </summary>
        public void Toggle()
        {
            try
            {
                if (window != null && window.IsVisible)
                {
                    Log.Information("侧出栏: 快捷键收起");
                    window.HidePanel(true, true);
                    return;
                }

                Show();
            }
            catch (Exception ex)
            {
                Log.Information($"切换侧出栏失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 显示侧出栏
        /// </summary>
        public void Show()
        {
            try
            {
                SideOutSettings settings = GeneralSettingsService.Instance.GetSideOutSettings();
                List<DesktopManagerWindow> partitions = GetOrderedPartitions()
                    .Where(p => !pinnedIds.Contains(p.WindowId))
                    .ToList();
                List<SideOutCardItem> cards = BuildCards(partitions);
                SideOutPlacement placement = CalculatePlacement(settings);

                // 打开侧出栏意味着要重新选择分区，先让上次提升的分区落回桌面层
                DesktopLayerService.ReleaseRaisedWindow();

                if (window == null || !window.IsLoaded)
                {
                    window = new SideOutWindow();
                    window.CardSelected += OnCardSelected;
                    window.PinRequested += OnPinRequested;
                    window.Closed += OnWindowClosed;
                }

                window.ShowPanel(cards, settings, placement);

                Log.Information($"侧出栏: 显示，{cards.Count} 个分区卡片，位置={settings.ResolvePosition()}");
            }
            catch (Exception ex)
            {
                Log.Information($"显示侧出栏失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 分区按最近使用顺序排列，其余保持原有顺序
        /// </summary>
        private List<DesktopManagerWindow> GetOrderedPartitions()
        {
            List<DesktopManagerWindow> all = WindowManagerService.Instance.GetAllWindows()
                .Where(w => w.IsLoaded && !string.IsNullOrEmpty(w.WindowId))
                .ToList();

            var result = new List<DesktopManagerWindow>();

            foreach (string id in recentOrder)
            {
                DesktopManagerWindow? match = all.FirstOrDefault(w => w.WindowId == id);
                if (match != null && !result.Contains(match))
                {
                    result.Add(match);
                }
            }

            foreach (DesktopManagerWindow item in all)
            {
                if (!result.Contains(item))
                {
                    result.Add(item);
                }
            }

            return result;
        }

        /// <summary>
        /// 为每个分区生成一张卡片
        /// </summary>
        private static List<SideOutCardItem> BuildCards(IEnumerable<DesktopManagerWindow> partitions)
        {
            var cards = new List<SideOutCardItem>();

            foreach (DesktopManagerWindow partition in partitions)
            {
                var viewModel = partition.DataContext as DesktopManagerViewModel;

                cards.Add(new SideOutCardItem
                {
                    PartitionId = partition.WindowId,
                    Target = partition,
                    OpenIcon = partition.OpenIcon,
                    Title = string.IsNullOrWhiteSpace(viewModel?.Name) ? "未命名分区" : viewModel.Name,
                    IconCountText = viewModel == null ? string.Empty : $"{viewModel.Icons.Count} 个图标",
                    AccentBrush = CreateAccentBrush(viewModel),
                    Icons = viewModel?.Icons ?? new ObservableCollection<DesktopIcon>(),
                    CardWidth = CardWidth,
                    CardHeight = CardHeight
                });
            }

            return cards;
        }

        /// <summary>
        /// 取分区标题栏颜色作为卡片强调色（复制一份，避免绑定到会变化的画刷）
        /// </summary>
        private static Brush CreateAccentBrush(DesktopManagerViewModel? viewModel)
        {
            Brush brush;

            if (viewModel?.TitleBackground is SolidColorBrush source)
            {
                brush = (SolidColorBrush)source.Clone();
            }
            else
            {
                brush = new SolidColorBrush(Color.FromRgb(0x2D, 0x6C, 0xDF));
            }

            if (brush.CanFreeze)
            {
                brush.Freeze();
            }

            return brush;
        }

        /// <summary>
        /// 计算侧出栏在鼠标所在显示器上的位置
        /// </summary>
        private static SideOutPlacement CalculatePlacement(SideOutSettings settings)
        {
            if (!GetCursorPos(out POINT cursor))
            {
                return CreateFallbackPlacement(settings);
            }

            IntPtr monitor = MonitorFromPoint(cursor, MONITOR_DEFAULTTONEAREST);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };

            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
            {
                return CreateFallbackPlacement(settings);
            }

            double scale = 1.0;

            try
            {
                if (GetDpiForMonitor(monitor, MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 && dpiX > 0)
                {
                    scale = dpiX / 96.0;
                }
            }
            catch
            {
                // 老系统没有 Shcore.dll 时按 100% 处理
            }

            int panelWidth = (int)Math.Round(PanelWidth * scale);
            RECT work = info.rcWork;
            int left = settings.ResolvePosition() == SideOutPosition.Left
                ? work.Left
                : work.Right - panelWidth;

            return new SideOutPlacement(left, work.Top, panelWidth, work.Bottom - work.Top, scale);
        }

        /// <summary>
        /// 取不到鼠标所在显示器时退回主屏工作区
        /// </summary>
        private static SideOutPlacement CreateFallbackPlacement(SideOutSettings settings)
        {
            Rect work = SystemParameters.WorkArea;
            int panelWidth = (int)Math.Round(PanelWidth);
            int left = settings.ResolvePosition() == SideOutPosition.Left
                ? (int)work.Left
                : (int)(work.Right - panelWidth);

            return new SideOutPlacement(left, (int)work.Top, panelWidth, (int)work.Height, 1.0);
        }

        /// <summary>
        /// 点击卡片：更新最近使用顺序，收起侧出栏并把分区提到最前
        /// </summary>
        private void OnCardSelected(object? sender, SideOutCardItem card)
        {
            try
            {
                if (!string.IsNullOrEmpty(card.PartitionId))
                {
                    recentOrder.Remove(card.PartitionId);
                    recentOrder.Insert(0, card.PartitionId);
                }

                if (card.Target is Window target && target.IsLoaded)
                {
                    DesktopLayerService.RaiseToFront(target);
                }
            }
            catch (Exception ex)
            {
                Log.Information($"从侧出栏激活分区失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 把卡片钉成独立悬浮窗：脱离侧出栏，保持最上层并可拖动
        /// </summary>
        private void OnPinRequested(SideOutCardItem card, int pixelLeft, int pixelTop, double scale)
        {
            try
            {
                if (string.IsNullOrEmpty(card.PartitionId) || pinnedWindows.ContainsKey(card.PartitionId))
                {
                    return;
                }

                var pinned = new SideOutPinnedWindow();

                pinned.Unpinned += (s, item) => ForgetPinned(item.PartitionId);
                pinned.Closed += (s, e) => ForgetPinned(card.PartitionId);

                // 稍微错开一点，避免和侧出栏里上移后的卡片完全重叠，看起来像是从卡片堆里抽出来的
                int offsetX = GeneralSettingsService.Instance.GetSideOutSettings().ResolvePosition() == SideOutPosition.Left ? 26 : -26;
                int offsetY = 22;

                pinned.ShowPinned(card, pixelLeft + offsetX, pixelTop + offsetY, scale);

                pinnedIds.Add(card.PartitionId);
                pinnedWindows[card.PartitionId] = pinned;
            }
            catch (Exception ex)
            {
                Log.Information($"钉住分区卡片失败: {ex.Message}");
            }
        }

        private void ForgetPinned(string partitionId)
        {
            if (string.IsNullOrEmpty(partitionId))
            {
                return;
            }

            pinnedIds.Remove(partitionId);
            pinnedWindows.Remove(partitionId);
        }

        private void OnWindowClosed(object? sender, EventArgs e)
        {
            if (window != null)
            {
                window.CardSelected -= OnCardSelected;
                window.PinRequested -= OnPinRequested;
                window.Closed -= OnWindowClosed;
                window = null;
            }
        }
    }
}
