using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Layouter.Models;
using Layouter.Services;
using Layouter.Utility;

namespace Layouter.Views
{
    /// <summary>
    /// 快捷键设置窗口
    /// </summary>
    /// <remarks>
    /// 每行对应一个功能（全局搜索、新建分区、自动排列图标、打开分区管理）。
    /// 用户在捕获区按下组合键后即时更新，确定时统一写入配置并立即重新注册。
    /// </remarks>
    public partial class HotkeySettingsWindow : Window
    {
        private readonly ObservableCollection<HotkeySettingItem> items = new ObservableCollection<HotkeySettingItem>();

        /// <summary>当前正在录制的捕获区（鼠标点过的那个方框）</summary>
        private FrameworkElement? captureBox;

        /// <summary>是否已临时注销全局快捷键</summary>
        private bool hotkeysSuspended;

        public HotkeySettingsWindow()
        {
            InitializeComponent();

            HotkeyList.ItemsSource = items;

            LoadItems();

            Loaded += Window_Loaded;
            Closed += Window_Closed;
        }

        /// <summary>
        /// 打开期间临时注销全局快捷键
        /// </summary>
        /// <remarks>
        /// 已注册的全局快捷键会被系统直接吞掉，对应的键盘消息根本不会送到本窗口，
        /// 用户按下 Ctrl+Alt+S 之类的组合键时只会触发对应功能，捕获区毫无反应。
        /// 因此录制期间必须先注销，关闭窗口后再按配置重新注册。
        /// </remarks>
        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (hotkeysSuspended)
            {
                return;
            }

            hotkeysSuspended = true;
            GlobalHotkeyService.Instance.Unregister();
            Log.Information("快捷键设置: 已临时注销全局快捷键，开始录制");
        }

        /// <summary>
        /// 关闭时按当前配置恢复全局快捷键
        /// </summary>
        private void Window_Closed(object? sender, EventArgs e)
        {
            if (!hotkeysSuspended)
            {
                return;
            }

            hotkeysSuspended = false;
            GlobalHotkeyService.RegisterConfiguredHotkeys();
            Log.Information("快捷键设置: 窗口已关闭，按当前配置重新注册全局快捷键");
        }

        /// <summary>
        /// 读取当前配置并填充列表
        /// </summary>
        private void LoadItems()
        {
            items.Clear();

            foreach (HotkeyAction action in HotkeyActionInfo.All)
            {
                items.Add(new HotkeySettingItem(action, GeneralSettingsService.Instance.GetHotkey(action)));
            }
        }

        /// <summary>
        /// 点击捕获区：让它获得焦点，之后的按键才会被记录
        /// </summary>
        private void CaptureBox_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (FindCaptureBox(e.OriginalSource) is FrameworkElement box)
            {
                captureBox = box;
                box.Focus();
                e.Handled = true;
            }
        }

        /// <summary>
        /// 捕获区获得焦点：提示开始录制
        /// </summary>
        private void CaptureBox_GotFocus(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is FrameworkElement box && box.DataContext is HotkeySettingItem item)
            {
                captureBox = box;
                item.ShowPendingModifiers("按下组合键…");
                HintText.Text = "正在录制，按下组合键即可；按 Esc 放弃本次修改。";
            }
        }

        /// <summary>
        /// 捕获区失去焦点：把临时显示的修饰键还原成已保存的快捷键
        /// </summary>
        private void CaptureBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is FrameworkElement box
                && box.DataContext is HotkeySettingItem item)
            {
                if (ReferenceEquals(captureBox, box))
                {
                    captureBox = null;
                }

                item.RefreshDisplay();
            }
        }

        /// <summary>
        /// 录制快捷键
        /// </summary>
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            HotkeySettingItem? item = ResolveCaptureTarget();

            if (item == null)
            {
                return;
            }

            e.Handled = true;

            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            // 只按住修饰键时先显示出来，方便用户看清当前按住了什么
            if (IsModifierKey(key))
            {
                item.ShowPendingModifiers(GlobalHotkeyService.BuildGesture(Keyboard.Modifiers, Key.None));
                HintText.Text = "请继续按下主键（字母、数字或功能键）";
                return;
            }

            // Esc 放弃本次修改
            if (key == Key.Escape)
            {
                item.RefreshDisplay();
                HintText.Text = "快捷键至少需要包含一个修饰键（Ctrl / Alt / Shift / Win），否则会与日常输入冲突。";
                return;
            }

            if (Keyboard.Modifiers == ModifierKeys.None)
            {
                item.ShowPendingModifiers("需要至少一个修饰键");
                HintText.Text = "直接按字母或数字会与日常输入冲突，请配合 Ctrl / Alt / Shift / Win 使用。";
                return;
            }

            item.SetGesture(GlobalHotkeyService.BuildGesture(Keyboard.Modifiers, key));
            HintText.Text = "点击「确定」保存这个快捷键。";
        }

        /// <summary>
        /// 找到当前应接收录制的那一行
        /// </summary>
        /// <remarks>
        /// 优先使用鼠标点过的捕获区，键盘焦点作为兜底，
        /// 这样即使 Border 上的焦点状态异常（例如被按钮抢走）也不会录不进去。
        /// </remarks>
        private HotkeySettingItem? ResolveCaptureTarget()
        {
            if (captureBox?.DataContext is HotkeySettingItem tracked)
            {
                return tracked;
            }

            return (Keyboard.FocusedElement as FrameworkElement)?.DataContext as HotkeySettingItem;
        }

        /// <summary>
        /// 找到捕获区控件
        /// </summary>
        private static FrameworkElement? FindCaptureBox(object? source)
        {
            DependencyObject? current = source as DependencyObject;

            while (current != null)
            {
                if (current is Border border && Equals(border.Tag, "HotkeyCapture"))
                {
                    return border;
                }

                current = VisualTreeHelper.GetParent(current);
            }

            return null;
        }

        private static bool IsModifierKey(Key key)
        {
            switch (key)
            {
                case Key.LeftCtrl:
                case Key.RightCtrl:
                case Key.LeftAlt:
                case Key.RightAlt:
                case Key.LeftShift:
                case Key.RightShift:
                case Key.LWin:
                case Key.RWin:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// 恢复默认快捷键
        /// </summary>
        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            foreach (HotkeySettingItem item in items)
            {
                item.SetGesture(HotkeyActionInfo.GetDefaultGesture(item.Action));
            }

            HintText.Text = "已恢复默认快捷键，点击「确定」保存。";
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        /// <summary>
        /// 保存配置
        /// </summary>
        private void Confirm_Click(object sender, RoutedEventArgs e)
        {
            // 同一组键不能绑定到两个功能，否则后注册的会注册失败
            var duplicates = items
                .Where(i => !string.IsNullOrEmpty(i.Gesture))
                .GroupBy(i => i.Gesture, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .ToList();

            if (duplicates.Count > 0)
            {
                string names = string.Join("、", duplicates.SelectMany(g => g).Select(i => i.DisplayName));
                AppMessageBox.ShowWarning($"以下功能使用了相同的快捷键：{names}\n请修改后再保存。", "快捷键冲突");
                return;
            }

            foreach (HotkeySettingItem item in items)
            {
                GeneralSettingsService.Instance.SetHotkey(item.Action, item.Gesture);
            }

            DialogResult = true;
        }
    }
}
