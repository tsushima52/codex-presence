using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace LocalPresence
{
    internal sealed partial class Panel
    {
        bool Motion
        {
            get { return Window.IsVisible && Window.IsLoaded && !closing && SystemParameters.ClientAreaAnimation; }
        }

        // Set the final value first. Reversals start at the current rendered
        // position, and no animation continues holding a property afterwards.
        static void Ease(IAnimatable target, DependencyProperty property, double from, double to, int ms)
        {
            target.BeginAnimation(property, null);
            ((DependencyObject)target).SetValue(property, to);
            if (ms == 0 || Math.Abs(from - to) < .001) return;
            var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms)) {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            target.BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
        }

        void BindMotion()
        {
            foreach (var name in new[] { "ShowActions", "AnimateIcon", "UseAsset", "SharedApp", "AutoStart",
                                         "Resume", "AutoUpdate", "UsageOptIn" })
            {
                var box = Part<CheckBox>(name);
                box.ApplyTemplate();
                SetSwitch(box, false);
                box.Loaded += delegate { SetSwitch(box, false); };
                box.IsVisibleChanged += delegate { if (box.IsLoaded) SetSwitch(box, false); };
                box.Checked += delegate { SetSwitch(box, true); };
                box.Unchecked += delegate { SetSwitch(box, true); };
            }
            Part<Grid>("Tabs").SizeChanged += delegate { SetPill(false); };
        }

        void SetSwitch(CheckBox box, bool animate)
        {
            if (box.Template == null) return;
            var knob = box.Template.FindName("Knob", box) as Border;
            var track = box.Template.FindName("OnTrack", box) as Border;
            if (knob == null || track == null) return;
            var shift = knob.RenderTransform as TranslateTransform;
            if (shift == null) knob.RenderTransform = shift = new TranslateTransform();
            bool active = box.IsChecked == true;
            bool glide = animate && box.IsVisible && Motion;
            Ease(shift, TranslateTransform.XProperty, shift.X, active ? 17 : 0, glide ? 205 : 0);
            Ease(track, UIElement.OpacityProperty, track.Opacity, active ? 1 : 0, glide ? 160 : 0);
        }

        void SetPill(bool animate)
        {
            var pill = Part<Border>("TabPill");
            var tab = Part<RadioButton>("SettingsTab");
            var shift = (TranslateTransform)pill.RenderTransform;
            double offset = settingsOpen ? tab.TranslatePoint(new Point(), Part<Grid>("Tabs")).X : 0;
            Ease(shift, TranslateTransform.XProperty, shift.X, offset, animate && Motion ? 265 : 0);
        }

        void SlidePage(bool toSettings)
        {
            SetPill(true);
            var page = Part<StackPanel>("PageContent");
            var slide = (TranslateTransform)page.RenderTransform;
            bool glide = Motion;
            Ease(slide, TranslateTransform.XProperty, toSettings ? 18 : -18, 0, glide ? 255 : 0);
            Ease(page, UIElement.OpacityProperty, .45, 1, glide ? 180 : 0);
        }

        void RevealNumber(TextBlock value)
        {
            Ease(value, UIElement.OpacityProperty, .55, 1, Motion ? 200 : 0);
        }

        static string ModelDetails(Snapshot state)
        {
            var info = state.Info;
            string result = info.Model;
            if (!String.IsNullOrEmpty(info.Effort)) result += "  ·  " + info.Effort;
            if (!String.IsNullOrEmpty(info.Speed)) result += "  ·  " + info.Speed;
            return result;
        }

        string UpdatedAt(long seconds)
        {
            if (seconds <= 0) return "";
            DateTime t = DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime;
            string stamp = t.ToString(t.Date == DateTime.Today ? "HH:mm" : (english ? "MMM d, HH:mm" : "dd.MM HH:mm"),
                                      CultureInfo.InvariantCulture);
            return T("Обновлено в ", "Updated at ") + stamp;
        }

        void ShowLimits(Snapshot state)
        {
            Reading info = state != null && state.Ready ? state.Info : null;
            int? week = info == null ? null : info.Week;
            int? five = info == null ? null : info.FiveHours;
            bool both = five.HasValue && week.HasValue;
            string weekTime = week.HasValue ? UpdatedAt(info.LimitTime) : "";
            string fiveTime = five.HasValue ? UpdatedAt(info.FiveHourTime) : "";
            // A single bar fills the row. When two values are available, keep
            // each observation time on its own bar instead of mixing reports.
            var weekly = Part<StackPanel>("WeekPanel");
            var shortTerm = Part<StackPanel>("FiveHourPanel");
            Grid.SetColumn(weekly, both ? 1 : 0);
            Grid.SetColumnSpan(weekly, both ? 1 : 2);
            Grid.SetColumnSpan(shortTerm, both ? 1 : 2);
            weekly.Margin = new Thickness(both ? 10 : 0, 0, 0, 0);
            shortTerm.Margin = new Thickness(0, 0, both ? 10 : 0, 0);
            weekly.ToolTip = week.HasValue ? weekTime : null;
            shortTerm.ToolTip = five.HasValue ? fiveTime : null;
            SetMeter(weekly, "Meter", "MeterFill", "WeekLeft", week, both);
            SetMeter(shortTerm, "FiveHourMeter", "FiveHourFill", "FiveHourLeft", five, both);

            var source = Part<TextBlock>("Source");
            source.Visibility = ShowIf(!both);
            if (state == null || both) source.Text = "";
            else if (state.Started <= 0) source.Text = T("Активность скрыта", "Activity hidden");
            else if (!state.Ready) source.Text = T("Отправь сообщение в Codex", "Send a message in Codex");
            else if (five.HasValue || week.HasValue) source.Text = five.HasValue ? fiveTime : weekTime;
            else source.Text = T("Жду данные о лимите", "Waiting for limit data");
        }

        void SetMeter(StackPanel panel, string meterName, string fillName, string textName, int? remaining, bool both)
        {
            panel.Visibility = Part<Border>(meterName).Visibility = ShowIf(remaining.HasValue);
            var text = Part<TextBlock>(textName);
            text.HorizontalAlignment = both ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            string label = remaining.HasValue ? remaining.Value.ToString(CultureInfo.InvariantCulture) + "%" : "";
            if (text.Text == label) return;
            text.Text = label;
            var scale = (ScaleTransform)Part<Border>(fillName).RenderTransform;
            Ease(scale, ScaleTransform.ScaleXProperty, scale.ScaleX, Math.Min(1, Math.Max(0, remaining.GetValueOrDefault() / 100.0)),
                Motion && !settingsOpen && remaining.HasValue ? 400 : 0);
        }
    }
}
