using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using Avalonia.Controls;
using System.Linq;
using Avalonia.Media;
using Avalonia.Threading;
using TinyMetropolis.Controls;
using TinyMetropolis.Models;
using TinyMetropolis.Models.Catalog;
using TinyMetropolis.Models.Factories;
using TinyMetropolis.Models.Items;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace TinyMetropolis.ViewModels;

public enum BankOperation
{
    Borrow,
    Invest,
    PayOff,
    Withdraw
}

public enum ToolKind
{
    Select,
    Build,
    Bulldoze,
    /// <summary>Buy a land plot next to the city (<see cref="LandRules"/>).</summary>
    Expand
}

public sealed partial class ToolItem : ObservableObject
{
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isLocked;

    /// <summary>City level needed to build it (1 = always available).</summary>
    public int UnlockLevel { get; init; } = 1;
    public string LockText => $"🔒 Unlocks at level {UnlockLevel}";

    /// <summary>For limited buildings (factories): "1 / 1 built" etc.; empty otherwise.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasCount))] private string _countText = "";
    [ObservableProperty] private IBrush _countBrush = Brushes.Gray;
    public bool HasCount => CountText.Length > 0 && !IsLocked;
    public double Opacity => IsLocked ? 0.45 : 1;

    partial void OnIsLockedChanged(bool value)
    {
        OnPropertyChanged(nameof(Opacity));
        OnPropertyChanged(nameof(HasCount));
    }

    public ToolItem(ToolKind kind, BuildingType? buildType, string name, string info, Color color)
    {
        Kind = kind;
        BuildType = buildType;
        Name = name;
        Info = info;
        Color = new SolidColorBrush(color);
    }

    public ToolKind Kind { get; }
    public BuildingType? BuildType { get; }
    public string Name { get; }
    public string Info { get; }
    public IBrush Color { get; }

    /// <summary>Set by the view model: makes this the active tool.</summary>
    public IRelayCommand? SelectCommand { get; set; }
}

/// <summary>A collapsible group of tools in the build menu.</summary>
public sealed partial class ToolCategory : ObservableObject
{
    [ObservableProperty] private bool _isExpanded = true;

    public ToolCategory(string name, params ToolItem[] tools)
    {
        Name = name;
        Tools = tools;
    }

    public string Name { get; }
    public ToolItem[] Tools { get; }
}

/// <summary>A product a selected factory can be ordered to make.</summary>
/// <summary>The selected station, the road tiles it reaches (with distance) and the houses it protects.</summary>
public sealed record StationFocus(Building Station, IReadOnlyDictionary<(int X, int Y), int> Coverage, HashSet<Building> Houses);

/// <summary>One item a house needs for its next level, with what the warehouse holds.</summary>
public sealed class RequestItemViewModel
{
    public RequestItemViewModel(IItem item, int need, int have)
    {
        Ok = have >= need;
        Image = ItemImages.Get(item);
        Text = Ok
            ? $"✔ {need} {item.Name}"
            : $"✘ {need - have} {item.Name} missing, {need} in total";
        Brush = Ok ? Brushes.LightGreen : new SolidColorBrush(Color.FromRgb(235, 120, 100));
    }

    public bool Ok { get; }
    public Avalonia.Media.Imaging.Bitmap? Image { get; }
    public string Text { get; }
    public IBrush Brush { get; }
}

/// <summary>One amount in the finances table, coloured by sign.</summary>
public sealed record FinanceCell(string Text, IBrush Brush)
{
    private static readonly IBrush Plus = new SolidColorBrush(Color.FromRgb(110, 210, 130));
    private static readonly IBrush Minus = new SolidColorBrush(Color.FromRgb(235, 120, 100));
    private static readonly IBrush Neutral = new SolidColorBrush(Color.FromRgb(140, 148, 158));

    public static readonly FinanceCell Empty = new("—", Neutral);

    public static FinanceCell Of(long? value)
    {
        if (value is not { } v || v == 0) return Empty;
        return new FinanceCell(v > 0 ? $"+${v:N0}" : $"−${-v:N0}", v > 0 ? Plus : Minus);
    }
}

/// <summary>A line of the finances table: a group header, a category, or a total.</summary>
public sealed class FinanceRowViewModel
{
    public string Name { get; init; } = "";
    public bool IsHeader { get; init; }
    public bool IsTotal { get; init; }
    public bool IsLine => !IsHeader;
    public FontWeight Weight => IsTotal ? FontWeight.Bold : FontWeight.Normal;
    public IBrush Background { get; init; } = Brushes.Transparent;
    public FinanceCell Expected { get; init; } = FinanceCell.Empty;
    public FinanceCell Yesterday { get; init; } = FinanceCell.Empty;
    public FinanceCell Week { get; init; } = FinanceCell.Empty;
    public FinanceCell AllTime { get; init; } = FinanceCell.Empty;
}

/// <summary>A saved city on the start screen.</summary>
public sealed partial class SavedCityViewModel : ObservableObject
{
    [ObservableProperty] private bool _isConfirmingDelete;
    [ObservableProperty] private string _error = "";

    public SavedCityViewModel(SavedCityInfo info, Action<SavedCityViewModel> load, Action<SavedCityViewModel> delete)
    {
        FilePath = info.FilePath;
        Name = info.Name;
        Details = $"Population {info.Population:N0} · ${info.Money:N0}" + (string.IsNullOrEmpty(info.DateText) ? "" : $" · {info.DateText}");
        LastPlayed = "Last played " + Ago(DateTime.UtcNow - info.LastPlayedUtc);
        LoadCommand = new RelayCommand(() => load(this));
        DeleteCommand = new RelayCommand(() =>
        {
            if (IsConfirmingDelete) delete(this);
            else IsConfirmingDelete = true;
        });
        CancelDeleteCommand = new RelayCommand(() => IsConfirmingDelete = false);
    }

    public string FilePath { get; }
    public string Name { get; }
    public string Details { get; }
    public string LastPlayed { get; }
    public IRelayCommand LoadCommand { get; }
    public IRelayCommand DeleteCommand { get; }
    public IRelayCommand CancelDeleteCommand { get; }

    private static string Ago(TimeSpan t) =>
        t.TotalMinutes < 1 ? "just now" :
        t.TotalHours < 1 ? $"{(int)t.TotalMinutes} min ago" :
        t.TotalDays < 1 ? $"{(int)t.TotalHours} h ago" :
        t.TotalDays < 2 ? "yesterday" : $"{(int)t.TotalDays} days ago";
}

/// <summary>An item the selected factory can be asked to produce (a button in a 2-column grid).</summary>
public sealed class ProductOptionViewModel
{
    public ProductOptionViewModel(IItem item, string? error, bool locked, Action order, bool showHint = true)
    {
        Name = item.Name;
        Image = ItemImages.Get(item);
        Details = locked
            ? $"🔒 Level {item.UnlockLevel}"
            : $"${item.ProductionCost():N0} · {City.FormatDuration(City.ProductionDays(item))} · sells ${item.Value:N0}";
        Inputs = item.Requirements.Count == 0 ? "" : "Needs " + item.RequirementsText();
        CanOrder = error == null;
        IsLocked = locked;
        Hint = locked || !showHint ? "" : error ?? "";
        Tooltip = $"{item.Name} — {item.Group}\nCost ${item.ProductionCost():N0} · takes {City.FormatDuration(City.ProductionDays(item))} · sells for ${item.Value:N0}\n" +
                  $"Needs: {item.RequirementsText()}\nUnlocks at level {item.UnlockLevel}" + (error != null ? $"\n{error}" : "");
        OrderCommand = new RelayCommand(order);
    }

    public string Name { get; }
    public Avalonia.Media.Imaging.Bitmap? Image { get; }
    public string Details { get; }
    public string Inputs { get; }
    public string Tooltip { get; }
    public bool HasInputs => Inputs.Length > 0;
    public bool CanOrder { get; }
    public bool IsLocked { get; }
    public IBrush DetailsBrush => IsLocked ? Brushes.Gold : Brushes.Gray;
    public string Hint { get; }
    public bool HasHint => Hint.Length > 0;
    public IRelayCommand OrderCommand { get; }
}

/// <summary>One slot of the selected factory's queue: free, waiting, producing or ready.</summary>
public sealed partial class SlotViewModel : ObservableObject
{
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _status = "";

    public SlotViewModel(int index, ProductionSlot? slot, SlotState state, bool canSend, Action send,
        bool canMoveUp = false, Action? moveUp = null, Func<string?>? checkRush = null, Action? rush = null)
    {
        _checkRush = checkRush;
        RushCommand = new RelayCommand(rush ?? (() => { }));
        CanMoveUp = canMoveUp;
        MoveUpCommand = new RelayCommand(moveUp ?? (() => { }));
        Slot = slot;
        Title = $"Slot {index + 1}";
        State = state;
        ProductName = slot?.Item.Name ?? "Free";
        Image = ItemImages.Get(slot?.Item);
        CanSend = canSend;
        SendCommand = new RelayCommand(send);
        Update();
    }

    public ProductionSlot? Slot { get; }
    public string Title { get; }
    public SlotState State { get; }
    public string ProductName { get; }
    public Avalonia.Media.Imaging.Bitmap? Image { get; }
    public bool HasImage => Image != null;
    public bool IsProducing => State == SlotState.Producing;
    public bool IsReady => State == SlotState.Ready;
    public bool CanSend { get; }
    public IRelayCommand SendCommand { get; }
    /// <summary>Ready and sendable: the whole slot is clickable (see MainWindow.OnSlotTapped).</summary>
    public bool ClickToSend => IsReady && CanSend;
    public string? SendTooltip => ClickToSend ? "Click to send it to the warehouse" : null;
    public bool IsWaiting => State == SlotState.Waiting;
    public bool CanMoveUp { get; }
    public IRelayCommand MoveUpCommand { get; }

    // Rush (spend Overtime to finish now): cost and availability change with time, so Update() refreshes them.
    private readonly Func<string?>? _checkRush;
    [ObservableProperty] private bool _canRush;
    [ObservableProperty] private string _rushText = "";
    [ObservableProperty] private string _rushTooltip = "";
    [ObservableProperty] private IBrush _rushBrush = Brushes.White;
    public IRelayCommand RushCommand { get; }
    public bool ShowRush => IsProducing && _checkRush != null;

    public string Icon => State switch
    {
        SlotState.Free => "○",
        SlotState.Waiting => "⏸",
        SlotState.Producing => "⚙",
        _ => "✔"
    };

    public IBrush StateBrush => State switch
    {
        SlotState.Free => Brushes.Gray,
        SlotState.Waiting => Brushes.SkyBlue,
        SlotState.Producing => Brushes.Gold,
        _ => Brushes.LimeGreen
    };

    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#9AA3AD"));
    private static readonly IBrush ReadyBrush = new SolidColorBrush(Color.Parse("#7CFC8A"));
    public IBrush StatusBrush => IsReady ? ReadyBrush : MutedBrush;
    public FontWeight StatusWeight => IsReady ? FontWeight.SemiBold : FontWeight.Normal;

    public void Update()
    {
        Progress = (Slot?.Progress ?? 0) * 100;
        Status = State switch
        {
            SlotState.Free => "empty — order an item",
            SlotState.Waiting => $"waiting in line · takes {City.FormatDuration((Slot?.TotalSeconds ?? 0) / City.SecondsPerDay)}",
            SlotState.Producing => $"{City.FormatDuration((Slot?.Remaining ?? 0) / City.SecondsPerDay)} left",
            _ => CanSend ? "READY — click to send to the warehouse" : "READY"
        };

        if (!ShowRush || Slot == null) return;
        var cost = City.RushCost(Slot);
        var error = _checkRush!();
        CanRush = error == null;
        RushText = $"{OvertimeRules.Text(cost)} Rush";
        // Disabled buttons fade their text: a strong solid color keeps the "can't" readable.
        RushBrush = CanRush ? Brushes.White : WarningBrush;
        RushTooltip = (error == null ? "Finish now" : "Can't rush: " + error) +
                      $"\nCosts {OvertimeRules.Text(cost)} Overtime (by production time left); " +
                      $"then this factory's workers rest {City.RealTimeText(OvertimeRules.CooldownPerPoint * cost)}.";
    }

    private static readonly IBrush WarningBrush = new SolidColorBrush(Color.Parse("#FF4D3D"));
}

/// <summary>A collapsible group of items (<c>IItem.Group</c>) in the warehouse window.</summary>
public sealed partial class StockGroupViewModel : ObservableObject
{
    private readonly Action<string, bool> _expandedChanged;
    [ObservableProperty] private bool _isExpanded;

    public StockGroupViewModel(string name, IReadOnlyList<StockViewModel> items, bool isExpanded, Action<string, bool> expandedChanged)
    {
        Name = name;
        Items = items;
        _isExpanded = isExpanded;
        _expandedChanged = expandedChanged;
        var total = items.Sum(i => i.Count);
        CountText = total == 0 ? "none in stock" : $"{total} in stock";
    }

