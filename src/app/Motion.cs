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

        void ShowLimit(int? week)
        {
            var meter = Part<Border>("Meter");
            var scale = (ScaleTransform)Part<Border>("MeterFill").RenderTransform;
            var text = Part<TextBlock>("WeekLeft");
            var label = week.HasValue ? week.Value.ToString(CultureInfo.InvariantCulture) + "%" : "";
            meter.Visibility = Part<StackPanel>("LimitLabel").Visibility = ShowIf(week.HasValue);
            if (text.Text == label) return;
            text.Text = label;
            Ease(scale, ScaleTransform.ScaleXProperty, scale.ScaleX, Math.Min(1, Math.Max(0, week.GetValueOrDefault() / 100.0)),
                Motion && !settingsOpen ? 400 : 0);
        }
    }
}
