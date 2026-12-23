using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Windows.Input;
using LaboratoryManagement.Application.Common;
using LaboratoryManagement.Application.Interfaces;
using LaboratoryManagement.Application.Services;
using LaboratoryManagement.Desktop.Common;
using LaboratoryManagement.Desktop.Services;
using LaboratoryManagement.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LaboratoryManagement.Desktop.ViewModels;

public sealed class LoginViewModel : DialogViewModel
{
    private readonly AuthService _auth; private readonly IDialogService _dialogs;
    private static readonly string RememberFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LaboratoryManagement", "lastuser.txt");
    public LoginViewModel(AuthService auth, IDialogService dialogs)
    {
        _auth = auth; _dialogs = dialogs;
        try { if (File.Exists(RememberFile)) { Username = File.ReadAllText(RememberFile).Trim(); RememberUsername = Username.Length > 0; } } catch { }
    }
    public string AppName { get; set; } = "Laboratory Management System";
    public string Version { get; set; } = "";
    private string _username = ""; public string Username { get => _username; set => Set(ref _username, value); }
    public string Password { get; set; } = "";
    public bool RememberUsername { get; set; }
    private string? _message; public string? Message { get => _message; set => Set(ref _message, value); }

    public ICommand LoginCommand => new AsyncRelayCommand(async () =>
    {
        Message = null;
        if (string.IsNullOrWhiteSpace(Username) || string.IsNullOrEmpty(Password)) { Message = "Enter your username and password."; return; }
        IsBusy = true;
        try
        {
            var (ok, msg) = await _auth.LoginAsync(Username, Password);
            if (!ok) { Message = msg; return; }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(RememberFile)!);
                if (RememberUsername) File.WriteAllText(RememberFile, Username); else if (File.Exists(RememberFile)) File.Delete(RememberFile);
            }
            catch { /* non-critical */ }
            if (msg == "MUSTCHANGE")
            {
                Ui.Info("You must choose a new password before continuing.");
                _dialogs.ChangePassword(true);
            }
            Close(true);
        }
        finally { IsBusy = false; }
    });
}

public sealed class FirstUserViewModel : DialogViewModel
{
    private readonly AuthService _auth;
    public FirstUserViewModel(AuthService auth) => _auth = auth;
    private string _username = ""; public string Username { get => _username; set => Set(ref _username, value); }
    private string _full = ""; public string FullName { get => _full; set => Set(ref _full, value); }
    private string _roleName = SystemRoles.LabOwner; public string RoleName { get => _roleName; set => Set(ref _roleName, value); }
    private string _laboratoryName = ""; public string LaboratoryName { get => _laboratoryName; set => Set(ref _laboratoryName, value); }
    private string _address = ""; public string Address { get => _address; set => Set(ref _address, value); }
    private string _email = ""; public string Email { get => _email; set => Set(ref _email, value); }
    private string _phone = ""; public string Phone { get => _phone; set => Set(ref _phone, value); }
    public string Password { get; set; } = "";
    public string Confirm { get; set; } = "";
    public ICommand CreateCommand => new AsyncRelayCommand(async () =>
    {
        if (Password != Confirm) throw new BusinessRuleException("The passwords do not match.");
        await _auth.CreateFirstUserAsync(Username, FullName, Password, RoleName, LaboratoryName, Address, Email, Phone);
        Ui.Info("Initial user account created. Please sign in.");
        Close(true);
    });
}

public sealed class NavigatorProxy : INavigator
{
    public INavigator? Current { get; set; }
    public void Go<T>(Action<T>? init = null) where T : ViewModelBase => Current?.Go(init);
}

public sealed class NavItem : ObservableBase
{
    public NavItem(string title, string glyph, Type viewModelType, Func<bool> visible, bool isEnabled)
    {
        Title = title;
        Glyph = glyph;
        ViewModelType = viewModelType;
        Visible = visible;
        _isEnabled = isEnabled;
    }

    public string Title { get; }
    public string Glyph { get; }
    public Type ViewModelType { get; }
    public Func<bool> Visible { get; }
    private bool _isEnabled;
    public bool IsEnabled { get => _isEnabled; set => Set(ref _isEnabled, value); }
}

public sealed class AboutViewModel : ViewModelBase
{
    private readonly ClientActivationService _activation;
    public AboutViewModel(ClientActivationService activation, SettingsService settings)
    {
        _activation = activation;
        ClientName = settings.Get(SettingKeys.LabName);
        Email = settings.Get(SettingKeys.LabEmail);
        Address = settings.Get(SettingKeys.LabAddress);
        ClientPhone = settings.Get(SettingKeys.LabPhone);
    }

    public string DeveloperName => "Jahangir Ali";
    public string CompanyName => "Techbyte Systems";
    public string PhoneNumber => "+92 000 0000000 (placeholder - replace before release)";
    public string WebsiteUrl => "https://www.techbytesystems.com";
    public bool IsActivated => _activation.IsActivated;
    public string ClientName { get; }
    public string Email { get; }
    public string Address { get; }
    public string ClientPhone { get; }
    private string? _activationMessage;
    public string? ActivationMessage { get => _activationMessage; set => Set(ref _activationMessage, value); }

