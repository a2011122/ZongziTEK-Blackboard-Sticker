using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ZongziTEK_Blackboard_Sticker
{
    public partial class TimetableEditorItem : UserControl
    {
        public TimetableEditorItem()
        {
            InitializeComponent();
        }

        public event EventHandler LessonInfoChanged;
        public event EventHandler LessonDeleting;

        private bool isLoaded = false;
        private Point dragStartPoint;

        public static readonly DependencyProperty SubjectProperty =
            DependencyProperty.Register("Subject", typeof(string), typeof(TimetableEditorItem), new PropertyMetadata("", OnLessonPropertyChanged));

        public string Subject
        {
            get { return (string)GetValue(SubjectProperty); }
            set { SetValue(SubjectProperty, value); }
        }

        public static readonly DependencyProperty SubjectSuggestionsProperty =
            DependencyProperty.Register("SubjectSuggestions", typeof(IEnumerable<string>), typeof(TimetableEditorItem), new PropertyMetadata(null));

        public IEnumerable<string> SubjectSuggestions
        {
            get { return (IEnumerable<string>)GetValue(SubjectSuggestionsProperty); }
            set { SetValue(SubjectSuggestionsProperty, value); }
        }

        public static readonly DependencyProperty PeriodLabelProperty =
            DependencyProperty.Register("PeriodLabel", typeof(string), typeof(TimetableEditorItem), new PropertyMetadata(""));

        public string PeriodLabel
        {
            get { return (string)GetValue(PeriodLabelProperty); }
            set { SetValue(PeriodLabelProperty, value); }
        }

        public static readonly DependencyProperty IsExamProperty =
            DependencyProperty.Register("IsExam", typeof(bool), typeof(TimetableEditorItem), new PropertyMetadata(false, OnLessonPropertyChanged));

        public bool IsExam
        {
            get { return (bool)GetValue(IsExamProperty); }
            set { SetValue(IsExamProperty, value); }
        }

        public static readonly DependencyProperty IsDoubleLessonProperty =
            DependencyProperty.Register("IsDoubleLesson", typeof(bool), typeof(TimetableEditorItem), new PropertyMetadata(false, OnDoubleLessonPropertyChanged));

        public bool IsDoubleLesson
        {
            get { return (bool)GetValue(IsDoubleLessonProperty); }
            set { SetValue(IsDoubleLessonProperty, value); }
        }

        public static readonly DependencyProperty IsSplitBelowProperty =
            DependencyProperty.Register("IsSplitBelow", typeof(bool), typeof(TimetableEditorItem), new PropertyMetadata(false));

        public bool IsSplitBelow
        {
            get { return (bool)GetValue(IsSplitBelowProperty); }
            set { SetValue(IsSplitBelowProperty, value); }
        }

        public static readonly DependencyProperty IsStrongClassOverNotificationEnabledProperty =
            DependencyProperty.Register("IsStrongClassOverNotificationEnabled", typeof(bool), typeof(TimetableEditorItem), new PropertyMetadata(false));

        public bool IsStrongClassOverNotificationEnabled
        {
            get { return (bool)GetValue(IsStrongClassOverNotificationEnabledProperty); }
            set { SetValue(IsStrongClassOverNotificationEnabledProperty, value); }
        }

        private static void OnLessonPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is TimetableEditorItem item && item.isLoaded)
            {
                item.LessonInfoChanged?.Invoke(item, EventArgs.Empty);
            }
        }

        private static void OnDoubleLessonPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is TimetableEditorItem item && item.TextBlockDoubleLesson != null)
            {
                item.TextBlockDoubleLesson.Visibility = item.IsDoubleLesson ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void OnLessonDeleting()
        {
            LessonDeleting?.Invoke(this, EventArgs.Empty);
        }

        private void MenuItemDelete_Click(object sender, RoutedEventArgs e)
        {
            OnLessonDeleting();
        }

        private void MenuItemSplit_Click(object sender, RoutedEventArgs e)
        {
            IsSplitBelow = MenuItemSplit.IsChecked;
            LessonInfoChanged?.Invoke(this, EventArgs.Empty);
        }

        private void MenuItemStrongNotification_Click(object sender, RoutedEventArgs e)
        {
            IsStrongClassOverNotificationEnabled = MenuItemStrongNotification.IsChecked;
            LessonInfoChanged?.Invoke(this, EventArgs.Empty);
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            MenuItemSplit.IsChecked = IsSplitBelow;
            MenuItemStrongNotification.IsChecked = IsStrongClassOverNotificationEnabled;
            TextBlockDoubleLesson.Visibility = IsDoubleLesson ? Visibility.Visible : Visibility.Collapsed;
            isLoaded = true;
        }

        private void DragHandle_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            dragStartPoint = e.GetPosition(null);
        }

        private void DragHandle_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            Point current = e.GetPosition(null);
            if (Math.Abs(current.X - dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(current.Y - dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            DragDrop.DoDragDrop(this, this, DragDropEffects.Move);
        }
    }
}