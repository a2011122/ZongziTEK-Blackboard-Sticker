using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using ZongziTEK_Blackboard_Sticker.Fork;

namespace ZongziTEK_Blackboard_Sticker.Pages.SettingsPages
{
    public partial class AboutPage : Page
    {
        public AboutPage()
        {
            InitializeComponent();

            Version version = Assembly.GetExecutingAssembly().GetName().Version;
            TextBlockVersion.Text = version.ToString();
            RunForkRepository.Text = ForkUtils.ForkRepositoryUrl;
            RunUpstreamRepository.Text = ForkUtils.UpstreamRepositoryUrl;
        }

        private void HyperlinkFork_Click(object sender, RoutedEventArgs e)
        {
            ForkUtils.OpenForkRepository();
        }

        private void Hyperlink_Click(object sender, RoutedEventArgs e)
        {
            ForkUtils.OpenUpstreamRepository();
        }
    }
}