    public ICommand ActivateCommand => new AsyncRelayCommand(async () =>
    {
        ActivationMessage = null;
        try
        {
            await _activation.ActivateAsync(new ClientActivationRequest(ClientName, Email, Address, ClientPhone));
            ActivationMessage = "Activation successful. The application is now enabled.";
            OnPropertyChanged(nameof(IsActivated));
            CommandManager.InvalidateRequerySuggested();
        }
        catch (BusinessRuleException ex)
        {
            ActivationMessage = ex.Message;
        }
        catch (HttpRequestException ex)
        {
            ActivationMessage = ex.Message;
        }
    }, () => !IsActivated);
}

public sealed class MainViewModel : ViewModelBase, INavigator
{
    private readonly IServiceProvider _sp; private readonly AuthService _auth; private readonly IDialogService _dialogs;
    private readonly ClientActivationService _activation;
    public ICurrentUser User { get; }
    public event Action? LogoutRequested;

    public MainViewModel(IServiceProvider sp, ICurrentUser user, AuthService auth, IDialogService dialogs, SettingsService settings, OperationalReportService reports, NavigatorProxy proxy, ClientActivationService activation)
    {
        proxy.Current = this;
        _sp = sp; User = user; _auth = auth; _dialogs = dialogs; _activation = activation;
        LabName = settings.Get(SettingKeys.LabName);
        NavItems = new ObservableCollection<NavItem>(new[]
        {
            new NavItem("Dashboard", "", typeof(DashboardViewModel), () => user.Has(Permissions.DashboardView), activation.IsActivated),
            new NavItem("New order", "", typeof(NewOrderViewModel), () => user.Has(Permissions.OrdersCreate), activation.IsActivated),
            new NavItem("Orders", "", typeof(OrdersViewModel), () => user.Has(Permissions.OrdersView), activation.IsActivated),
            new NavItem("Patients", "", typeof(PatientsViewModel), () => user.Has(Permissions.PatientsView), activation.IsActivated),
            new NavItem("Doctors", "", typeof(DoctorsViewModel), () => user.Has(Permissions.DoctorsView), activation.IsActivated),
            new NavItem("Samples", "", typeof(SamplesViewModel), () => settings.FullWorkflow && user.Has(Permissions.SamplesManage), activation.IsActivated),
            new NavItem("Results", "", typeof(ResultsViewModel), () => user.Has(Permissions.ResultsEnter), activation.IsActivated),
            new NavItem("Verification", "", typeof(VerificationViewModel), () => settings.FullWorkflow && (user.Has(Permissions.ResultsVerify) || user.Has(Permissions.ReportsAmend)), activation.IsActivated),
            new NavItem("Test catalog", "", typeof(TestsViewModel), () => user.Has(Permissions.TestsView), activation.IsActivated),
            new NavItem("Reports", "", typeof(ReportsViewModel), () => reports.Available().Any(), activation.IsActivated),
            new NavItem("Users & roles", "", typeof(UsersViewModel), () => user.Has(Permissions.UsersManage), activation.IsActivated),
            new NavItem("Backup", "", typeof(BackupViewModel), () => user.Has(Permissions.BackupManage), activation.IsActivated),
            new NavItem("Settings", "", typeof(SettingsViewModel), () => user.Has(Permissions.SettingsManage), activation.IsActivated),
            new NavItem("About", "", typeof(AboutViewModel), () => true, true),
        }.Where(n => n.Visible()));
        _activation.ActivationChanged += OnActivationChanged;
    }

    public string LabName { get; }
    public ObservableCollection<NavItem> NavItems { get; }
    private NavItem? _selectedNav;
    public NavItem? SelectedNav
    {
        get => _selectedNav;
        set
        {
            if (value != null && !value.IsEnabled) return;
            if (Set(ref _selectedNav, value) && value != null) _ = ShowAsync(value.ViewModelType, null);
        }
    }
    private ViewModelBase? _current; public ViewModelBase? CurrentPage { get => _current; private set => Set(ref _current, value); }

    private async Task ShowAsync(Type type, Action<ViewModelBase>? init)
    {
        try
        {
            var vm = (ViewModelBase)_sp.GetRequiredService(type);
            init?.Invoke(vm);
            CurrentPage = vm;
            await vm.LoadAsync();
        }
        catch (Exception ex) { Ui.HandleException(ex); }
    }

    public void Go<T>(Action<T>? init = null) where T : ViewModelBase
    {
        var item = NavItems.FirstOrDefault(n => n.ViewModelType == typeof(T));
        if (item == null || !item.IsEnabled) { Ui.Warning("This page is unavailable until the client is activated."); return; }
        _selectedNav = item; OnPropertyChanged(nameof(SelectedNav));
        _ = ShowAsync(typeof(T), init == null ? null : vm => init((T)vm));
    }

    private void OnActivationChanged(bool isActivated)
    {
        foreach (var item in NavItems)
            item.IsEnabled = isActivated || item.ViewModelType == typeof(AboutViewModel);
        if (isActivated && _selectedNav?.ViewModelType == typeof(AboutViewModel))
            SelectedNav = NavItems.FirstOrDefault(n => n.ViewModelType == typeof(DashboardViewModel) && n.IsEnabled)
                ?? NavItems.FirstOrDefault(n => n.IsEnabled && n.ViewModelType != typeof(AboutViewModel));
    }

    public void Start()
    {
        SelectedNav = NavItems.FirstOrDefault(n => n.IsEnabled);
    }

    public ICommand LogoutCommand => new AsyncRelayCommand(async () => { await _auth.LogoutAsync(); LogoutRequested?.Invoke(); });
    public ICommand ChangePasswordCommand => new RelayCommand(() => _dialogs.ChangePassword());
}