    public string Name { get; }
    public IReadOnlyList<StockViewModel> Items { get; }
    public string CountText { get; }

    partial void OnIsExpandedChanged(bool value) => _expandedChanged(Name, value);
}

/// <summary>One item line in the warehouse window.</summary>
public sealed class StockViewModel
{
    public StockViewModel(IItem item, int count, Action sell)
    {
        Name = item.Name;
        Image = ItemImages.Get(item);
        Count = count;
        var factory = FactoryCatalog.All.FirstOrDefault(f => f.CanMake(item));
        Info = item is SpecialItem special
            ? (Expansions.All.Contains(item)
                ? $"{special.Group} · one comes with every delivered daily order, or given when a house evolves · {special.Use} ({LandRules.PlotCostText} per plot)"
                : $"{special.Group} · one comes with every delivered daily order, or given when a house evolves ({HouseLevels.SpecialItemChanceText}) · {special.Use}")
            : $"{item.Group} · made at {factory?.Name} · {item.RequirementsText()}";
        SellText = $"Sell ${item.Value:N0}";
        CanSell = count > 0;
        SellCommand = new RelayCommand(sell);
    }

    public string Name { get; }
    public Avalonia.Media.Imaging.Bitmap? Image { get; }
    public int Count { get; }
    public string Info { get; }
    public string SellText { get; }
    public bool CanSell { get; }
    public IRelayCommand SellCommand { get; }
}

/// <summary>One item line in the delivery order window: how many are asked for and how many the warehouse has.</summary>
/// <summary>A term choice in the bank dialog.</summary>
public sealed class BankTermViewModel(int days, string rateText)
{
    public int Days { get; } = days;
    public string Label { get; } = $"{days} days";
    public string RateText { get; } = rateText;
}

/// <summary>One loan or investment in the Bank tab. Kept between refreshes (see SyncRows), so its texts are observable.</summary>
public sealed partial class BankContractViewModel : ObservableObject
{
    public BankContractViewModel(int id, Action act)
    {
        Id = id;
        ActCommand = new RelayCommand(act);
    }

    public int Id { get; }
    public IRelayCommand ActCommand { get; }
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _detail = "";
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _actionText = "";
    [ObservableProperty] private string _actionTip = "";
    [ObservableProperty] private bool _canAct;
}

public sealed class OrderRowViewModel
{
    private static readonly IBrush Enough = new SolidColorBrush(Color.Parse("#7BD88F"));
    private static readonly IBrush Missing = new SolidColorBrush(Color.Parse("#FF4D3D"));

    public OrderRowViewModel(IItem item, int needed, int have)
    {
        Name = item.Name;
        Image = ItemImages.Get(item);
        Text = $"{Math.Min(have, needed)} / {needed}";
        Brush = have >= needed ? Enough : Missing;
    }

    public string Name { get; }
    public Avalonia.Media.Imaging.Bitmap? Image { get; }
    public string Text { get; }
    public IBrush Brush { get; }
}

/// <summary>One material line in the auto-build screen. Built once when the screen opens, then refreshed.</summary>
public sealed partial class AutoBuildRowViewModel : ObservableObject
{
    private readonly City _city;

    public AutoBuildRowViewModel(City city, IItem item)
    {
        _city = city;
        Item = item;
        Name = item.Name;
        Image = ItemImages.Get(item);
        Info = $"{City.FormatDuration(City.ProductionDays(item))} · ${item.ProductionCost():N0} each";
        _target = city.AutoBuildTarget(item);
        Refresh();
    }

    public IItem Item { get; }
    public string Name { get; }
    public Avalonia.Media.Imaging.Bitmap? Image { get; }
    public string Info { get; }

    [ObservableProperty] private decimal? _target;
    [ObservableProperty] private bool _isUnlocked;
    [ObservableProperty] private int _inWarehouse;
    [ObservableProperty] private int _inProduction;
    [ObservableProperty] private int _toMake;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private IBrush _statusBrush = Brushes.Gray;

    partial void OnTargetChanged(decimal? value)
    {
        _city.SetAutoBuildTarget(Item, (int)Math.Clamp(value ?? 0, 0, 10_000));
        Refresh();
    }

    private static readonly IBrush Ok = new SolidColorBrush(Color.Parse("#7BD88F"));
    private static readonly IBrush Busy = new SolidColorBrush(Color.Parse("#5BB0F0"));
    private static readonly IBrush Warn = new SolidColorBrush(Color.Parse("#FF4D3D"));

    public void Refresh()
    {
        IsUnlocked = _city.Level >= Item.UnlockLevel;
        InWarehouse = _city.Count(Item);
        InProduction = _city.InProduction(Item);
        ToMake = _city.AutoBuildNeeded(Item);

        var blocker = _city.AutoBuildBlocker(Item);
        (Status, StatusBrush) =
            blocker != null ? (blocker, IsUnlocked ? Warn : Brushes.Gray)
            : _city.AutoBuildTarget(Item) == 0 ? ("Not managed", Brushes.Gray)
            : ToMake > 0 ? (_city.AutoBuildEnabled ? "Ordering…" : "Ready to order", Busy)
            : InProduction > 0 ? ("Target covered (some still in production)", Busy)
            : ("✓ Stock reached", Ok);
    }
}

public partial class MainWindowViewModel : ViewModelBase
{
    private const double AutoSaveIntervalSeconds = 60;
    private readonly DispatcherTimer _timer;
    private double _sinceAutoSave;

    /// <summary>Save file of the city being played (null while on the start screen).</summary>
    public string? CurrentSavePath { get; private set; }

    // ------------------------------------------------------------ start screen

    [ObservableProperty] private bool _isStartScreenVisible;
    [ObservableProperty] private string _newCityName = "My City";
    [ObservableProperty] private string _windowTitle = "Tiny Metropolis";
    [ObservableProperty] private bool _hasSavedCities;
    [ObservableProperty] private string _startScreenMessage = "";
    public ObservableCollection<SavedCityViewModel> SavedCities { get; } = new();
    public string SavesFolderText => SaveManager.SavesFolder;
    public bool CanResume => CurrentSavePath != null;

    public void ShowStartScreen()
    {
        RefreshSavedCities();
        StartScreenMessage = "";
        var n = SavedCities.Count + 1;
        NewCityName = n == 1 ? "My City" : $"City {n}";
        while (SavedCities.Any(c => c.Name == NewCityName)) NewCityName = $"City {++n}";
        IsStartScreenVisible = true;
        IsAutoBuildVisible = false; // its rows belong to the city being left
        IsWarehouseVisible = false;
        IsOrderVisible = false;
        OnPropertyChanged(nameof(CanResume));
    }

    private void RefreshSavedCities()
    {
        SavedCities.Clear();
        foreach (var info in SaveManager.ListCities())
            SavedCities.Add(new SavedCityViewModel(info, LoadCity, DeleteCity));
        HasSavedCities = SavedCities.Count > 0;
    }

    [RelayCommand]
    private void StartNewCity()
    {
        var name = string.IsNullOrWhiteSpace(NewCityName) ? "My City" : NewCityName.Trim();
        SelectedBuilding = null;
        City.NewGame(name);
        CurrentSavePath = SaveManager.NewPathFor(name);
        Messages.Clear();
        Log($"🏙 {name} was founded. Good luck, Mayor! Extend the highway (left) with roads, then build houses, power, water and sewage. " +
            $"No fires during the first {City.FireGraceDays} days — build a fire station before then!");
        EnterGame();
        CenterOnHighway();
        AutoSave(); // the city appears in the list right away
    }

    private void LoadCity(SavedCityViewModel city)
    {
        try
        {
            var json = File.ReadAllText(city.FilePath);
            Messages.Clear();
            CurrentSavePath = city.FilePath;
            EnterGame();
            LoadFromJson(json);
        }
        catch (Exception ex)
        {
            CurrentSavePath = null;
            IsStartScreenVisible = true;
            city.Error = $"Could not open: {ex.Message}";
        }
    }

    private void DeleteCity(SavedCityViewModel city)
    {
        try
        {
            SaveManager.Delete(city.FilePath);
            if (city.FilePath == CurrentSavePath) CurrentSavePath = null;
        }
        catch (Exception ex)
        {
            city.Error = $"Could not delete: {ex.Message}";
            return;
        }

        RefreshSavedCities();
        OnPropertyChanged(nameof(CanResume));
    }

    /// <summary>Imports a save file from anywhere into the profile folder and plays it.</summary>
    public void ImportCity(string json, string fallbackName)
    {
        var data = SaveData.FromJson(json);
        if (string.IsNullOrWhiteSpace(data.CityName)) data.CityName = fallbackName;
        var path = SaveManager.NewPathFor(data.CityName);
        SaveManager.Write(path, data.ToJson());
        Messages.Clear();
        CurrentSavePath = path;
        EnterGame();
        LoadFromJson(json);
        City.Name = data.CityName;
        UpdateTitle();
    }

    private void EnterGame()
    {
        IsStartScreenVisible = false;
        MovingBuilding = null; // belonged to the previous city
        Speed = 1;
        _sinceAutoSave = 0;
        UpdateTitle();
    }

    private void UpdateTitle() => WindowTitle = $"Tiny Metropolis — {City.Name}";

    /// <summary>Saves the current city and goes back to the start screen.</summary>
    [RelayCommand]
    private void OpenMenu()
    {
        AutoSave();
        ShowStartScreen();
    }

    [RelayCommand]
    private void ResumeCity() => IsStartScreenVisible = false;

    [RelayCommand]
    private void SaveNow()
    {
        if (AutoSave()) Log($"💾 {City.Name} saved.");
    }

    [ObservableProperty] private string _offlineSummary = "";
    [ObservableProperty] private bool _isOfflineSummaryVisible;

    [ObservableProperty] private ToolItem _selectedTool;
    [ObservableProperty] private int _overlayIndex;
    [ObservableProperty] private int _speed = 1;
    [ObservableProperty] private double _dayProgressValue;
    [ObservableProperty] private string _clockText = "";
    [ObservableProperty] private Building? _selectedBuilding;
    [ObservableProperty] private string _selectedInfo = "Click a construction with the Select tool to inspect it.";
    [ObservableProperty] private bool _canUpgrade;
    [ObservableProperty] private bool _isHouseSelected;
    [ObservableProperty] private bool _isUpgradableSelected;
    [ObservableProperty] private string _upgradeButtonText = "⬆ Upgrade";
    [ObservableProperty] private string _upgradeHint = "";

    [ObservableProperty] private bool _isFactorySelected;
    [ObservableProperty] private string _readyText = "";
    [ObservableProperty] private bool _canSend;
    [ObservableProperty] private string _sendHint = "";

    [ObservableProperty] private string _moneyText = "";
    [ObservableProperty] private string _populationText = "";
    [ObservableProperty] private string _happinessText = "";
    [ObservableProperty] private IBrush _happinessBrush = Brushes.LightGreen;
    [ObservableProperty] private string _dateText = "";
    [ObservableProperty] private string _powerText = "";
    [ObservableProperty] private string _waterText = "";
    [ObservableProperty] private string _sewageText = "";
    [ObservableProperty] private IBrush _sewageBrush = Brushes.Tan;
    [ObservableProperty] private string _storageText = "";
    [ObservableProperty] private string _balanceText = "";

    // Intersection inspector
    [ObservableProperty] private bool _isIntersectionSelected;
    [ObservableProperty] private int _intersectionTypeIndex;
    [ObservableProperty] private int _stopAxisIndex;
    [ObservableProperty] private decimal? _greenNS = 6;
    [ObservableProperty] private decimal? _greenEW = 6;
    [ObservableProperty] private decimal? _yellow = 2;
    [ObservableProperty] private bool _isTwoWayStop;
    [ObservableProperty] private bool _isTrafficLight;
    [ObservableProperty] private string _intersectionStatus = "";
    private bool _loadingIntersection;

    // Left turns per origin (checked = allowed); a box shows only when that origin has a road to its left.
    [ObservableProperty] private bool _leftFromNorth = true;
    [ObservableProperty] private bool _leftFromSouth = true;
    [ObservableProperty] private bool _leftFromEast = true;
    [ObservableProperty] private bool _leftFromWest = true;
    [ObservableProperty] private bool _hasLeftFromNorth;
    [ObservableProperty] private bool _hasLeftFromSouth;
    [ObservableProperty] private bool _hasLeftFromEast;
    [ObservableProperty] private bool _hasLeftFromWest;

    /// <summary>First tile clicked with the road tool (null = waiting for the first click).</summary>
    [ObservableProperty] private (int X, int Y)? _roadStart;
    [ObservableProperty] private IBrush _moneyBrush = Brushes.LightGreen;
    [ObservableProperty] private IBrush _powerBrush = Brushes.Gold;
    [ObservableProperty] private IBrush _waterBrush = Brushes.DeepSkyBlue;
    [ObservableProperty] private IBrush _storageBrush = Brushes.BurlyWood;

