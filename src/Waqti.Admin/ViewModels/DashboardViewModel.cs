using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Waqti.Admin.Services;
using Waqti.Core.Data;
using Waqti.Core.Models;

namespace Waqti.Admin.ViewModels;

public partial class DashboardViewModel : ObservableObject
{
    private readonly Action<UserRow> _navigateToDetail;

    [ObservableProperty]
    private ObservableCollection<UserRow> _standardUsers = [];

    [ObservableProperty]
    private ObservableCollection<UserRow> _adminUsers = [];

    [ObservableProperty]
    private ObservableCollection<EventRecord> _eventRecords = [];

    [ObservableProperty]
    private Visibility _noStandardUsersVisibility = Visibility.Collapsed;

    [ObservableProperty]
    private ObservableCollection<UserRow> _filteredStandardUsers = [];

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private string _lastRefreshedText = string.Empty;

    [ObservableProperty]
    private string _usersErrorMessage = string.Empty;

    [ObservableProperty]
    private Visibility _usersErrorVisibility = Visibility.Collapsed;

    [ObservableProperty]
    private Visibility _searchEmptyVisibility = Visibility.Collapsed;

    [ObservableProperty]
    private Visibility _eventsEmptyVisibility = Visibility.Collapsed;

    [ObservableProperty]
    private string _eventsErrorMessage = string.Empty;

    [ObservableProperty]
    private Visibility _eventsErrorVisibility = Visibility.Collapsed;

    public Dictionary<string, string> SidToUsername { get; private set; } = new();

    public DashboardViewModel(Action<UserRow> navigateToDetail)
    {
        _navigateToDetail = navigateToDetail;
    }

    public void LoadAll()
    {
        RefreshUsers();
        RefreshEvents();
    }

    partial void OnSearchQueryChanged(string value) => ApplyUserFilter();

    private void ApplyUserFilter()
    {
        var query = SearchQuery.Trim();
        var matches = StandardUsers.Where(user => string.IsNullOrEmpty(query)
            || user.Username.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
        FilteredStandardUsers = new ObservableCollection<UserRow>(matches);
        SearchEmptyVisibility = string.IsNullOrEmpty(query) || matches.Count > 0
            ? Visibility.Collapsed : Visibility.Visible;
    }

    [RelayCommand]
    private void RefreshUsers()
    {
        try
        {
            UsersErrorMessage = string.Empty;
            UsersErrorVisibility = Visibility.Collapsed;
            var systemUsers = UserDiscovery.GetAllLocalUsers();

            foreach (var (sid, username, isAdmin) in systemUsers)
            {
                if (isAdmin) continue;
                var existing = UserRepository.GetBySid(sid);
                var isRestricted = existing?.IsRestricted ?? true;
                var dbUser = UserRepository.Upsert(sid, username, isRestricted);
                var limit = LimitRepository.GetByUserId(dbUser.Id);
                if (limit is null)
                {
                    LimitRepository.Upsert(new LimitConfig
                    {
                        UserId = dbUser.Id,
                        DailyMinutes = 120,
                        ScheduleStart = new TimeOnly(8, 0),
                        ScheduleEnd = new TimeOnly(22, 0)
                    });
                }
            }

            // Remove users who have been promoted to admin from the DB
            foreach (var (sid, username, isAdmin) in systemUsers)
            {
                if (!isAdmin) continue;
                UserRepository.DeleteBySid(sid);
            }

            var dbUsers = UserRepository.GetAll();
            var standard = dbUsers.Select(UserRow.FromDatabase).ToList();
            var admins = systemUsers
                .Where(u => u.IsAdmin)
                .Select(u => UserRow.ForAdmin(u.Sid, u.Username))
                .ToList();

            StandardUsers = new ObservableCollection<UserRow>(standard);
            AdminUsers = new ObservableCollection<UserRow>(admins);
            NoStandardUsersVisibility = standard.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ApplyUserFilter();
            LastRefreshedText = Waqti.Core.Localization.LocalizationManager.T(
                "last_refresh_format", LocalizedStrings.Instance.CurrentLanguage, DateTime.Now.ToString("t"));
            UsersErrorMessage = string.Empty;
            UsersErrorVisibility = Visibility.Collapsed;

            SidToUsername = standard.Concat(admins).ToDictionary(u => u.Sid, u => u.Username);
        }
        catch (Exception ex)
        {
            UsersErrorMessage = ex.Message;
            UsersErrorVisibility = Visibility.Visible;
        }
    }

    [RelayCommand]
    private void RefreshEvents()
    {
        try
        {
            EventsErrorMessage = string.Empty;
            EventsErrorVisibility = Visibility.Collapsed;
            var events = EventRepository.GetEvents();
            foreach (var evt in events)
            {
                evt.Username = SidToUsername.TryGetValue(evt.UserSid, out var name) ? name : evt.UserSid;
            }
            EventRecords = new ObservableCollection<EventRecord>(events);
            EventsEmptyVisibility = events.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            EventsErrorMessage = ex.Message;
            EventsErrorVisibility = Visibility.Visible;
        }
    }

    [RelayCommand]
    private void NavigateToUser(UserRow user)
    {
        _navigateToDetail(user);
    }
}
