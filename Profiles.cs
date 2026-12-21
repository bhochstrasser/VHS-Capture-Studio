using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Studio;

public partial class MainWindow
{
    private static readonly string ProfilesFile = Path.Combine(App.Home, "profiles.json");
    private ProfileBook book = ProfileBook.Empty;
    private Guid activeId;
    private bool syncingPicker;
    private string? profileError;
    private NamedProfile? Active => book.Find(activeId);
    private CaptureProfile? Saved => Active?.Settings;
    private sealed record Choice(Guid Id, string Name, bool Default)
    {
        public override string ToString() => Default ? Name + "   ·   Default" : Name;
    }

    // Keep the last actual display state, including a missing input. A disconnected
    // device should not, by itself, cause a prompt to discard edits.
    private sealed record InputState(InputDevice? Video, InputDevice? Audio, InputMode? Mode, string? Ratio, string? Order);
    private InputState? baseline;
    private InputState ReadInputs() => new(VideoInput.SelectedItem as InputDevice,
        AudioInput.SelectedItem as InputDevice, Modes.SelectedItem as InputMode,
        Aspect.SelectedItem as string, Fields.SelectedItem as string);
    private bool Edited => baseline != null && baseline != ReadInputs();

    private void OpenProfiles()
    {
        try
        {
            book = ProfileBook.Open(ProfilesFile, prefs.Profile);
            activeId = book.DefaultId;
        }
        catch (Exception ex)
        {
            App.Log(ex.ToString());
            profileError = $"Could not load {ProfilesFile}. The file was left untouched. {ex.Message}";
        }
        SyncPicker();
    }

    private void SyncPicker()
    {
        syncingPicker = true;
        try
        {
            var choices = book.Items.Select(p => new Choice(p.Id, p.Name, p.Id == book.DefaultId)).ToArray();
            foreach (var picker in new[] { ProfilePicker, LivePicker })
            {
                picker.ItemsSource = choices;
                picker.SelectedIndex = Array.FindIndex(book.Items, p => p.Id == activeId);
                picker.ToolTip = picker.SelectedItem?.ToString();
            }
            ProfilePicker.Visibility = Active == null ? Visibility.Collapsed : Visibility.Visible;
            NoProfiles.Visibility = Active == null ? Visibility.Visible : Visibility.Collapsed;
            NoProfiles.Text = profileError ?? "No saved profiles. Choose your inputs and use Save as.";
            UpdateActions();
        }
        finally { syncingPicker = false; }
    }

    private void UpdateActions()
    {
        bool idle = discovery == null && profileError == null;
        bool named = idle && Active != null;
        ProfilePicker.IsEnabled = named;
        RenameButton.IsEnabled = DeleteButton.IsEnabled = named;
        DefaultButton.IsEnabled = named && activeId != book.DefaultId;
        var draft = CurrentProfile();
        SaveCopy.IsEnabled = idle && problem == null && draft != null;
        CommitProfile.IsEnabled = named && SaveCopy.IsEnabled && draft != Saved;
    }

    private bool ConfirmDiscard()
    {
        if (!Edited) return true;
        return MessageBox.Show(this, "Discard the unsaved capture settings? Your saved profiles will stay unchanged.",
            "Unsaved changes", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    private async void ProfileChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ready || syncingPicker || sender is not ComboBox { SelectedItem: Choice next } || next.Id == activeId) return;
        bool change = discovery == null && preview == null && ConfirmDiscard();
        if (change) activeId = next.Id;
        syncingPicker = true;
        try
        {
            foreach (var picker in new[] { ProfilePicker, LivePicker })
            {
                picker.SelectedIndex = Array.FindIndex(book.Items, p => p.Id == activeId);
                picker.ToolTip = picker.SelectedItem?.ToString();
            }
        }
        finally { syncingPicker = false; }
        if (change) await CheckInputs(true);
    }

    // Commit a replacement only after the atomic file save succeeds.
    private bool CommitBook(ProfileBook next, Guid selection)
    {
        if (profileError != null || discovery != null) return false;
        try { next.Write(ProfilesFile); }
        catch (Exception ex)
        {
            Notify("Could not save profiles. Your previous profiles are unchanged. " + ex.Message);
            return false;
        }
        book = next;
        activeId = selection;
        SyncPicker();
        App.Log($"Profiles updated. Count {book.Items.Length}. Active ID {activeId}.");
        return true;
    }

