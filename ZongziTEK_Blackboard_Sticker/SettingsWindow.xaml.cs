using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using ZongziTEK_Blackboard_Sticker.Pages.SettingsPages;

namespace ZongziTEK_Blackboard_Sticker
{
    /// <summary>
    /// SettingsWindow.xaml 的交互逻辑
    /// </summary>
    public partial class SettingsWindow : Window
    {
        public SettingsWindow()
        {
            InitializeComponent();

            NavigationViewRoot.SelectedItem = NavigationViewRoot.MenuItems[0];
        }

        public void ShowLockScreenSettings()
        {
            if (NavigationViewRoot.MenuItems.Count > 7)
            {
                NavigationViewRoot.SelectedItem = NavigationViewRoot.MenuItems[7];
            }
            FrameRoot.Navigate(typeof(LockScreenSettingsPage));
        }

        private List<Type> pages = new()
        {
            typeof(BehaviorSettingsPage),
            typeof(LookSettingsPage),
            typeof(StorageSettingsPage),
            typeof(TimetableSettingsPage),
            typeof(InfoBoardSettingsPage),
            typeof(AutomationSettingsPage),
            typeof(InteractionsSettingsPage),
            typeof(LockScreenSettingsPage),
            typeof(AboutPage)
        };

        private void NavigationViewRoot_SelectionChanged(iNKORE.UI.WPF.Modern.Controls.NavigationView sender, iNKORE.UI.WPF.Modern.Controls.NavigationViewSelectionChangedEventArgs args)
        {
            NavigateFromNavigationItem(args.SelectedItemContainer ?? args.SelectedItem ?? sender.SelectedItem);
        }

        private void NavigationViewRoot_ItemInvoked(iNKORE.UI.WPF.Modern.Controls.NavigationView sender, iNKORE.UI.WPF.Modern.Controls.NavigationViewItemInvokedEventArgs args)
        {
            NavigateFromNavigationItem(args.InvokedItemContainer ?? args.InvokedItem);
        }

        private void NavigateFromNavigationItem(object item)
        {
            if (item == null) return;
            int currentPageIndex = -1;
            if (item is DependencyObject dependencyObject)
            {
                currentPageIndex = NavigationViewRoot.MenuItems.IndexOf(dependencyObject);
                if (currentPageIndex < 0)
                {
                    int footerIndex = NavigationViewRoot.FooterMenuItems.IndexOf(dependencyObject);
                    if (footerIndex >= 0) currentPageIndex = pages.Count - NavigationViewRoot.FooterMenuItems.Count + footerIndex;
                }
            }
            if (currentPageIndex < 0)
            {
                string content = item as string ?? (item as ContentControl)?.Content as string;
                if (content == "关于") currentPageIndex = pages.Count - 1;
            }
            if (currentPageIndex < 0 || currentPageIndex >= pages.Count) return;
            Type targetPage = pages[currentPageIndex];
            if (FrameRoot.Content != null && FrameRoot.Content.GetType() == targetPage) return;
            FrameRoot.Navigate(targetPage);
        }
    }
}