    public MainWindowViewModel()
    {
        ToolCategories = new ObservableCollection<ToolCategory>
        {
            new("🛠 Tools",
                new ToolItem(ToolKind.Select, null, "Select", "Inspect / produce / upgrade", Colors.SlateGray),
                new ToolItem(ToolKind.Bulldoze, null, "Bulldoze", "Demolish (no refund)", Colors.IndianRed),
                new ToolItem(ToolKind.Expand, null, "Expand land",
                    $"Buy a {LandRules.PlotSize}x{LandRules.PlotSize} plot next to the city: {LandRules.PlotCostText}", Colors.SaddleBrown)),
            new("🛣 Roads", Build(BuildingType.Road)),
            new("🏠 Residential", Build(BuildingType.House)),
            new("🏭 Industry",
                Build(BuildingType.MaterialsFactory),
                Build(BuildingType.SuppliesFactory),
                Build(BuildingType.ToolsFactory),
                Build(BuildingType.FarmFactory),
                Build(BuildingType.FurnitureFactory),
                Build(BuildingType.GardeningFactory),
                Build(BuildingType.FoodFactory),
                Build(BuildingType.ClothingFactory),
                Build(BuildingType.FastFoodFactory),
                Build(BuildingType.AppliancesFactory),
                Build(BuildingType.Warehouse)),
            new("⚡ Utilities",
                Build(BuildingType.PowerPlant),
                Build(BuildingType.WaterPump),
                Build(BuildingType.SewagePlant)),
            new("🚓 Services", Services.All.Where(s => s.HasCapacity).Select(s => Build(s.Station)).ToArray()),
            new("🌳 Leisure", Services.All.Where(s => !s.HasCapacity).Select(s => Build(s.Station)).ToArray()),
        };
        Tools = ToolCategories.SelectMany(c => c.Tools).ToList();
        foreach (var tool in Tools)
        {
            var t = tool;
            t.SelectCommand = new RelayCommand(() => SelectedTool = t);
        }

        _selectedTool = Tools[0];
        _selectedTool.IsSelected = true;

        City.Changed += OnCityChanged;
        City.Message += Log;
        City.Alert += OnAlert;
        City.LevelUp += (_, text) => OnLevelUp(text);
        City.SpecialFound += OnSpecialFound;
        City.ChristmasGift += OnChristmasGift;
        City.OrderNews += OnOrderNews;
        OnCityChanged();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        if (Design.IsDesignMode) return;

        SaveManager.MigrateLegacyAutoSave();
        ShowStartScreen();

        _timer.Tick += OnTick;
        _timer.Start();
    }

    private static ToolItem Build(BuildingType type)
    {
        var d = Defs.Get(type);
        var size = d.Width == 1 ? "" : $" · {d.Width}x{d.Height}";
        var upkeep = d.Upkeep <= 0 ? ""
            : d.PowerOutput > 0 ? $" · ${d.Upkeep}/day + ${UtilityCosts.PerMwUsed:0.##}/MW used"
            : d.WaterOutput > 0 ? $" · ${d.Upkeep}/day + ${UtilityCosts.PerKlUsed:0.##}/kL used"
            : d.SewageOutput > 0 ? $" · ${d.Upkeep}/day + ${UtilityCosts.PerSewageKlUsed:0.##}/kL treated"
            : $" · ${d.Upkeep}/day";
        return new ToolItem(ToolKind.Build, type, d.Name, $"${d.Cost:N0}{size}{upkeep}", BuildingColors.For(type))
        {
            UnlockLevel = FactoryCatalog.IsFactory(type) ? FactoryCatalog.Info(type).UnlockLevel : 1
        };
    }

    public City City { get; } = new();
    public ObservableCollection<ToolCategory> ToolCategories { get; }
    public IReadOnlyList<ToolItem> Tools { get; }
    public ObservableCollection<string> Messages { get; } = new();
    public ObservableCollection<ProductOptionViewModel> ProductOptions { get; } = new();
    public ObservableCollection<SlotViewModel> Slots { get; } = new();
    /// <summary>Warehouse window: items grouped by type, in catalog order.</summary>
    public ObservableCollection<StockGroupViewModel> StockGroups { get; } = new();

    /// <summary>Raised whenever the map needs to be redrawn.</summary>
    public event Action? RedrawRequested;

    /// <summary>Asks the map to scroll to a tile.</summary>
    public event Action<int, int>? FocusRequested;

    /// <summary>Opens the map on the highway (the map is much bigger than the window).</summary>
    private void CenterOnHighway()
    {
        if (City.Buildings.FirstOrDefault(b => b.IsHighway) is { } h)
            FocusRequested?.Invoke(h.X + 6, h.Y);
    }

    // ------------------------------------------------------------ alert pop-up

    private const double ToastSeconds = 7;
    private double _toastRemaining;
    private (int X, int Y) _toastTarget;
    [ObservableProperty] private string _toastText = "";
    [ObservableProperty] private bool _isToastVisible;
    [ObservableProperty] private string _toastHint = "";
    [ObservableProperty] private IBrush _toastBackground = AlertBackground;
    [ObservableProperty] private IBrush _toastBorder = AlertBorder;

    private static readonly IBrush AlertBackground = new SolidColorBrush(Color.FromArgb(0xE6, 0xB3, 0x26, 0x1E));
    private static readonly IBrush AlertBorder = new SolidColorBrush(Color.FromRgb(0xFF, 0xD2, 0x7A));
    private static readonly IBrush SuccessBackground = new SolidColorBrush(Color.FromArgb(0xEE, 0x1E, 0x7A, 0x3C));
    private static readonly IBrush SuccessBorder = new SolidColorBrush(Color.FromRgb(0xF0, 0xC8, 0x50));

    /// <summary>Good news (level-up): green, celebratory pop-up instead of the red alert.</summary>
    private void OnLevelUp(string text)
    {
        OnAlert(text, -1, -1);
        ToastHint = "Your city is growing — keep it up!";
        ToastBackground = SuccessBackground;
        ToastBorder = SuccessBorder;
    }

    /// <summary>Specials announced by the pop-up on screen now (several houses can evolve in a row).</summary>
    private readonly List<string> _toastSpecials = new();

    /// <summary>Good news: residents gave a special item when their house evolved. Clicking opens the warehouse window.</summary>
    private void OnSpecialFound(IItem special, Building house)
    {
        // Keep adding to the pop-up while it still shows specials.
        var names = IsToastVisible && _toastOpensWarehouse ? new List<string>(_toastSpecials) : new List<string>();
        names.Add(special.Name);

        OnAlert(names.Count == 1
            ? $"🎁 You got a {special.Name}! (the residents of the evolved {HouseLevels.Names[house.Level]} gave it)"
            : $"🎁 You got {names.Count} gifts: {string.Join(", ", names)}!", -1, -1);
        ToastHint = FoundItemsHint;
        ToastBackground = SuccessBackground;
        ToastBorder = SuccessBorder;
        _toastSpecials.AddRange(names);
        _toastOpensWarehouse = true;
    }

    private bool _toastOpensWarehouse;

    private const string FoundItemsHint = "Special items upgrade warehouses, expansion items buy land · click to open the warehouse";

    /// <summary>December 25 gift: green pop-up; clicking opens the warehouse window.</summary>
    private void OnChristmasGift(IItem gift)
    {
        OnAlert($"🎄 Merry Christmas! The city got a {gift.Name} as a gift!", -1, -1);
        ToastHint = FoundItemsHint;
        ToastBackground = SuccessBackground;
        ToastBorder = SuccessBorder;
        _toastOpensWarehouse = true;
    }

    private void OnAlert(string text, int x, int y)
    {
        _toastOpensWarehouse = false;
        _toastOpensOrder = false;
        _toastSpecials.Clear();
        ToastText = text;
        _toastTarget = (x, y);
        ToastHint = x >= 0 ? "Click to see where it happened" : "";
        ToastBackground = AlertBackground;
        ToastBorder = AlertBorder;
        _toastRemaining = ToastSeconds;
        IsToastVisible = true;
    }

    /// <summary>Clicking the pop-up shows the place where it happened.</summary>
    [RelayCommand]
    private void ShowToastTarget()
    {
        IsToastVisible = false;
        if (_toastOpensOrder)
        {
            OpenOrder();
            return;
        }

        if (_toastOpensWarehouse)
        {
            OpenWarehouse();
            return;
        }

        if (_toastTarget.X < 0) return; // e.g. level-up: nothing to show on the map
        SelectedBuilding = City.At(_toastTarget.X, _toastTarget.Y);
        FocusRequested?.Invoke(_toastTarget.X, _toastTarget.Y);
    }

    [RelayCommand]
    private void DismissToast() => IsToastVisible = false;

    // ------------------------------------------------------------------ ruins

    [ObservableProperty] private bool _isRuinSelected;
    [ObservableProperty] private bool _canRebuild;
    [ObservableProperty] private string _rebuildText = "";

    [RelayCommand]
    private void Rebuild()
    {
        if (SelectedBuilding is not { } ruin) return;
        var house = City.TryRebuild(ruin, out var error);
        if (house == null)
        {
            Log(error!);
            return;
        }

        Log($"🏠 The ruins at ({house.X},{house.Y}) were cleared into an empty lot.");
        SelectedBuilding = house;
    }

    /// <summary>Overlay actually displayed: picking a service tool shows its coverage automatically.</summary>
    public OverlayMode EffectiveOverlay =>
        SelectedTool.BuildType is { } tool && Services.ForStation(tool) is { } toolService ? toolService.Overlay
        : SelectedTool.BuildType is BuildingType.PowerPlant or BuildingType.WaterPump or BuildingType.SewagePlant ? OverlayMode.Utilities
        : StationFocus != null && Services.ForStation(StationFocus.Station.Type) is { } focused ? focused.Overlay
        : (OverlayMode)OverlayIndex;

    /// <summary>Coverage of the selected service building (station, hospital, school, plaza), highlighted on the map.</summary>
    public StationFocus? StationFocus { get; private set; }

    partial void OnSelectedToolChanged(ToolItem value)
    {
        foreach (var t in Tools) t.IsSelected = t == value;
        RoadStart = null;
        MovingBuilding = null;
        RedrawRequested?.Invoke();
    }

    partial void OnRoadStartChanged((int X, int Y)? value) => RedrawRequested?.Invoke();

    partial void OnIntersectionTypeIndexChanged(int value)
    {
        IsTwoWayStop = value == (int)IntersectionControl.TwoWayStop;
        IsTrafficLight = value == (int)IntersectionControl.TrafficLight;
        ApplyIntersection();
    }

    partial void OnStopAxisIndexChanged(int value) => ApplyIntersection();
    partial void OnGreenNSChanged(decimal? value) => ApplyIntersection();
    partial void OnGreenEWChanged(decimal? value) => ApplyIntersection();
    partial void OnYellowChanged(decimal? value) => ApplyIntersection();
    partial void OnLeftFromNorthChanged(bool value) => ApplyIntersection();
    partial void OnLeftFromSouthChanged(bool value) => ApplyIntersection();
    partial void OnLeftFromEastChanged(bool value) => ApplyIntersection();
    partial void OnLeftFromWestChanged(bool value) => ApplyIntersection();

    /// <summary>
    /// Whether cars from that side can turn left at all here: there must be a road on the origin side
    /// and one on their left (from the north, cars head south, so their left is east).
    /// </summary>
    private bool LeftTurnExists(Building b, Side origin)
    {
        var (dx, dy) = origin switch
        {
            Side.North => (0, -1),
            Side.South => (0, 1),
            Side.East => (1, 0),
            _ => (-1, 0)
        };
        var (lx, ly) = IntersectionSettings.LeftOf((-dx, -dy));
        return City.IsRoad(b.X + dx, b.Y + dy) && City.IsRoad(b.X + lx, b.Y + ly);
    }

    /// <summary>Writes the inspector values into the selected intersection.</summary>
    private void ApplyIntersection()
    {
        if (_loadingIntersection || !IsIntersectionSelected || SelectedBuilding is not { } b) return;
        var s = City.GetOrCreateIntersection(b.X, b.Y);
        s.Control = (IntersectionControl)IntersectionTypeIndex;
        s.StopAxis = (Axis)StopAxisIndex;
        s.GreenNS = (double)Math.Clamp(GreenNS ?? 6, 1, 120);
        s.GreenEW = (double)Math.Clamp(GreenEW ?? 6, 1, 120);
        s.Yellow = (double)Math.Clamp(Yellow ?? 2, 0.5m, 10);
        s.NoLeftFrom = (LeftFromNorth ? Side.None : Side.North) | (LeftFromSouth ? Side.None : Side.South) |
                       (LeftFromEast ? Side.None : Side.East) | (LeftFromWest ? Side.None : Side.West);
        UpdateIntersectionStatus();
        RedrawRequested?.Invoke();
    }

