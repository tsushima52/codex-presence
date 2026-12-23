using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace LocalPresence
{
    internal sealed partial class Settings
    {
        internal ActivityMode Actions
        {
            get
            {
                try
                {
                    var file = new FileInfo(Path.Combine(Folder, "activity.txt"));
                    if (file.Exists && file.Length <= 16 &&
                        (file.Attributes & FileAttributes.ReparsePoint) == 0 &&
                        (file.Directory.Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        switch (File.ReadAllText(file.FullName).Trim())
                        {
                            case "animated": return ActivityMode.Animated;
                            case "text": return ActivityMode.Text;
                        }
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return ActivityMode.Classic;
            }
        }

        internal bool SaveActions(ActivityMode mode)
        {
            return WritePreference("activity.txt", mode == ActivityMode.Animated ? "animated" :
                mode == ActivityMode.Text ? "text" : "classic");
        }
    }

    internal sealed partial class Panel
    {
        ActivityMode activityMode;
        AnimatedIcon animatedIcon;

        void BindActivity()
        {
            var show = Part<CheckBox>("ShowActions");
            var animate = Part<CheckBox>("AnimateIcon");
            show.IsChecked = activityMode != ActivityMode.Classic;
            animate.IsEnabled = show.IsChecked == true;
            animate.IsChecked = activityMode == ActivityMode.Animated;
            show.Click += delegate
            {
                // A custom Discord asset stays in use until animation is explicitly enabled.
                var mode = show.IsChecked == true ?
                    (useAsset.IsChecked == true ? ActivityMode.Text : ActivityMode.Animated) : ActivityMode.Classic;
                ChangeActivity(mode);
            };
            animate.Click += delegate
            {
                ChangeActivity(animate.IsChecked == true ? ActivityMode.Animated : ActivityMode.Text);
            };
            RenderActivity();
        }

        void ChangeActivity(ActivityMode requested)
        {
            if (closing || phase == Phase.Switching) return;
            if (settings.SaveActions(requested)) activityMode = requested;
            else MessageBox.Show(Window, T("Не удалось сохранить режим активности. Предыдущий выбор остаётся в силе.",
                "Could not save your activity mode. Your previous choice is still in effect."), "Codex Presence");
            Part<CheckBox>("ShowActions").IsChecked = activityMode != ActivityMode.Classic;
            Part<CheckBox>("AnimateIcon").IsEnabled = activityMode != ActivityMode.Classic;
            Part<CheckBox>("AnimateIcon").IsChecked = activityMode == ActivityMode.Animated;
            useAsset.IsEnabled = sharingId == null && activityMode != ActivityMode.Animated;
            if (worker != null) generation = worker.Change(sharingId, useAsset.IsChecked == true, activityMode);
            RenderActivity();
        }

        void RenderActivity()
        {
            if (closing || animatedIcon == null) return;
            bool available = latest != null && latest.Ready;
            var kind = available ? latest.Info.Action : ActionKind.Sleeping;
            var mode = available ? activityMode : ActivityMode.Classic;
            Part<TextBlock>("ActionLabel").Text = Activity.Details(mode, kind);
            bool moving = mode == ActivityMode.Animated;
            var logo = Part<Image>("Logo");
            logo.Width = logo.Height = moving ? 80 : 96;
            logo.Margin = new Thickness(moving ? 0 : -8);
            animatedIcon.Show(moving ? Activity.Motion(kind) : null,
                Window.IsVisible && !settingsOpen && SystemParameters.ClientAreaAnimation);
        }
    }
}
