using System;
using System.Media;
using System.Windows;
using System.Windows.Threading;

namespace ZongziTEK_Blackboard_Sticker
{
    public partial class CountdownTimerWindow : Window
    {
        private readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private DateTime endTime;

        public CountdownTimerWindow(string title, int durationSeconds)
        {
            InitializeComponent();
            Title = string.IsNullOrWhiteSpace(title) ? "计时器" : title;
            TextBlockTitle.Text = Title;
            endTime = DateTime.Now.AddSeconds(Math.Max(1, durationSeconds));
            timer.Tick += Timer_Tick;
            timer.Start();
            UpdateDisplay();
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            UpdateDisplay();
            if (DateTime.Now >= endTime)
            {
                timer.Stop();
                TextBlockTime.Text = "时间到";
                SystemSounds.Exclamation.Play();
            }
        }

        private void UpdateDisplay()
        {
            TimeSpan left = endTime - DateTime.Now;
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            TextBlockTime.Text = left.TotalHours >= 1 ? left.ToString(@"hh\:mm\:ss") : left.ToString(@"mm\:ss");
        }

        private void ButtonStop_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            timer.Stop();
        }
    }
}