    private void UpdateIntersectionStatus()
    {
        if (!IsIntersectionSelected || SelectedBuilding is not { } b) return;
        var waiting = City.Traffic.WaitingAt((b.X, b.Y));
        var s = City.ControlAt(b.X, b.Y);
        var clock = City.Traffic.Clock;
        IntersectionStatus = s?.Control switch
        {
            IntersectionControl.TrafficLight =>
                $"North–South: {s.LightFor(Axis.NorthSouth, clock)} ({s.SecondsToChange(Axis.NorthSouth, clock):0}s)\n" +
                $"East–West: {s.LightFor(Axis.EastWest, clock)} ({s.SecondsToChange(Axis.EastWest, clock):0}s)\n" +
                $"Full cycle: {s.Cycle:0}s (includes {IntersectionSettings.AllRed:0}s all-red per change) · {waiting} waiting",
            IntersectionControl.FourWayStop => $"Every car stops, then goes in arrival order. {waiting} waiting.",
            IntersectionControl.TwoWayStop => $"{(s.StopAxis == Axis.NorthSouth ? "North–South" : "East–West")} traffic stops and yields. {waiting} waiting.",
            _ => $"Cars cross when the intersection is clear. {waiting} waiting."
        };
    }
    partial void OnOverlayIndexChanged(int value) => RedrawRequested?.Invoke();
    /// <summary>Index of the tab shown in the right side bar (0 = Inspector).</summary>
    [ObservableProperty] private int _sideTabIndex;

    private const int InspectorTab = 0;

    partial void OnSelectedBuildingChanged(Building? value)
    {
        if (value != null) SideTabIndex = InspectorTab;
        SetRightPanelAutoOpen(value != null); // a hidden side panel follows the selection
        RefreshSelection();
        RefreshOrder(); // the warehouse shows the order button
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (IsToastVisible)
        {
            _toastRemaining -= _timer.Interval.TotalSeconds;
            if (_toastRemaining <= 0) IsToastVisible = false;
        }

        if (IsStartScreenVisible) return; // nothing runs on the start screen

        // The daily order follows the computer's clock, so it runs even while the game is paused.
        City.UpdateDailyOrder(DateTime.Now);
        _sinceOrderRefresh += _timer.Interval.TotalSeconds;
        if (_sinceOrderRefresh >= 1)
        {
            _sinceOrderRefresh = 0;
            City.UpdateOvertime(DateTime.UtcNow); // real clock too: refills while paused
            RefreshOrder(); // countdown
            RefreshOvertime();
            foreach (var sl in Slots) sl.Update(); // rush cooldowns and Overtime change while paused
        }

        _sinceAutoSave += _timer.Interval.TotalSeconds;
        if (_sinceAutoSave >= AutoSaveIntervalSeconds) AutoSave();

        if (Speed <= 0) return;
        var dt = _timer.Interval.TotalSeconds * Speed;

        City.Tick(dt);
        City.Traffic.Update(dt);
        if (City.Traffic.Cars.Count > 0) RedrawRequested?.Invoke();
        UpdateIntersectionStatus();
        foreach (var sl in Slots) sl.Update();
        if (City.AnyProducing || City.AnyCooldown || City.AnyBurning) RedrawRequested?.Invoke();
        if (IsRuinSelected) RefreshSelection(); // live "cleared in" countdown

        // Keep the cooldown countdown of the selected house live.
        if (IsHouseSelected && SelectedBuilding != null &&
            (City.CooldownLeft(SelectedBuilding) > 0 || City.RequestWaitLeft(SelectedBuilding) > 0))
            RefreshSelection();

        DayProgressValue = City.DayProgress * 100;
        ClockText = City.ClockText;
        DateText = City.DateText;
    }

    // -------------------------------------------------------------------- bank

    [ObservableProperty] private string _bankSummary = "";
    [ObservableProperty] private string _loanText = "";
    [ObservableProperty] private string _investText = "";
    [ObservableProperty] private string _netWorthText = "";
    public ObservableCollection<BankContractViewModel> LoanRows { get; } = new();
    public ObservableCollection<BankContractViewModel> DepositRows { get; } = new();

    public string LoanRateText => $"{BankRules.Terms.Min(t => t.LoanRatePerDay):P2}–{BankRules.Terms.Max(t => t.LoanRatePerDay):P2} per day";
    public string InvestRateText => $"{BankRules.Terms.Min(t => t.InvestRatePerDay):P2}–{BankRules.Terms.Max(t => t.InvestRatePerDay):P2} per day";

    private void UpdateBank()
    {
        LoanText = City.Loans.Count == 0
            ? $"No loans. You can borrow up to ${City.AvailableCredit:N0}."
            : $"Owed: ${City.Loan:N0} in {City.Loans.Count} loan(s) · paying ${City.DailyLoanPayment:N0} tonight " +
              $"(${City.DailyLoanInterest:N0} interest)\nCan still borrow ${City.AvailableCredit:N0} (limit ${City.CreditLimit:N0})";
        InvestText = City.Deposits.Count == 0
            ? $"Nothing invested. Minimum ${BankRules.MinInvestment:N0}."
            : $"Invested: ${City.Invested:N0} in {City.Deposits.Count} investment(s) · earning ${City.DailyInvestmentInterest:N0} tonight";
        NetWorthText = $"${City.NetWorth:N0}";
        BankSummary = $"Interest so far: earned ${City.TotalInterestEarned:N0} · paid ${City.TotalInterestPaid:N0}\n" +
                      "Loan installments and investment interest are settled every day at midnight, with taxes and upkeep. " +
                      "Longer terms have higher rates. Paying a loan off early waives its remaining interest; " +
                      $"withdrawing an investment early costs {BankRules.EarlyWithdrawalFee:P0} of it.";

        SyncRows(LoanRows, City.Loans, l => l.Id, id => new BankContractViewModel(id, () => OpenBankDialog(BankOperation.PayOff, id)),
            (row, l) =>
            {
                row.Title = $"${l.Amount:N0} · {l.Days} days · {l.RatePerDay:P2}/day";
                row.Detail = $"Owes ${l.PrincipalLeft:N0} + ${l.InterestLeft:N0} interest · ${l.NextPayment:N0} tonight · {l.DaysLeft} day(s) left";
                row.Progress = 100.0 * (l.Days - l.DaysLeft) / l.Days;
                row.ActionText = $"Pay off ${l.PrincipalLeft:N0}";
                row.CanAct = City.CheckPayOff(l.Id) == null;
                row.ActionTip = City.CheckPayOff(l.Id) ?? $"Pay the ${l.PrincipalLeft:N0} still owed now; the ${l.InterestLeft:N0} interest left is waived.";
            });
        SyncRows(DepositRows, City.Deposits, d => d.Id, id => new BankContractViewModel(id, () => OpenBankDialog(BankOperation.Withdraw, id)),
            (row, d) =>
            {
                row.Title = $"${d.Amount:N0} · {d.Days} days · {d.RatePerDay:P2}/day";
                row.Detail = $"Earns ${d.NextInterest:N0} tonight · ${d.InterestLeft:N0} interest to come · {d.DaysLeft} day(s) left";
                row.Progress = 100.0 * (d.Days - d.DaysLeft) / d.Days;
                row.ActionText = $"Withdraw early (−${d.EarlyFee:N0} fee)";
                row.CanAct = true;
                row.ActionTip = $"Get ${d.Amount - d.EarlyFee:N0} back now. Waiting {d.DaysLeft} day(s) returns all ${d.Amount:N0} plus ${d.InterestLeft:N0} interest.";
            });
    }

    /// <summary>Updates the rows in place (so buttons keep working between ticks); rebuilds only when contracts change.</summary>
    private static void SyncRows<T>(ObservableCollection<BankContractViewModel> rows, IReadOnlyList<T> items, Func<T, int> id,
        Func<int, BankContractViewModel> create, Action<BankContractViewModel, T> update)
    {
        if (!rows.Select(r => r.Id).SequenceEqual(items.Select(id)))
        {
            rows.Clear();
            foreach (var item in items) rows.Add(create(id(item)));
        }

        for (var i = 0; i < items.Count; i++) update(rows[i], items[i]);
    }

    // ------------------------------------------------------------ bank dialog

    private BankOperation _bankOperation;
    private int _bankTargetId;
    [ObservableProperty] private bool _isBankDialogOpen;
    [ObservableProperty] private bool _isBankNewContract;
    [ObservableProperty] private string _bankDialogTitle = "";
    [ObservableProperty] private string _bankDialogInfo = "";
    [ObservableProperty] private string _bankDialogConfirmText = "";
    [ObservableProperty] private decimal? _bankDialogAmount;
    [ObservableProperty] private string _bankDialogPreview = "";
    [ObservableProperty] private string _bankDialogError = "";
    [ObservableProperty] private bool _canConfirmBank;
    [ObservableProperty] private BankTermViewModel? _bankDialogTerm;
    public ObservableCollection<BankTermViewModel> BankTerms { get; } = new();

    private long DialogAmount => (long)Math.Max(0, Math.Round(BankDialogAmount ?? 0));
    private int DialogDays => BankDialogTerm?.Days ?? 0;

    private long MaxFor(BankOperation op) => op switch
    {
        BankOperation.Borrow => City.AvailableCredit,
        BankOperation.Invest => Math.Max(0, City.Money),
        _ => 0
    };

    private void OpenBankDialog(BankOperation op, int targetId = 0)
    {
        _bankOperation = op;
        _bankTargetId = targetId;
        IsBankNewContract = op is BankOperation.Borrow or BankOperation.Invest;
        (BankDialogTitle, BankDialogConfirmText) = op switch
        {
            BankOperation.Borrow => ("💳 New loan", "Borrow"),
            BankOperation.Invest => ("📈 New investment", "Invest"),
            BankOperation.PayOff => ("💳 Pay off this loan?", "Pay off"),
            _ => ("📈 Withdraw this investment early?", "Withdraw")
        };

        if (IsBankNewContract)
        {
            BankTerms.Clear();
            foreach (var term in BankRules.Terms)
            {
                var rate = op == BankOperation.Borrow ? term.LoanRatePerDay : term.InvestRatePerDay;
                BankTerms.Add(new BankTermViewModel(term.Days, $"{rate:P2}/day · {rate * term.Days:P1}"));
            }

            BankDialogTerm = BankTerms[0];
            BankDialogAmount = Math.Min(5000, MaxFor(op));
        }

        IsBankDialogOpen = true;
        ValidateBankDialog();
    }

    private void ValidateBankDialog()
    {
        if (!IsBankDialogOpen) return;
        var amount = DialogAmount;
        var term = BankRules.Term(DialogDays);
        string? error;

        switch (_bankOperation)
        {
            case BankOperation.Borrow:
                BankDialogInfo = $"How much, and in how many days to pay it back? The city pays an installment (part of the amount + interest) " +
                                 $"every midnight. You can borrow up to ${City.AvailableCredit:N0} (limit ${City.CreditLimit:N0} owed in all, " +
                                 $"now ${City.Loan:N0}). Minimum ${BankRules.MinLoan:N0}.";
                BankDialogPreview = term == null ? "" : LoanPreview(amount, term);
                error = City.CheckLoan(amount, DialogDays);
                break;
            case BankOperation.Invest:
                BankDialogInfo = $"How much, and for how many days? The investment pays interest every midnight and the amount comes back " +
                                 $"on its last day. Withdrawing earlier costs {BankRules.EarlyWithdrawalFee:P0}. Minimum ${BankRules.MinInvestment:N0}. " +
                                 $"Cash available: ${City.Money:N0}.";
                BankDialogPreview = term == null ? "" : InvestPreview(amount, term);
                error = City.CheckInvest(amount, DialogDays);
                break;
            case BankOperation.PayOff:
                if (City.FindLoan(_bankTargetId) is not { } loan)
                {
                    IsBankDialogOpen = false; // paid in full meanwhile
                    return;
                }

                BankDialogInfo = $"Loan of ${loan.Amount:N0} for {loan.Days} days, {loan.DaysLeft} day(s) left. You have ${City.Money:N0} in cash.";
                BankDialogPreview = $"Pay ${loan.PrincipalLeft:N0} now. The ${loan.InterestLeft:N0} interest still to come is waived.";
                error = City.CheckPayOff(loan.Id);
                break;
            default:
                if (City.FindDeposit(_bankTargetId) is not { } deposit)
                {
                    IsBankDialogOpen = false; // ended meanwhile
                    return;
                }

                BankDialogInfo = $"Investment of ${deposit.Amount:N0} for {deposit.Days} days, {deposit.DaysLeft} day(s) left.";
                BankDialogPreview = $"You get ${deposit.Amount - deposit.EarlyFee:N0} back now (fee ${deposit.EarlyFee:N0}) and lose the " +
                                    $"${deposit.InterestLeft:N0} interest still to come. Interest already received is kept.";
                error = null;
                break;
        }

        BankDialogError = error ?? "";
        CanConfirmBank = error == null;
    }

