using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using TinyMetropolis.ViewModels;

namespace TinyMetropolis.Views;

public partial class MainWindow : Window
{
    private static readonly IReadOnlyList<FilePickerFileType> SaveTypes =
        new[] { new FilePickerFileType("City save") { Patterns = new[] { "*.json" } } };

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private MainWindowViewModel? Vm => DataContext as MainWindowViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Vm is { } vm)
        {
            Map.Attach(vm);
            vm.FocusRequested += (x, y) => Map.FocusOn(x, y);
            vm.PropertyChanged += (_, args) =>
            {
                // Put the cursor in the amount box so the user can type right away.
                if (args.PropertyName == nameof(MainWindowViewModel.IsBankDialogOpen) && vm.IsBankDialogOpen)
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => BankAmountBox.Focus());
                // A different construction selected: show its inspector from the top.
                if (args.PropertyName == nameof(MainWindowViewModel.SelectedBuilding))
                    InspectorScroll.ScrollToHome();
            };
        }
    }

    /// <summary>A ready production slot is clickable as a whole: sends its item to the warehouse.</summary>
    private void OnSlotTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: SlotViewModel { ClickToSend: true } slot })
        {
            slot.SendCommand.Execute(null);
            e.Handled = true;
        }
    }

    // Listens even when a focused control (e.g. an Auto-build number box) already handled the key,
    // so Esc and the F2/F3 shortcuts always work.
    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (Vm is not { } vm) return;
        if (e.Key == Key.Escape)
        {
            vm.CancelTool();
            e.Handled = true;
        }
        else if (vm.HandleShortcut(e.Key))
            e.Handled = true;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        Vm?.AutoSave();
        base.OnClosing(e);
    }

    /// <summary>Start screen: copy a save file from anywhere into the profile folder and play it.</summary>
    private async void OnImportClick(object? sender, RoutedEventArgs e)
    {
        if (Vm is not { } vm) return;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import a city",
                AllowMultiple = false,
                FileTypeFilter = SaveTypes
            });
            if (files.Count == 0) return;

            await using var stream = await files[0].OpenReadAsync();
            using var reader = new StreamReader(stream);
            vm.ImportCity(await reader.ReadToEndAsync(), Path.GetFileNameWithoutExtension(files[0].Name));
        }
        catch (Exception ex)
        {
            vm.StartScreenMessage = $"Could not import that file: {ex.Message}";
        }
    }
}