    private void SaveProfile(object sender, RoutedEventArgs e)
    {
        if (Active is not NamedProfile entry || CurrentProfile() is not CaptureProfile draft) return;
        if ((entry.Settings.VideoId != draft.VideoId || entry.Settings.AudioId != draft.AudioId) &&
            MessageBox.Show(this, $"Replace the inputs in “{entry.Name}” with {draft.VideoName} and {draft.AudioName}?\n\nTo keep both setups, choose No and use Save as.",
                "Change profile inputs", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (!CommitBook(book.Update(entry.Id, draft), entry.Id)) return;
        baseline = ReadInputs();
        UpdateProfile();
    }

    private void SaveAsProfile(object sender, RoutedEventArgs e)
    {
        if (CurrentProfile() is not CaptureProfile draft) return;
        string? name = AskName(null, ProfileBook.SuggestName(draft));
        if (name == null) return;
        var next = book.Add(name, draft);
        if (!CommitBook(next, next.Items[^1].Id)) return;
        baseline = ReadInputs();
        UpdateProfile();
    }

    private void RenameProfile(object sender, RoutedEventArgs e)
    {
        if (Active is not NamedProfile entry) return;
        string? name = AskName(entry, entry.Name);
        if (name == null || name == entry.Name) return;
        if (CommitBook(book.Rename(entry.Id, name), entry.Id)) UpdateProfile();
    }

    private void MakeDefault(object sender, RoutedEventArgs e)
    {
        if (Active != null && CommitBook(book.MakeDefault(activeId), activeId)) UpdateProfile();
    }

    private async void DeleteProfile(object sender, RoutedEventArgs e)
    {
        if (Active is not NamedProfile entry) return;
        var next = book.Remove(entry.Id);
        string after = next.Find(next.DefaultId) is NamedProfile fallback
            ? $"“{fallback.Name}” will open as the default." : "There will be no saved profiles.";
        string discard = Edited ? "\nThis also discards unsaved changes." : "";
        if (MessageBox.Show(this, $"Delete “{entry.Name}”? {after}{discard}\n\nVideo files will stay in place.",
            "Delete capture profile", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        if (CommitBook(next, next.DefaultId)) await CheckInputs(true);
    }

    private string? AskName(NamedProfile? rename, string suggestion)
    {
        var dialog = new Window
        {
            Owner = this, Title = rename == null ? "Save profile as" : "Rename profile",
            ShowInTaskbar = false, Width = 440, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            Background = (Brush)Resources["Surface"], Foreground = Foreground, FontSize = 14
        };
        var panel = new StackPanel { Margin = new Thickness(22) };
        dialog.Content = panel;
        panel.Children.Add(new TextBlock { Text = "Profile name", FontWeight = FontWeights.SemiBold });
        var input = new TextBox
        {
            Text = suggestion, Padding = new Thickness(10,8,10,8), Margin = new Thickness(0,8,0,6),
            Background = (Brush)Resources["ButtonBrush"], Foreground = Foreground, CaretBrush = Foreground,
            BorderBrush = (Brush)Resources["Accent"], MaxLength = 60
        };
        panel.Children.Add(input);
        var message = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Resources["Muted"] };
        panel.Children.Add(message);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0,18,0,0) };
        panel.Children.Add(row);
        // Dynamic resources in the shared button styles need a local lookup in the owned window.
        foreach (string key in new[] { "ButtonBrush", "Ink", "Accent", "OnAccent" })
            dialog.Resources[key] = Resources[key];
        var cancel = new Button { Content = "Cancel", IsCancel = true, Style = (Style)Resources[typeof(Button)] };
        var ok = new Button { Content = rename == null ? "Save" : "Rename", IsDefault = true,
            Margin = new Thickness(8,0,0,0), Style = (Style)Resources["Primary"] };
        row.Children.Add(cancel);
        row.Children.Add(ok);
        string? valid = null;
        void Validate()
        {
            try
            {
                valid = book.CheckedName(input.Text, rename?.Id ?? Guid.Empty);
                message.Text = rename == null ? "Creates a separate copy of the current settings." : "Only the name will change.";
                ok.IsEnabled = true;
            }
            catch (ArgumentException ex) { valid = null; message.Text = ex.Message; ok.IsEnabled = false; }
        }
        Validate();
        input.TextChanged += (_, _) => Validate();
        ok.Click += (_, _) => dialog.DialogResult = true;
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return dialog.ShowDialog() == true ? valid : null;
    }
}