    private static string LoanPreview(long amount, BankTerm term)
    {
        var interest = BankRules.LoanInterest(amount, term);
        var daily = BankRules.Share(amount, term.Days) + BankRules.Share(interest, term.Days);
        return $"Pays about ${daily:N0} per day for {term.Days} days.\n" +
               $"Interest ${interest:N0} ({term.LoanRatePerDay * term.Days:P1}) · total ${amount + interest:N0}.";
    }

    private static string InvestPreview(long amount, BankTerm term)
    {
        var interest = BankRules.InvestInterest(amount, term);
        return $"Earns about ${BankRules.Share(interest, term.Days):N0} per day for {term.Days} days " +
               $"(${interest:N0} in all, {term.InvestRatePerDay * term.Days:P1}), then the ${amount:N0} comes back.\n" +
               $"Withdrawing earlier costs ${BankRules.EarlyFee(amount):N0}.";
    }

    partial void OnBankDialogAmountChanged(decimal? value) => ValidateBankDialog();
    partial void OnBankDialogTermChanged(BankTermViewModel? value) => ValidateBankDialog();

    [RelayCommand]
    private void SetBankFraction(string fraction)
    {
        var max = MaxFor(_bankOperation);
        var value = fraction == "max" ? max : (long)(max * double.Parse(fraction, System.Globalization.CultureInfo.InvariantCulture));
        if (fraction != "max") value = value / 100 * 100; // round down to $100
        BankDialogAmount = value;
    }

    [RelayCommand]
    private void ConfirmBank()
    {
        var amount = DialogAmount;
        var days = DialogDays;
        var payOff = City.FindLoan(_bankTargetId)?.PrincipalLeft ?? 0;
        var deposit = City.FindDeposit(_bankTargetId);
        string? error;
        var ok = _bankOperation switch
        {
            BankOperation.Borrow => City.TryTakeLoan(amount, days, out error),
            BankOperation.Invest => City.TryInvest(amount, days, out error),
            BankOperation.PayOff => City.TryPayOff(_bankTargetId, out error),
            _ => City.TryWithdraw(_bankTargetId, out error)
        };

        if (!ok)
        {
            BankDialogError = error!;
            CanConfirmBank = false;
            return;
        }

        IsBankDialogOpen = false;
        Log(_bankOperation switch
        {
            BankOperation.Borrow => $"🏦 Borrowed ${amount:N0} for {days} days.",
            BankOperation.Invest => $"🏦 Invested ${amount:N0} for {days} days.",
            BankOperation.PayOff => $"🏦 Paid off a loan: ${payOff:N0}.",
            _ => $"🏦 Withdrew ${deposit!.Amount - deposit.EarlyFee:N0} early (fee ${deposit.EarlyFee:N0})."
        });
    }

    [RelayCommand]
    private void CancelBank() => IsBankDialogOpen = false;

    [RelayCommand]
    private void TakeLoan() => OpenBankDialog(BankOperation.Borrow);

    [RelayCommand]
    private void Invest() => OpenBankDialog(BankOperation.Invest);

    // ---------------------------------------------------------- daily order

    private double _sinceOrderRefresh;
    private bool _toastOpensOrder;

    [ObservableProperty] private bool _isOrderVisible;
    [ObservableProperty] private string _orderButtonText = "🚚";
    [ObservableProperty] private IBrush _orderButtonBrush = Brushes.Gray;
    [ObservableProperty] private string _trophyText = "🏆 0";
    [ObservableProperty] private string _orderStatus = "";
    [ObservableProperty] private string _orderRewardText = "";
    [ObservableProperty] private string _orderStreakText = "";
    [ObservableProperty] private string _orderHint = "";
    [ObservableProperty] private bool _canDeliverOrder;
    [ObservableProperty] private bool _hasOpenOrder;
    [ObservableProperty] private bool _showOrderInInspector;
    [ObservableProperty] private IBrush _orderHintBrush = Brushes.Gray;
    public ObservableCollection<OrderRowViewModel> OrderRows { get; } = new();

    [RelayCommand]
    private void OpenOrder()
    {
        CloseScreens();
        IsOrderVisible = true;
        RefreshOrder();
    }

    [RelayCommand]
    private void CloseOrder() => IsOrderVisible = false;

    [RelayCommand]
    private void DeliverOrder()
    {
        if (!City.TryDeliverOrder(out var error)) Log(error!);
        RefreshOrder();
    }

    // Refusing asks first: the button only opens this dialog; the order is turned down on "Refuse order".
    [ObservableProperty] private bool _isRefuseDialogOpen;
    [ObservableProperty] private string _refuseDialogInfo = "";

    [RelayCommand]
    private void RefuseOrder()
    {
        if (City.Order is not { State: OrderState.Open }) { Log("No open order right now"); return; }
        RefuseDialogInfo = "The truck leaves without the items and today's reward is gone. You lose nothing else" +
                           (City.OrderStreak > 0
                               ? $": your {City.OrderStreak}-day streak is kept (it just doesn't grow today)."
                               : ".") +
                           $"\nThe next order comes tomorrow at {OrderRules.OpenTime:HH:mm}.";
        IsRefuseDialogOpen = true;
    }

    [RelayCommand]
    private void ConfirmRefuse()
    {
        IsRefuseDialogOpen = false;
        if (!City.TryRefuseOrder(out var error)) Log(error!);
        RefreshOrder();
    }

    [RelayCommand]
    private void CancelRefuse() => IsRefuseDialogOpen = false;

    /// <summary>Good news about the order: green pop-up; clicking opens the order window.</summary>
    private void OnOrderNews(string text)
    {
        OnAlert(text, -1, -1);
        ToastHint = "Click to open the delivery order";
        ToastBackground = SuccessBackground;
        ToastBorder = SuccessBorder;
        _toastOpensOrder = true;
    }

    private static readonly IBrush OrderWarning = new SolidColorBrush(Color.Parse("#FF4D3D"));

    [ObservableProperty] private string _overtimeText = "";
    [ObservableProperty] private string _overtimeTooltip = "";

    private void RefreshOvertime()
    {
        OvertimeText = $"{OvertimeRules.Text(City.Overtime)}/{OvertimeRules.Max}";
        OvertimeTooltip = "Overtime: spend it on a factory slot to rush (finish at once) the item in production. " +
                          $"Costs {OvertimeRules.Text(OvertimeRules.PointsPerTier)}–{OvertimeRules.MaxCost} by production time left; " +
                          $"+1 every {OvertimeRules.RefillEvery.TotalHours:0}h on your computer's clock, max {OvertimeRules.Max}.\n" +
                          (City.OvertimeFull ? "The pool is full: points earned now are lost — use some!"
                              : $"Next point in {City.RealTimeText(City.NextOvertimeIn(DateTime.UtcNow))}.");
    }

