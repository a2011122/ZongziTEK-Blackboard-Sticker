using iNKORE.UI.WPF.Controls;
using iNKORE.UI.WPF.Modern;
using iNKORE.UI.WPF.Modern.Common.IconKeys;
using iNKORE.UI.WPF.Modern.Controls;
using IWshRuntimeLibrary;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Drawing = System.Drawing;
using File = System.IO.File;
using MessageBox = iNKORE.UI.WPF.Modern.Controls.MessageBox;
using ZongziTEK_Blackboard_Sticker.Helpers;
using ZongziTEK_Blackboard_Sticker.Models;

namespace ZongziTEK_Blackboard_Sticker
{
    public partial class LauncherEditor : Window
    {
        private TeachingStore launcherStore = new TeachingStore();

        public LauncherEditor()
        {
            InitializeComponent();
            Task.Run(() =>
            {
                Dispatcher.BeginInvoke(() =>
                {
                    LoadList();
                });
            });
            SystemEvents.UserPreferenceChanged += SystemEvents_UserPreferenceChanged;
        }

        private bool isAnimationDisabledOnce = false;

        private async void LoadList()
        {
            ListStackPanel.Children.Clear();
            ListStackPanelCandidates.Children.Clear();
            ListStackPanel.Children.Add(new TextBlock { Text = "正在加载启动台…", Opacity = 0.6 });
            launcherStore = ToolActionHelper.Load();

            Dictionary<string, Drawing.Bitmap> fileInfo = new();
            string LinkPath = AppDomain.CurrentDomain.BaseDirectory + @"LauncherLinks\";
            if (!new DirectoryInfo(LinkPath).Exists)
            {
                try { new DirectoryInfo(LinkPath).Create(); }
                catch { }
            }
            try
            {
                string[] files = Directory.GetFiles(LinkPath);
                foreach (string filePath in files)
                {
                    if (!filePath.EndsWith(".lnk"))
                    {
                        continue;
                    }
                    try
                    {
                        WshShell shell = new();
                        IWshShortcut wshShortcut = (IWshShortcut)shell.CreateShortcut(filePath);
                        Drawing.Bitmap icon = Drawing.Icon.ExtractAssociatedIcon(wshShortcut.TargetPath).ToBitmap();
                        fileInfo.Add(filePath, icon);
                    }
                    catch { }
                }

                List<BuiltinLauncherItem> builtins = await Task.Run(() => LauncherBuiltinHelper.GetAll());
                ListStackPanel.Children.Clear();
                ListStackPanelCandidates.Children.Clear();
                foreach (BuiltinLauncherItem builtin in builtins.Where(b => LauncherBuiltinHelper.IsVisible(b, launcherStore)))
                {
                    BuiltinLauncherItem captured = builtin;
                    Border item = CreateRow(CreateBuiltinIcon(captured), captured.Name, false, () =>
                    {
                        if (MessageBox.Show("确认移除吗", "编辑启动台", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        LauncherBuiltinHelper.Hide(captured, launcherStore);
                        ToolActionHelper.Save(launcherStore);
                        isAnimationDisabledOnce = true;
                        ButtonRefresh_Click(null, null);
                    });
                    ListStackPanel.Children.Add(item);
                    AnimateItem(item);
                }

                foreach (KeyValuePair<string, Drawing.Bitmap> file in fileInfo)
                {
                    string capturedPath = file.Key;
                    Image image = new()
                    {
                        Height = 19,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    BitmapSource bitmapSource = System.Windows.Interop.Imaging.
                        CreateBitmapSourceFromHBitmap(file.Value.GetHbitmap(), IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    image.Source = bitmapSource;
                    string name = Path.GetFileName(file.Key).Remove(Path.GetFileName(file.Key).LastIndexOf("."), 4);
                    Border item = CreateRow(image, name, false, () =>
                    {
                        if (MessageBox.Show("确认删除吗", "编辑启动台", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        try
                        {
                            File.Delete(capturedPath);
                            isAnimationDisabledOnce = true;
                            ButtonRefresh_Click(null, null);
                        }
                        catch (Exception ex) { MessageBox.Show("删除该项时出现错误：\r\n" + ex.Message); }
                    });
                    ListStackPanel.Children.Add(item);
                    AnimateItem(item);
                }

                foreach (ToolAction tool in launcherStore.LauncherExtras.ToList())
                {
                    ToolAction captured = tool;
                    FontIcon icon = new()
                    {
                        Icon = ToolActionHelper.GetIcon(captured),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    string name = string.IsNullOrWhiteSpace(captured.Name) ? ToolActionHelper.GetTypeDisplayName(captured.Type) : captured.Name;
                    Border item = CreateRow(icon, name, false, () =>
                    {
                        if (MessageBox.Show("确认移除吗", "编辑启动台", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                        launcherStore.LauncherExtras.Remove(captured);
                        ToolActionHelper.Save(launcherStore);
                        isAnimationDisabledOnce = true;
                        ButtonRefresh_Click(null, null);
                    });
                    ListStackPanel.Children.Add(item);
                    AnimateItem(item);
                }

                foreach (BuiltinLauncherItem builtin in builtins.Where(b => !LauncherBuiltinHelper.IsVisible(b, launcherStore)))
                {
                    BuiltinLauncherItem captured = builtin;
                    Border item = CreateRow(CreateBuiltinIcon(captured), captured.Name, true, () =>
                    {
                        LauncherBuiltinHelper.Show(captured, launcherStore);
                        ToolActionHelper.Save(launcherStore);
                        isAnimationDisabledOnce = true;
                        ButtonRefresh_Click(null, null);
                    });
                    ListStackPanelCandidates.Children.Add(item);
                    AnimateItem(item);
                }

                if (ListStackPanel.Children.Count == 0)
                {
                    ListStackPanel.Children.Add(new TextBlock { Text = "暂无启动台项", Opacity = 0.6 });
                }
                if (ListStackPanelCandidates.Children.Count == 0)
                {
                    ListStackPanelCandidates.Children.Add(new TextBlock { Text = "暂无候选", Opacity = 0.6 });
                }

                ListScrollViewer.Visibility = Visibility.Visible;
            }
            catch (Exception e)
            {
                ListStackPanel.Children.Clear();
                ListStackPanelCandidates.Children.Clear();
                ListStackPanel.Children.Add(new TextBlock { Text = "加载失败：" + e.Message, Opacity = 0.8, TextWrapping = TextWrapping.Wrap });
                ListStackPanelCandidates.Children.Add(new TextBlock { Text = "暂无候选", Opacity = 0.6 });
                ListScrollViewer.Visibility = Visibility.Visible;
            }
            isAnimationDisabledOnce = false;
        }

        private void AnimateItem(Border borderItem)
        {
            if (!isAnimationDisabledOnce && MainWindow.Settings.Look.IsAnimationEnhanced)
            {
                DoubleAnimation opacityAnimation = new()
                {
                    From = 0,
                    To = 1,
                    Duration = TimeSpan.FromMilliseconds(220),
                    EasingFunction = new CubicEase() { EasingMode = EasingMode.EaseOut }
                };
                borderItem.BeginAnimation(OpacityProperty, opacityAnimation);

                ThicknessAnimation marginAnimation = new()
                {
                    From = new Thickness(0, 12, 0, borderItem.Margin.Bottom),
                    To = new Thickness(0, 0, 0, borderItem.Margin.Bottom),
                    Duration = TimeSpan.FromMilliseconds(220),
                    EasingFunction = new CubicEase() { EasingMode = EasingMode.EaseOut }
                };
                borderItem.BeginAnimation(MarginProperty, marginAnimation);
            }
        }

        private FrameworkElement CreateBuiltinIcon(BuiltinLauncherItem item)
        {
            if (item.Type == "thispc")
            {
                try
                {
                    return new Image
                    {
                        Source = new BitmapImage(new Uri("pack://application:,,,/Resources/ThisPC.ico")),
                        Height = 19,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                }
                catch { }
            }
            if (item.Type == "app" && !string.IsNullOrWhiteSpace(item.Target) && File.Exists(item.Target))
            {
                try
                {
                    using (Drawing.Bitmap bitmap = Drawing.Icon.ExtractAssociatedIcon(item.Target).ToBitmap())
                    {
                        BitmapSource source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bitmap.GetHbitmap(), IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        return new Image { Source = source, Height = 19, VerticalAlignment = VerticalAlignment.Center };
                    }
                }
                catch { }
            }
            return new FontIcon
            {
                Icon = ToolActionHelper.GetIcon(new ToolAction { Type = item.Type }),
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private Border CreateRow(FrameworkElement icon, string name, bool isCandidate, Action buttonAction)
        {
            Border border = new()
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Height = 48,
                Background = (Brush)FindResource(ThemeKeys.CardBackgroundFillColorDefaultBrushKey),
                CornerRadius = new CornerRadius(4),
                BorderBrush = (Brush)FindResource("BorderBrush"),
                BorderThickness = new Thickness(1)
            };
            Grid grid = new()
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(16, 8, 16, 8)
            };
            SimpleStackPanel content = new()
            {
                Spacing = 8,
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(icon);
            content.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
            Button button = new()
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Width = 28,
                Height = 28,
                Background = Brushes.Transparent,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, -6, 0),
                Content = new FontIcon { Icon = isCandidate ? FluentSystemIcons.Add_20_Regular : FluentSystemIcons.Delete_20_Regular }
            };
            button.Click += (s, e) => buttonAction?.Invoke();
            grid.Children.Add(content);
            grid.Children.Add(button);
            border.Child = grid;
            return border;
        }

        private void ButtonRefresh_Click(object sender, RoutedEventArgs e)
        {
            ListStackPanel.Children.Clear();
            ListStackPanelCandidates.Children.Clear();
            LauncherBuiltinHelper.ClearCache();
            LoadList();
        }

        private void ButtonNew_Click(object sender, RoutedEventArgs e)
        {
            TextBoxFilePath.Text = "";
            TextBoxLinkName.Text = "";
            ListScrollViewer.Visibility = Visibility.Collapsed;

            ThicknessAnimation gridInsertMarginAnimation = new()
            {
                From = new Thickness(0, 72, 0, -72),
                To = new Thickness(0),
                Duration = TimeSpan.FromMilliseconds(500),
                EasingFunction = new CubicEase() { EasingMode = EasingMode.EaseOut }
            };
            GridInsert.BeginAnimation(MarginProperty, gridInsertMarginAnimation);

            DoubleAnimation gridInsertOpacityAnimation = new()
            {
                From = 0,
                To = 1,
                Duration = TimeSpan.FromMilliseconds(500),
                EasingFunction = new CubicEase() { EasingMode = EasingMode.EaseOut }
            };
            GridInsert.BeginAnimation(OpacityProperty, gridInsertOpacityAnimation);

            GridInsert.Visibility = Visibility.Visible;
        }

        private void ButtonCancelNew_Click(object sender, RoutedEventArgs e)
        {
            HideInsertPanel();
        }

        private void ButtonSaveNew_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                WshShell shell = new WshShell();
                IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(AppDomain.CurrentDomain.BaseDirectory + @"LauncherLinks\" + TextBoxLinkName.Text + ".lnk");
                shortcut.TargetPath = TextBoxFilePath.Text;
                shortcut.WorkingDirectory = Path.GetFullPath(TextBoxFilePath.Text);
                shortcut.Description = "ZongziTEK";
                shortcut.Save();
                HideInsertPanel();
                ButtonRefresh_Click(null, null);
            }
            catch (Exception ex) { MessageBox.Show("新建项时出现错误：\r\n" + ex.Message); }
        }

        private void HideInsertPanel()
        {
            GridInsert.Visibility = Visibility.Collapsed;
            ListScrollViewer.Visibility = Visibility.Visible;
        }

        private void ButtonBrowsePath_Click(object sender, RoutedEventArgs e)
        {
            System.Windows.Forms.OpenFileDialog fileBrowser = new System.Windows.Forms.OpenFileDialog()
            {
                Title = "选择文件",
                Multiselect = false,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
            };
            fileBrowser.ShowDialog();
            TextBoxFilePath.Text = fileBrowser.FileName;
        }

        private void TextBoxFilePath_TextChanged(object sender, TextChangedEventArgs e)
        {
            try
            {
                TextBoxLinkName.Text = Path.GetFileNameWithoutExtension(TextBoxFilePath.Text);
            }
            catch (Exception) { }
        }

        private void SystemEvents_UserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            isAnimationDisabledOnce = true;
            ButtonRefresh_Click(null, null);
        }
    }
}