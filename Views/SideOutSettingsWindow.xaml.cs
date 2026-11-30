using System;
using System.Windows;
using Layouter.Models;
using Layouter.Services;
using Layouter.Utility;

namespace Layouter.Views
{
    /// <summary>
    /// 侧出栏设置窗口
    /// </summary>
    /// <remarks>
    /// 所有选项改完立即写配置，所以可以随时点「预览效果」查看真实表现；
    /// 打开时使用非模态窗口，否则模态对话框会把侧出栏一起禁用，预览就没法操作了。
    /// </remarks>
    public partial class SideOutSettingsWindow : Window
    {
        /// <summary>初始化期间不响应控件事件，避免把默认值当成用户修改写回配置</summary>
        private bool initializing = true;

        public SideOutSettingsWindow()
        {
            InitializeComponent();

            LoadSettings();
            initializing = false;
        }

        /// <summary>
        /// 打开侧出栏设置窗口（单例、非模态）
        /// </summary>
        public static void ShowSettings()
        {
            try
            {
                SingletonWindowManager.Instance.ShowWindow<SideOutSettingsWindow>(
                    () => new SideOutSettingsWindow(), false);
            }
            catch (Exception ex)
            {
                Log.Information($"打开侧出栏设置失败: {ex.Message}");
                AppMessageBox.Show($"打开侧出栏设置失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void LoadSettings()
        {
            SideOutSettings settings = GeneralSettingsService.Instance.GetSideOutSettings();
            ApplyToUi(settings);

            RefreshHotkeyText();
        }

        private void ApplyToUi(SideOutSettings settings)
        {
            SideOutPosition position = settings.ResolvePosition();
            PositionLeftRadio.IsChecked = position == SideOutPosition.Left;
            PositionRightRadio.IsChecked = position == SideOutPosition.Right;

            SideOutAnimation animation = settings.ResolveAnimation();
            AnimationNoneRadio.IsChecked = animation == SideOutAnimation.None;
            AnimationFadeRadio.IsChecked = animation == SideOutAnimation.Fade;
            AnimationSlideRadio.IsChecked = animation == SideOutAnimation.Slide;

            SideOutLayout layout = settings.ResolveLayout();
            LayoutStackedRadio.IsChecked = layout == SideOutLayout.Stacked;
            LayoutExpandedRadio.IsChecked = layout == SideOutLayout.Expanded;

            SideOutCloseMode closeMode = settings.ResolveCloseMode();
            CloseOutsideRadio.IsChecked = closeMode == SideOutCloseMode.Outside;
            CloseEscRadio.IsChecked = closeMode == SideOutCloseMode.Esc;
            CloseBothRadio.IsChecked = closeMode == SideOutCloseMode.Both;
        }

        private SideOutSettings Collect()
        {
            return new SideOutSettings
            {
                Position = PositionLeftRadio.IsChecked == true
                    ? nameof(SideOutPosition.Left)
                    : nameof(SideOutPosition.Right),

                Animation = AnimationNoneRadio.IsChecked == true
                    ? nameof(SideOutAnimation.None)
                    : AnimationFadeRadio.IsChecked == true
                        ? nameof(SideOutAnimation.Fade)
                        : nameof(SideOutAnimation.Slide),

                Layout = LayoutStackedRadio.IsChecked == true
                    ? nameof(SideOutLayout.Stacked)
                    : nameof(SideOutLayout.Expanded),

                CloseMode = CloseOutsideRadio.IsChecked == true
                    ? nameof(SideOutCloseMode.Outside)
                    : CloseEscRadio.IsChecked == true
                        ? nameof(SideOutCloseMode.Esc)
                        : nameof(SideOutCloseMode.Both)
            };
        }

        /// <summary>
        /// 任一选项变化：立即保存
        /// </summary>
        private void Option_Changed(object sender, RoutedEventArgs e)
        {
            if (initializing)
            {
                return;
            }

            GeneralSettingsService.Instance.SetSideOutSettings(Collect());
        }

        private void RefreshHotkeyText()
        {
            string gesture = GeneralSettingsService.Instance.GetHotkey(HotkeyAction.SideOut);

            HotkeyText.Text = string.IsNullOrWhiteSpace(gesture)
                ? "未设置（可在快捷键设置中配置）"
                : GlobalHotkeyService.FormatGesture(gesture);
        }

        /// <summary>
        /// 修改唤出快捷键
        /// </summary>
        private void HotkeySettings_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var window = new HotkeySettingsWindow();

                if (IsLoaded)
                {
                    window.Owner = this;
                    window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                }

                if (window.ShowDialog() == true)
                {
                    GlobalHotkeyService.RegisterConfiguredHotkeys();
                }

                RefreshHotkeyText();
            }
            catch (Exception ex)
            {
                Log.Information($"打开快捷键设置失败: {ex.Message}");
                AppMessageBox.Show($"打开快捷键设置失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>
        /// 用当前配置预览侧出栏
        /// </summary>
        private void Preview_Click(object sender, RoutedEventArgs e)
        {
            SideOutService.Instance.Show();
        }

        /// <summary>
        /// 恢复默认配置
        /// </summary>
        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            SideOutSettings defaults = SideOutSettings.CreateDefault();

            initializing = true;
            try
            {
                ApplyToUi(defaults);
            }
            finally
            {
                initializing = false;
            }

            GeneralSettingsService.Instance.SetSideOutSettings(defaults);
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