    private static string TimeLeft(TimeSpan t) =>
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes:00}m" : $"{t.Minutes}m {t.Seconds:00}s";

    /// <summary>Top-bar button (always) and order window (when open).</summary>
    private void RefreshOrder()
    {
        var now = DateTime.Now;
        var today = DateOnly.FromDateTime(now);
        var order = City.Order;
        var open = City.HasOpenOrder;
        HasOpenOrder = open;
        ShowOrderInInspector = open && SelectedBuilding?.Type == BuildingType.Warehouse;
        TrophyText = $"🏆 {City.Trophies}";
        RefreshOvertime();

        var nextOrder = TimeOnly.FromDateTime(now) < OrderRules.OpenTime ? $"today at {OrderRules.OpenTime:HH:mm}" : $"tomorrow at {OrderRules.OpenTime:HH:mm}";
        if (open)
        {
            var ready = order!.Items.Count(i => City.Count(i.Item) >= i.Quantity);
            var left = order.Deadline - now;
            OrderButtonText = $"🚚 {ready}/{order.Items.Count} · {TimeLeft(left)}";
            OrderButtonBrush = ready == order.Items.Count ? Brushes.LightGreen : left < TimeSpan.FromHours(2) ? Brushes.OrangeRed : Brushes.Gold;
        }
        else
        {
            OrderButtonText = order?.Date != today ? $"🚚 Next {nextOrder}"
                : order.State == OrderState.Delivered ? "🚚 ✔ Delivered"
                : order.State == OrderState.Refused ? "🚚 Refused"
                : $"🚚 Next {nextOrder}";
            OrderButtonBrush = Brushes.Gray;
        }

        if (!IsOrderVisible) return;

        OrderRows.Clear();
        if (open)
        {
            foreach (var (item, qty) in order!.Items) OrderRows.Add(new OrderRowViewModel(item, qty, City.Count(item)));
            OrderStatus = $"The truck waits at the warehouse until {OrderRules.CloseTime:HH:mm} ({TimeLeft(order.Deadline - now)} left)." +
                          (City.OrderTruckParked ? "" : " It is driving there now.");
            var streak = City.StreakIfDelivered;
            OrderRewardText = $"Reward: ${City.OrderCashReward:N0}" +
                              (streak > 1 ? $" (+{OrderRules.StreakBonus(streak):P0} streak bonus)" : "") +
                              $" · 🏆 1 trophy · 🗺 {OrderRules.ExpansionItemsPerOrder} expansion item (random) · 🎁 {OrderRules.SpecialItemsPerOrder} special item (random)";
            var error = City.CheckDeliverOrder();
            CanDeliverOrder = error == null;
            OrderHint = error ?? "Everything is in the warehouse — deliver it!";
            OrderHintBrush = error == null ? Brushes.LightGreen : OrderWarning;
        }
        else
        {
            OrderStatus = order?.Date == today && order.State == OrderState.Delivered
                ? $"Today's order is delivered. The next truck comes {nextOrder}."
                : order?.Date == today && order.State == OrderState.Refused
                ? $"You turned down today's order. The next truck comes {nextOrder}."
                : $"No order right now. A truck comes every day from {OrderRules.OpenTime:HH:mm} to {OrderRules.CloseTime:HH:mm} (your computer's clock). Next one {nextOrder}.";
            OrderRewardText = "";
            CanDeliverOrder = false;
            OrderHint = "";
        }

        var current = City.CurrentStreak(today);
        OrderStreakText = $"🔥 Streak: {current} day(s) in a row · 🏆 {City.Trophies} trophy(ies) · " +
                          $"each day in a row adds +{OrderRules.StreakBonusPerDay:P0} cash (max +{OrderRules.MaxStreakBonus:P0})";
    }

    // ------------------------------------------------------------- auto-build

    [ObservableProperty] private bool _isAutoBuildVisible;
    [ObservableProperty] private bool _autoBuildEnabled;
    [ObservableProperty] private bool _autoBuildSendFirst;

    partial void OnAutoBuildSendFirstChanged(bool value) => City.AutoBuildSendFirst = value;
    [ObservableProperty] private string _autoBuildSummary = "";
    [ObservableProperty] private string _autoBuildResult = "";
    public ObservableCollection<AutoBuildRowViewModel> AutoBuildRows { get; } = new();

    [RelayCommand]
    private void OpenAutoBuild()
    {
        CloseScreens();
        // Rows are created once per opening so typing in a quantity box isn't interrupted by refreshes.
        AutoBuildRows.Clear();
        foreach (var item in City.AutoBuildItems) AutoBuildRows.Add(new AutoBuildRowViewModel(City, item));
        AutoBuildEnabled = City.AutoBuildEnabled;
        AutoBuildSendFirst = City.AutoBuildSendFirst;
        AutoBuildResult = "";
        IsAutoBuildVisible = true;
        RefreshAutoBuild();
    }

    [RelayCommand]
    private void CloseAutoBuild() => IsAutoBuildVisible = false;

    // Warehouse window (F3): stock by group, selling and "send all". The list itself is StockGroups (RefreshStock).
    [ObservableProperty] private bool _isWarehouseVisible;

    [RelayCommand]
    private void OpenWarehouse()
    {
        CloseScreens();
        RefreshStock();
        IsWarehouseVisible = true;
    }

    [RelayCommand]
    private void CloseWarehouse() => IsWarehouseVisible = false;

    /// <summary>Closes the full-window screens (order, finances, auto-build, warehouse) so a newly opened one is on top.</summary>
    private void CloseScreens()
    {
        IsOrderVisible = false;
        IsFinanceVisible = false;
        IsAutoBuildVisible = false;
        IsWarehouseVisible = false;
    }

    /// <summary>Keyboard shortcuts: F4 = auto-build, F3 = warehouse (each key also closes its screen). False if not handled.</summary>
    public bool HandleShortcut(Avalonia.Input.Key key)
    {
        if (IsStartScreenVisible || IsBankDialogOpen || IsRushDialogOpen || IsExpandDialogOpen || IsRefuseDialogOpen)
            return false;
        switch (key)
        {
            case Avalonia.Input.Key.F4:
                if (IsAutoBuildVisible) CloseAutoBuild();
                else OpenAutoBuild();
                return true;
            case Avalonia.Input.Key.F3:
                if (IsWarehouseVisible) CloseWarehouse();
                else OpenWarehouse();
                return true;
            default:
                return false;
        }
    }

    partial void OnAutoBuildEnabledChanged(bool value)
    {
        City.AutoBuildEnabled = value;
        RefreshAutoBuild();
    }

    /// <summary>Runs one auto-build pass now (works whether or not automatic mode is on).</summary>
    [RelayCommand]
    private void RunAutoBuild()
    {
        var sent = City.AutoBuildSendFirst ? City.SendReadyAutoBuildItems() : 0;
        var ordered = City.RunAutoBuild();
        AutoBuildResult = (sent > 0 ? $"Sent {sent} ready item(s) to the warehouse. " : "") +
                          (ordered > 0 ? $"Ordered {ordered} item(s)." : "Nothing could be ordered right now — see the status column.");
        RefreshAutoBuild();
    }

    [RelayCommand]
    private void ClearAutoBuildTargets()
    {
        foreach (var row in AutoBuildRows) row.Target = 0;
    }

    private void RefreshAutoBuild()
    {
        if (!IsAutoBuildVisible) return;
        foreach (var row in AutoBuildRows) row.Refresh();
        var factories = City.Buildings.Where(b => b.Type == BuildingType.MaterialsFactory).ToList();
        var working = factories.Count(b => b.Operational);
        var toMake = AutoBuildRows.Sum(r => r.ToMake);
        AutoBuildSummary = factories.Count == 0
            ? "No Materials Factory yet — build one to use auto-build."
            : $"Materials Factories: {working} of {factories.Count} working · {City.AutoBuildFreeSlots} free slot(s) · " +
              $"{toMake} item(s) still to order · cash ${City.Money:N0}";
    }

    // ------------------------------------------------------------ preferences

    private readonly AppSettings _settings = Design.IsDesignMode ? new AppSettings() : AppSettings.Load();

    /// <summary>Inspector: factory information open or folded (remembered between sessions).</summary>
    public bool IsFactoryInfoExpanded
    {
        get => _settings.FactoryInfoExpanded;
        set
        {
            if (_settings.FactoryInfoExpanded == value) return;
            _settings.FactoryInfoExpanded = value;
            OnPropertyChanged();
            SaveSettings();
        }
    }

    /// <summary>Warehouse window: hide items with none in stock (remembered between sessions).</summary>
    public bool WarehouseOnlyInStock
    {
        get => _settings.WarehouseOnlyInStock;
        set
        {
            if (_settings.WarehouseOnlyInStock == value) return;
            _settings.WarehouseOnlyInStock = value;
            OnPropertyChanged();
            SaveSettings();
            RefreshStock();
        }
    }

    // Side panels: both slide in and out (Width transitions in MainWindow.axaml); each state is remembered.
    private const double LeftPanelFullWidth = 215;
    private const double RightPanelFullWidth = 330;

    /// <summary>Right panel open for now although not pinned (something is selected, or the warehouse was asked for).</summary>
    private bool _rightPanelAutoOpen;

    public bool IsRightPanelOpen => _settings.RightPanelVisible || _rightPanelAutoOpen;
    public double LeftPanelWidth => _settings.LeftPanelVisible ? LeftPanelFullWidth : 0;
    public double RightPanelWidth => IsRightPanelOpen ? RightPanelFullWidth : 0;
    public string LeftToggleText => _settings.LeftPanelVisible ? "◀" : "▶";
    public string RightToggleText => IsRightPanelOpen ? "▶" : "◀";

    [RelayCommand]
    private void ToggleLeftPanel()
    {
        _settings.LeftPanelVisible = !_settings.LeftPanelVisible;
        SaveSettings();
        OnPropertyChanged(nameof(LeftPanelWidth));
        OnPropertyChanged(nameof(LeftToggleText));
    }

    /// <summary>
    /// Hiding unpins the panel and closes it now (even with a selection: it comes back on the next one).
    /// Showing pins it open.
    /// </summary>
    [RelayCommand]
    private void ToggleRightPanel()
    {
        if (IsRightPanelOpen)
        {
            _settings.RightPanelVisible = false;
            _rightPanelAutoOpen = false;
        }
        else _settings.RightPanelVisible = true;

        SaveSettings();
        RaiseRightPanelChanged();
    }

    private void SetRightPanelAutoOpen(bool open)
    {
        if (_rightPanelAutoOpen == open) return;
        _rightPanelAutoOpen = open;
        RaiseRightPanelChanged();
    }

    private void RaiseRightPanelChanged()
    {
        OnPropertyChanged(nameof(IsRightPanelOpen));
        OnPropertyChanged(nameof(RightPanelWidth));
        OnPropertyChanged(nameof(RightToggleText));
    }

    private void SaveSettings()
    {
        if (!Design.IsDesignMode) _settings.Save();
    }

    /// <summary>Header of the folding factory information: its name, and a warning when it is stopped.</summary>
    [ObservableProperty] private string _factoryInfoHeader = "";

    // --------------------------------------------------------------- finances

    [ObservableProperty] private bool _isFinanceVisible;
    [ObservableProperty] private string _financeCash = "";
    [ObservableProperty] private string _financeNetWorth = "";
    [ObservableProperty] private string _financeLoan = "";
    [ObservableProperty] private string _financeInvested = "";
    [ObservableProperty] private FinanceCell _financeExpectedProfit = FinanceCell.Empty;
    [ObservableProperty] private IReadOnlyList<FinanceDay>? _financeChartDays;
    public ObservableCollection<FinanceRowViewModel> FinanceRows { get; } = new();

    [RelayCommand]
    private void OpenFinances()
    {
        CloseScreens();
        IsFinanceVisible = true;
        RefreshFinances();
    }

    [RelayCommand]
    private void CloseFinances() => IsFinanceVisible = false;

    private static readonly IBrush TotalRowBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
    private static readonly IBrush ResultRowBrush = new SolidColorBrush(Color.FromArgb(55, 90, 140, 220));

    private void RefreshFinances()
    {
        if (!IsFinanceVisible) return;
        var f = City.Finance;

        FinanceCash = $"${City.Money:N0}";
        FinanceNetWorth = $"${City.NetWorth:N0}";
        FinanceLoan = $"${City.Loan:N0}";
        FinanceInvested = $"${City.Invested:N0}";

        FinanceRowViewModel Line(string name, Func<FinanceCategory, bool> include, bool total = false, IBrush? bg = null,
            bool withExpected = true)
        {
            var cats = Enum.GetValues<FinanceCategory>().Where(include).ToList();
            long? expected = null;
            if (withExpected)
            {
                var values = cats.Select(City.ExpectedPerDay).Where(v => v != null).ToList();
                if (values.Count > 0) expected = values.Sum(v => v!.Value);
            }

            return new FinanceRowViewModel
            {
                Name = name,
                IsTotal = total,
                Background = bg ?? Brushes.Transparent,
                Expected = FinanceCell.Of(expected),
                Yesterday = FinanceCell.Of(f.Yesterday == null ? null : cats.Sum(c => f.Yesterday.Get(c))),
                Week = FinanceCell.Of(cats.Sum(c => f.LastDays(c, 7))),
                AllTime = FinanceCell.Of(cats.Sum(c => f.AllTime.GetValueOrDefault(c)))
            };
        }

        bool In(FinanceCategory c, FinanceGroup g) => FinanceInfo.GroupOf(c) == g;

        FinanceRows.Clear();
        foreach (var (group, title, totalName) in new[]
                 {
                     (FinanceGroup.Income, "INCOME", "Total income"),
                     (FinanceGroup.Expenses, "EXPENSES", "Total expenses"),
                 })
        {
            FinanceRows.Add(new FinanceRowViewModel { Name = title, IsHeader = true });
            foreach (var c in Enum.GetValues<FinanceCategory>().Where(c => In(c, group)))
                FinanceRows.Add(Line(FinanceInfo.NameOf(c), x => x == c));
            FinanceRows.Add(Line(totalName, c => In(c, group), true, TotalRowBrush));
        }

        var result = Line("NET RESULT (income − expenses)", c => !In(c, FinanceGroup.Bank), true, ResultRowBrush);
        FinanceRows.Add(result);
        FinanceExpectedProfit = result.Expected;

        FinanceRows.Add(new FinanceRowViewModel { Name = "BANK TRANSFERS (cash moved, not profit)", IsHeader = true });
        foreach (var c in Enum.GetValues<FinanceCategory>().Where(c => In(c, FinanceGroup.Bank)))
            FinanceRows.Add(Line(FinanceInfo.NameOf(c), x => x == c));
        FinanceRows.Add(Line("Net bank transfers", c => In(c, FinanceGroup.Bank), true, TotalRowBrush));
        FinanceRows.Add(Line("CASH CHANGE (result + transfers)", _ => true, true, ResultRowBrush));

        // Chart: last 30 finished days.
        FinanceChartDays = f.History.TakeLast(30).Select(d =>
        {
            var month = d.Day / City.DaysPerMonth;
            return new FinanceDay($"{d.Day % City.DaysPerMonth + 1}/{month % 12 + 1}", d.Income, d.Expenses);
        }).ToList();
    }

    private void OnCityChanged()
    {
        RefreshFinances();
        RefreshOrder();
        RefreshAutoBuild();
        UpdateBank();
        ValidateBankDialog(); // limits change as money changes
        MoneyText = $"${City.Money:N0}";
        MoneyBrush = City.Money < 0 ? Brushes.OrangeRed : Brushes.LightGreen;
        PopulationText = $"{City.Population:N0}";
        var happy = City.AverageHappiness;
        HappinessText = happy < 0 ? "—" : $"{Happiness.Face(happy)} {happy}%";
        HappinessBrush = happy < 0 ? Brushes.Gray : happy >= 60 ? Brushes.LightGreen : happy >= 40 ? Brushes.Gold : Brushes.OrangeRed;
        DateText = City.DateText;
        PowerText = $"{City.PowerUsed}/{City.PowerSupply} MW";
        PowerBrush = City.PowerDemand > City.PowerSupply ? Brushes.OrangeRed : Brushes.Gold;
        WaterText = $"{City.WaterUsed}/{City.WaterSupply} kL";
        WaterBrush = City.WaterDemand > City.WaterSupply ? Brushes.OrangeRed : Brushes.DeepSkyBlue;
        SewageText = $"{City.SewageUsed}/{City.SewageSupply} kL" +
                     (City.SewageGraceActive ? $" · free until day {Math.Ceiling(City.SewageGraceUntil) + 1:0}" : "");
        SewageBrush = City.SewageDemand > City.SewageSupply ? (City.SewageGraceActive ? Brushes.Orange : Brushes.OrangeRed) : Brushes.Tan;
        StorageText = $"{City.StoredItems}/{City.WarehouseCapacity}";
        StorageBrush = City.WarehouseCapacity > 0 && City.StoredItems >= City.WarehouseCapacity ? Brushes.OrangeRed : Brushes.BurlyWood;
        var balance = City.LastIncome - City.LastExpenses;
        BalanceText = $"+${City.LastIncome:N0} −${City.LastExpenses:N0} = {(balance >= 0 ? "+" : "−")}${Math.Abs(balance):N0}";

        // Level & XP
        var level = City.Level;
        LevelText = $"Level {level}";
        var from = City.XpForLevel(level);
        var to = City.XpForLevel(level + 1);
        XpProgress = level >= City.MaxLevel ? 100 : 100.0 * (City.Xp - from) / Math.Max(1, to - from);
        XpText = level >= City.MaxLevel ? $"{City.Xp:N0} XP (max level)" : $"{City.Xp - from:N0} / {to - from:N0} XP";
        foreach (var t in Tools)
        {
            t.IsLocked = level < t.UnlockLevel;
            if (t.BuildType is { } bt && FactoryCatalog.IsFactory(bt))
            {
                var info = FactoryCatalog.Info(bt);
                var built = City.CountOf(bt);
                var allowed = info.MaxCount(level);
                t.CountText = $"{built} / {allowed} built" +
                              (built >= allowed && info.NextLevelForMore(level) is { } next ? $" · +1 at level {next}" : "");
                t.CountBrush = built >= allowed ? Brushes.Orange : Brushes.LightGreen;
            }
            else if (t.BuildType == BuildingType.Warehouse)
            {
                var built = City.CountOf(BuildingType.Warehouse);
                t.CountText = $"{built} / 1 built";
                t.CountBrush = built >= 1 ? Brushes.Orange : Brushes.LightGreen;
            }
        }

        RefreshStock();

        if (SelectedBuilding != null && !City.Buildings.Contains(SelectedBuilding))
            SelectedBuilding = null;
        else
            RefreshSelection();

        RedrawRequested?.Invoke();
    }

    /// <summary>
    /// warehouse window: items already unlocked plus every special item (warehouse upgrades need them all,
    /// so a missing one must still be listed), and anything in stock;
    /// only the ones in stock when <see cref="WarehouseOnlyInStock"/> is on.
    /// </summary>
    private void RefreshStock()
    {
        var level = City.Level;
        StockGroups.Clear();
        var groups = ItemResolver.All
            .Where(i => City.Count(i) > 0 || (!WarehouseOnlyInStock && (i is SpecialItem || i.UnlockLevel <= level)))
            .GroupBy(i => i.Group); // keeps catalog order, groups by their first item
        foreach (var group in groups)
        {
            var items = group.Select(it => new StockViewModel(it, City.Count(it), () => City.TrySell(it))).ToList();
            StockGroups.Add(new StockGroupViewModel(group.Key, items,
                !_settings.WarehouseCollapsedGroups.Contains(group.Key), OnStockGroupExpanded));
        }
    }

    /// <summary>Remembers which warehouse groups are folded (the list is rebuilt on every city change).</summary>
    private void OnStockGroupExpanded(string group, bool expanded)
    {
        var folded = _settings.WarehouseCollapsedGroups;
        if (expanded) folded.Remove(group);
        else if (!folded.Contains(group)) folded.Add(group);
        if (!_settingAllStockGroups) SaveSettings();
    }

    private bool _settingAllStockGroups;

    /// <summary>Warehouse window: opens (true) or folds (false) every group; remembered like a single fold.</summary>
    [RelayCommand]
    private void ExpandAllStockGroups(bool expand)
    {
        _settingAllStockGroups = true;
        try
        {
            foreach (var g in StockGroups) g.IsExpanded = expand;
        }
        finally
        {
            _settingAllStockGroups = false;
        }

        SaveSettings();
    }

    private void RefreshSelection()
    {
        var b = SelectedBuilding;
        ProductOptions.Clear();
        Slots.Clear();
        IsFactorySelected = b?.IsFactory == true;
        CanMoveSelected = b != null && City.CheckMoveSource(b) == null;
        IsHouseSelected = b?.Type == BuildingType.House;
        // Houses have no request while residents settle in (it is picked when the cooldown ends).
        // Warehouses always show the special items for their next level.
        var revealed = b is { Type: BuildingType.House } && City.CooldownLeft(b) <= 0 && City.RequestWaitLeft(b) <= 0;
        IEnumerable<(IItem Item, int Quantity)> needed =
            revealed ? b!.UpgradeRequest
            : b is { Type: BuildingType.Warehouse } ? WarehouseLevels.UpgradeItems(b.Level + 1)
            : Array.Empty<(IItem, int)>();
        var request = needed.Select(r => new RequestItemViewModel(r.Item, r.Quantity, City.Count(r.Item))).ToList();
        // Rebuild only when something changed (this runs every frame while a house cools down).
        if (!request.Select(r => r.Text).SequenceEqual(HouseRequest.Select(r => r.Text)))
        {
            HouseRequest.Clear();
            foreach (var r in request) HouseRequest.Add(r);
        }

        HasHouseRequest = HouseRequest.Count > 0;
        CanReroll = b != null && IsHouseSelected && City.CheckReroll(b) == null;
        ShowReroll = b != null && IsHouseSelected && b.Level < HouseLevels.MaxLevel && City.CooldownLeft(b) <= 0;
        RerollText = b == null || !IsHouseSelected ? ""
            : City.RequestWaitLeft(b) > 0 ? $"📝 New request in {City.FormatDuration(City.RequestWaitLeft(b))}"
            : $"🔄 New request (${City.RerollCost(b):N0})";
        IsUpgradableSelected = b?.IsUpgradable == true;
        StationFocus = b != null && Services.ForStation(b.Type) != null
            ? new StationFocus(b, City.CoverageOf(b), City.HousesServedBy(b))
            : null;
        UpgradeButtonText = b != null && b.IsUpgradable && b.Type != BuildingType.House && b.Level < b.MaxLevel
            ? $"⬆ Upgrade to Lv {b.Level + 1} (${(b.Type == BuildingType.Warehouse ? WarehouseLevels.UpgradeCost(b.Level + 1) : FacilityLevels.UpgradeCost(b.Def, b.Level + 1)):N0})"
            : b is { Type: BuildingType.House, Level: 0 } ? "🏠 Build the house"
            : "⬆ Upgrade";
        IsRuinSelected = b?.Type == BuildingType.Ruin;
        CanRebuild = b != null && IsRuinSelected && City.CheckRebuild(b) == null;
        RebuildText = $"🔨 Clear into a lot (${City.RebuildCost})";
        IsIntersectionSelected = b != null && City.IsIntersection(b.X, b.Y);
        if (IsIntersectionSelected)
        {
            _loadingIntersection = true;
            var s = City.GetOrCreateIntersection(b!.X, b.Y);
            IntersectionTypeIndex = (int)s.Control;
            StopAxisIndex = (int)s.StopAxis;
            GreenNS = (decimal)s.GreenNS;
            GreenEW = (decimal)s.GreenEW;
            Yellow = (decimal)s.Yellow;
            LeftFromNorth = s.LeftAllowedFrom(Side.North);
            LeftFromSouth = s.LeftAllowedFrom(Side.South);
            LeftFromEast = s.LeftAllowedFrom(Side.East);
            LeftFromWest = s.LeftAllowedFrom(Side.West);
            HasLeftFromNorth = LeftTurnExists(b, Side.North);
            HasLeftFromSouth = LeftTurnExists(b, Side.South);
            HasLeftFromEast = LeftTurnExists(b, Side.East);
            HasLeftFromWest = LeftTurnExists(b, Side.West);
            _loadingIntersection = false;
            UpdateIntersectionStatus();
        }

        if (b == null)
        {
            SelectedInfo = "Click a construction with the Select tool to inspect it.";
            CanUpgrade = false;
            UpgradeHint = "";
            return;
        }

        SelectedInfo = City.Describe(b);
        FactoryInfoHeader = b.IsFactory ? b.DisplayName + (b.Operational ? "" : "  ·  ⚠ stopped") : "";
        var upgradeError = IsUpgradableSelected ? City.CheckUpgrade(b) : "";
        CanUpgrade = upgradeError == null;
        UpgradeHint = !IsUpgradableSelected ? "" : upgradeError ?? "Ready to upgrade!";

        if (b.IsFactory)
        {
            var factory = b.Factory!;
            ProduceHint = !factory.HasFreeSpace ? "The queue is full — send ready items or add a queue slot to order more." : "";
            foreach (var item in factory.Items)
            {
                var it = item;
                // The "queue is full" reason is shown once above the grid instead of on every item.
                ProductOptions.Add(new ProductOptionViewModel(it, City.CheckOrder(b, it), City.Level < it.UnlockLevel,
                    () => Order(b, it), showHint: factory.HasFreeSpace));
            }

            var sendError = City.CheckSend(b);
            CanSend = sendError == null;
            for (var i = 0; i < factory.QueueSize; i++)
            {
                var slot = i < factory.Queue.Count ? factory.Queue[i] : null;
                var state = slot == null ? SlotState.Free : factory.StateOf(slot);
                Slots.Add(new SlotViewModel(i, slot, state, CanSend, () => { if (slot != null) SendSlot(b, slot); },
                    slot != null && factory.CanMove(slot, -1),
                    () => { if (slot != null) City.MoveInQueue(b, slot, -1); },
                    slot == null ? null : () => City.CheckRush(b, slot, DateTime.UtcNow),
                    () => { if (slot != null) Rush(b, slot); }));
            }

            var producing = factory.Queue.Count(sl => factory.StateOf(sl) == SlotState.Producing);
            var waiting = factory.Queue.Count(sl => factory.StateOf(sl) == SlotState.Waiting);
            ReadyText = (factory.ProducesInParallel ? "Parallel: all slots work at once · " : "Sequential: one item at a time · ") +
                        $"{factory.FreeSpace} free · {producing} producing" + (waiting > 0 ? $" · {waiting} waiting" : "") +
                        $" · {factory.ReadyCount} ready";
            SendHint = factory.ReadyCount == 0 ? ""
                : !factory.HasFreeSpace && !factory.IsProducing ? (sendError ?? "The queue is full of ready items — send them!")
                : sendError ?? "";

            var expandError = City.CheckExpandQueue(b);
            CanExpandQueue = expandError == null;
            ExpandQueueText = factory.CanExpand
                ? $"➕ Add a queue slot ({factory.QueueSize} → {factory.QueueSize + 1}) for ${factory.ExpandPrice:N0}"
                : $"Queue at maximum ({Factory.MaxQueueSize} slots)";
            ExpandQueueHint = factory.CanExpand ? expandError ?? "" : "";
        }

        RedrawRequested?.Invoke();
    }

    private void Order(Building factory, IItem item)
    {
        if (!City.TryOrder(factory, item, out var error))
            Log(error!);
    }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasProduceHint))] private string _produceHint = "";
    public bool HasProduceHint => ProduceHint.Length > 0;

    [ObservableProperty] private bool _canExpandQueue;
    [ObservableProperty] private string _expandQueueText = "";
    [ObservableProperty] private string _expandQueueHint = "";

    [RelayCommand]
    private void ExpandQueue()
    {
        if (SelectedBuilding is not { Factory: { } f } b) return;
        if (City.TryExpandQueue(b, out var error)) Log($"➕ {f.Name} now has {f.QueueSize} queue slots.");
        else Log(error!);
    }

    // Level & XP (top bar)
    [ObservableProperty] private string _levelText = "";
    [ObservableProperty] private string _xpText = "";
    [ObservableProperty] private double _xpProgress;

    public void Log(string message)
    {
        Messages.Insert(0, $"[{City.DateText}] {message}");
        while (Messages.Count > 60) Messages.RemoveAt(Messages.Count - 1);
    }

    /// <summary>Called by the map when the user clicks (or drags over) a tile.</summary>
    public void HandleTileAction(int x, int y, bool isDrag)
    {
        if (MovingBuilding != null)
        {
            if (!isDrag) PlaceMoving(x, y, false); // the inspector's Move button: this click puts it down
            return;
        }

        switch (SelectedTool.Kind)
        {
            case ToolKind.Select:
                if (!isDrag)
                {
                    SelectedBuilding = City.At(x, y);
                    // Clicking the already selected building should also bring the inspector back.
                    if (SelectedBuilding != null) SideTabIndex = InspectorTab;
                }
                break;

            case ToolKind.Bulldoze:
            {
                var b = City.At(x, y);
                if (b == null) break;
                if (City.TryDemolish(b, out var error)) _demolishedThisStroke = true;
                else if (!isDrag) Log(error!);
                break;
            }

            case ToolKind.Expand:
            {
                if (isDrag) break;
                var (px, py) = City.PlotOf(x, y);
                if (City.CheckExpand(px, py) is { } error) LogOnce(error);
                else AskExpand(px, py);
                break;
            }

            case ToolKind.Build when SelectedTool.BuildType == BuildingType.Road:
                if (!isDrag) HandleRoadClick(x, y);
                break;

            case ToolKind.Build when SelectedTool.BuildType is { } type:
            {
                if (isDrag && City.At(x, y) != null) break;
                if (!City.TryPlace(type, x, y, out var error))
                {
                    if (!isDrag || error!.StartsWith("Not enough"))
                        LogOnce(error!);
                }

                break;
            }
        }
    }

    // ---- Moving (free): hold the click on a construction (Select tool), drag it and release; or the inspector's
    // Move button, then click the new place. Either way, Esc / right-click puts it back.

    /// <summary>Construction being moved (the map draws it following the mouse), or null.</summary>
    public Building? MovingBuilding { get; private set; }

    /// <summary>Tile of <see cref="MovingBuilding"/> that was grabbed, relative to its top-left corner.</summary>
    private (int DX, int DY) _moveGrab;

    /// <summary>Top-left tile <see cref="MovingBuilding"/> would get with the mouse on (x, y).</summary>
    public (int X, int Y) MoveTarget(int x, int y) => (x - _moveGrab.DX, y - _moveGrab.DY);

    private void PickUp(Building b, int grabX, int grabY)
    {
        MovingBuilding = b;
        _moveGrab = (grabX - b.X, grabY - b.Y);
        RedrawRequested?.Invoke();
    }

    /// <summary>Called by the map when the click is held on (x, y): lifts the construction there. False if nothing moves.</summary>
    public bool TryStartHoldMove(int x, int y)
    {
        if (SelectedTool.Kind != ToolKind.Select || MovingBuilding != null) return false;
        if (City.At(x, y) is not { } b || City.CheckMoveSource(b) != null) return false;
        SelectedBuilding = b;
        PickUp(b, x, y);
        return true;
    }

    /// <summary>Puts the construction down with the mouse on (x, y). Held drag: a failed drop puts it back.
    /// Button mode: it stays in hand so the player can try another place.</summary>
    public void PlaceMoving(int x, int y, bool fromHold)
    {
        if (MovingBuilding is not { } moving) return;
        var (tx, ty) = MoveTarget(x, y);
        if (tx == moving.X && ty == moving.Y)
        {
            CancelMove(); // put back where it was
            return;
        }

        if (!City.TryMove(moving, tx, ty, out var error))
        {
            LogOnce(error!);
            if (fromHold) CancelMove();
            return;
        }

        MovingBuilding = null;
        SelectedBuilding = moving;
        RefreshSelection();
        RedrawRequested?.Invoke();
    }

    public void CancelMove()
    {
        MovingBuilding = null;
        RedrawRequested?.Invoke();
    }

    /// <summary>Inspector button: picks the selected construction up by its center; the next click puts it down.</summary>
    [RelayCommand]
    private void MoveSelected()
    {
        if (SelectedBuilding is not { } b) return;
        if (City.CheckMoveSource(b) is { } error) { Log(error); return; }
        SelectedTool = Tools[0];
        PickUp(b, b.X + (b.Width - 1) / 2, b.Y + (b.Height - 1) / 2);
    }

    [ObservableProperty] private bool _canMoveSelected;

    // Bulldoze is one-shot: after demolishing, the tool goes back to Select when the mouse is released
    // (not on the first demolish, so dragging still clears several tiles in one stroke).
    private bool _demolishedThisStroke;

    /// <summary>Called by the map when the left button is released.</summary>
    public void EndTileStroke()
    {
        if (_demolishedThisStroke && SelectedTool.Kind == ToolKind.Bulldoze)
            SelectedTool = Tools[0];
        _demolishedThisStroke = false;
    }

    private void LogOnce(string message)
    {
        if (Messages.FirstOrDefault()?.EndsWith(message) == true) return;
        Log(message);
    }

    /// <summary>Right-click / Esc: closes a dialog, then an open screen (finances, auto-build, warehouse, order), cancels a road in progress, then the tool.</summary>
    public void CancelTool()
    {
        if (IsRefuseDialogOpen)
        {
            CancelRefuse();
            return;
        }

        if (IsBankDialogOpen)
        {
            IsBankDialogOpen = false;
            return;
        }

        if (IsRushDialogOpen)
        {
            CancelRush();
            return;
        }

        if (IsExpandDialogOpen)
        {
            CancelExpand();
            return;
        }

        if (IsFinanceVisible || IsAutoBuildVisible || IsWarehouseVisible || IsOrderVisible)
        {
            CloseScreens();
            return;
        }

        if (MovingBuilding != null) CancelMove();
        else if (RoadStart != null) RoadStart = null;
        else SelectedTool = Tools[0];
    }

    /// <summary>Two-click road building: first click = start tile, second click = end tile.</summary>
    private void HandleRoadClick(int x, int y)
    {
        if (RoadStart is not { } start)
        {
            if (City.At(x, y) is { } b && b.Type != BuildingType.Road)
            {
                LogOnce("A road can't start on a building");
                return;
            }

            if (!City.IsOwned(x, y))
            {
                LogOnce(City.NotOwnedText);
                return;
            }

            RoadStart = (x, y);
            return;
        }

        var path = City.PlanRoad(start, (x, y));
        var tiles = path == null ? 0 : City.NewRoadTiles(path);
        if (City.TryBuildRoad(path, out var error))
        {
            Log($"🛣 Built {tiles} road tile(s) for ${tiles * Defs.Get(BuildingType.Road).Cost:N0}.");
            RoadStart = null;
        }
        else LogOnce(error!);
    }

    // ------------------------------------------------------------ save / load

    public string SaveToJson() => City.ToSaveData().ToJson();

    public void LoadFromJson(string json)
    {
        var data = SaveData.FromJson(json);
        SelectedBuilding = null;
        City.Restore(data);
        Log("📂 Game loaded.");
        CatchUpOfflineTime(data.SavedAtUtc);
        CenterOnHighway();
    }

    /// <summary>Idle progress: simulate the real time that passed since the save.</summary>
    private void CatchUpOfflineTime(DateTime? savedAtUtc)
    {
        if (savedAtUtc is not { } saved) return;
        var elapsed = DateTime.UtcNow - saved;
        if (elapsed < TimeSpan.FromSeconds(2)) return;

        var report = City.SimulateOffline(elapsed);
        var openBefore = City.HasOpenOrder ? City.Order : null;
        City.UpdateDailyOrder(DateTime.Now, force: true);
        OfflineSummary = report.ToText();
        if (openBefore is { State: OrderState.Missed })
            OfflineSummary += $"\n\n🚚 The delivery order of {openBefore.Date:dd/MM} was missed: the truck left at {OrderRules.CloseTime:HH:mm}.";
        else if (City.HasOpenOrder)
            OfflineSummary += $"\n\n🚚 A delivery truck is waiting at the warehouse until {OrderRules.CloseTime:HH:mm}!";
        IsOfflineSummaryVisible = true;
        Log($"⏰ While you were away ({OfflineReport.FormatRealTime(report.Elapsed)}): {report.Days} day(s) passed, " +
            $"balance {(report.MoneyAfter - report.MoneyBefore >= 0 ? "+" : "-")}${Math.Abs(report.MoneyAfter - report.MoneyBefore):N0}, " +
            $"{report.Produced.Values.Sum()} product(s) finished.");
    }

    [RelayCommand]
    private void DismissOfflineSummary() => IsOfflineSummaryVisible = false;

    /// <summary>Saves the current city to its file in the profile folder. Returns false on failure.</summary>
    public bool AutoSave()
    {
        _sinceAutoSave = 0;
        if (CurrentSavePath == null) return false;
        try
        {
            SaveManager.Write(CurrentSavePath, SaveToJson());
            return true;
        }
        catch (Exception ex)
        {
            Log($"Saving failed: {ex.Message}");
            return false;
        }
    }

    // ---------------------------------------------------------------- commands

    [RelayCommand]
    private void SetSpeed(string value) => Speed = int.Parse(value);

    [RelayCommand]
    private void Reroll()
    {
        if (SelectedBuilding is not { } house) return;
        if (City.TryReroll(house, out var error))
            Log($"🔄 Asked the house at ({house.X},{house.Y}) for a new request: it arrives in {City.FormatDuration(City.RequestWaitLeft(house))}.");
        else
            Log(error!);
    }

    /// <summary>Items the selected house needs for its next level (all of them, with stock).</summary>
    public ObservableCollection<RequestItemViewModel> HouseRequest { get; } = new();
    [ObservableProperty] private bool _hasHouseRequest;

    [ObservableProperty] private bool _canReroll;
    [ObservableProperty] private bool _showReroll;
    [ObservableProperty] private string _rerollText = "";

    [RelayCommand]
    private void Upgrade()
    {
        if (SelectedBuilding == null) return;
        var b = SelectedBuilding;
        if (City.TryUpgrade(b, out var error))
            Log(b.Type switch
            {
                BuildingType.House => $"🏠 House upgraded to {HouseLevels.Names[b.Level]} (Lv {b.Level})!",
                // Warehouses have no maximum level and no level names.
                BuildingType.Warehouse => $"⬆ Warehouse upgraded to Lv {b.Level} ({WarehouseLevels.Capacity(b.Level)} items)!",
                _ => $"⬆ {b.Def.Name} upgraded to {FacilityLevels.Names[b.Level]} (Lv {b.Level})!"
            });
        else
            Log(error!);
    }

    // Rush confirmation: the Rush button only opens this dialog; Overtime is spent on "Rush now".
    private (Building Factory, ProductionSlot Slot)? _rushPending;
    [ObservableProperty] private bool _isRushDialogOpen;
    [ObservableProperty] private string _rushDialogTitle = "";
    [ObservableProperty] private string _rushDialogInfo = "";

    private void Rush(Building factory, ProductionSlot slot)
    {
        var error = City.CheckRush(factory, slot, DateTime.UtcNow);
        if (error != null) { Log(error); return; }
        var cost = City.RushCost(slot);
        _rushPending = (factory, slot);
        RushDialogTitle = $"Rush {slot.Item.Name}?";
        RushDialogInfo = $"Finish it now for {OvertimeRules.Text(cost)} Overtime (you have {City.Overtime} of {OvertimeRules.Max}).\n" +
                         $"Afterwards this factory's workers rest {City.RealTimeText(OvertimeRules.CooldownPerPoint * cost)} before they can rush again.";
        IsRushDialogOpen = true;
    }

    [RelayCommand]
    private void ConfirmRush()
    {
        IsRushDialogOpen = false;
        if (_rushPending is not { } p) return;
        _rushPending = null;
        if (!City.TryRush(p.Factory, p.Slot, out var error)) Log(error!);
    }

    [RelayCommand]
    private void CancelRush()
    {
        IsRushDialogOpen = false;
        _rushPending = null;
    }

    // Land confirmation: clicking a plot with the Expand tool only opens this dialog; the items are spent on "Buy land".
    /// <summary>Plot waiting for confirmation (the map outlines it), or null.</summary>
    public (int PX, int PY)? PendingExpansion { get; private set; }
    [ObservableProperty] private bool _isExpandDialogOpen;
    [ObservableProperty] private string _expandDialogInfo = "";

    private void AskExpand(int px, int py)
    {
        var s = LandRules.PlotSize;
        var left = string.Join(", ", LandRules.PlotCost.Select(c => $"{City.Count(c.Item) - c.Quantity} {c.Item.Name}"));
        PendingExpansion = (px, py);
        ExpandDialogInfo =
            $"Buy the {s}×{s} plot at tiles ({px * s},{py * s})–({px * s + s - 1},{py * s + s - 1}) for {LandRules.PlotCostText}.\n" +
            $"Left afterwards: {left}.\n" +
            $"The city will own {City.OwnedPlots + 1} of {City.TotalPlots} plots.";
        IsExpandDialogOpen = true;
        RedrawRequested?.Invoke();
    }

    [RelayCommand]
    private void ConfirmExpand()
    {
        IsExpandDialogOpen = false;
        if (PendingExpansion is not { } p) return;
        PendingExpansion = null;
        if (!City.TryExpand(p.PX, p.PY, out var error)) Log(error!);
        RedrawRequested?.Invoke();
    }

    [RelayCommand]
    private void CancelExpand()
    {
        IsExpandDialogOpen = false;
        PendingExpansion = null;
        RedrawRequested?.Invoke();
    }

    private void SendSlot(Building factory, ProductionSlot slot)
    {
        var name = slot.Item.Name;
        if (City.SendToWarehouse(factory, out var error, slot) > 0)
            Log($"🚚 {name} sent to the warehouse.");
        if (error != null) Log(error);
    }

    [RelayCommand]
    private void SendToWarehouse()
    {
        if (SelectedBuilding == null) return;
        var sent = City.SendToWarehouse(SelectedBuilding, out var error);
        if (sent > 0) Log($"🚚 {sent} product(s) sent to the warehouse.");
        if (error != null) Log(error);
    }

    [RelayCommand]
    private void SendAllToWarehouse()
    {
        var sent = City.SendAllToWarehouse(out var error);
        Log(sent > 0 ? $"🚚 {sent} product(s) sent to the warehouse." : error ?? "No products ready.");
        if (sent > 0 && error != null) Log(error);
    }
}

