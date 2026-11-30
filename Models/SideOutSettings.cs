using System;

namespace Layouter.Models
{
    /// <summary>
    /// 侧出栏从屏幕哪一侧出现
    /// </summary>
    public enum SideOutPosition
    {
        Left,
        Right
    }

    /// <summary>
    /// 侧出栏的动画效果
    /// </summary>
    public enum SideOutAnimation
    {
        /// <summary>无动画，直接显示/隐藏</summary>
        None,

        /// <summary>淡入淡出</summary>
        Fade,

        /// <summary>从屏幕边缘滑入/滑出</summary>
        Slide
    }

    /// <summary>
    /// 侧出栏中卡片的排布方式
    /// </summary>
    public enum SideOutLayout
    {
        /// <summary>卡片层层堆叠，悬停时自动前置</summary>
        Stacked,

        /// <summary>纵向完整排列，超出时滚动查看</summary>
        Expanded
    }

    /// <summary>
    /// 侧出栏的关闭方式
    /// </summary>
    public enum SideOutCloseMode
    {
        /// <summary>仅点击侧出栏外部时关闭</summary>
        Outside,

        /// <summary>仅按 Esc 时关闭</summary>
        Esc,

        /// <summary>点击外部或按 Esc 都可以关闭</summary>
        Both
    }

    /// <summary>
    /// 侧出栏配置
    /// </summary>
    /// <remarks>
    /// 枚举以字符串保存，配置文件被手工改坏时读取会退回默认值，
    /// 不会因为一个陌生取值导致整份通用设置读取失败。
    /// </remarks>
    public class SideOutSettings
    {
        /// <summary>出现位置：Left / Right</summary>
        public string Position { get; set; } = nameof(SideOutPosition.Left);

        /// <summary>动画效果：None / Fade / Slide</summary>
        public string Animation { get; set; } = nameof(SideOutAnimation.Slide);

        /// <summary>展示方式：Stacked / Expanded</summary>
        public string Layout { get; set; } = nameof(SideOutLayout.Stacked);

        /// <summary>关闭方式：Outside / Esc / Both</summary>
        public string CloseMode { get; set; } = nameof(SideOutCloseMode.Both);

        public SideOutPosition ResolvePosition()
        {
            return Parse(Position, SideOutPosition.Left);
        }

        public SideOutAnimation ResolveAnimation()
        {
            return Parse(Animation, SideOutAnimation.Slide);
        }

        public SideOutLayout ResolveLayout()
        {
            return Parse(Layout, SideOutLayout.Stacked);
        }

        public SideOutCloseMode ResolveCloseMode()
        {
            return Parse(CloseMode, SideOutCloseMode.Both);
        }

        public SideOutSettings Clone()
        {
            return new SideOutSettings
            {
                Position = Position,
                Animation = Animation,
                Layout = Layout,
                CloseMode = CloseMode
            };
        }

        /// <summary>
        /// 恢复默认配置
        /// </summary>
        public static SideOutSettings CreateDefault()
        {
            return new SideOutSettings();
        }

        private static T Parse<T>(string? value, T fallback) where T : struct, Enum
        {
            return Enum.TryParse(value, true, out T result) && Enum.IsDefined(typeof(T), result)
                ? result
                : fallback;
        }
    }

    /// <summary>
    /// 侧出栏在屏幕上的像素位置与缩放比例
    /// </summary>
    /// <remarks>
    /// 位置统一用物理像素表达，窗口显示后再用 SetWindowPos 校正一次，
    /// 这样多显示器、不同缩放比例下也能贴准屏幕边缘。
    /// </remarks>
    public readonly struct SideOutPlacement
    {
        public SideOutPlacement(int pixelLeft, int pixelTop, int pixelWidth, int pixelHeight, double dpiScale)
        {
            PixelLeft = pixelLeft;
            PixelTop = pixelTop;
            PixelWidth = pixelWidth;
            PixelHeight = pixelHeight;
            DpiScale = dpiScale <= 0 ? 1.0 : dpiScale;
        }

        /// <summary>物理像素左边界</summary>
        public int PixelLeft { get; }

        /// <summary>物理像素上边界</summary>
        public int PixelTop { get; }

        /// <summary>物理像素宽度</summary>
        public int PixelWidth { get; }

        /// <summary>物理像素高度</summary>
        public int PixelHeight { get; }

        /// <summary>目标显示器的 DPI 缩放比例（96 DPI = 1.0）</summary>
        public double DpiScale { get; }
    }
}
