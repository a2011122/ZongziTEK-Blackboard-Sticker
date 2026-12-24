using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using iNKORE.UI.WPF.Modern.Common.IconKeys;
using iNKORE.UI.WPF.Modern.Controls;
using ZongziTEK_Blackboard_Sticker.Models;
using MessageBox = iNKORE.UI.WPF.Modern.Controls.MessageBox;

namespace ZongziTEK_Blackboard_Sticker
{
    public partial class ScheduleEditorWindow : Window
    {
        public ScheduleTemplate ResultTemplate { get; private set; }

        private class PeriodRow
        {
            public TextBox LabelBox;
            public TextBox StartBox;
            public TextBox EndBox;
            public Period Source;
        }

        private readonly List<PeriodRow> rows = new List<PeriodRow>();

        public ScheduleEditorWindow(ScheduleTemplate template)
        {
            InitializeComponent();
            ResultTemplate = template;
            TextBoxName.Text = template.Name;
            SelectStage(template.Stage);
            foreach (var period in template.Periods)
            {
                rows.Add(CreateRow(period));
            }
            BuildRows();
        }

        private void SelectStage(string stage)
        {
            for (int i = 0; i < ComboBoxStage.Items.Count; i++)
            {
                if (ComboBoxStage.Items[i] is ComboBoxItem item && (string)item.Tag == stage)
                {
                    ComboBoxStage.SelectedIndex = i;
                    return;
                }
            }
            ComboBoxStage.SelectedIndex = 0;
        }

        private string GetSelectedStage()
        {
            if (ComboBoxStage.SelectedItem is ComboBoxItem item) return (string)item.Tag;
            return "custom";
        }

        private PeriodRow CreateRow(Period period)
        {
            return new PeriodRow
            {
                Source = period,
                LabelBox = new TextBox { Text = period?.Label ?? "", VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center },
                StartBox = new TextBox { Text = period != null ? period.StartTime.ToString(@"hh\:mm") : "08:00", VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center },
                EndBox = new TextBox { Text = period != null ? period.EndTime.ToString(@"hh\:mm") : "08:45", VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center }
            };
        }

        private void BuildRows()
        {
            PeriodsPanel.Children.Clear();
            for (int i = 0; i < rows.Count; i++)
            {
                PeriodRow row = rows[i];
                Grid grid = new Grid { Margin = new Thickness(0, 0, 0, 4), Height = 40 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });

                TextBlock indexText = new TextBlock { Text = (i + 1).ToString(), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                Grid.SetColumn(indexText, 0);
                grid.Children.Add(indexText);

                row.LabelBox.Margin = new Thickness(4, 0, 4, 0);
                Grid.SetColumn(row.LabelBox, 1);
                grid.Children.Add(row.LabelBox);

                row.StartBox.Margin = new Thickness(4, 0, 4, 0);
                Grid.SetColumn(row.StartBox, 2);
                grid.Children.Add(row.StartBox);

                row.EndBox.Margin = new Thickness(4, 0, 4, 0);
                Grid.SetColumn(row.EndBox, 3);
                grid.Children.Add(row.EndBox);

                Button deleteButton = new Button
                {
                    Padding = new Thickness(0),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Content = new FontIcon { Icon = FluentSystemIcons.Delete_20_Regular }
                };
                deleteButton.Click += (s, e) =>
                {
                    int index = rows.IndexOf(row);
                    if (index >= 0)
                    {
                        rows.RemoveAt(index);
                        BuildRows();
                    }
                };
                Grid.SetColumn(deleteButton, 4);
                grid.Children.Add(deleteButton);

                PeriodsPanel.Children.Add(grid);
            }
        }

        private void ButtonAddPeriod_Click(object sender, RoutedEventArgs e)
        {
            TimeSpan start = new TimeSpan(8, 0, 0);
            TimeSpan end = new TimeSpan(8, 45, 0);
            if (rows.Count > 0 && TimeSpan.TryParse(rows[rows.Count - 1].EndBox.Text, out TimeSpan lastEnd))
            {
                start = lastEnd + TimeSpan.FromMinutes(10);
                end = start + TimeSpan.FromMinutes(45);
            }
            rows.Add(CreateRow(new Period { Label = "第" + (rows.Count + 1) + "节", StartTime = start, EndTime = end }));
            BuildRows();
        }

        private void ButtonCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void ButtonOk_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TextBoxName.Text))
            {
                MessageBox.Show("请填写时间表名称");
                return;
            }
            if (rows.Count == 0)
            {
                MessageBox.Show("至少需要保留一个节次");
                return;
            }

            var periods = new List<Period>();
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (!TimeSpan.TryParseExact(row.StartBox.Text.Trim(), new[] { @"hh\:mm", @"h\:mm" }, CultureInfo.InvariantCulture, out TimeSpan start) &&
                    !TimeSpan.TryParse(row.StartBox.Text.Trim(), out start))
                {
                    MessageBox.Show("第" + (i + 1) + "节的开始时间格式不正确，请使用 HH:mm");
                    return;
                }
                if (!TimeSpan.TryParseExact(row.EndBox.Text.Trim(), new[] { @"hh\:mm", @"h\:mm" }, CultureInfo.InvariantCulture, out TimeSpan end) &&
                    !TimeSpan.TryParse(row.EndBox.Text.Trim(), out end))
                {
                    MessageBox.Show("第" + (i + 1) + "节的结束时间格式不正确，请使用 HH:mm");
                    return;
                }
                if (end <= start)
                {
                    MessageBox.Show("第" + (i + 1) + "节的结束时间必须晚于开始时间");
                    return;
                }
                periods.Add(new Period
                {
                    Index = i,
                    Label = string.IsNullOrWhiteSpace(row.LabelBox.Text) ? "第" + (i + 1) + "节" : row.LabelBox.Text.Trim(),
                    StartTime = start,
                    EndTime = end
                });
            }

            ResultTemplate = new ScheduleTemplate
            {
                Id = ResultTemplate.Id,
                Name = TextBoxName.Text.Trim(),
                Stage = GetSelectedStage(),
                Periods = periods
            };
            ResultTemplate.Normalize();
            DialogResult = true;
        }
    }
}