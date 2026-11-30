using System;
using System.Windows;
using System.Windows.Interop;
using Layouter.Models;
using static System.Windows.Win32;

namespace Layouter.Views
{
    /// <summary>
    /// 钉住的卡片：从侧出栏脱离出来的独立悬浮卡片
    /// </summary>
    /// <remarks>
    /// 卡片始终保持最上层，可按住标题条拖动；点击图钉取消钉住后窗口关闭，
    /// 下次唤出侧出栏时该分区重新回到卡片列表。
    /// </remarks>
    public partial class SideOutPinnedWindow : Window
    {
        /// <summary>窗口四周为投影留出的边距（DIP）</summary>
        private const double ShadowMargin = 18;

        private SideOutCardItem? card;

        /// <summary>取消钉住</summary>
        public event EventHandler<SideOutCardItem>? Unpinned;

        public SideOutPinnedWindow()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 在指定屏幕位置显示钉住的卡片
        /// </summary>
        /// <param name="item">卡片数据</param>
        /// <param name="pixelLeft">卡片左上角的屏幕横坐标（物理像素）</param>
        /// <param name="pixelTop">卡片左上角的屏幕纵坐标（物理像素）</param>
        /// <param name="scale">DPI 缩放比例</param>
        public void ShowPinned(SideOutCardItem item, int pixelLeft, int pixelTop, double scale)
        {
            card = item;

            if (scale <= 0)
            {
                scale = 1;
            }

            item.IsActive = true;
            item.IsPinned = true;
            item.Hovered = null;
            item.ActivateRequested = null;
            item.PinToggleRequested = OnPinToggle;

            CardView.Item = item;

            Width = item.CardWidth + ShadowMargin * 2;
            Height = item.CardHeight + ShadowMargin * 2;
            Left = pixelLeft / scale - ShadowMargin;
            Top = pixelTop / scale - ShadowMargin;

            Show();

            IntPtr handle = new WindowInteropHelper(this).Handle;

            if (handle != IntPtr.Zero)
            {
                // 用物理像素精确落位，避免不同缩放比例下的换算误差；不抢焦点，侧出栏可以继续操作
                SetWindowPos(handle, HWND_TOPMOST,
                    pixelLeft - (int)Math.Round(ShadowMargin * scale),
                    pixelTop - (int)Math.Round(ShadowMargin * scale),
                    (int)Math.Round(Width * scale),
                    (int)Math.Round(Height * scale),
                    SWP_NOACTIVATE | SWP_SHOWWINDOW);
            }

            Log.Information($"侧出栏: 钉住卡片 {item.Title} 位置=({pixelLeft},{pixelTop})");
        }

        private void OnPinToggle(SideOutCardItem item)
        {
            item.IsPinned = false;
            Log.Information($"侧出栏: 取消钉住 {item.Title}");

            Unpinned?.Invoke(this, item);
            Close();
        }
    }
}