public static class BuildingColors
{
    public static Color For(BuildingType type) => type switch
    {
        BuildingType.Road => Color.FromRgb(90, 90, 95),
        BuildingType.House => Color.FromRgb(230, 170, 90),
        BuildingType.MaterialsFactory => Color.FromRgb(120, 130, 145),
        BuildingType.SuppliesFactory => Color.FromRgb(170, 110, 70),
        BuildingType.ToolsFactory => Color.FromRgb(200, 130, 50),
        BuildingType.FarmFactory => Color.FromRgb(120, 170, 80),
        BuildingType.FurnitureFactory => Color.FromRgb(150, 95, 60),
        BuildingType.GardeningFactory => Color.FromRgb(60, 150, 90),
        BuildingType.FoodFactory => Color.FromRgb(230, 150, 170),
        BuildingType.ClothingFactory => Color.FromRgb(190, 110, 170),
        BuildingType.FastFoodFactory => Color.FromRgb(230, 80, 60),
        BuildingType.AppliancesFactory => Color.FromRgb(90, 140, 200),
        BuildingType.Warehouse => Color.FromRgb(170, 140, 100),
        BuildingType.PowerPlant => Color.FromRgb(230, 200, 40),
        BuildingType.WaterPump => Color.FromRgb(60, 150, 230),
        BuildingType.PoliceStation => Color.FromRgb(50, 80, 200),
        BuildingType.FireStation => Color.FromRgb(210, 50, 40),
        BuildingType.Hospital => Color.FromRgb(40, 170, 150),
        BuildingType.School => Color.FromRgb(230, 180, 40),
        BuildingType.SewagePlant => Color.FromRgb(120, 100, 70),
        BuildingType.Plaza => Color.FromRgb(80, 180, 80),
        _ => Colors.Gray
    };
}
